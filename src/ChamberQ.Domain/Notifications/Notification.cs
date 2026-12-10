using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Notifications;

public enum NotificationType
{
    SerialConfirmed,
    SessionStarted,
    NearTurn,
    Called,
    ThankYou,
    SessionPaused,
    SessionCancelled,
}

public enum NotificationChannel
{
    InApp,
    WebPush,
    Sms,
}

public enum NotificationStatus
{
    Pending,
    Sent,
    Acknowledged,
    Failed,
}

/// <summary>A delivery record. Unique per (outbox message, user, channel), so retries never send twice.</summary>
public sealed class Notification : Entity
{
    private Notification() { }

    public Notification(Guid userId, Guid? queueEntryId, Guid outboxMessageId, NotificationType type,
        NotificationChannel channel, string title, string body, DateTimeOffset now)
    {
        UserId = userId;
        QueueEntryId = queueEntryId;
        OutboxMessageId = outboxMessageId;
        Type = type;
        Channel = channel;
        Title = title;
        Body = body;
        CreatedAt = now;
        Status = NotificationStatus.Pending;
    }

    public Guid UserId { get; private set; }
    public Guid? QueueEntryId { get; private set; }
    public Guid OutboxMessageId { get; private set; }
    public NotificationType Type { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public NotificationStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }

    /// <summary>Seen in the app's notification list. Separate from push acknowledgement, which stops SMS escalation.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    public void MarkSent(DateTimeOffset now)
    {
        Attempts++;
        Status = NotificationStatus.Sent;
        SentAt = now;
    }

    public void MarkFailed()
    {
        Attempts++;
        Status = NotificationStatus.Failed;
    }

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;

    public void Acknowledge(DateTimeOffset now)
    {
        Status = NotificationStatus.Acknowledged;
        AcknowledgedAt ??= now;
    }
}

/// <summary>A browser's Web Push subscription. Revoked when the push service answers 404 or 410.</summary>
public sealed class PushSubscription : Entity
{
    private PushSubscription() { }

    public PushSubscription(Guid userId, string endpoint, string p256dh, string auth, string platform, DateTimeOffset now)
    {
        UserId = userId;
        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        Platform = platform;
        CreatedAt = now;
    }

    public Guid UserId { get; private set; }
    public string Endpoint { get; private set; } = string.Empty;
    public string P256dh { get; private set; } = string.Empty;
    public string Auth { get; private set; } = string.Empty;
    public string Platform { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastSuccessAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public void Refresh(Guid userId, string p256dh, string auth, DateTimeOffset now)
    {
        UserId = userId;
        P256dh = p256dh;
        Auth = auth;
        RevokedAt = null;
        CreatedAt = now;
    }

    public void RecordSuccess(DateTimeOffset now) => LastSuccessAt = now;

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
