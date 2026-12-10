using ChamberQ.Domain.Queue;

namespace ChamberQ.Domain.Tests;

public sealed class PacePolicyTests
{
    [Theory]
    [InlineData(8, 8, 480)]     // matches the estimate: unchanged
    [InlineData(8, 12, 552)]    // 0.3 * 720 + 0.7 * 480
    [InlineData(8, 0.5, 372)]   // clamped up to 2 min: 0.3 * 120 + 0.7 * 480
    [InlineData(8, 60, 768)]    // forgotten tap, clamped to 3 x 8 min: 0.3 * 1440 + 0.7 * 480
    public void Learns_with_an_outlier_clamp(double paceMinutes, double actualMinutes, int expectedSeconds)
    {
        var learned = PacePolicy.Default.Learn(TimeSpan.FromMinutes(paceMinutes), TimeSpan.FromMinutes(actualMinutes));

        learned.TotalSeconds.ShouldBe(expectedSeconds);
    }

    [Fact]
    public void Ending_a_consultation_updates_the_session_pace()
    {
        var (session, entries) = SessionFixture.WithPatients(2);
        session.CallNext(null, SessionFixture.Start, PacePolicy.Default);

        session.CallNext(entries[0].Id, SessionFixture.Start.AddMinutes(12), PacePolicy.Default);

        session.PaceSeconds.ShouldBe(552);
    }
}
