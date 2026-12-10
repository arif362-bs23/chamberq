using System.Text.Json;
using ChamberQ.Application.Queue;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChamberQ.Infrastructure.Jobs;

/// <summary>
/// Processes committed domain events one at a time. FOR UPDATE SKIP LOCKED lets several Worker
/// replicas share the work safely; queueVersion on every broadcast makes ordering harmless.
/// Failed messages are retried with back-off and give up after 10 attempts.
/// </summary>
public sealed partial class OutboxProcessor(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OutboxProcessor> logger)
    : BackgroundService
{
    private const int MaxAttempts = 10;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly System.Reflection.Assembly DomainAssembly = typeof(ISessionEvent).Assembly;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                while (await ProcessNextAsync(stoppingToken))
                {
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogLoopFailed(logger, ex);
            }
        }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.GetUtcNow();

        var outcome = await db.InTransactionAsync(async tx =>
        {
            var message = await db.OutboxMessages
                .FromSql($"""
                    SELECT * FROM outbox_messages
                    WHERE processed_at IS NULL AND attempts < {MaxAttempts} AND (next_attempt_at IS NULL OR next_attempt_at <= {now})
                    ORDER BY occurred_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .SingleOrDefaultAsync(ct);
            if (message is null)
            {
                return Outcome.Empty;
            }

            try
            {
                var type = DomainAssembly.GetType(message.Type)
                    ?? throw new InvalidOperationException($"Unknown event type {message.Type}.");
                var domainEvent = (IDomainEvent)(JsonSerializer.Deserialize(message.Payload, type)
                    ?? throw new InvalidOperationException("Empty event payload."));

                await scope.ServiceProvider.GetRequiredService<QueueEventProcessor>().ProcessAsync(message.Id, domainEvent, ct);
                message.ProcessedAt = clock.GetUtcNow();
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Outcome.Processed;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await tx.RollbackAsync(ct);
                LogMessageFailed(logger, ex, message.Id, message.Type);
                return new Outcome(true, message.Id, ex.Message);
            }
        }, ct);

        if (outcome.FailedId is { } failedId)
        {
            await RecordFailureAsync(failedId, outcome.Error ?? "Unknown error", ct);
        }

        return outcome.Found;
    }

    private readonly record struct Outcome(bool Found, Guid? FailedId = null, string? Error = null)
    {
        public static Outcome Empty => new(false);
        public static Outcome Processed => new(true);
    }

    private async Task RecordFailureAsync(Guid messageId, string error, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.OutboxMessages.SingleAsync(m => m.Id == messageId, ct);
        message.Attempts++;
        message.LastError = error.Length > 1000 ? error[..1000] : error;
        message.NextAttemptAt = clock.GetUtcNow().AddSeconds(Math.Pow(2, message.Attempts));
        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox loop failed")]
    private static partial void LogLoopFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageId} ({Type}) failed")]
    private static partial void LogMessageFailed(ILogger logger, Exception ex, Guid messageId, string type);
}
