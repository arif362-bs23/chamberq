using ChamberQ.Application.Eta;
using ChamberQ.Domain.Queue;
using Microsoft.Extensions.Time.Testing;

namespace ChamberQ.Domain.Tests;

public sealed class QueueEtaCalculatorTests
{
    [Fact]
    public void Before_the_session_starts_times_count_from_the_scheduled_start()
    {
        var (session, _) = SessionFixture.WithPatients(3, started: false);
        var clock = new FakeTimeProvider(SessionFixture.Start.AddMinutes(-30));

        var etas = new QueueEtaCalculator(clock).Calculate(session);

        etas.Select(e => e.Ahead).ShouldBe([0, 1, 2]);
        etas.Select(e => e.Eta).ShouldBe([
            SessionFixture.Start,
            SessionFixture.Start.AddMinutes(10),   // 12:08 rounded up to 12:10
            SessionFixture.Start.AddMinutes(20)]); // 12:16 rounded up to 12:20
    }

    [Fact]
    public void During_a_consultation_the_next_patient_waits_for_the_remaining_time()
    {
        var (session, _) = SessionFixture.WithPatients(3);
        session.CallNext(null, SessionFixture.Start, PacePolicy.Default);
        var clock = new FakeTimeProvider(SessionFixture.Start.AddMinutes(3));

        var etas = new QueueEtaCalculator(clock).Calculate(session);

        etas.Count.ShouldBe(2);
        etas[0].Eta.ShouldBe(SessionFixture.Start.AddMinutes(10)); // 12:03 + 5 min left = 12:08, rounded up
        etas[1].Eta.ShouldBe(SessionFixture.Start.AddMinutes(20)); // 12:16 rounded up
    }

    [Fact]
    public void A_consultation_running_long_pushes_everyone_back_with_the_clock()
    {
        var (session, _) = SessionFixture.WithPatients(2);
        session.CallNext(null, SessionFixture.Start, PacePolicy.Default);
        var clock = new FakeTimeProvider(SessionFixture.Start.AddMinutes(20)); // 12 min over the 8 min pace

        var etas = new QueueEtaCalculator(clock).Calculate(session);

        etas[0].Eta.ShouldBe(SessionFixture.Start.AddMinutes(25)); // at least 1 min remaining: 12:21, rounded up
    }

    [Fact]
    public void A_paused_session_resumes_at_the_announced_time()
    {
        var (session, _) = SessionFixture.WithPatients(1);
        session.Pause(SessionFixture.Start.AddMinutes(30), SessionFixture.Start);
        var clock = new FakeTimeProvider(SessionFixture.Start.AddMinutes(5));

        new QueueEtaCalculator(clock).Calculate(session).Single().Eta.ShouldBe(SessionFixture.Start.AddMinutes(30));
    }
}
