using ChamberQ.Application.Admin;
using ChamberQ.Application.Billing;
using ChamberQ.Application.Notifications;
using ChamberQ.Application.Queue;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChamberQ.Infrastructure.Jobs;

/// <summary>
/// Every 15 s: escalate unacknowledged "called" pushes to SMS. Every 60 s: re-broadcast active
/// sessions so expected times move with the clock, and tidy forgotten sessions. Every hour (and at
/// start): open the coming week's sessions from weekly schedules. A PostgreSQL advisory lock makes
/// sure only one replica runs these at a time.
/// </summary>
public sealed partial class PeriodicJobs(IServiceScopeFactory scopes, ILogger<PeriodicJobs> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CalledGrace = TimeSpan.FromSeconds(60);
    private const long LockKey = 0x43_68_61_6D_62_65_72; // "Chamber"

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick);
        var tick = 0;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            tick++;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var everyMinute = tick % 4 == 0;
                var everyHour = tick % 240 == 1;
                await db.InTransactionAsync(async tx =>
                {
                    var leader = await db.Database
                        .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"")
                        .SingleAsync(stoppingToken);
                    if (!leader)
                    {
                        return false;
                    }

                    await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>()
                        .EscalateUnacknowledgedCallsAsync(CalledGrace, stoppingToken);
                    if (everyMinute)
                    {
                        await scope.ServiceProvider.GetRequiredService<ActiveSessionBroadcaster>().BroadcastAsync(stoppingToken);
                    }

                    // These take their own row locks and transactions, so they run on a separate connection
                    // while this transaction keeps holding the leader lock.
                    if (everyHour || everyMinute)
                    {
                        await using var work = scopes.CreateAsyncScope();
                        if (everyHour)
                        {
                            await work.ServiceProvider.GetRequiredService<BillingCycleService>().RunAsync(stoppingToken);
                            await work.ServiceProvider.GetRequiredService<SessionScheduler>().OpenUpcomingAsync(stoppingToken);
                        }

                        if (everyMinute)
                        {
                            await work.ServiceProvider.GetRequiredService<SessionHousekeeping>().TidyAsync(stoppingToken);
                        }
                    }

                    await tx.CommitAsync(stoppingToken);
                    return true;
                }, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogJobFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Periodic job failed")]
    private static partial void LogJobFailed(ILogger logger, Exception ex);
}
