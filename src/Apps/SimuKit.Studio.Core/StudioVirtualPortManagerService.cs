// -----------------------------------------------------------------------
//  <copyright file="StudioVirtualPortManagerService.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.IO.Ports;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.Core;

/// <summary>Owns Studio-created or Studio-reserved virtual serial leases for the application lifetime.</summary>
public sealed class StudioVirtualPortManagerService(IExtensionResolver resolver, TimeProvider timeProvider) : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, ActiveLease> _leases = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, IVirtualSerialPortProvider> _providers = new(StringComparer.Ordinal);

    /// <summary>Returns OS-visible serial endpoints without opening or reserving them.</summary>
    public Task<IReadOnlyList<string>> GetPhysicalPortsAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<string>>(
        () => SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray(), cancellationToken);

    /// <summary>Checks registered providers and reports optional management capabilities.</summary>
    public async Task<IReadOnlyList<StudioVirtualPortProviderInfo>> GetProvidersAsync(string settingsJson = "{}", string? configuredProviderId = null, CancellationToken cancellationToken = default)
    {
        using JsonDocument configuredSettings = JsonDocument.Parse(settingsJson);
        using JsonDocument defaultSettings = JsonDocument.Parse("{}");
        List<StudioVirtualPortProviderInfo> result = [];
        foreach (ExtensionDescriptor descriptor in resolver.Describe<IVirtualSerialPortProvider>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                JsonElement settings = StringComparer.Ordinal.Equals(descriptor.Id, configuredProviderId) ? configuredSettings.RootElement : defaultSettings.RootElement;
                IVirtualSerialPortProvider provider = GetProvider(descriptor.Id, settings);
                ProviderAvailability availability = await provider.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
                VirtualPortManagementCapabilities capabilities = GetManagementCapabilities(provider);
                result.Add(new(descriptor.Id, descriptor.Name, string.Join(", ", provider.Capabilities.Names.Order(StringComparer.Ordinal)),
                    availability.IsAvailable, availability.Reason ?? (availability.IsAvailable ? "Available" : "Not available"), capabilities));
            }
            // Provider factories and availability probes are extension code. A provider can be
            // misconfigured or fail with a provider-specific exception; keep that failure in
            // its row instead of letting one provider terminate the Studio dispatcher.
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                result.Add(new(descriptor.Id, descriptor.Name, string.Join(", ", descriptor.Capabilities.Keys.Order(StringComparer.Ordinal)),
                    false, GetRootMessage(exception), new(false, false, false, false, false)));
            }
        }
        return result;
    }

    /// <summary>Pairs acquired or reserved by this Studio process.</summary>
    public IReadOnlyList<StudioVirtualPortLeaseInfo> GetActiveLeases() => _leases.Values
        .Select(item => new StudioVirtualPortLeaseInfo(item.Lease.Id, item.Lease.ProviderId, item.Lease.ClientPort,
            item.Lease.SimulatorPort, item.Lease.IsOwned, item.Purpose))
        .OrderBy(item => item.ProviderId, StringComparer.Ordinal).ThenBy(item => item.ClientPort, StringComparer.Ordinal).ToArray();

    /// <summary>Returns provider-reported pair relationships only where an optional provider contract supports them.</summary>
    public async Task<IReadOnlyList<ManagedVirtualSerialPair>> GetProviderReportedPairsAsync(string settingsJson = "{}", string? configuredProviderId = null, CancellationToken cancellationToken = default)
    {
        using JsonDocument configuredSettings = JsonDocument.Parse(settingsJson);
        using JsonDocument defaultSettings = JsonDocument.Parse("{}");
        List<ManagedVirtualSerialPair> pairs = [];
        foreach (ExtensionDescriptor descriptor in resolver.Describe<IVirtualSerialPortProvider>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            JsonElement settings = StringComparer.Ordinal.Equals(descriptor.Id, configuredProviderId) ? configuredSettings.RootElement : defaultSettings.RootElement;
            try
            {
                IVirtualSerialPortProvider provider = GetProvider(descriptor.Id, settings);
                if (provider is not IVirtualSerialPortManagementCapability management || !management.ManagementCapabilities.CanEnumerateProviderPairs) continue;
                IReadOnlyList<ManagedVirtualSerialPair> reported = await management.ListManagedPairsAsync(cancellationToken).ConfigureAwait(false);
                pairs.AddRange(reported);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Provider construction failures are surfaced in GetProvidersAsync. Pair
                // enumeration is best-effort so an unavailable provider cannot crash refresh.
            }
        }
        return pairs;
    }

    /// <summary>Creates a new provider-owned pair using automatic or explicit provider-supported names.</summary>
    public async Task<StudioVirtualPortLeaseInfo> CreatePairAsync(string providerId, string providerSettingsJson,
        string clientPort, string simulatorPort, CancellationToken cancellationToken = default)
    {
        using JsonDocument settings = JsonDocument.Parse(providerSettingsJson);
        IVirtualSerialPortProvider provider = GetProvider(providerId, settings.RootElement);
        bool canCreate = provider is IVirtualSerialPortManagementCapability management
            ? management.ManagementCapabilities.CanCreatePairs
            : provider.Capabilities.Supports("dynamicAllocation");
        if (!canCreate)
            throw new NotSupportedException($"Provider '{providerId}' does not support dynamic pair allocation.");
        ProviderAvailability availability = await provider.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable) throw new InvalidOperationException(availability.Reason ?? $"Provider '{providerId}' is unavailable.");
        IVirtualSerialPortLease lease = await provider.AcquireAsync(new(clientPort, simulatorPort, DeleteOnDispose: true), cancellationToken).ConfigureAwait(false);
        return await TrackLeaseAsync(lease, "Created; Studio owns cleanup for this lease.").ConfigureAwait(false);
    }

    /// <summary>Reserves a user-selected existing pair without claiming deletion ownership.</summary>
    public async Task<StudioVirtualPortLeaseInfo> ReserveExistingPairAsync(string providerId, string providerSettingsJson,
        string clientPort, string simulatorPort, CancellationToken cancellationToken = default)
    {
        using JsonDocument settings = JsonDocument.Parse(providerSettingsJson);
        IVirtualSerialPortProvider provider = GetProvider(providerId, settings.RootElement);
        bool canReserve = provider is IVirtualSerialPortManagementCapability management
            ? management.ManagementCapabilities.CanReserveExistingPairs
            : provider.Capabilities.Supports("existingEndpoints");
        if (!canReserve)
            throw new NotSupportedException($"Provider '{providerId}' does not support reservation of existing endpoints.");
        ProviderAvailability availability = await provider.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable) throw new InvalidOperationException(availability.Reason ?? $"Provider '{providerId}' is unavailable.");
        IVirtualSerialPortLease lease = await provider.AcquireAsync(new(clientPort, simulatorPort, DeleteOnDispose: false), cancellationToken).ConfigureAwait(false);
        return await TrackLeaseAsync(lease, "Reserved; external endpoints will be left intact when released.").ConfigureAwait(false);
    }

    /// <summary>Releases one Studio-tracked lease, deleting only pairs whose lease owns cleanup.</summary>
    public async Task ReleaseAsync(string leaseId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_leases.TryRemove(leaseId, out ActiveLease? active)) return;
        try { await active.Lease.DisposeAsync().ConfigureAwait(false); }
        catch
        {
            _leases.TryAdd(leaseId, active);
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        List<Exception> failures = [];
        foreach (string id in _leases.Keys)
        {
            try { await ReleaseAsync(id).ConfigureAwait(false); }
            catch (Exception exception) { failures.Add(exception); }
        }
        if (failures.Count > 0) throw new AggregateException("One or more virtual port leases failed to clean up at Studio shutdown.", failures);
    }

    private async Task<StudioVirtualPortLeaseInfo> TrackLeaseAsync(IVirtualSerialPortLease lease, string purpose)
    {
        ActiveLease active = new(lease, purpose);
        if (!_leases.TryAdd(lease.Id, active))
        {
            await lease.DisposeAsync().ConfigureAwait(false);
            throw new InvalidOperationException("Provider returned a duplicate virtual port lease identifier.");
        }
        return new(lease.Id, lease.ProviderId, lease.ClientPort, lease.SimulatorPort, lease.IsOwned, purpose);
    }

    private IVirtualSerialPortProvider GetProvider(string providerId, JsonElement settings)
    {
        string serialized = settings.GetRawText();
        string key = providerId + "\n" + serialized;
        IVirtualSerialPortProvider provider = _providers.GetOrAdd(key, _ =>
            resolver.Create<IVirtualSerialPortProvider>(providerId, settings, new ExtensionContext(resolver, timeProvider, _ => { })));
        return provider;
    }

    private static VirtualPortManagementCapabilities GetManagementCapabilities(IVirtualSerialPortProvider provider) =>
        provider is IVirtualSerialPortManagementCapability optional ? optional.ManagementCapabilities :
        new(false, provider.Capabilities.Supports("dynamicAllocation"), provider.Capabilities.Supports("existingEndpoints"),
            provider.Capabilities.Supports("dynamicAllocation"), false);

    private static string GetRootMessage(Exception exception)
    {
        while (exception.InnerException is not null) exception = exception.InnerException;
        return exception.Message;
    }

    private sealed record ActiveLease(IVirtualSerialPortLease Lease, string Purpose);
}

/// <summary>Provider row for Virtual Port Manager.</summary>
public sealed record StudioVirtualPortProviderInfo(string Id, string Name, string Capabilities, bool IsAvailable,
    string Status, VirtualPortManagementCapabilities Management);

/// <summary>Studio-process lease row for Virtual Port Manager.</summary>
public sealed record StudioVirtualPortLeaseInfo(string Id, string ProviderId, string ClientPort, string SimulatorPort,
    bool IsOwned, string Purpose);
