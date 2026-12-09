// -----------------------------------------------------------------------
//  <copyright file="SimuKitServerApplication.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Microsoft.AspNetCore.Server.Kestrel.Core;
using System.Net;

namespace SimuKit.Server;

/// <summary>Creates a secured ASP.NET Core control plane over existing SimuKit session APIs.</summary>
public static class SimuKitServerApplication
{
    /// <summary>Builds the server application with an explicit validated settings object.</summary>
    public static WebApplication Build(string[] args, SimuKitServerOptions? options = null, TimeProvider? timeProvider = null)
    {
        options ??= SimuKitServerOptions.FromEnvironment();
        options.Validate();
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Limits.MaxRequestBodySize = options.MaximumRequestBodyBytes;
            kestrel.Listen(options.BindAddress, options.Port, listen =>
            {
                if (!IPAddress.IsLoopback(options.BindAddress)) listen.UseHttps(options.CertificatePath!, options.CertificatePassword);
            });
        });
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(timeProvider ?? TimeProvider.System);
        builder.Services.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = 16_384;
            options.StreamBufferCapacity = 16;
        });
        builder.Services.AddSingleton<SimulationSessionRegistry>();
        builder.Services.AddHostedService<SessionTtlCleanupService>();

        WebApplication application = builder.Build();
        application.UseMiddleware<ServerApiErrorMiddleware>();
        application.UseMiddleware<ServerAuthenticationMiddleware>();
        application.MapGet("/health", () => Results.Ok(new { status = "ready" }));
        ServerEndpoints.Map(application);
        application.MapHub<DiagnosticsHub>("/api/v1/diagnostics");
        return application;
    }
}
