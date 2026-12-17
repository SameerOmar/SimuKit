// -----------------------------------------------------------------------
//  <copyright file="ServerEndpoints.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine;
using SimuKit.Server.Contracts;

namespace SimuKit.Server;

internal static class ServerEndpoints
{
    public static void Map(WebApplication application)
    {
        RouteGroupBuilder api = application.MapGroup("/api/v1");
        api.MapGet("/info", (SimuKitServerOptions options) => Results.Ok(CreateServerInfo(options)));
        api.MapGet("/plugins", (SimulationSessionRegistry sessions) => Results.Ok(sessions.Plugins));
        api.MapPost("/sessions", CreateSessionAsync);
        api.MapGet("/sessions/{sessionId:guid}", GetSession);
        api.MapDelete("/sessions/{sessionId:guid}", DeleteSessionAsync);
        api.MapGet("/sessions/{sessionId:guid}/simulators", GetSimulators);
        api.MapPost("/sessions/{sessionId:guid}/simulators/{simulatorId}/events", TriggerEventAsync);
        api.MapPatch("/sessions/{sessionId:guid}/simulators/{simulatorId}/variables", SetVariableAsync);
        api.MapPost("/sessions/{sessionId:guid}/simulators/{simulatorId}/faults", SetFaultAsync);
        // Compatibility aliases for clients generated against the original v1 collection name.
        api.MapGet("/sessions/{sessionId:guid}/devices", GetSimulators);
        api.MapPost("/sessions/{sessionId:guid}/devices/{simulatorId}/events", TriggerEventAsync);
        api.MapPatch("/sessions/{sessionId:guid}/devices/{simulatorId}/variables", SetVariableAsync);
        api.MapPost("/sessions/{sessionId:guid}/devices/{simulatorId}/faults", SetFaultAsync);
        api.MapGet("/sessions/{sessionId:guid}/traffic", GetTraffic);
    }

    private static async Task<IResult> CreateSessionAsync(HttpContext context, SessionCreateRequest request, SimulationSessionRegistry sessions)
    {
        if (string.IsNullOrWhiteSpace(request.WorkspaceId))
            throw new ServerApiException(StatusCodes.Status400BadRequest, "WORKSPACE_ID_REQUIRED", "A workspace identifier is required.");
        SessionResponse session = await sessions.CreateAsync(ServerIdentity.GetOwnerId(context), request.WorkspaceId, context.RequestAborted).ConfigureAwait(false);
        return Results.Created($"/api/v1/sessions/{session.Id:D}", new SessionCreateResponse(session));
    }

    private static IResult GetSession(HttpContext context, Guid sessionId, SimulationSessionRegistry sessions)
    {
        return Results.Ok(SimulationSessionRegistry.CreateResponse(sessions.GetOwned(ServerIdentity.GetOwnerId(context), sessionId)));
    }

    private static async Task<IResult> DeleteSessionAsync(HttpContext context, Guid sessionId, SimulationSessionRegistry sessions)
    {
        await sessions.DeleteAsync(ServerIdentity.GetOwnerId(context), sessionId).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static IResult GetSimulators(HttpContext context, Guid sessionId, SimulationSessionRegistry sessions)
    {
        ManagedSimulationSession session = sessions.GetOwned(ServerIdentity.GetOwnerId(context), sessionId);
        return Results.Ok(session.Host.EngineSession.Simulators.Select(SimulationSessionRegistry.ToSimulatorResponse).ToArray());
    }

    private static async Task<IResult> TriggerEventAsync(HttpContext context, Guid sessionId, string simulatorId, SimulatorEventRequest request, SimulationSessionRegistry sessions, SimuKitServerOptions options)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || (request.Parameters?.Count ?? 0) > options.MaximumEventsPerRequest)
            throw new ServerApiException(StatusCodes.Status400BadRequest, "EVENT_INVALID", "The event name or parameter count is invalid.");
        ManagedSimulationSession session = sessions.GetOwned(ServerIdentity.GetOwnerId(context), sessionId);
        ImmutableDictionary<string, JsonElement> parameters = (request.Parameters ?? new Dictionary<string, JsonElement>())
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        await session.Host.EngineSession.GetSimulator(simulatorId)
            .TriggerEventAsync(new SimulatorEvent(request.Name, parameters, source: request.Source ?? "server-api"), context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> SetVariableAsync(HttpContext context, Guid sessionId, string simulatorId, VariableUpdateRequest request, SimulationSessionRegistry sessions, SimuKitServerOptions options)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Value.ValueKind == JsonValueKind.Undefined ||
            JsonSerializer.SerializeToUtf8Bytes(request.Value).Length > options.MaximumVariableJsonBytes)
            throw new ServerApiException(StatusCodes.Status400BadRequest, "VARIABLE_UPDATE_INVALID", "The variable update is empty or exceeds its JSON value limit.");
        ManagedSimulationSession session = sessions.GetOwned(ServerIdentity.GetOwnerId(context), sessionId);
        await session.Host.EngineSession.GetSimulator(simulatorId).SetVariableAsync(request.Name, request.Value.Clone(), context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> SetFaultAsync(HttpContext context, Guid sessionId, string simulatorId, FaultUpdateRequest request, SimulationSessionRegistry sessions)
    {
        if (string.IsNullOrWhiteSpace(request.FaultId))
            throw new ServerApiException(StatusCodes.Status400BadRequest, "FAULT_ID_REQUIRED", "A profile-declared fault identifier is required.");
        ManagedSimulationSession session = sessions.GetOwned(ServerIdentity.GetOwnerId(context), sessionId);
        await session.Host.EngineSession.GetSimulator(simulatorId).SetFaultEnabledAsync(request.FaultId, request.Enabled, context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static IResult GetTraffic(HttpContext context, Guid sessionId, long? after, int? limit, SimulationSessionRegistry sessions)
    {
        long cursor = after ?? 0;
        int pageSize = limit ?? 100;
        if (cursor < 0 || pageSize is < 1 or > 500)
            throw new ServerApiException(StatusCodes.Status400BadRequest, "TRAFFIC_QUERY_INVALID", "Traffic cursor must be non-negative and limit must be between 1 and 500.");
        ManagedSimulationSession session = sessions.GetOwned(ServerIdentity.GetOwnerId(context), sessionId);
        EngineTraceSnapshot snapshot = session.Host.GetTraceSnapshot();
        bool truncated = cursor < snapshot.FirstAvailableSequence - 1;
        TrafficRecordResponse[] records = snapshot.Records.Where(record => record.Sequence > cursor).Take(pageSize).Select(ToTrafficResponse).ToArray();
        return Results.Ok(new TrafficResponse(records, snapshot.FirstAvailableSequence, snapshot.LatestSequence, snapshot.DroppedRecordCount, truncated));
    }

    private static TrafficRecordResponse ToTrafficResponse(EngineTraceRecord record)
    {
        return new TrafficRecordResponse(record.Sequence, record.Timestamp, record.SimulatorId, record.Kind, record.CorrelationId, record.PayloadLength,
            record.SnapshotRevision, record.Diagnostic?.Code);
    }

    private static ServerInfoResponse CreateServerInfo(SimuKitServerOptions options)
    {
        bool tlsEnabled = !System.Net.IPAddress.IsLoopback(options.BindAddress);
        string scheme = tlsEnabled ? "https" : "http";
        string bindAddress = new UriBuilder(scheme, options.BindAddress.ToString(), options.Port).Uri.AbsoluteUri;
        return new ServerInfoResponse("v1", bindAddress, options.AdvertisedManagementAddress ?? bindAddress, tlsEnabled);
    }
}
