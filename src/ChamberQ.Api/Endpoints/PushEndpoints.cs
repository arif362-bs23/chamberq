using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Notifications;
using ChamberQ.Infrastructure.Push;
using Microsoft.Extensions.Options;

namespace ChamberQ.Api.Endpoints;

public sealed record PushKeys(string P256dh, string Auth);

public sealed record PushSubscriptionRequest(string Endpoint, PushKeys Keys, string? Platform);

public sealed record PushUnsubscribeRequest(string Endpoint);

public static class PushEndpoints
{
    public static void MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        var push = app.MapGroup("/api/push").WithTags("Push");

        push.MapGet("/public-key", (IOptions<VapidOptions> vapid) =>
            TypedResults.Ok(new { publicKey = vapid.Value.IsConfigured ? vapid.Value.PublicKey : null }));

        push.MapPost("/subscriptions", (PushSubscriptionRequest body, ICommandHandler<SavePushSubscription, Done> h,
            CancellationToken ct) => h.Send(new SavePushSubscription(body.Endpoint, body.Keys.P256dh, body.Keys.Auth, body.Platform), ct))
            .RequireAuthorization();

        push.MapPost("/subscriptions/remove", (PushUnsubscribeRequest body, ICommandHandler<RemovePushSubscription, Done> h,
            CancellationToken ct) => h.Send(new RemovePushSubscription(body.Endpoint), ct)).RequireAuthorization();

        app.MapPost("/api/notifications/{notificationId:guid}/ack", (Guid notificationId,
            ICommandHandler<AcknowledgeNotification, Done> h, CancellationToken ct) =>
            h.Send(new AcknowledgeNotification(notificationId), ct)).WithTags("Push").RequireAuthorization();
    }
}
