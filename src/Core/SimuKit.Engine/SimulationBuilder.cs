// -----------------------------------------------------------------------
//  <copyright file="SimulationBuilder.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine.Internal;

namespace SimuKit.Engine;

/// <summary>Builds and transactionally starts an isolated simulation session.</summary>
public sealed class SimulationBuilder
{
    private readonly SimulationDefinition _definition;
    private readonly IExtensionResolver _resolver;
    private readonly SimulationEngineOptions _options;
    private readonly Dictionary<string, JsonElement> _deviceDocuments = new(StringComparer.Ordinal);
    private int _started;

    /// <summary>Creates a builder for validated immutable definitions.</summary>
    public SimulationBuilder(SimulationDefinition definition, IExtensionResolver resolver, SimulationEngineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(resolver);
        _definition = definition;
        _resolver = resolver;
        _options = options ?? new SimulationEngineOptions();
        ValidateDefinition(definition, _options);
    }

    /// <summary>Attaches a cloned full device profile for initial state and variables not represented by common contracts.</summary>
    public SimulationBuilder WithDeviceProfile(string deviceId, JsonElement profileDocument)
    {
        if (Volatile.Read(ref _started) != 0)
        {
            throw new InvalidOperationException("A started builder cannot be changed.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        if (!_definition.Devices.Any(device => StringComparer.Ordinal.Equals(device.Id, deviceId)))
        {
            throw new ArgumentException("Device ID is not part of this simulation definition.", nameof(deviceId));
        }

        if (profileDocument.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Device profile must be a JSON object.", nameof(profileDocument));
        }

        _deviceDocuments[deviceId] = profileDocument.Clone();
        return this;
    }

    /// <summary>Creates a session only after every selected initial device is ready.</summary>
    public ValueTask<SimulationSession> StartAsync(CancellationToken cancellationToken = default) => StartAsync(null, cancellationToken);

    /// <summary>Creates a session with only the requested enabled devices initially started.</summary>
    public async ValueTask<SimulationSession> StartAsync(IEnumerable<string>? initiallyStartedDeviceIds, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            throw new InvalidOperationException("A simulation builder starts at most one session.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        Guid sessionId = Guid.NewGuid();
        HashSet<string> startIds = initiallyStartedDeviceIds is null
            ? _definition.Devices.Where(device => device.Enabled).Select(device => device.Id).ToHashSet(StringComparer.Ordinal)
            : initiallyStartedDeviceIds.ToHashSet(StringComparer.Ordinal);
        HashSet<string> enabledIds = _definition.Devices.Where(device => device.Enabled).Select(device => device.Id).ToHashSet(StringComparer.Ordinal);
        if (!startIds.IsSubsetOf(enabledIds))
            throw new ArgumentException("Initially started device IDs must refer to enabled devices in this simulation definition.", nameof(initiallyStartedDeviceIds));
        EngineTraceBuffer trace = new EngineTraceBuffer(_options.TraceCapacity, sessionId, _options.TimeProvider);
        using CancellationTokenSource startupCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationTokenSource sessionLifetime = new CancellationTokenSource();
        List<DeviceRuntime> runtimes = new List<DeviceRuntime>();
        try
        {
            trace.Record("SessionStarting");
            foreach (DeviceDefinition definition in _definition.Devices.Where(device => device.Enabled))
            {
                startupCancellation.Token.ThrowIfCancellationRequested();
                _deviceDocuments.TryGetValue(definition.Id, out JsonElement profile);
                DeviceRuntime runtime = await DeviceRuntime.CreateAsync(sessionId, definition, profile, _resolver, _options, trace,
                    startupCancellation.Token, sessionLifetime.Token).ConfigureAwait(false);
                runtimes.Add(runtime);
            }

            startupCancellation.Token.ThrowIfCancellationRequested();
            Diagnostic[] behaviorDiagnostics = runtimes.SelectMany(runtime => runtime.ValidateBehaviorProfile()).ToArray();
            if (behaviorDiagnostics.Any(diagnostic => diagnostic.Severity == SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error))
            {
                throw new SimulationEngineException("CFG_BEHAVIOR_INVALID", "Behavior profile failed semantic validation before transport startup.", behaviorDiagnostics);
            }

            for (int index = runtimes.Count - 1; index >= 0; index--)
            {
                if (startIds.Contains(runtimes[index].DeviceId)) continue;
                await runtimes[index].StopAndDisposeAsync().ConfigureAwait(false);
                runtimes.RemoveAt(index);
            }

            foreach (DeviceRuntime runtime in runtimes)
            {
                startupCancellation.Token.ThrowIfCancellationRequested();
                await runtime.StartTransportAsync(startupCancellation.Token).ConfigureAwait(false);
            }

            foreach (DeviceRuntime runtime in runtimes)
            {
                startupCancellation.Token.ThrowIfCancellationRequested();
                await runtime.InitializeBehaviorAsync(startupCancellation.Token).ConfigureAwait(false);
            }

            foreach (DeviceRuntime runtime in runtimes)
            {
                await runtime.StartWorkersAsync(startupCancellation.Token).ConfigureAwait(false);
            }

            startupCancellation.Token.ThrowIfCancellationRequested();
            SimulationSession session = new SimulationSession(sessionId, _definition, runtimes.ToImmutableArray(),
                async (deviceId, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    DeviceDefinition definition = _definition.Devices.First(device => StringComparer.Ordinal.Equals(device.Id, deviceId));
                    _deviceDocuments.TryGetValue(deviceId, out JsonElement profile);
                    return await DeviceRuntime.CreateAsync(sessionId, definition, profile, _resolver, _options, trace, token, sessionLifetime.Token)
                        .ConfigureAwait(false);
                }, trace, _options.TimeProvider, sessionLifetime);
            await session.StartIngressAsync(startupCancellation.Token).ConfigureAwait(false);
            startupCancellation.Token.ThrowIfCancellationRequested();
            if (session.Lifecycle != SimulationLifecycle.Running)
            {
                throw new SimulationEngineException("ENGINE_NOT_READY", "A device failed before the session readiness barrier completed.", session.Diagnostics);
            }

            trace.Record("SessionReady");
            return session;
        }
        catch (OperationCanceledException)
        {
            TryCancel(startupCancellation, trace, sessionId);
            TryCancel(sessionLifetime, trace, sessionId);
            await RollbackAsync(runtimes, trace).ConfigureAwait(false);
            sessionLifetime.Dispose();
            trace.Record("StartupCancelled");
            throw;
        }
        catch (Exception exception)
        {
            TryCancel(sessionLifetime, trace, sessionId);
            Diagnostic diagnostic = exception is SimulationEngineException engineException && !engineException.Diagnostics.IsDefaultOrEmpty
                ? engineException.Diagnostics[0]
                : new SimuKit.Abstractions.Diagnostics.Diagnostic(
                    exception is AdapterOperationException adapterException ? adapterException.Code : "ENGINE_START_FAILED",
                    SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error,
                    "Simulation startup failed; acquired resources were rolled back.",
                    SessionId: sessionId);
            trace.Record("StartupFailed", diagnostic: diagnostic);
            await RollbackAsync(runtimes, trace).ConfigureAwait(false);
            sessionLifetime.Dispose();
            string failureCode = exception is SimulationEngineException typedException ? typedException.Code : diagnostic.Code;
            throw new SimulationEngineException(failureCode, diagnostic.Message,
                exception is SimulationEngineException original && !original.Diagnostics.IsDefaultOrEmpty ? original.Diagnostics : [diagnostic], exception);
        }
    }

    private static void ValidateDefinition(SimulationDefinition definition, SimulationEngineOptions options)
    {
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        int enabledDevices = 0;
        foreach (DeviceDefinition device in definition.Devices)
        {
            if (!ids.Add(device.Id))
            {
                throw new ArgumentException($"Duplicate device ID '{device.Id}'.", nameof(definition));
            }

            if (device.Enabled)
            {
                enabledDevices++;
            }
        }

        if (enabledDevices > options.MaximumDevices)
        {
            throw new ArgumentException($"Enabled device count exceeds the configured limit of {options.MaximumDevices}.", nameof(definition));
        }
    }

    private static async ValueTask RollbackAsync(List<DeviceRuntime> runtimes, EngineTraceBuffer trace)
    {
        for (int index = runtimes.Count - 1; index >= 0; index--)
        {
            try
            {
                await runtimes[index].StopAndDisposeAsync().ConfigureAwait(false);
            }
            catch { trace.Record("RollbackCleanupFailed", runtimes[index].DeviceId); }
        }
    }

    private static void TryCancel(CancellationTokenSource source, EngineTraceBuffer trace, Guid sessionId)
    {
        try
        {
            source.Cancel();
        }
        catch (AggregateException)
        {
            trace.Record("CancellationCallbackFailed", diagnostic: new SimuKit.Abstractions.Diagnostics.Diagnostic(
                "ENGINE_CANCELLATION_CALLBACK_FAILED",
                SimuKit.Abstractions.Diagnostics.DiagnosticSeverity.Error,
                "A cancellation callback failed during startup rollback.",
                SessionId: sessionId));
        }
    }
}
