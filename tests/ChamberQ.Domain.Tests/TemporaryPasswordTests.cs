using ChamberQ.Application.Security;

namespace ChamberQ.Domain.Tests;

public sealed class TemporaryPasswordTests
{
    [Fact]
    public void Always_satisfies_the_password_policy_and_avoids_look_alike_characters()
    {
        for (var i = 0; i < 500; i++)
        {
            var password = TemporaryPassword.Generate();

            password.Length.ShouldBe(16);
            password.ShouldContain(c => char.IsAsciiLetterUpper(c));
            password.ShouldContain(c => char.IsAsciiLetterLower(c));
            password.ShouldContain(c => char.IsAsciiDigit(c));
            password.ShouldContain(c => !char.IsAsciiLetterOrDigit(c));
            password.IndexOfAny(['0', 'O', '1', 'l', 'I']).ShouldBe(-1);
        }
    }

    [Fact]
    public void Is_not_repeated()
    {
        var passwords = Enumerable.Range(0, 1000).Select(_ => TemporaryPassword.Generate()).ToHashSet();

        passwords.Count.ShouldBe(1000);
    }

    [Fact]
    public void Refuses_lengths_below_the_policy_minimum() =>
        Should.Throw<ArgumentOutOfRangeException>(() => TemporaryPassword.Generate(8));
}
