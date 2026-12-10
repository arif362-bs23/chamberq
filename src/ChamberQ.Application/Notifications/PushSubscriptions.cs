using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Notifications;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Notifications;

public sealed record SavePushSubscription(string Endpoint, string P256dh, string Auth, string? Platform) : ICommand<Done>;

public sealed class SavePushSubscriptionValidator : AbstractValidator<SavePushSubscription>
{
    /// <summary>
    /// The server will POST to this URL, so only known browser push services are accepted.
    /// Without this allowlist a user could make the server call internal addresses (SSRF).
    /// </summary>
    private static readonly string[] AllowedHostSuffixes =
    [
        "fcm.googleapis.com",
        "push.services.mozilla.com",
        "web.push.apple.com",
        "notify.windows.com",
    ];

    public SavePushSubscriptionValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty().MaximumLength(1000).Must(BeKnownPushService)
            .WithMessage("This push service is not supported.");
        RuleFor(x => x.P256dh).NotEmpty().MaximumLength(200).Matches("^[A-Za-z0-9_-]+={0,2}$");
        RuleFor(x => x.Auth).NotEmpty().MaximumLength(100).Matches("^[A-Za-z0-9_-]+={0,2}$");
        RuleFor(x => x.Platform).MaximumLength(20);
    }

    public static bool BeKnownPushService(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && AllowedHostSuffixes.Any(suffix =>
            uri.Host.Equals(suffix, StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase));
}

public sealed class SavePushSubscriptionHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<SavePushSubscription, Done>
{
    public async Task<Result<Done>> HandleAsync(SavePushSubscription command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var now = clock.GetUtcNow();
        var existing = await db.PushSubscriptions.SingleOrDefaultAsync(s => s.Endpoint == command.Endpoint, ct);
        if (existing is null)
        {
            db.PushSubscriptions.Add(new PushSubscription(userId, command.Endpoint, command.P256dh, command.Auth,
                command.Platform ?? "unknown", now));
        }
        else
        {
            // The same browser signed in as someone else now: the subscription follows the current user.
            existing.Refresh(userId, command.P256dh, command.Auth, now);
        }

        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

public sealed record RemovePushSubscription(string Endpoint) : ICommand<Done>;

public sealed class RemovePushSubscriptionHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RemovePushSubscription, Done>
{
    public async Task<Result<Done>> HandleAsync(RemovePushSubscription command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var existing = await db.PushSubscriptions.SingleOrDefaultAsync(s => s.Endpoint == command.Endpoint && s.UserId == userId, ct);
        existing?.Revoke(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

public sealed record AcknowledgeNotification(Guid NotificationId) : ICommand<Done>;

/// <summary>The service worker reports that a push was shown; this stops the SMS escalation.</summary>
public sealed class AcknowledgeNotificationHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<AcknowledgeNotification, Done>
{
    public async Task<Result<Done>> HandleAsync(AcknowledgeNotification command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == command.NotificationId && n.UserId == userId, ct);
        if (notification is null)
        {
            return Error.NotFound("notification.not_found", "Notification not found.");
        }

        notification.Acknowledge(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}
