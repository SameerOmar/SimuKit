// -----------------------------------------------------------------------
//  <copyright file="ProviderManagerViewModel.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Abstractions.Plugins;
using SimuKit.Studio.Core;

namespace SimuKit.Studio.ViewModels;

/// <summary>Inspects virtual-port providers and manages only leases acquired by this Studio process.</summary>
public partial class ProviderManagerViewModel(StudioVirtualPortManagerService manager, IStudioDialogs dialogs) : ObservableObject
{
    /// <summary>Provider statuses from the latest availability check.</summary>
    public ObservableCollection<ProviderStatusViewModel> Providers { get; } = [];
    /// <summary>Whether provider information has been populated.</summary>
    public bool HasProviders => Providers.Count > 0;
    /// <summary>Currently OS-visible physical endpoints.</summary>
    public ObservableCollection<string> PhysicalPorts { get; } = [];
    /// <summary>Active leases acquired or reserved by this Studio process.</summary>
    public ObservableCollection<StudioVirtualPortLeaseInfo> ActiveLeases { get; } = [];
    /// <summary>Whether this Studio process currently holds any provider leases or reservations.</summary>
    public bool HasActiveLeases => ActiveLeases.Count > 0;
    /// <summary>Pairs enumerated by providers that implement the optional management contract.</summary>
    public ObservableCollection<ManagedVirtualSerialPair> ProviderReportedPairs { get; } = [];
    /// <summary>Whether a provider reported manageable port pairs.</summary>
    public bool HasProviderReportedPairs => ProviderReportedPairs.Count > 0;
    /// <summary>Provider settings passed to provider factories as JSON.</summary>
    [ObservableProperty] private string _providerSettingsJson = "{}";
    /// <summary>Provider selected for create or reserve operations.</summary>
    [ObservableProperty] private string? _selectedProviderId;
    /// <summary>Capability and diagnostic details for the selected provider.</summary>
    public string SelectedProviderManagement => Providers.FirstOrDefault(provider => provider.Id == SelectedProviderId) is { } provider
        ? $"{provider.ManagementCapabilities}; {provider.Status}"
        : "Select a provider to inspect its management capabilities.";
    /// <summary>Capabilities of the currently selected provider, when available.</summary>
    public ProviderStatusViewModel? SelectedProvider
    {
        get => Providers.FirstOrDefault(provider => provider.Id == SelectedProviderId);
        set => SelectedProviderId = value?.Id;
    }
    /// <summary>Whether the selected provider is available and supports pair creation.</summary>
    public bool CanCreateSelectedPair => SelectedProvider is { IsAvailable: true, CanCreatePairs: true };
    /// <summary>Whether the selected provider is available and supports existing-pair reservation.</summary>
    public bool CanReserveSelectedPair => SelectedProvider is { IsAvailable: true, CanReserveExistingPairs: true };
    /// <summary>Whether a lease is currently selected for release.</summary>
    public bool HasSelectedLease => SelectedLease is not null;
    /// <summary>Client endpoint requested for allocation; supported providers accept `auto`.</summary>
    [ObservableProperty] private string _clientPortName = "auto";
    /// <summary>Simulator endpoint requested for allocation; supported providers accept `auto`.</summary>
    [ObservableProperty] private string _simulatorPortName = "auto";
    /// <summary>Existing endpoint to reserve for the client.</summary>
    [ObservableProperty] private string? _existingClientPort;
    /// <summary>Existing endpoint to reserve for the simulator.</summary>
    [ObservableProperty] private string? _existingSimulatorPort;
    /// <summary>Selected active lease.</summary>
    [ObservableProperty] private StudioVirtualPortLeaseInfo? _selectedLease;
    /// <summary>Summary from the last provider and endpoint refresh or management command.</summary>
    [ObservableProperty] private string _status = "Refresh providers and endpoints to inspect capabilities.";

    /// <summary>Refreshes provider diagnostics and OS endpoint listing without acquiring leases.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<StudioVirtualPortProviderInfo> providers = await manager.GetProvidersAsync(ProviderSettingsJson, SelectedProviderId, cancellationToken).ConfigureAwait(true);
            IReadOnlyList<string> ports = await manager.GetPhysicalPortsAsync(cancellationToken).ConfigureAwait(true);
            IReadOnlyList<ManagedVirtualSerialPair> reportedPairs = await manager.GetProviderReportedPairsAsync(ProviderSettingsJson, SelectedProviderId, cancellationToken).ConfigureAwait(true);
            Providers.Clear();
            foreach (StudioVirtualPortProviderInfo provider in providers)
            {
                VirtualPortManagementCapabilities caps = provider.Management;
                string management = $"Create {YesNo(caps.CanCreatePairs)} · reserve {YesNo(caps.CanReserveExistingPairs)} · list {YesNo(caps.CanEnumerateProviderPairs)} · delete {YesNo(caps.CanDeleteOwnedPairs)} · orphans {YesNo(caps.CanDetectOrphans)}";
                string capabilitySummary = caps.CanCreatePairs && caps.CanReserveExistingPairs ? "Create + reserve"
                    : caps.CanCreatePairs ? "Dynamic allocation"
                    : caps.CanReserveExistingPairs ? "Existing endpoints"
                    : "No pair management";
                string shortStatus = provider.IsAvailable ? "Available"
                    : provider.Status.Contains("requires", StringComparison.OrdinalIgnoreCase) ? "Needs settings"
                    : "Unavailable";
                string details = $"Transport: {provider.Capabilities}. {management}. Status: {provider.Status}";
                Providers.Add(new(provider.Id, provider.Name, capabilitySummary, provider.IsAvailable, shortStatus, details,
                    caps.CanCreatePairs, caps.CanReserveExistingPairs, caps.CanEnumerateProviderPairs, caps.CanDeleteOwnedPairs, caps.CanDetectOrphans));
            }
            PhysicalPorts.Clear();
            foreach (string port in ports) PhysicalPorts.Add(port);
            ProviderReportedPairs.Clear();
            foreach (ManagedVirtualSerialPair pair in reportedPairs) ProviderReportedPairs.Add(pair);
            OnPropertyChanged(nameof(HasProviders));
            OnPropertyChanged(nameof(HasProviderReportedPairs));
            OnPropertyChanged(nameof(SelectedProvider));
            OnPropertyChanged(nameof(CanCreateSelectedPair));
            OnPropertyChanged(nameof(CanReserveSelectedPair));
            if (!providers.Any(item => item.Id == SelectedProviderId))
                SelectedProviderId = providers.FirstOrDefault(item => item.IsAvailable && item.Management.CanCreatePairs)?.Id
                    ?? providers.FirstOrDefault(item => item.IsAvailable && item.Management.CanReserveExistingPairs)?.Id;
            OnPropertyChanged(nameof(SelectedProviderManagement));
            if (ExistingClientPort is null) ExistingClientPort = ports.FirstOrDefault();
            if (ExistingSimulatorPort is null) ExistingSimulatorPort = ports.Skip(1).FirstOrDefault();
            RefreshLeases();
            Status = $"Checked {Providers.Count} provider(s) and found {PhysicalPorts.Count} OS-visible serial endpoint(s). No external endpoint was opened or modified.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { Status = "Provider refresh canceled."; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        { Status = $"Provider refresh failed: {exception.Message}"; }
    }

    /// <summary>Creates a provider-owned pair through the registered provider contract.</summary>
    [RelayCommand]
    private async Task CreatePairAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedProviderId)) throw new InvalidOperationException("Select an available provider first.");
            StudioVirtualPortLeaseInfo pair = await manager.CreatePairAsync(SelectedProviderId, ProviderSettingsJson,
                ClientPortName, SimulatorPortName, cancellationToken).ConfigureAwait(true);
            RefreshLeases();
            SelectedLease = ActiveLeases.FirstOrDefault(item => item.Id == pair.Id);
            Status = $"Created {pair.ClientPort} ↔ {pair.SimulatorPort} using {pair.ProviderId}. Studio owns this lease's cleanup.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { Status = "Pair creation canceled. Provider startup rollback was requested."; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        { Status = $"Pair creation failed: {exception.Message}"; }
    }

    /// <summary>Reserves two existing OS endpoints without acquiring deletion ownership.</summary>
    [RelayCommand]
    private async Task ReservePairAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedProviderId)) throw new InvalidOperationException("Select an existing-endpoint provider first.");
            if (string.IsNullOrWhiteSpace(ExistingClientPort) || string.IsNullOrWhiteSpace(ExistingSimulatorPort))
                throw new InvalidOperationException("Select both existing endpoints first.");
            StudioVirtualPortLeaseInfo pair = await manager.ReserveExistingPairAsync(SelectedProviderId, ProviderSettingsJson,
                ExistingClientPort, ExistingSimulatorPort, cancellationToken).ConfigureAwait(true);
            RefreshLeases();
            SelectedLease = ActiveLeases.FirstOrDefault(item => item.Id == pair.Id);
            Status = $"Reserved {pair.ClientPort} ↔ {pair.SimulatorPort}. Releasing the reservation leaves both external endpoints intact.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { Status = "Pair reservation canceled."; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        { Status = $"Pair reservation failed: {exception.Message}"; }
    }

    /// <summary>Releases the selected lease, confirming before deleting an owned pair.</summary>
    [RelayCommand]
    private async Task ReleasePairAsync(CancellationToken cancellationToken)
    {
        StudioVirtualPortLeaseInfo? pair = SelectedLease;
        if (pair is null) { Status = "Select an active lease first."; return; }
        if (pair.IsOwned)
        {
            bool approved = dialogs is IStudioVirtualPortDialogs asyncDialogs
                ? await asyncDialogs.ConfirmDeleteOwnedVirtualPairAsync(pair.ClientPort, pair.SimulatorPort, cancellationToken).ConfigureAwait(true)
                : dialogs.ConfirmDeleteOwnedVirtualPair(pair.ClientPort, pair.SimulatorPort);
            if (!approved) { Status = "Owned pair cleanup canceled; lease remains active."; return; }
        }
        try
        {
            await manager.ReleaseAsync(pair.Id, cancellationToken).ConfigureAwait(true);
            RefreshLeases();
            SelectedLease = null;
            Status = pair.IsOwned
                ? $"Released the owned pair {pair.ClientPort} ↔ {pair.SimulatorPort}; provider cleanup completed."
                : $"Released the reservation for {pair.ClientPort} ↔ {pair.SimulatorPort}; external endpoints were left intact.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { Status = "Lease release canceled before cleanup started."; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        { Status = $"Lease release failed; the lease remains listed for retry: {exception.Message}"; RefreshLeases(); }
    }

    private void RefreshLeases()
    {
        string? selectedId = SelectedLease?.Id;
        ActiveLeases.Clear();
        foreach (StudioVirtualPortLeaseInfo lease in manager.GetActiveLeases()) ActiveLeases.Add(lease);
        SelectedLease = ActiveLeases.FirstOrDefault(item => item.Id == selectedId);
        OnPropertyChanged(nameof(HasActiveLeases));
    }

    private static string YesNo(bool value) => value ? "yes" : "no";

    partial void OnSelectedProviderIdChanged(string? value)
    {
        OnPropertyChanged(nameof(SelectedProviderManagement));
        OnPropertyChanged(nameof(SelectedProvider));
        OnPropertyChanged(nameof(CanCreateSelectedPair));
        OnPropertyChanged(nameof(CanReserveSelectedPair));
    }

    partial void OnSelectedLeaseChanged(StudioVirtualPortLeaseInfo? value) => OnPropertyChanged(nameof(HasSelectedLease));
}
