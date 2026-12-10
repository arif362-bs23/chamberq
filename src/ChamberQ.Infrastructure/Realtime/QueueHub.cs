using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Queue;
using ChamberQ.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ChamberQ.Infrastructure.Realtime;

/// <summary>Messages the server sends to browsers. Payload shapes are versioned by adding fields only.</summary>
public interface IQueueClient
{
    Task QueueUpdated(PublicQueueView view);

    Task Notification(InAppNotification notification);
}

[Authorize]
public sealed class QueueHub(SessionAccess access) : Hub<IQueueClient>
{
    public static string GroupFor(Guid sessionId) => $"session:{sessionId:N}";

    /// <summary>Joins a session's broadcast group, only for its participants and staff.</summary>
    public async Task WatchSession(Guid sessionId)
    {
        if (!Guid.TryParse(Context.UserIdentifier, out var userId)
            || !await access.CanWatchAsync(userId, sessionId, Context.ConnectionAborted))
        {
            throw new HubException("Session not found.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(sessionId), Context.ConnectionAborted);
    }

    public Task UnwatchSession(Guid sessionId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupFor(sessionId), Context.ConnectionAborted);
}

public sealed class SignalRRealtimePublisher(IHubContext<QueueHub, IQueueClient> hub) : IRealtimePublisher
{
    public Task QueueUpdatedAsync(PublicQueueView view, CancellationToken ct) =>
        hub.Clients.Group(QueueHub.GroupFor(view.SessionId)).QueueUpdated(view);

    public Task NotifyUserAsync(Guid userId, InAppNotification notification, CancellationToken ct) =>
        hub.Clients.User(userId.ToString()).Notification(notification);
}
