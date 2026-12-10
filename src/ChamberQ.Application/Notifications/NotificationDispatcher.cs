using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Notifications;

/// <summary>
/// Delivers planned notifications on every channel and records each delivery. Safe to run twice
/// for the same outbox message: rows are unique per (message, user, channel).
/// </summary>
public sealed class NotificationDispatcher(
    IAppDbContext db,
    IRealtimePublisher realtime,
    IPushSender push,
    ISmsSender sms,
    IUserDirectory users,
    TimeProvider clock)
{
    public async Task DispatchAsync(Guid outboxMessageId, IReadOnlyList<NotificationIntent> intents, CancellationToken ct)
    {
        foreach (var intent in intents)
        {
            var already = await db.Notifications.AnyAsync(n => n.OutboxMessageId == outboxMessageId
                && n.UserId == intent.UserId && n.Channel == NotificationChannel.InApp, ct);
            if (already)
            {
                continue;
            }

            var now = clock.GetUtcNow();
            var inApp = Record(outboxMessageId, intent, NotificationChannel.InApp, now);
            await realtime.NotifyUserAsync(intent.UserId,
                new InAppNotification(inApp.Id, intent.Type.ToString(), intent.Title, intent.Body, intent.QueueEntryId, intent.Urgent, now), ct);
            inApp.MarkSent(now);

            var pushed = await PushAsync(outboxMessageId, intent, now, ct);
            if (intent.Type == NotificationType.Called && !pushed)
            {
                // Nobody can be reached by push: do not wait for the escalation timer.
                await SmsAsync(outboxMessageId, intent, now, ct);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>"Called" pushes that were not acknowledged within the grace period go out again by SMS.</summary>
    public async Task EscalateUnacknowledgedCallsAsync(TimeSpan grace, CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow() - grace;
        var pending = await db.Notifications
            .Where(n => n.Type == NotificationType.Called && n.Channel == NotificationChannel.WebPush
                && n.Status == NotificationStatus.Sent && n.SentAt < cutoff
                && !db.Notifications.Any(s => s.OutboxMessageId == n.OutboxMessageId && s.UserId == n.UserId
                    && s.Channel == NotificationChannel.Sms))
            .OrderBy(n => n.SentAt) // oldest calls first
            .Take(50)
            .ToListAsync(ct);

        foreach (var n in pending)
        {
            await SmsAsync(n.OutboxMessageId, new NotificationIntent(n.UserId, n.QueueEntryId, n.Type, n.Title, n.Body, true),
                clock.GetUtcNow(), ct);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> PushAsync(Guid outboxMessageId, NotificationIntent intent, DateTimeOffset now, CancellationToken ct)
    {
        var subscriptions = await db.PushSubscriptions
            .Where(s => s.UserId == intent.UserId && s.RevokedAt == null)
            .ToListAsync(ct);
        if (subscriptions.Count == 0)
        {
            return false;
        }

        var row = Record(outboxMessageId, intent, NotificationChannel.WebPush, now);
        var message = new PushMessage(row.Id, intent.Title, intent.Body, intent.Urgent, "/patient");
        var delivered = false;
        foreach (var subscription in subscriptions)
        {
            switch (await push.SendAsync(subscription, message, ct))
            {
                case PushOutcome.Sent:
                    subscription.RecordSuccess(now);
                    delivered = true;
                    break;
                case PushOutcome.Gone:
                    subscription.Revoke(now);
                    break;
                default:
                    break;
            }
        }

        if (delivered)
        {
            row.MarkSent(now);
        }
        else
        {
            row.MarkFailed();
        }

        return delivered;
    }

    private async Task SmsAsync(Guid outboxMessageId, NotificationIntent intent, DateTimeOffset now, CancellationToken ct)
    {
        var row = Record(outboxMessageId, intent, NotificationChannel.Sms, now);
        var phone = await users.GetPhoneAsync(intent.UserId, ct);
        if (phone is not null && await sms.SendAsync(phone, $"{intent.Title}. {intent.Body}", ct))
        {
            row.MarkSent(now);
        }
        else
        {
            row.MarkFailed();
        }
    }

    private Notification Record(Guid outboxMessageId, NotificationIntent intent, NotificationChannel channel, DateTimeOffset now)
    {
        var row = new Notification(intent.UserId, intent.QueueEntryId, outboxMessageId, intent.Type, channel, intent.Title, intent.Body, now);
        db.Notifications.Add(row);
        return row;
    }
}
