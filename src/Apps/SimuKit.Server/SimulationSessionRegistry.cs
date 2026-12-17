// -----------------------------------------------------------------------
//  <copyright file="SimulationSessionRegistry.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Configuration;
using SimuKit.Defaults;
using SimuKit.Engine;
using SimuKit.Server.Contracts;
using SimuKit.Testing;
using SimuKit.VirtualPort.Providers;

namespace SimuKit.Server;

internal sealed class SimulationSessionRegistry : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly SimuKitServerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly DefaultPluginSet _plugins;
    private readonly Dictionary<Guid, ManagedSimulationSession> _sessions = [];
    private readonly Dictionary<string, int> _reservationsByOwner = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _streamLimit;
    private readonly Dictionary<string, SemaphoreSlim> _ownerStreamLimits = new(StringComparer.Ordinal);
    private int _reservations;
    private bool _disposed;

    public SimulationSessionRegistry(SimuKitServerOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
        _plugins = DefaultPluginSet.Create(null, [new SerialLoomVirtualPortPlugin(), new SocatVirtualPortPlugin()]);
        _streamLimit = new SemaphoreSlim(options.MaximumDiagnosticStreams, options.MaximumDiagnosticStreams);
    }

    public PluginCatalogResponse Plugins
    {
        get
        {
            ExtensionDescriptor[] extensions = _plugins.Catalog.Describe<ITransportAdapter>()
                .Concat(_plugins.Catalog.Describe<IProtocolAdapter>())
                .Concat(_plugins.Catalog.Describe<IFramingAdapter>())
                .Concat(_plugins.Catalog.Describe<ISimulatorBehaviorAdapter>())
                .Concat(_plugins.Catalog.Describe<IVirtualSerialPortProvider>())
                .OrderBy(extension => extension.Id, StringComparer.Ordinal).ToArray();
            return new PluginCatalogResponse(
                _plugins.Catalog.Plugins.Select(plugin => new PluginResponse(plugin.Id, plugin.Version.ToString())).OrderBy(plugin => plugin.Id, StringComparer.Ordinal).ToArray(),
                extensions.Select(extension => new ExtensionResponse(extension.Id, extension.ContractType.Name, extension.Version.ToString(),
                    extension.Capabilities.Keys.OrderBy(capability => capability, StringComparer.Ordinal).ToArray())).ToArray());
        }
    }

    public async Task<SessionResponse> CreateAsync(string ownerId, string workspaceId, CancellationToken cancellationToken)
    {
        if (!_options.ApprovedWorkspaces.TryGetValue(workspaceId, out string? workspacePath))
            throw new ServerApiException(StatusCodes.Status404NotFound, "WORKSPACE_NOT_APPROVED", "The requested workspace is not approved by this server.");

        lock (_gate)
        {
            ThrowIfDisposed();
            int ownerCount = _sessions.Values.Count(session => session.OwnerId == ownerId) + _reservationsByOwner.GetValueOrDefault(ownerId);
            if (_sessions.Count + _reservations >= _options.MaximumSessions || ownerCount >= _options.MaximumSessionsPerOwner)
                throw new ServerApiException(StatusCodes.Status429TooManyRequests, "SESSION_QUOTA_EXCEEDED", "The active session quota has been reached.");
            _reservations++;
            _reservationsByOwner[ownerId] = _reservationsByOwner.GetValueOrDefault(ownerId) + 1;
        }

        SimuKitHost? host = null;
        bool reservationActive = true;
        try
        {
            SimuKitHostBuilder builder = SimuKitHost.CreateBuilder()
                .UseResolver(_plugins.Catalog)
                .WithWorkspaceRoot(_options.ProfileRoot)
                .WithConfigurationOptions(CreateConfigurationOptions(_plugins.Catalog, _options.ProfileRoot))
                .LoadWorkspace(workspacePath);
            host = await builder.StartAsync(cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = _timeProvider.GetUtcNow();
            ManagedSimulationSession managed = new(ownerId, workspaceId, host, now) { ExpiresAt = GetExpiration(now, now) };
            lock (_gate)
            {
                ReleaseReservation(ownerId);
                reservationActive = false;
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(SimulationSessionRegistry));
                }

                _sessions.Add(host.Id, managed);
            }

            return CreateResponse(managed);
        }
        catch
        {
            if (reservationActive)
            {
                lock (_gate) ReleaseReservation(ownerId);
            }
            if (host is not null) await host.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public ManagedSimulationSession GetOwned(string ownerId, Guid sessionId)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out ManagedSimulationSession? session) || session.OwnerId != ownerId || Volatile.Read(ref session.IsDisposed) != 0)
                throw new ServerApiException(StatusCodes.Status404NotFound, "SESSION_NOT_FOUND", "The requested session does not exist.");
            DateTimeOffset now = _timeProvider.GetUtcNow();
            if (session.ExpiresAt <= now)
                throw new ServerApiException(StatusCodes.Status404NotFound, "SESSION_NOT_FOUND", "The requested session does not exist.");
            session.LastActivityAt = now;
            session.ExpiresAt = GetExpiration(session.CreatedAt, now);
            return session;
        }
    }

    public async Task DeleteAsync(string ownerId, Guid sessionId)
    {
        ManagedSimulationSession? session;
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out session)) return;
            if (session.OwnerId != ownerId)
                throw new ServerApiException(StatusCodes.Status404NotFound, "SESSION_NOT_FOUND", "The requested session does not exist.");
            _sessions.Remove(sessionId);
            Interlocked.Exchange(ref session.IsDisposed, 1);
        }

        session.Cancel();
        await session.Host.DisposeAsync().ConfigureAwait(false);
        session.DisposeLifetime();
    }

    public async Task<int> ExpireAsync()
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        ManagedSimulationSession[] expired;
        lock (_gate)
        {
            expired = _sessions.Values.Where(session => session.ExpiresAt <= now).ToArray();
            foreach (ManagedSimulationSession session in expired)
            {
                _sessions.Remove(session.Host.Id);
                Interlocked.Exchange(ref session.IsDisposed, 1);
            }
        }

        foreach (ManagedSimulationSession session in expired)
        {
            session.Cancel();
            await session.Host.DisposeAsync().ConfigureAwait(false);
            session.DisposeLifetime();
        }
        return expired.Length;
    }

    public DiagnosticStreamLease? TryAcquireDiagnosticStream(string ownerId)
    {
        SemaphoreSlim ownerLimit;
        lock (_gate)
        {
            if (!_ownerStreamLimits.TryGetValue(ownerId, out ownerLimit!))
            {
                ownerLimit = new SemaphoreSlim(_options.MaximumDiagnosticStreamsPerOwner, _options.MaximumDiagnosticStreamsPerOwner);
                _ownerStreamLimits.Add(ownerId, ownerLimit);
            }
        }

        if (!_streamLimit.Wait(0)) return null;
        if (!ownerLimit.Wait(0))
        {
            _streamLimit.Release();
            return null;
        }

        return new DiagnosticStreamLease(_streamLimit, ownerLimit);
    }

    public async ValueTask DisposeAsync()
    {
        ManagedSimulationSession[] sessions;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            sessions = _sessions.Values.ToArray();
            _sessions.Clear();
            foreach (ManagedSimulationSession session in sessions) Interlocked.Exchange(ref session.IsDisposed, 1);
        }

        foreach (ManagedSimulationSession session in sessions)
        {
            session.Cancel();
            await session.Host.DisposeAsync().ConfigureAwait(false);
            session.DisposeLifetime();
        }
        foreach (SemaphoreSlim ownerLimit in _ownerStreamLimits.Values) ownerLimit.Dispose();
        _streamLimit.Dispose();
        _plugins.Dispose();
    }

    public static SessionResponse CreateResponse(ManagedSimulationSession session)
    {
        return new SessionResponse(session.Host.Id, session.Host.EngineSession.Lifecycle.ToString(), session.CreatedAt, session.ExpiresAt,
            session.Host.EngineSession.Simulators.Select(simulator => ToSimulatorResponse(simulator)).ToArray());
    }

    public static SimulatorResponse ToSimulatorResponse(SimulatorInstance simulator)
    {
        string endpointAddress = simulator.Endpoint.Address;
        if (Uri.TryCreate(endpointAddress, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" or "ws" or "wss" or "tcp" or "udp")
            endpointAddress = new UriBuilder(uri) { UserName = string.Empty, Password = string.Empty, Query = string.Empty, Fragment = string.Empty }.Uri.AbsoluteUri;
        Dictionary<string, string> metadata = simulator.Endpoint.Metadata
            .Where(pair => !ContainsSensitiveName(pair.Key) && pair.Key.Length <= 128 && pair.Value.Length <= 512)
            .Take(64)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return new SimulatorResponse(simulator.Id, simulator.Snapshot.State, simulator.Snapshot.Revision, simulator.Endpoint.Kind, endpointAddress,
            metadata,
            simulator.Snapshot.Variables.Select(pair => new SimulatorVariableResponse(pair.Key, pair.Value.ValueKind.ToString())).ToArray());
    }

    private static bool ContainsSensitiveName(string value)
    {
        return value.Contains("secret", StringComparison.OrdinalIgnoreCase) || value.Contains("password", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("token", StringComparison.OrdinalIgnoreCase) || value.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("privatekey", StringComparison.OrdinalIgnoreCase) || value.Contains("authorization", StringComparison.OrdinalIgnoreCase);
    }

    private ConfigurationLoadOptions CreateConfigurationOptions(IExtensionResolver resolver, string profileRoot)
    {
        ImmutableDictionary<Uri, JsonElement>.Builder schemas = ImmutableDictionary.CreateBuilder<Uri, JsonElement>();
        string schemaDirectory = Path.Combine(AppContext.BaseDirectory, "schemas");
        if (Directory.Exists(schemaDirectory))
        {
            foreach (string path in Directory.EnumerateFiles(schemaDirectory, "*.schema.json", SearchOption.TopDirectoryOnly))
            {
                using JsonDocument schema = JsonDocument.Parse(File.ReadAllBytes(path));
                if (schema.RootElement.TryGetProperty("$id", out JsonElement id) && Uri.TryCreate(id.GetString(), UriKind.Absolute, out Uri? uri))
                    schemas[uri] = schema.RootElement.Clone();
            }
        }

        return new ConfigurationLoadOptions(workspaceRoot: profileRoot, extensionResolver: resolver, pluginSettingsSchemas: schemas.ToImmutable());
    }

    private void ReleaseReservation(string ownerId)
    {
        _reservations--;
        int remaining = _reservationsByOwner.GetValueOrDefault(ownerId) - 1;
        if (remaining <= 0) _reservationsByOwner.Remove(ownerId);
        else _reservationsByOwner[ownerId] = remaining;
    }

    private DateTimeOffset GetExpiration(DateTimeOffset createdAt, DateTimeOffset lastActivityAt)
    {
        DateTimeOffset absoluteExpiry = createdAt + _options.SessionTtl;
        DateTimeOffset idleExpiry = lastActivityAt + _options.IdleTtl;
        return absoluteExpiry < idleExpiry ? absoluteExpiry : idleExpiry;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(SimulationSessionRegistry));
    }
}
