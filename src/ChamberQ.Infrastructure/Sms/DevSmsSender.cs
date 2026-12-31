using ChamberQ.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChamberQ.Infrastructure.Sms;

/// <summary>
/// Stand-in for an SMS gateway until a real adapter replaces it (M2): writes the message, including sign-in
/// codes, to the log instead of sending it.
/// <list type="bullet">
/// <item>Development: always.</item>
/// <item>A test deployment (any environment except Production): only with <c>Sms:LogMessagesForTesting=true</c>,
/// so testers read their code from the host's log viewer. Anyone who can read those logs can sign in as any patient,
/// so use it only with test data.</item>
/// <item>Production: never. Messages are not sent and the failure is logged without their content.</item>
/// </list>
/// </summary>
public sealed partial class DevSmsSender : ISmsSender
{
    private readonly ILogger<DevSmsSender> logger;
    private readonly bool logMessages;

    public DevSmsSender(IHostEnvironment env, IConfiguration config, ILogger<DevSmsSender> logger)
    {
        this.logger = logger;
        logMessages = env.IsDevelopment() || (!env.IsProduction() && config.GetValue<bool>("Sms:LogMessagesForTesting"));
        if (logMessages && !env.IsDevelopment())
        {
            LogTestMode(logger, env.EnvironmentName);
        }
    }

    public Task<bool> SendAsync(string phoneE164, string text, CancellationToken ct)
    {
        if (!logMessages)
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

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "TEST MODE ({Environment}): SMS messages, including sign-in codes, are written to the log instead of being sent. Never use with real patients.")]
    private static partial void LogTestMode(ILogger logger, string environment);
}
