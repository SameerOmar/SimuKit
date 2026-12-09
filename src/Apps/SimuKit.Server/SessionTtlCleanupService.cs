// -----------------------------------------------------------------------
//  <copyright file="SessionTtlCleanupService.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server;

internal sealed class SessionTtlCleanupService(SimulationSessionRegistry sessions, SimuKitServerOptions options, TimeProvider timeProvider, ILogger<SessionTtlCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(options.CleanupInterval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    int removed = await sessions.ExpireAsync().ConfigureAwait(false);
                    if (removed > 0) logger.LogInformation("Expired {Count} simulation sessions.", removed);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError("Session TTL cleanup encountered a cleanup failure.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
