using ChamberQ.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChamberQ.Infrastructure.Sms;

/// <summary>
/// Development stand-in for an SMS gateway: writes the message to the log so you can read sign-in
/// codes locally. Outside Development it refuses to log message content and reports failure.
/// A real gateway adapter replaces this in M2.
/// </summary>
public sealed partial class DevSmsSender(IHostEnvironment env, ILogger<DevSmsSender> logger) : ISmsSender
{
    public Task<bool> SendAsync(string phoneE164, string text, CancellationToken ct)
    {
        if (!env.IsDevelopment())
        {
            LogNotConfigured(logger, Mask(phoneE164));
            return Task.FromResult(false);
        }

        LogDevSms(logger, Mask(phoneE164), text);
        return Task.FromResult(true);
    }

    private static string Mask(string phone) => phone.Length <= 7 ? "***" : $"{phone[..6]}*****{phone[^3..]}";

    [LoggerMessage(Level = LogLevel.Warning, Message = "DEV SMS to {Phone}: {Text}")]
    private static partial void LogDevSms(ILogger logger, string phone, string text);

    [LoggerMessage(Level = LogLevel.Error, Message = "No SMS gateway configured; message to {Phone} was not sent")]
    private static partial void LogNotConfigured(ILogger logger, string phone);
}
