using ChamberQ.Application.Notifications;
using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Tests;

public sealed class InputRulesTests
{
    [Theory]
    [InlineData("01712345678", "+8801712345678")]
    [InlineData("+880 1712-345678", "+8801712345678")]
    [InlineData("8801712345678", "+8801712345678")]
    [InlineData("+447911123456", "+447911123456")]
    public void Phone_numbers_are_normalised_to_e164(string input, string expected)
    {
        PhoneNumber.TryNormalize(input, out var e164).ShouldBeTrue();
        e164.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("01212345678")]
    [InlineData("12345")]
    [InlineData("+880171234567891234567890")]
    [InlineData("not a phone")]
    public void Invalid_phone_numbers_are_rejected(string input) =>
        PhoneNumber.TryNormalize(input, out _).ShouldBeFalse();

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("https://web.push.apple.com/abc", true)]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]          // not TLS
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/abc", false)]    // odd port
    [InlineData("https://evilfcm.googleapis.com.attacker.test/x", false)]  // look-alike host
    [InlineData("https://169.254.169.254/latest/meta-data", false)]        // SSRF to cloud metadata
    [InlineData("https://localhost/admin", false)]
    public void Only_known_push_services_are_accepted(string endpoint, bool allowed) =>
        SavePushSubscriptionValidator.BeKnownPushService(endpoint).ShouldBe(allowed);
}
