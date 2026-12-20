// -----------------------------------------------------------------------
//  <copyright file="SimulatorRuntime.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Engine.Internal;

internal sealed class SimulatorRuntime : IAsyncDisposable
{
    private readonly Guid _sessionId;
    private readonly SimulatorDefinition _definition;
    private readonly ITransportAdapter _transport;
    private readonly IFramingAdapter? _framing;
    private readonly IProtocolAdapter _protocol;
    private readonly ISimulatorBehaviorAdapter _behavior;
    private readonly SimulationEngineOptions _options;
    private readonly EngineTraceBuffer _trace;
    private readonly CancellationTokenSource _lifetime;
    private readonly Channel<ActorCommand> _mailbox;
    private readonly OutboundScheduler _outbox;
    private readonly CommunicationSessionCoordinator _communicationSessions;
    private readonly ScheduledEventScheduler _scheduledEvents;
    private readonly ProtocolContext _protocolContext;
    private readonly FramingContext _framingContext;
    private readonly JsonElement _behaviorSettings;
    private readonly JsonElement _profileDocument;
    private readonly FaultPipeline _faults;
    private readonly ImmutableDictionary<string, ICommittedActionExecutor> _postCommitActions;
    private readonly SemaphoreSlim _framingGate = new(1, 1);
    private readonly string _initialState;
    private readonly ImmutableDictionary<string, JsonElement> _initialVariables;
    private SimulatorSnapshot _snapshot;
    private Task? _actorTask;
    private Task? _receiveTask;
    private Action<Diagnostic>? _fatalHandler;
    private readonly TaskCompletionSource _actorStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _receiveStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _transportStarted;
    private int _disposed;
    private long _generation;

    private SimulatorRuntime(
        Guid sessionId,
        SimulatorDefinition definition,
        ITransportAdapter transport,
        IFramingAdapter? framing,
        IProtocolAdapter protocol,
        ISimulatorBehaviorAdapter behavior,
        SimulationEngineOptions options,
        EngineTraceBuffer trace,
        CancellationToken lifetimeToken,
        JsonElement profileDocument,
        FaultPipeline faults,
        ImmutableDictionary<string, ICommittedActionExecutor> postCommitActions)
    {
        _sessionId = sessionId;
        _definition = definition;
        _transport = transport;
        _framing = framing;
        _protocol = protocol;
        _behavior = behavior;
        _options = options;
        _trace = trace;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        _mailbox = Channel.CreateBounded<ActorCommand>(new BoundedChannelOptions(options.MailboxCapacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });
        _behaviorSettings = definition.Behavior.Settings.Clone();
        _profileDocument = profileDocument.ValueKind == JsonValueKind.Object ? profileDocument.Clone() : default;
        _faults = faults;
        _postCommitActions = postCommitActions;
        (_initialState, _initialVariables) = ReadInitialState(profileDocument);
        _snapshot = new SimulatorSnapshot(definition.Id, _initialState, _initialVariables);
        _protocolContext = new ProtocolContext(definition.Id, definition.Protocol.Settings.Clone());
        _framingContext = new FramingContext(definition.Id, definition.Framing?.Settings.Clone() ?? EmptyObject());
        _communicationSessions = new CommunicationSessionCoordinator(options.TimeProvider,
            maximumPendingExchanges: definition.Communication.MaximumPendingExchanges);
        _outbox = new OutboundScheduler(
            transport,
            options,
            () => Interlocked.Read(ref _generation),
            (code, correlation, length) => trace.Record("Diagnostic", definition.Id, correlation, diagnostic: new Diagnostic(code, DiagnosticSeverity.Error, "Outbound transport operation failed or was rejected.", SessionId: sessionId, SimulatorId: definition.Id, CorrelationId: correlation)),
            (kind, correlation, length) => trace.Record(kind, definition.Id, correlation, length));
        _scheduledEvents = new ScheduledEventScheduler(options, () => Interlocked.Read(ref _generation), DispatchScheduledEventAsync,
            (code, eventName) => Report(code, "A scheduled behavior event could not be queued or dispatched.", eventName),
            (kind, eventName) => trace.Record(kind, definition.Id, eventName));
    }

    public string SimulatorId => _definition.Id;
    public SimulationEndpoint Endpoint { get; private set; } = null!;
    public SimulatorSnapshot Snapshot => Volatile.Read(ref _snapshot);
    public long Generation => Interlocked.Read(ref _generation);

    public IReadOnlyList<Diagnostic> ValidateBehaviorProfile()
    {
        bool requiresProfile = _behavior is ISimulatorProfileValidator || _postCommitActions.Values.Any(action => action is ISimulatorProfileValidator);
        if (requiresProfile && _profileDocument.ValueKind != JsonValueKind.Object)
        {
            return [new Diagnostic("CFG_BEHAVIOR_PROFILE_REQUIRED", DiagnosticSeverity.Error,
                "A selected behavior or action extension requires the full validated simulator profile.", JsonPointer: "/behavior")];
        }

        IEnumerable<Diagnostic> diagnostics = (_behavior is ISimulatorProfileValidator validator ? validator.ValidateProfile(_profileDocument) : [])
            .Concat(_postCommitActions.Values.OfType<ISimulatorProfileValidator>().SelectMany(actionValidator => actionValidator.ValidateProfile(_profileDocument)));
        return diagnostics
            .Select(diagnostic => diagnostic with { SessionId = _sessionId, SimulatorId = SimulatorId })
            .ToArray();
    }

    public void SetFatalHandler(Action<Diagnostic> fatalHandler)
    {
        _fatalHandler = fatalHandler;
    }

    public static async ValueTask<SimulatorRuntime> CreateAsync(
        Guid sessionId,
        SimulatorDefinition definition,
        JsonElement profileDocument,
        IExtensionResolver resolver,
        SimulationEngineOptions options,
        EngineTraceBuffer trace,
        CancellationToken startupToken,
        CancellationToken lifetimeToken)
    {
        ITransportAdapter? transport = null;
        IFramingAdapter? framing = null;
        IProtocolAdapter? protocol = null;
        ISimulatorBehaviorAdapter? behavior = null;
        ExtensionContext extensionContext = new ExtensionContext(resolver, options.TimeProvider, diagnostic => trace.Record("PluginDiagnostic", definition.Id, diagnostic: diagnostic with { SessionId = sessionId, SimulatorId = definition.Id }));
        FaultPipeline? faults = null;
        ImmutableDictionary<string, ICommittedActionExecutor>.Builder postCommitActions = ImmutableDictionary.CreateBuilder<string, ICommittedActionExecutor>(StringComparer.Ordinal);
        try
        {
            faults = await FaultPipeline.CreateAsync(profileDocument, definition.Id, resolver, extensionContext, startupToken).ConfigureAwait(false);
            transport = resolver.Create<ITransportAdapter>(definition.Transport.PluginId, definition.Transport.Settings, extensionContext);
            if (definition.Framing is { } framingSelection)
            {
                framing = resolver.Create<IFramingAdapter>(framingSelection.PluginId, framingSelection.Settings, extensionContext);
            }

            protocol = resolver.Create<IProtocolAdapter>(definition.Protocol.PluginId, definition.Protocol.Settings, extensionContext);
            ValidateWireByteOwnership(sessionId, definition.Id, framing, protocol);
            behavior = resolver.Create<ISimulatorBehaviorAdapter>(definition.Behavior.PluginId, definition.Behavior.Settings, extensionContext);
            foreach (string pluginId in EnumeratePostCommitActionPluginIds(profileDocument).Distinct(StringComparer.Ordinal))
            {
                postCommitActions.Add(pluginId, resolver.Create<ICommittedActionExecutor>(pluginId, EmptyObject(), extensionContext));
            }

            return new SimulatorRuntime(sessionId, definition, transport, framing, protocol, behavior, options, trace, lifetimeToken, profileDocument, faults, postCommitActions.ToImmutable());
        }
        catch
        {
            foreach (ICommittedActionExecutor executor in postCommitActions.Values) await executor.DisposeAsync().ConfigureAwait(false);
            if (faults is not null) await faults.DisposeAsync().ConfigureAwait(false);
            await DisposeCreatedAsync(behavior, transport, trace, definition.Id).ConfigureAwait(false);
            throw;
        }
    }

    public async ValueTask StartTransportAsync(CancellationToken cancellationToken)
    {
        try
        {
            Endpoint = await _transport.StartAsync(new TransportStartContext(SimulatorId, cancellationToken), cancellationToken).ConfigureAwait(false);
            _transportStarted = true;
            _trace.Record("SimulatorEndpointReady", SimulatorId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new AdapterOperationException("TRANSPORT_START_FAILED", "A simulator transport failed to start.", exception);
        }
    }

    public async ValueTask InitializeBehaviorAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _behavior.InitializeAsync(new SimulatorContext(SimulatorId, _behaviorSettings, _options.TimeProvider), cancellationToken).ConfigureAwait(false);
            _trace.Record("BehaviorInitialized", SimulatorId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new AdapterOperationException("BEHAVIOR_INITIALIZE_FAILED", "A simulator behavior failed to initialize.", exception);
        }
    }

    public async ValueTask StartWorkersAsync(CancellationToken cancellationToken)
    {
        _actorTask = Task.Run(ProcessActorAsync);
        await _actorStarted.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        await _outbox.StartAsync(cancellationToken).ConfigureAwait(false);
        await _scheduledEvents.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask StartIngressAsync(CancellationToken sessionToken)
    {
        _receiveTask = Task.Run(() => ReceiveAsync(sessionToken));
        await _receiveStarted.Task.WaitAsync(sessionToken).ConfigureAwait(false);
    }

    public async ValueTask TriggerEventAsync(SimulatorEvent simulatorEvent, CancellationToken cancellationToken)
    {
        EventCommand command = new EventCommand(simulatorEvent, cancellationToken);
        await WriteCommandAsync(command, cancellationToken).ConfigureAwait(false);
        await command.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask ResetAsync(CancellationToken cancellationToken)
    {
        ResetCommand command = new ResetCommand(cancellationToken);
        await WriteCommandAsync(command, cancellationToken).ConfigureAwait(false);
        await command.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        _communicationSessions.ResetAll();
    }

    public ValueTask<CommunicationAcknowledgmentResult> SendWithAcknowledgmentAsync(
        string connectionId, string correlationId, ReadOnlyMemory<byte> encodedRequest, TimeSpan timeout, int maximumRetries,
        CancellationToken cancellationToken)
    {
        long exchangeGeneration = Generation;
        return _communicationSessions.SendUntilAcknowledgedAsync(connectionId, correlationId, encodedRequest,
            (request, token) => EnqueueCommunicationRequestAsync(connectionId, correlationId, request, exchangeGeneration, token),
            timeout, maximumRetries, cancellationToken);
    }

    public ValueTask<CommunicationAcknowledgmentResult> SendWithAcknowledgmentAsync(
        string connectionId, string correlationId, ReadOnlyMemory<byte> encodedRequest, CancellationToken cancellationToken)
    {
        CommunicationSessionSettings settings = _definition.Communication;
        return SendWithAcknowledgmentAsync(connectionId, correlationId, encodedRequest,
            TimeSpan.FromMilliseconds(settings.AcknowledgmentTimeoutMilliseconds), settings.MaximumRetries, cancellationToken);
    }

    private async ValueTask EnqueueCommunicationRequestAsync(string connectionId, string correlationId, ReadOnlyMemory<byte> request,
        long generation, CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte> payload = request;
        if (_framing is not null)
        {
            await _framingGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                payload = _framing.Frame(request, _framingContext).ToArray();
            }
            finally
            {
                _framingGate.Release();
            }
        }

        TransportEnvelope envelope = new(Endpoint.Address, payload.Span, connectionId, correlationId);
        await _outbox.EnqueueAsync(envelope, TimeSpan.Zero, generation, cancellationToken).ConfigureAwait(false);
    }

    public bool AcknowledgeCommunication(string connectionId, string correlationId) => _communicationSessions.Acknowledge(connectionId, correlationId);

    public bool RejectCommunication(string connectionId, string correlationId) => _communicationSessions.Reject(connectionId, correlationId);

    public async ValueTask SetVariableAsync(string name, JsonElement value, CancellationToken cancellationToken)
    {
        SetVariableCommand command = new SetVariableCommand(name, value.Clone(), cancellationToken);
        await WriteCommandAsync(command, cancellationToken).ConfigureAwait(false);
        await command.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask SetFaultEnabledAsync(string faultId, bool enabled, CancellationToken cancellationToken)
    {
        SetFaultCommand command = new SetFaultCommand(faultId, enabled, cancellationToken);
        await WriteCommandAsync(command, cancellationToken).ConfigureAwait(false);
        await command.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask ScheduleSendAsync(TransportEnvelope envelope, TimeSpan delay, CancellationToken cancellationToken)
    {
        return _outbox.EnqueueAsync(envelope, delay, Generation, cancellationToken);
    }

    public async ValueTask StopAndDisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            _lifetime.Cancel();
        }
        catch (AggregateException) { _trace.Record("CancellationCallbackFailed", SimulatorId); }

        _communicationSessions.ResetAll();

        _mailbox.Writer.TryComplete();

        if (_transportStarted)
        {
            try
            {
                await _transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch { _trace.Record("TransportStopFailed", SimulatorId); }
        }

        await ObserveWorkerAsync(_receiveTask).ConfigureAwait(false);
        await ObserveWorkerAsync(_actorTask).ConfigureAwait(false);
        Exception? cleanupFailure = null;
        try { await _scheduledEvents.DisposeAsync().ConfigureAwait(false); }
        catch (Exception exception) { cleanupFailure = exception; _trace.Record("ScheduledEventsDisposeFailed", SimulatorId); }
        try
        {
            await _outbox.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) { cleanupFailure = exception; _trace.Record("OutboxDisposeFailed", SimulatorId); }

        try
        {
            await _faults.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) { cleanupFailure ??= exception; _trace.Record("FaultStrategiesDisposeFailed", SimulatorId); }

        foreach (ICommittedActionExecutor action in _postCommitActions.Values)
        {
            try { await action.DisposeAsync().ConfigureAwait(false); }
            catch (Exception exception) { cleanupFailure ??= exception; _trace.Record("PostCommitActionDisposeFailed", SimulatorId); }
        }

        try
        {
            await DisposeCreatedAsync(_behavior, _transport).ConfigureAwait(false);
        }
        catch (Exception exception) { cleanupFailure ??= exception; }
        finally
        {
            _framingGate.Dispose();
            _lifetime.Dispose();
            _trace.Record("SimulatorDisposed", SimulatorId);
        }

        if (cleanupFailure is not null)
        {
            throw new SimulationEngineException("ENGINE_CLEANUP_FAILED", "One or more simulator resources failed to dispose.", innerException: cleanupFailure);
        }
    }

    public ValueTask DisposeAsync()
    {
        return StopAndDisposeAsync();
    }

    private async Task ReceiveAsync(CancellationToken sessionToken)
    {
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(sessionToken, _lifetime.Token);
        CancellationToken cancellationToken = linked.Token;
        Dictionary<string, BufferedStreamState> streamBuffer = new Dictionary<string, BufferedStreamState>(StringComparer.Ordinal);
        try
        {
            _receiveStarted.TrySetResult();
            IAsyncEnumerator<TransportEnvelope> receiver = _transport.ReceiveAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                Task<bool> pendingRead = receiver.MoveNextAsync().AsTask();
                while (true)
                {
                    if (_framing is not null && streamBuffer.Count > 0)
                    {
                        TimeSpan? timeout = _framing.GetIdleFrameTimeout(_framingContext);
                        BufferedStreamState[] pendingBuffers = streamBuffer.Values.Where(state => state.Bytes.Count > 0 && state.LastEnvelope is not null).ToArray();
                        if (timeout is { } idleTimeout && idleTimeout > TimeSpan.Zero && pendingBuffers.Length > 0)
                        {
                            DateTimeOffset now = _options.TimeProvider.GetUtcNow();
                            DateTimeOffset nextDue = pendingBuffers.Min(state => state.LastReceivedAt + idleTimeout);
                            TimeSpan remaining = nextDue - now;
                            if (remaining <= TimeSpan.Zero)
                            {
                                foreach (BufferedStreamState? state in pendingBuffers.Where(state => now - state.LastReceivedAt >= idleTimeout))
                                {
                                    await DrainFramesAsync(state.Bytes, state.LastEnvelope!, cancellationToken, idleFlush: true).ConfigureAwait(false);
                                    if (state.Bytes.Count == 0)
                                    {
                                        state.LastEnvelope = null;
                                    }
                                    else
                                    {
                                        state.LastReceivedAt = now;
                                    }
                                }

                                continue;
                            }

                            using CancellationTokenSource timerCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                            Task timer = Task.Delay(remaining, _options.TimeProvider, timerCancellation.Token);
                            Task completed = await Task.WhenAny(pendingRead, timer).ConfigureAwait(false);
                            if (completed == timer)
                            {
                                try
                                {
                                    await timer.ConfigureAwait(false);
                                }
                                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }

                                continue;
                            }

                            timerCancellation.Cancel();
                        }
                    }

                    if (!await pendingRead.ConfigureAwait(false))
                    {
                        break;
                    }

                    TransportEnvelope envelope = receiver.Current;
                    pendingRead = receiver.MoveNextAsync().AsTask();
                    _trace.Record("TransportReceived", SimulatorId, envelope.CorrelationId, envelope.Payload.Length);
                    if (_framing is null)
                    {
                        if (envelope.Payload.Length > _options.MaximumFrameBytes)
                        {
                            Report("FRAME_LIMIT", "Transport message exceeds the configured frame bound.", envelope.CorrelationId);
                            continue;
                        }

                        await DecodeAndQueueAsync(envelope, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    string connectionKey = envelope.ConnectionId ?? string.Empty;
                    if (!streamBuffer.TryGetValue(connectionKey, out BufferedStreamState? stream))
                    {
                        if (streamBuffer.Count >= _options.MaximumStreamConnections)
                        {
                            Report("FRAME_CONNECTION_LIMIT", "Simulator exceeded its bounded number of stream frame buffers.", envelope.CorrelationId);
                            continue;
                        }

                        streamBuffer.Add(connectionKey, stream = new BufferedStreamState());
                    }

                    long totalBufferedBytes = streamBuffer.Values.Sum(existing => (long)existing.Bytes.Count);
                    if (stream.Bytes.Count + envelope.Payload.Length > _options.MaximumFrameBytes ||
                        totalBufferedBytes + envelope.Payload.Length > _options.MaximumBufferedBytes)
                    {
                        stream.Bytes.Clear();
                        Report("FRAME_BUFFER_LIMIT", "Buffered stream data exceeds a configured per-frame or aggregate bound.", envelope.CorrelationId);
                        continue;
                    }

                    foreach (byte value in envelope.Payload)
                    {
                        stream.Bytes.Add(value);
                    }

                    stream.LastEnvelope = envelope;
                    stream.LastReceivedAt = _options.TimeProvider.GetUtcNow();
                    await DrainFramesAsync(stream.Bytes, envelope, cancellationToken).ConfigureAwait(false);
                    if (stream.Bytes.Count == 0)
                    {
                        stream.LastEnvelope = null;
                    }
                }

                if (!cancellationToken.IsCancellationRequested)
                {
                    ReportFatal("TRANSPORT_RECEIVE_CLOSED", "A simulator transport receive loop ended unexpectedly.");
                }
            }
            finally
            {
                await receiver.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            ReportFatal("TRANSPORT_RECEIVE_FAILED", "A simulator transport receive loop failed.");
        }
    }

    private async ValueTask DrainFramesAsync(List<byte> buffer, TransportEnvelope source, CancellationToken cancellationToken, bool idleFlush = false)
    {
        int currentInputByteCount = idleFlush ? 0 : source.Payload.Length;
        while (buffer.Count > 0)
        {
            byte[] bytes = buffer.ToArray();
            FrameDecodeResult result;
            await _framingGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                result = _framing!.TryReadFrame(new ReadOnlySequence<byte>(bytes), _framingContext with
                {
                    ReceiveTimestamp = idleFlush ? _options.TimeProvider.GetUtcNow() : source.Timestamp,
                    CurrentInputByteCount = currentInputByteCount,
                    TimeProvider = _options.TimeProvider,
                    IsIdleFlush = idleFlush
                });
            }
            catch (Exception)
            {
                Report("FRAME_INVALID", "Framing adapter failed while processing transport data.", source.CorrelationId);
                buffer.Clear();
                return;
            }
            finally { _framingGate.Release(); }

            if (result.Consumed < 0 || result.Consumed > bytes.Length || result.Examined < 0 || result.Examined > bytes.Length)
            {
                Report("FRAME_INVALID", "Framing adapter returned positions outside the supplied buffer.", source.CorrelationId);
                buffer.Clear();
                return;
            }

            if (result.Status == FrameDecodeStatus.Incomplete)
            {
                if (result.Consumed != 0 || buffer.Count > _options.MaximumFrameBytes)
                {
                    Report("FRAME_INVALID", "Incomplete framing result did not preserve buffered data.", source.CorrelationId);
                    buffer.Clear();
                }

                return;
            }

            if (result.Status == FrameDecodeStatus.Invalid)
            {
                Report("FRAME_INVALID", "Framing adapter rejected input; the engine advanced to guarantee progress.", source.CorrelationId);
                RemovePrefix(buffer, result.Consumed == 0 ? 1 : result.Consumed);
                currentInputByteCount = 0;
                continue;
            }

            if (result.Consumed == 0 || result.Frame.IsDefault || result.Frame.Length > _options.MaximumFrameBytes)
            {
                Report("FRAME_INVALID", "Framing adapter returned an empty, unbounded, or non-progressing frame.", source.CorrelationId);
                RemovePrefix(buffer, result.Consumed == 0 ? 1 : result.Consumed);
                currentInputByteCount = 0;
                continue;
            }

            TransportEnvelope frame = new TransportEnvelope(source.EndpointId, result.Frame.AsSpan(), source.ConnectionId, source.CorrelationId, source.Timestamp, source.Metadata);
            RemovePrefix(buffer, result.Consumed);
            currentInputByteCount = 0;
            await DecodeAndQueueAsync(frame, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask DecodeAndQueueAsync(TransportEnvelope envelope, CancellationToken cancellationToken)
    {
        ProtocolDecodeResult decoded;
        try
        {
            decoded = _protocol.Decode(envelope, _protocolContext);
        }
        catch (Exception)
        {
            Report("PROTOCOL_INVALID", "Protocol adapter failed to decode a complete frame.", envelope.CorrelationId);
            return;
        }

        if (decoded.Status != ProtocolDecodeStatus.Valid || decoded.Message is null)
        {
            Report(decoded.ErrorCode ?? "PROTOCOL_INVALID", "Protocol adapter rejected a complete frame.", envelope.CorrelationId);
            return;
        }

        ProtocolMessage message = decoded.Message;
        if (envelope.ConnectionId is { Length: > 0 } connectionId)
        {
            CommunicationSessionSettings settings = _definition.Communication;
            if (settings.AcknowledgmentCommands.Contains(message.Command, StringComparer.Ordinal))
            {
                if (settings.CorrelationField is null)
                    _communicationSessions.AcknowledgeNext(connectionId);
                else if (TryReadResponseCorrelation(message.Payload, settings.CorrelationField, out string responseCorrelation))
                    _communicationSessions.Acknowledge(connectionId, responseCorrelation);
            }
            else if (settings.NegativeAcknowledgmentCommands.Contains(message.Command, StringComparer.Ordinal))
            {
                if (settings.CorrelationField is null)
                    _communicationSessions.RejectNext(connectionId);
                else if (TryReadResponseCorrelation(message.Payload, settings.CorrelationField, out string responseCorrelation))
                    _communicationSessions.Reject(connectionId, responseCorrelation);
            }

            message = message with { Metadata = message.Metadata.SetItem("simukit.connectionId", connectionId) };
        }

        MessageCommand command = new MessageCommand(message);
        try
        {
            await _mailbox.Writer.WriteAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException) { }
    }

    private static bool TryReadResponseCorrelation(JsonElement payload, string fieldName, out string correlationId)
    {
        correlationId = string.Empty;
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty(fieldName, out JsonElement value))
            return false;
        correlationId = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => string.Empty
        };
        return !string.IsNullOrWhiteSpace(correlationId) && correlationId.Length <= 256;
    }

    private static void ValidateWireByteOwnership(Guid sessionId, string simulatorId, IFramingAdapter? framing, IProtocolAdapter protocol)
    {
        if (framing is not IWireByteOwnership framingOwnership || protocol is not IWireByteOwnership protocolOwnership)
        {
            return;
        }

        WireByteRole[] conflicts = framingOwnership.OwnedWireByteRoles
            .Intersect(protocolOwnership.OwnedWireByteRoles)
            .OrderBy(role => role)
            .ToArray();
        if (conflicts.Length == 0)
        {
            return;
        }

        string roles = string.Join(", ", conflicts);
        Diagnostic diagnostic = new("CFG_BYTE_OWNERSHIP_CONFLICT", DiagnosticSeverity.Error,
            $"Framing and protocol adapters both claim wire byte roles: {roles}.", JsonPointer: "/framing", SessionId: sessionId, SimulatorId: simulatorId);
        throw new SimulationEngineException("CFG_BYTE_OWNERSHIP_CONFLICT",
            "Framing and protocol byte ownership overlaps; choose one layer for each shared wire role.", [diagnostic]);
    }

    private async Task ProcessActorAsync()
    {
        try
        {
            _actorStarted.TrySetResult();
            await foreach (ActorCommand? command in _mailbox.Reader.ReadAllAsync(_lifetime.Token).ConfigureAwait(false))
            {
                switch (command)
                {
                    case MessageCommand message:
                        await ProcessMessageAsync(message.Message, _lifetime.Token).ConfigureAwait(false);
                        break;
                    case EventCommand eventCommand:
                        await ProcessEventAsync(eventCommand.Event, 0, eventCommand).ConfigureAwait(false);
                        break;
                    case ScheduledEventCommand scheduledEvent:
                        await ProcessEventAsync(scheduledEvent.Event, scheduledEvent.Depth, null).ConfigureAwait(false);
                        break;
                    case ResetCommand resetCommand:
                        await ProcessResetAsync(resetCommand).ConfigureAwait(false);
                        break;
                    case SetVariableCommand setVariableCommand:
                        ProcessSetVariable(setVariableCommand);
                        break;
                    case SetFaultCommand setFaultCommand:
                        ProcessSetFault(setFaultCommand);
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            while (_mailbox.Reader.TryRead(out ActorCommand? pending))
            {
                pending.Fail(new OperationCanceledException("Simulator actor stopped."));
            }
        }
    }

    private async ValueTask ProcessMessageAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        try
        {
            SimulatorActionPlan plan = await _behavior.HandleMessageAsync(message, Snapshot, cancellationToken).ConfigureAwait(false);
            await CommitPlanAsync(plan, message.CorrelationId, cancellationToken, message, null).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception) { Report("BEHAVIOR_FAILED", "Simulator behavior failed while handling a message.", message.CorrelationId); }
    }

    private async ValueTask ProcessEventAsync(SimulatorEvent simulatorEvent, int depth, EventCommand? command)
    {
        try
        {
            command?.CancellationToken.ThrowIfCancellationRequested();
            using CancellationTokenSource linked = command is null
                ? CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token)
                : CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, command.CancellationToken);
            SimulatorActionPlan plan = await _behavior.HandleEventAsync(simulatorEvent, Snapshot, linked.Token).ConfigureAwait(false);
            await CommitPlanAsync(plan, null, linked.Token, null, simulatorEvent.Name, depth).ConfigureAwait(false);
            command?.Completion.TrySetResult();
        }
        catch (OperationCanceledException) when (command?.CancellationToken.IsCancellationRequested == true)
        {
            command!.Completion.TrySetCanceled(command.CancellationToken);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            command?.Completion.TrySetCanceled(_lifetime.Token);
        }
        catch (Exception exception)
        {
            if (command is not null) command.Completion.TrySetException(new SimulationEngineException("BEHAVIOR_EVENT_FAILED", "Simulator behavior failed while handling an event.", innerException: exception));
            else Report("BEHAVIOR_EVENT_FAILED", "Scheduled simulator behavior failed while handling an event.", simulatorEvent.Name);
        }
    }

    private async ValueTask ProcessResetAsync(ResetCommand command)
    {
        try
        {
            command.CancellationToken.ThrowIfCancellationRequested();
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, command.CancellationToken);
            await _behavior.ResetAsync(linked.Token).ConfigureAwait(false);
            _faults.Reset();
            long generation = Interlocked.Increment(ref _generation);
            _outbox.NotifyGenerationChanged();
            SimulatorSnapshot reset = new SimulatorSnapshot(SimulatorId, _initialState, _initialVariables, Snapshot.Revision + 1);
            Volatile.Write(ref _snapshot, reset);
            _trace.Record("SimulatorReset", SimulatorId, revision: reset.Revision);
            _ = generation;
            command.Completion.TrySetResult();
        }
        catch (OperationCanceledException) when (command.CancellationToken.IsCancellationRequested)
        {
            command.Completion.TrySetCanceled(command.CancellationToken);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            command.Completion.TrySetCanceled(_lifetime.Token);
        }
        catch (Exception exception) { command.Completion.TrySetException(new SimulationEngineException("BEHAVIOR_RESET_FAILED", "Simulator behavior reset failed.", innerException: exception)); }
    }

    private void ProcessSetVariable(SetVariableCommand command)
    {
        try
        {
            command.CancellationToken.ThrowIfCancellationRequested();
            SimulatorSnapshot current = Snapshot;
            if (!current.Variables.TryGetValue(command.Name, out JsonElement previous))
            {
                throw new SimulationEngineException("SIMULATOR_VARIABLE_UNKNOWN", "A runtime variable control named an undeclared variable.");
            }

            if (previous.ValueKind != JsonValueKind.Null && previous.ValueKind != command.Value.ValueKind)
            {
                throw new SimulationEngineException("SIMULATOR_VARIABLE_TYPE", "A runtime variable control changed the declared JSON value type.");
            }

            ImmutableDictionary<string, JsonElement> values = current.Variables.SetItem(command.Name, command.Value.Clone());
            SimulatorSnapshot updated = new SimulatorSnapshot(SimulatorId, current.State, values, current.Revision + 1);
            Volatile.Write(ref _snapshot, updated);
            _trace.Record("SimulatorVariableSet", SimulatorId, revision: updated.Revision);
            command.Completion.TrySetResult();
        }
        catch (OperationCanceledException) when (command.CancellationToken.IsCancellationRequested)
        {
            command.Completion.TrySetCanceled(command.CancellationToken);
        }
        catch (Exception exception)
        {
            command.Completion.TrySetException(exception);
        }
    }

    private void ProcessSetFault(SetFaultCommand command)
    {
        try
        {
            command.CancellationToken.ThrowIfCancellationRequested();
            if (!_faults.SetEnabled(command.FaultId, command.Enabled))
            {
                throw new SimulationEngineException("FAULT_NOT_FOUND", "A runtime fault control named an undeclared profile fault.");
            }

            _trace.Record(command.Enabled ? "FaultEnabled" : "FaultDisabled", SimulatorId);
            command.Completion.TrySetResult();
        }
        catch (OperationCanceledException) when (command.CancellationToken.IsCancellationRequested)
        {
            command.Completion.TrySetCanceled(command.CancellationToken);
        }
        catch (Exception exception)
        {
            command.Completion.TrySetException(exception);
        }
    }

    private async ValueTask CommitPlanAsync(SimulatorActionPlan plan, string? correlationId, CancellationToken cancellationToken, ProtocolMessage? requestMessage, string? eventName, int scheduledDepth = 0)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (plan is null)
        {
            throw new SimulationEngineException("BEHAVIOR_PLAN_INVALID", "Simulator behavior returned no action plan.");
        }

        string? matchedRuleId = null;
        foreach (Diagnostic diagnostic in plan.Diagnostics.IsDefault ? [] : plan.Diagnostics)
        {
            _trace.Record("BehaviorDiagnostic", SimulatorId, correlationId, diagnostic: diagnostic with
            {
                SessionId = _sessionId,
                SimulatorId = this.SimulatorId,
                CorrelationId = correlationId ?? diagnostic.CorrelationId
            });
            const string rulePrefix = "Behavior rule matched: ";
            if (diagnostic.Code == "BEHAVIOR_RULE_MATCHED" && diagnostic.Message.StartsWith(rulePrefix, StringComparison.Ordinal))
            {
                matchedRuleId = diagnostic.Message[rulePrefix.Length..];
            }
        }

        SimulatorSnapshot previous = Snapshot;
        ImmutableDictionary<string, JsonElement>.Builder variables = previous.Variables.ToBuilder();
        if (plan.VariableUpdates is not null)
        {
            foreach (KeyValuePair<string, JsonElement> pair in plan.VariableUpdates)
            {
                variables[pair.Key] = pair.Value.Clone();
            }
        }

        SimulatorSnapshot next = new SimulatorSnapshot(SimulatorId, plan.TransitionTo ?? previous.State, variables.ToImmutable(), previous.Revision + 1);
        Volatile.Write(ref _snapshot, next);
        _trace.Record("StateCommitted", SimulatorId, correlationId, revision: next.Revision);

        if (!plan.ScheduledEvents.IsDefaultOrEmpty)
        {
            foreach (ScheduledSimulatorEvent scheduled in plan.ScheduledEvents)
            {
                if (scheduledDepth >= _options.MaximumScheduledEventDepth)
                {
                    Report("SCHEDULED_EVENT_DEPTH_LIMIT", "Scheduled event recursion exceeded the configured depth limit.", scheduled.Event.Name);
                    continue;
                }

                try { await _scheduledEvents.EnqueueAsync(scheduled, Generation, _lifetime.Token, scheduledDepth + 1).ConfigureAwait(false); }
                catch (SimulationEngineException exception) when (exception.Code == "SCHEDULED_EVENT_QUEUE_LIMIT") { }
            }
        }

        if (!plan.Outgoing.IsDefault)
        {
            IReadOnlyList<TransportEnvelope> effectiveOutgoing = _faults.Apply(SimulatorId, matchedRuleId, plan.Outgoing,
                (capability, correlation, length) =>
                {
                    if (_transport.Capabilities.Supports(capability))
                    {
                        return true;
                    }

                    Report("FAULT_CAPABILITY_UNSUPPORTED", $"Transport does not support the requested '{capability}' fault capability.", correlation);
                    return false;
                },
                (kind, correlation, length) => _trace.Record(kind, SimulatorId, correlation, length), correlationId);
            foreach (TransportEnvelope envelope in effectiveOutgoing)
            {
                try
                {
                    TransportEnvelope outgoing = envelope;
                    ImmutableDictionary<string, string> metadata = envelope.Metadata;
                    if (metadata.TryGetValue("simukit.applyFraming", out string? applyFraming))
                    {
                        metadata = metadata.Remove("simukit.applyFraming");
                        if (StringComparer.OrdinalIgnoreCase.Equals(applyFraming, "true") && _framing is not null)
                        {
                            await _framingGate.WaitAsync(_lifetime.Token).ConfigureAwait(false);
                            ImmutableArray<byte> framed;
                            try
                            {
                                framed = _framing.Frame(envelope.Payload.ToArray(), _framingContext);
                            }
                            finally { _framingGate.Release(); }

                            outgoing = new TransportEnvelope(Endpoint.Address, framed.AsSpan(), envelope.ConnectionId,
                                envelope.CorrelationId ?? correlationId, envelope.Timestamp, metadata);
                        }
                    }

                    if (StringComparer.Ordinal.Equals(outgoing.EndpointId, "simukit.behavior"))
                    {
                        outgoing = new TransportEnvelope(Endpoint.Address, outgoing.Payload.AsSpan(), outgoing.ConnectionId,
                            outgoing.CorrelationId ?? correlationId, outgoing.Timestamp, metadata);
                    }

                    TimeSpan delay = metadata.TryGetValue("simukit.send.delayMs", out string? delayText)
                        && int.TryParse(delayText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int delayMs)
                        && delayMs >= 0
                            ? TimeSpan.FromMilliseconds(delayMs)
                            : TimeSpan.Zero;
                    metadata = metadata.Remove("simukit.send.delayMs");
                    if (metadata != outgoing.Metadata)
                    {
                        outgoing = new TransportEnvelope(outgoing.EndpointId, outgoing.Payload.AsSpan(), outgoing.ConnectionId, outgoing.CorrelationId, outgoing.Timestamp, metadata);
                    }

                    await _outbox.EnqueueAsync(outgoing, delay, Generation, _lifetime.Token).ConfigureAwait(false);
                }
                catch (SimulationEngineException exception) when (exception.Code == "QUEUE_LIMIT")
                {
                    Report("QUEUE_LIMIT", "Behavior response was rejected because the bounded outbox is full.", envelope.CorrelationId);
                }
                catch (Exception)
                {
                    Report("RESPONSE_ENCODE_FAILED", "Behavior response could not be prepared for outbound delivery.", envelope.CorrelationId);
                }
            }
        }

        if (!plan.PostCommitActions.IsDefaultOrEmpty)
        {
            CommittedActionContext actionContext = new CommittedActionContext(_sessionId, SimulatorId, matchedRuleId, eventName,
                previous, next, requestMessage is null ? null : Redact(requestMessage.Payload), ReadResponsePayload(plan.Outgoing) is { } response ? Redact(response) : null,
                _profileDocument.ValueKind == JsonValueKind.Object ? Redact(_profileDocument) : _profileDocument.Clone(), _options.TimeProvider.GetUtcNow());
            foreach (PluginActionRequest action in plan.PostCommitActions)
            {
                if (!_postCommitActions.TryGetValue(action.PluginId, out ICommittedActionExecutor? executor))
                {
                    Report("ACTION_PLUGIN_NOT_CONFIGURED", "Behavior referenced a post-commit action plugin not prepared during startup.", correlationId);
                    continue;
                }

                try { await executor.ExecuteAsync(actionContext, action.Settings, _lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
                catch (Exception) { Report("ACTION_PLUGIN_FAILED", "A post-commit action failed while queuing work.", correlationId); }
            }
        }
    }

    public ImmutableArray<PluginActionHistoryEntry> GetActionHistory(string pluginId)
    {
        return _postCommitActions.TryGetValue(pluginId, out ICommittedActionExecutor? executor) && executor is ICommittedActionHistoryProvider history
            ? history.GetHistory()
            : [];
    }

    public ValueTask<ImmutableArray<PluginActionHistoryEntry>> WaitForActionHistoryChangeAsync(string pluginId, long afterSequence, CancellationToken cancellationToken)
    {
        if (_postCommitActions.TryGetValue(pluginId, out ICommittedActionExecutor? executor) && executor is ICommittedActionHistoryProvider history)
            return history.WaitForHistoryChangeAsync(afterSequence, cancellationToken);
        return ValueTask.FromException<ImmutableArray<PluginActionHistoryEntry>>(new NotSupportedException("The selected action plugin does not expose history."));
    }

    private static JsonElement? ReadResponsePayload(ImmutableArray<TransportEnvelope> outgoing)
    {
        if (outgoing.IsDefaultOrEmpty) return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(outgoing[^1].Payload.ToArray());
            return document.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    private static JsonElement Redact(JsonElement source)
    {
        JsonNode? node = JsonNode.Parse(source.GetRawText());
        RedactNode(node);
        using JsonDocument sanitized = JsonDocument.Parse(node?.ToJsonString() ?? "null");
        return sanitized.RootElement.Clone();
    }

    private static void RedactNode(JsonNode? node)
    {
        if (node is JsonObject objectNode)
        {
            foreach (string key in objectNode.Select(pair => pair.Key).ToArray())
            {
                if (IsSensitiveKey(key)) objectNode[key] = "[REDACTED]";
                else RedactNode(objectNode[key]);
            }
        }
        else if (node is JsonArray arrayNode)
        {
            foreach (JsonNode? item in arrayNode) RedactNode(item);
        }
        else if (node is JsonValue value && value.TryGetValue<string>(out string? text) && text is not null && text.Contains('=') && text.Contains('&'))
        {
            string[] pairs = text.Split('&');
            for (int index = 0; index < pairs.Length; index++)
            {
                int separator = pairs[index].IndexOf('=');
                if (separator > 0 && IsSensitiveKey(Uri.UnescapeDataString(pairs[index][..separator].Replace('+', ' '))))
                    pairs[index] = pairs[index][..(separator + 1)] + "[REDACTED]";
            }
            value.ReplaceWith(string.Join('&', pairs));
        }
    }

    private static bool IsSensitiveKey(string key)
    {
        string normalized = key.Replace("_", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        return normalized.Contains("secret", StringComparison.Ordinal) || normalized.Contains("token", StringComparison.Ordinal) ||
            normalized.Contains("password", StringComparison.Ordinal) || normalized.Contains("authorization", StringComparison.Ordinal) ||
            normalized is "pan" or "cvv" or "cvc" or "cardnumber" or "card" or "apikey" or "privatekeypem";
    }

    private static IEnumerable<string> EnumeratePostCommitActionPluginIds(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object) yield break;
        foreach (string section in new[] { "rules", "events" })
        {
            if (!profile.TryGetProperty(section, out JsonElement definitions) || definitions.ValueKind != JsonValueKind.Array) continue;
            foreach (JsonElement definition in definitions.EnumerateArray())
            {
                if (!definition.TryGetProperty("actions", out JsonElement actions) || actions.ValueKind != JsonValueKind.Array) continue;
                foreach (JsonElement action in actions.EnumerateArray())
                {
                    if (action.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String && type.GetString() == "plugin" &&
                        action.TryGetProperty("plugin", out JsonElement pluginId) && pluginId.ValueKind == JsonValueKind.String)
                        yield return pluginId.GetString()!;
                }
            }
        }
    }

    private async ValueTask WriteCommandAsync(ActorCommand command, CancellationToken cancellationToken)
    {
        if (_lifetime.IsCancellationRequested)
        {
            throw new SimulationEngineException("SIMULATOR_STOPPED", "Simulator is stopping.");
        }

        try
        {
            await _mailbox.Writer.WriteAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException) { throw new SimulationEngineException("SIMULATOR_STOPPED", "Simulator is stopping."); }
    }

    private async ValueTask DispatchScheduledEventAsync(SimulatorEvent simulatorEvent, int depth, CancellationToken cancellationToken)
    {
        await _mailbox.Writer.WriteAsync(new ScheduledEventCommand(simulatorEvent, depth), cancellationToken).ConfigureAwait(false);
    }

    private void Report(string code, string message, string? correlationId = null)
    {
        _trace.Record("Diagnostic", SimulatorId, correlationId, diagnostic: new Diagnostic(code, DiagnosticSeverity.Error, message, SessionId: _sessionId, SimulatorId: SimulatorId, CorrelationId: correlationId));
    }

    private void ReportFatal(string code, string message)
    {
        Diagnostic diagnostic = new Diagnostic(code, DiagnosticSeverity.Error, message, SessionId: _sessionId, SimulatorId: SimulatorId);
        _trace.Record("Diagnostic", SimulatorId, diagnostic: diagnostic);
        _fatalHandler?.Invoke(diagnostic);
    }

    private static (string State, ImmutableDictionary<string, JsonElement> Variables) ReadInitialState(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object || !profile.TryGetProperty("behavior", out JsonElement behavior) || behavior.ValueKind != JsonValueKind.Object)
        {
            return ("ready", ImmutableDictionary<string, JsonElement>.Empty.WithComparers(StringComparer.Ordinal));
        }

        string state = behavior.TryGetProperty("initialState", out JsonElement initial) && initial.ValueKind == JsonValueKind.String
            ? initial.GetString()!
            : "ready";
        ImmutableDictionary<string, JsonElement>.Builder variables = ImmutableDictionary.CreateBuilder<string, JsonElement>(StringComparer.Ordinal);
        if (behavior.TryGetProperty("variables", out JsonElement values) && values.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in values.EnumerateObject())
            {
                variables.Add(property.Name, property.Value.Clone());
            }
        }

        return (state, variables.ToImmutable());
    }

    private static JsonElement EmptyObject()
    {
        using JsonDocument document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }

    private static void RemovePrefix(List<byte> buffer, int count)
    {
        buffer.RemoveRange(0, Math.Min(count, buffer.Count));
    }

    private static async ValueTask ObserveWorkerAsync(Task? task)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private async ValueTask DisposeCreatedAsync(ISimulatorBehaviorAdapter? behavior, ITransportAdapter? transport)
    {
        await DisposeCreatedAsync(behavior, transport, _trace, SimulatorId).ConfigureAwait(false);
    }

    private static async ValueTask DisposeCreatedAsync(ISimulatorBehaviorAdapter? behavior, ITransportAdapter? transport, EngineTraceBuffer trace, string simulatorId)
    {
        Exception? failure = null;
        if (behavior is not null)
        {
            try
            {
                await behavior.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) { failure = exception; trace.Record("BehaviorDisposeFailed", simulatorId); }
        }

        if (transport is not null)
        {
            try
            {
                await transport.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) { failure ??= exception; trace.Record("TransportDisposeFailed", simulatorId); }
        }

        if (failure is not null)
        {
            throw new SimulationEngineException("ENGINE_CLEANUP_FAILED", "One or more adapter instances failed to dispose.", innerException: failure);
        }
    }

    private sealed class BufferedStreamState
    {
        public List<byte> Bytes { get; } = [];
        public TransportEnvelope? LastEnvelope
        {
            get; set;
        }
        public DateTimeOffset LastReceivedAt
        {
            get; set;
        }
    }

    private abstract class ActorCommand
    {
        public abstract void Fail(Exception exception);
    }

    private sealed class MessageCommand(ProtocolMessage message) : ActorCommand
    {
        public ProtocolMessage Message { get; } = message;
        public override void Fail(Exception exception)
        {
            _ = exception;
        }
    }

    private sealed class EventCommand(SimulatorEvent simulatorEvent, CancellationToken cancellationToken) : ActorCommand
    {
        public SimulatorEvent Event { get; } = simulatorEvent;
        public CancellationToken CancellationToken { get; } = cancellationToken;
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override void Fail(Exception exception)
        {
            if (exception is OperationCanceledException)
            {
                Completion.TrySetCanceled();
            }
            else
            {
                Completion.TrySetException(exception);
            }
        }
    }

    private sealed class ScheduledEventCommand(SimulatorEvent simulatorEvent, int depth) : ActorCommand
    {
        public SimulatorEvent Event { get; } = simulatorEvent;
        public int Depth { get; } = depth;
        public override void Fail(Exception exception) { _ = exception; }
    }

    private sealed class ResetCommand(CancellationToken cancellationToken) : ActorCommand
    {
        public CancellationToken CancellationToken { get; } = cancellationToken;
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override void Fail(Exception exception)
        {
            if (exception is OperationCanceledException)
            {
                Completion.TrySetCanceled();
            }
            else
            {
                Completion.TrySetException(exception);
            }
        }
    }

    private sealed class SetVariableCommand(string name, JsonElement value, CancellationToken cancellationToken) : ActorCommand
    {
        public string Name { get; } = name;
        public JsonElement Value { get; } = value;
        public CancellationToken CancellationToken { get; } = cancellationToken;
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Fail(Exception exception)
        {
            if (exception is OperationCanceledException)
            {
                Completion.TrySetCanceled();
            }
            else
            {
                Completion.TrySetException(exception);
            }
        }
    }

    private sealed class SetFaultCommand(string faultId, bool enabled, CancellationToken cancellationToken) : ActorCommand
    {
        public string FaultId { get; } = faultId;
        public bool Enabled { get; } = enabled;
        public CancellationToken CancellationToken { get; } = cancellationToken;
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Fail(Exception exception)
        {
            if (exception is OperationCanceledException)
            {
                Completion.TrySetCanceled();
            }
            else
            {
                Completion.TrySetException(exception);
            }
        }
    }
}
