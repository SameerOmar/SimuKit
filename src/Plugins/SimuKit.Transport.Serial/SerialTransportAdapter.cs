// -----------------------------------------------------------------------
//  <copyright file="SerialTransportAdapter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Transport.Serial;

internal sealed class SerialTransportAdapter : ITransportAdapter
{
    private static readonly JsonElement EmptySettings = JsonDocument.Parse("{}").RootElement.Clone();
    private readonly SerialPortConfiguration _configuration;
    private readonly IExtensionResolver _resolver;
    private readonly ISerialPortConnectionFactory _connectionFactory;
    private readonly TimeProvider _timeProvider;
    private readonly Action<Diagnostic> _reportDiagnostic;
    private readonly Channel<WriteRequest> _writes;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly string _endpointId = $"serial://{Guid.NewGuid():N}";
    private ISerialPortConnection? _port;
    private IVirtualSerialPortLease? _lease;
    private IVirtualSerialPortProvider? _provider;
    private SimulationEndpoint? _endpoint;
    private Task? _writer;
    private int _stopped;

    public SerialTransportAdapter(SerialPortConfiguration configuration, IExtensionResolver resolver,
        ISerialPortConnectionFactory connectionFactory, TimeProvider timeProvider, Action<Diagnostic> reportDiagnostic)
    {
        _configuration = configuration;
        _resolver = resolver;
        _connectionFactory = connectionFactory;
        _timeProvider = timeProvider;
        _reportDiagnostic = reportDiagnostic;
        _writes = Channel.CreateBounded<WriteRequest>(new BoundedChannelOptions(configuration.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
    }

    public TransportCapabilities Capabilities { get; } = new(ImmutableHashSet.Create(StringComparer.Ordinal, "serial", "byte-stream", "binary"));

    public async ValueTask<SimulationEndpoint> StartAsync(TransportStartContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        if (_endpoint is not null)
        {
            throw new InvalidOperationException("Serial transport can start only once.");
        }

        try
        {
            string? portName = _configuration.PortName;
            if (_configuration.Mode == SerialPortMode.Virtual)
            {
                _lease = await AcquireLeaseAsync(cancellationToken).ConfigureAwait(false);
                portName = _lease.SimulatorPort;
            }

            _port = _connectionFactory.Create(portName!, _configuration);
            await _port.OpenAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _writer = WriteLoopAsync(_lifetime.Token);
            ImmutableDictionary<string, string> metadata = ImmutableDictionary<string, string>.Empty
                .Add("portMode", _configuration.Mode.ToString().ToLowerInvariant())
                .Add("simulatorPort", portName!)
                .Add("baudRate", _configuration.BaudRate.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Add("dataBits", _configuration.DataBits.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Add("parity", _configuration.Parity.ToString())
                .Add("stopBits", _configuration.StopBits.ToString())
                .Add("handshake", _configuration.Handshake.ToString());
            string address = portName!;
            if (_lease is { } lease)
            {
                metadata = metadata.Add("clientPort", lease.ClientPort).Add("providerId", lease.ProviderId)
                    .Add("leaseId", lease.Id).Add("owned", lease.IsOwned.ToString());
                address = lease.ClientPort;
            }

            _endpoint = new SimulationEndpoint("serial", address, metadata);
            return _endpoint;
        }
        catch
        {
            await ReleaseResourcesAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async IAsyncEnumerable<TransportEnvelope> ReceiveAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ISerialPortConnection port = _port ?? throw new InvalidOperationException("Serial transport must start before receiving.");
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        byte[] buffer = new byte[_configuration.ReadBufferSize];
        while (!linked.IsCancellationRequested)
        {
            using CancellationTokenSource? timeout = _configuration.ReadTimeoutMilliseconds == 0 ? null : new CancellationTokenSource(TimeSpan.FromMilliseconds(_configuration.ReadTimeoutMilliseconds), _timeProvider);
            using CancellationTokenSource? readToken = timeout is null ? null : CancellationTokenSource.CreateLinkedTokenSource(linked.Token, timeout.Token);
            int count;
            try
            {
                count = await port.ReadAsync(buffer, readToken?.Token ?? linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!linked.IsCancellationRequested) { continue; }

            if (count == 0)
            {
                yield break;
            }

            yield return new TransportEnvelope(_endpointId, buffer.AsSpan(0, count), timestamp: _timeProvider.GetUtcNow());
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    public async ValueTask SendAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (_endpoint is null)
        {
            throw new InvalidOperationException("Serial transport must start before sending.");
        }

        if (envelope.Payload.Length > _configuration.MaximumWriteBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(envelope), $"Serial payload exceeds {_configuration.MaximumWriteBytes} bytes.");
        }

        byte[] payload = envelope.Payload.ToArray();
        TaskCompletionSource completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        using ITimer? timeout = _configuration.WriteTimeoutMilliseconds > 0
            ? _timeProvider.CreateTimer(_ => { try { linked.Cancel(); } catch (ObjectDisposedException) { } }, null,
                TimeSpan.FromMilliseconds(_configuration.WriteTimeoutMilliseconds), Timeout.InfiniteTimeSpan)
            : null;
        await _writes.Writer.WriteAsync(new WriteRequest(payload, completion, linked.Token), linked.Token).ConfigureAwait(false);
        await completion.Task.WaitAsync(linked.Token).ConfigureAwait(false);
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();
        _writes.Writer.TryComplete();
        List<Exception> failures = new List<Exception>();
        if (_port is not null)
        {
            try
            {
                await _port.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception error) { failures.Add(error); }
        }

        if (_writer is not null)
        {
            try
            {
                await _writer.ConfigureAwait(false);
            }
            catch (Exception error) when (error is not OperationCanceledException) { failures.Add(error); }
        }

        FailPendingWrites(new ObjectDisposedException(nameof(SerialTransportAdapter)));
        if (failures.Count > 0)
        {
            throw new AggregateException("Serial transport stop failed.", failures);
        }
    }

    public async ValueTask DisposeAsync()
    {
        List<Exception> failures = new List<Exception>();
        try
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error) { failures.Add(error); }

        try
        {
            await ReleaseResourcesAsync().ConfigureAwait(false);
        }
        catch (Exception error) { failures.Add(error); }
        finally { _lifetime.Dispose(); }

        if (failures.Count > 0)
        {
            throw new AggregateException("Serial transport disposal failed.", failures);
        }
    }

    private async Task WriteLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (WriteRequest? request in _writes.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    request.CancellationToken.ThrowIfCancellationRequested();
                    await _port!.WriteAsync(request.Payload, request.CancellationToken).ConfigureAwait(false);
                    request.Completion.TrySetResult();
                }
                catch (Exception error) { request.Completion.TrySetException(error); }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally { FailPendingWrites(new ObjectDisposedException(nameof(SerialTransportAdapter))); }
    }

    private async ValueTask<IVirtualSerialPortLease> AcquireLeaseAsync(CancellationToken cancellationToken)
    {
        JsonElement selection = _configuration.VirtualPort!.Value;
        string providerId = selection.GetProperty("plugin").GetString()!;
        JsonElement settings = selection.TryGetProperty("settings", out JsonElement configured) ? configured : EmptySettings;
        string[] required = selection.TryGetProperty("requiredCapabilities", out JsonElement caps) && caps.ValueKind == JsonValueKind.Object
            ? caps.EnumerateObject().Where(value => value.Value.ValueKind == JsonValueKind.True).Select(value => value.Name).ToArray()
            : caps.ValueKind == JsonValueKind.Array ? caps.EnumerateArray().Select(value => value.GetString()!).ToArray() : Array.Empty<string>();
        IReadOnlyList<ExtensionDescriptor> descriptors = _resolver.Describe<IVirtualSerialPortProvider>();
        string[] preferences = selection.TryGetProperty("preferredProviders", out JsonElement preferred) && preferred.ValueKind == JsonValueKind.Array
            ? preferred.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString()!).ToArray()
            : Array.Empty<string>();
        Dictionary<string, int> preferenceOrder = preferences.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => pair.index, StringComparer.Ordinal);
        string[] ids = providerId == "auto"
            ? descriptors.Where(descriptor => required.All(capability => descriptor.Capabilities.ContainsKey(capability)))
                .OrderBy(descriptor => preferenceOrder.TryGetValue(descriptor.Id, out int index) ? index : int.MaxValue)
                .ThenBy(descriptor => descriptor.Id, StringComparer.Ordinal).Select(descriptor => descriptor.Id).ToArray()
            : new[] { providerId };
        List<string> failures = new List<string>();
        foreach (string? id in ids)
        {
            IVirtualSerialPortProvider? provider = null;
            IVirtualSerialPortLease? lease = null;
            Exception? failure = null;
            try
            {
                JsonElement providerSettings = ReadProviderSettings(selection, id);
                provider = _resolver.Create<IVirtualSerialPortProvider>(id, providerSettings, CreateContext());
                ProviderAvailability availability = await provider.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
                if (!availability.IsAvailable || required.Any(capability => !provider.Capabilities.Supports(capability)))
                {
                    throw new InvalidOperationException(availability.Reason ?? "Provider is unavailable or does not satisfy the required capabilities.");
                }

                lease = await provider.AcquireAsync(ParseVirtualOptions(settings), cancellationToken).ConfigureAwait(false);
                if (!StringComparer.Ordinal.Equals(provider.Id, lease.ProviderId) || string.IsNullOrWhiteSpace(lease.ClientPort) || string.IsNullOrWhiteSpace(lease.SimulatorPort))
                {
                    throw new InvalidOperationException("Virtual serial provider returned an invalid lease.");
                }

                _provider = provider;
                return lease;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (lease is not null)
                {
                    await lease.DisposeAsync().ConfigureAwait(false);
                }

                if (provider is IAsyncDisposable cancelledProvider)
                {
                    await cancelledProvider.DisposeAsync().ConfigureAwait(false);
                }

                throw;
            }
            catch (Exception error) { failure = error; }

            if (lease is not null)
            {
                try
                {
                    await lease.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception cleanupError) { failure = new AggregateException(failure!, cleanupError); }
            }

            if (provider is IAsyncDisposable disposable)
            {
                try
                {
                    await disposable.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception cleanupError) { failure = failure is null ? cleanupError : new AggregateException(failure, cleanupError); }
            }

            failures.Add($"{id}: {failure?.Message ?? "provider did not acquire a lease"}");
            if (providerId != "auto")
            {
                throw new InvalidOperationException($"Virtual serial provider '{id}' could not acquire a lease: {failure?.Message}", failure);
            }
        }

        throw new InvalidOperationException("No registered virtual serial provider is available" + (failures.Count == 0 ? "." : $": {string.Join("; ", failures)}."));
    }

    private static JsonElement ReadProviderSettings(JsonElement selection, string providerId)
    {
        return selection.TryGetProperty("providerSettings", out JsonElement providerSettings) && providerSettings.ValueKind == JsonValueKind.Object &&
        providerSettings.TryGetProperty(providerId, out JsonElement configured) ? configured : EmptySettings;
    }

    private ExtensionContext CreateContext()
    {
        return new(_resolver, _timeProvider, _reportDiagnostic);
    }

    private static VirtualSerialPortOptions ParseVirtualOptions(JsonElement settings)
    {
        string client = ReadPort(settings, "clientPort");
        string simulator = ReadPort(settings, "simulatorPort");
        bool delete = settings.TryGetProperty("deleteOnDispose", out JsonElement value) && value.ValueKind == JsonValueKind.True;
        return new VirtualSerialPortOptions(client, simulator, delete);
    }
    private static string ReadPort(JsonElement settings, string name)
    {
        return settings.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
        ? value.GetString()! : throw new ArgumentException($"virtualPort.settings.{name} must be a non-empty port name.");
    }

    private async ValueTask ReleaseResourcesAsync()
    {
        List<Exception> failures = new List<Exception>();
        if (_port is { } port)
        {
            _port = null;
            try
            {
                await port.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error) { failures.Add(error); }
        }

        if (_lease is { } lease)
        {
            _lease = null;
            try
            {
                await lease.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error) { failures.Add(error); }
        }

        if (_provider is IAsyncDisposable provider)
        {
            try
            {
                await provider.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error) { failures.Add(error); }
        }

        _provider = null;
        if (failures.Count > 0)
        {
            throw new AggregateException("One or more serial resources failed to dispose.", failures);
        }
    }
    private void FailPendingWrites(Exception error)
    {
        while (_writes.Reader.TryRead(out WriteRequest? pending))
        {
            pending.Completion.TrySetException(error);
        }
    }
    private sealed record WriteRequest(byte[] Payload, TaskCompletionSource Completion, CancellationToken CancellationToken);
}
