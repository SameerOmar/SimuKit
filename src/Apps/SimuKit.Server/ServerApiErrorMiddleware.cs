// -----------------------------------------------------------------------
//  <copyright file="ServerApiErrorMiddleware.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Microsoft.AspNetCore.Http;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Configuration;
using SimuKit.Engine;
using SimuKit.Server.Contracts;
using SimuKit.Testing;

namespace SimuKit.Server;

internal sealed class ServerApiErrorMiddleware(RequestDelegate next, ILogger<ServerApiErrorMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            (int status, string code, string detail) = Map(exception);
            if (exception is not ServerApiException and not SimuKitConfigurationException and not ArgumentException and not KeyNotFoundException)
                logger.LogError("Control-plane request failed with {Code}.", code);
            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";
            if (status == StatusCodes.Status401Unauthorized) context.Response.Headers.WWWAuthenticate = "Bearer";
            await context.Response.WriteAsJsonAsync(new ApiErrorResponse("about:blank", code, status, detail, code), cancellationToken: context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static (int Status, string Code, string Detail) Map(Exception exception)
    {
        return exception switch
        {
            ServerApiException api => (api.StatusCode, api.Code, api.Message),
            SimuKitConfigurationException => (StatusCodes.Status400BadRequest, "WORKSPACE_INVALID", "The approved workspace failed configuration validation."),
            ArgumentException => (StatusCodes.Status400BadRequest, "REQUEST_INVALID", "The request contains an invalid value."),
            KeyNotFoundException => (StatusCodes.Status404NotFound, "SIMULATOR_NOT_FOUND", "The requested simulator does not exist in this session."),
            SimulationEngineException engine when engine.Code.StartsWith("CFG_", StringComparison.Ordinal) => (StatusCodes.Status400BadRequest, engine.Code, "The approved workspace failed semantic validation."),
            SimulationEngineException engine when engine.Code is "SIMULATOR_VARIABLE_UNKNOWN" or "SIMULATOR_VARIABLE_TYPE" or "FAULT_NOT_FOUND" => (StatusCodes.Status400BadRequest, engine.Code, "The requested control is not declared by the simulator profile."),
            SimulationEngineException engine when engine.Code == "QUEUE_LIMIT" => (StatusCodes.Status429TooManyRequests, engine.Code, "The simulator command queue is at capacity."),
            SimulationEngineException engine when engine.Code is "SESSION_NOT_RUNNING" or "SIMULATOR_STOPPED" or "OUTBOX_STOPPED" => (StatusCodes.Status409Conflict, engine.Code, "The simulation session is not accepting operations."),
            SimulationEngineException engine => (StatusCodes.Status503ServiceUnavailable, engine.Code, "The simulation engine could not complete this operation."),
            _ => (StatusCodes.Status503ServiceUnavailable, "SERVER_OPERATION_FAILED", "The simulation server could not complete the operation.")
        };
    }
}
