using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Notifications;

public sealed record NotificationItem(Guid Id, string Type, string Title, string Body, Guid? SerialId, bool Urgent,
    DateTimeOffset At, bool Read);

public sealed record NotificationFeed(int Unread, IReadOnlyList<NotificationItem> Items);

/// <summary>The bell: the signed-in user's latest in-app notifications.</summary>
public sealed record GetMyNotifications : IQuery<NotificationFeed>;

public sealed class GetMyNotificationsHandler(IAppDbContext db, ICurrentUser user) : IQueryHandler<GetMyNotifications, NotificationFeed>
{
    private const int PageSize = 30;

    public async Task<Result<NotificationFeed>> HandleAsync(GetMyNotifications query, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == userId && n.Channel == NotificationChannel.InApp);

        var unread = await mine.CountAsync(n => n.ReadAt == null, ct);
        var rows = await mine.OrderByDescending(n => n.CreatedAt).Take(PageSize).ToListAsync(ct);
        var items = rows.Select(n => new NotificationItem(n.Id, n.Type.ToString(), n.Title, n.Body, n.QueueEntryId,
            IsUrgent(n.Type), n.CreatedAt, n.ReadAt != null)).ToList();
        return new NotificationFeed(unread, items);
    }

    public static bool IsUrgent(NotificationType type) =>
        type is NotificationType.Called or NotificationType.NearTurn or NotificationType.SessionPaused;
}

public sealed record MarkMyNotificationsRead : ICommand<Done>;

public sealed class MarkMyNotificationsReadHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<MarkMyNotificationsRead, Done>
{
    public async Task<Result<Done>> HandleAsync(MarkMyNotificationsRead command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var now = clock.GetUtcNow();
        var unread = await db.Notifications
            .Where(n => n.UserId == userId && n.Channel == NotificationChannel.InApp && n.ReadAt == null)
            .OrderBy(n => n.CreatedAt)
            .Take(500)
            .ToListAsync(ct);
        unread.ForEach(n => n.MarkRead(now));
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}
