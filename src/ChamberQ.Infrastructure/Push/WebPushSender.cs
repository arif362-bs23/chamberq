using System.Net;
using System.Text.Json;
using ChamberQ.Application.Abstractions;
using Lib.Net.Http.WebPush;
using Microsoft.Extensions.Logging;
using DomainSubscription = ChamberQ.Domain.Notifications.PushSubscription;
using LibPushMessage = Lib.Net.Http.WebPush.PushMessage;
using LibSubscription = Lib.Net.Http.WebPush.PushSubscription;

namespace ChamberQ.Infrastructure.Push;

public sealed class VapidOptions
{
    public string Subject { get; set; } = string.Empty;
    public string PublicKey { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey)
        && !string.IsNullOrWhiteSpace(Subject);
}

/// <summary>
/// Standard Web Push with VAPID (ADR-007). The payload is encrypted end to end for the browser
/// (RFC 8291) and uses the Angular service worker's notification format.
/// </summary>
public sealed partial class WebPushSender(PushServiceClient client, ILogger<WebPushSender> logger) : IPushSender
{
    private static readonly int[] UrgentVibration = [300, 100, 300, 100, 300];
    private static readonly int[] NormalVibration = [100];

    public async Task<PushOutcome> SendAsync(DomainSubscription subscription, Application.Abstractions.PushMessage message, CancellationToken ct)
    {
        var target = new LibSubscription { Endpoint = subscription.Endpoint };
        target.SetKey(PushEncryptionKeyName.P256DH, subscription.P256dh);
        target.SetKey(PushEncryptionKeyName.Auth, subscription.Auth);

        var payload = JsonSerializer.Serialize(new
        {
            notification = new
            {
                title = message.Title,
                body = message.Body,
                icon = "icons/icon-192x192.png",
                badge = "icons/icon-72x72.png",
                tag = $"chamberq-{message.NotificationId:N}",
                requireInteraction = message.Urgent,
                vibrate = message.Urgent ? UrgentVibration : NormalVibration,
                data = new
                {
                    notificationId = message.NotificationId,
                    onActionClick = new { @default = new { operation = "navigateLastFocusedOrOpen", url = message.Url } },
                },
            },
        });

        var push = new LibPushMessage(payload)
        {
            Urgency = message.Urgent ? PushMessageUrgency.High : PushMessageUrgency.Normal,
            TimeToLive = 600,
        };

        try
        {
            await client.RequestPushMessageDeliveryAsync(target, push, ct);
            return PushOutcome.Sent;
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return PushOutcome.Gone;
        }
        catch (Exception ex) when (ex is PushServiceClientException or HttpRequestException or TaskCanceledException)
        {
            LogPushFailed(logger, ex, new Uri(subscription.Endpoint).Host);
            return PushOutcome.Failed;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Web Push to {PushHost} failed")]
    private static partial void LogPushFailed(ILogger logger, Exception ex, string pushHost);
}

/// <summary>Used when VAPID keys are not configured: the app still works, with in-app and SMS only.</summary>
public sealed class DisabledPushSender : IPushSender
{
    public Task<PushOutcome> SendAsync(DomainSubscription subscription, Application.Abstractions.PushMessage message, CancellationToken ct) =>
        Task.FromResult(PushOutcome.Failed);
}
