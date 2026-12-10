using ChamberQ.Application.Eta;
using ChamberQ.Domain.Queue;
using Microsoft.Extensions.Time.Testing;

namespace ChamberQ.Domain.Tests;

public sealed class CheckInTests
{
    private static readonly PacePolicy Pace = PacePolicy.Default;

    [Fact]
    public void Checking_in_is_a_queue_event_so_every_screen_refreshes()
    {
        var (session, entries) = SessionFixture.WithPatients(2);
        var before = session.QueueVersion;

        session.CheckIn(entries[1].Id, SessionFixture.Start).IsSuccess.ShouldBeTrue();

        entries[1].Status.ShouldBe(EntryStatus.CheckedIn);
        session.QueueVersion.ShouldBe(before + 1);
        session.DomainEvents.OfType<PatientCheckedIn>().Single().EntryId.ShouldBe(entries[1].Id);
    }

    [Fact]
    public void Walk_ins_are_checked_in_automatically()
    {
        var session = SessionFixture.Open();

        var entry = session.TakeSerial(Guid.NewGuid(), EntrySource.WalkIn, Guid.NewGuid(), SessionFixture.Start).Value;

        entry.Status.ShouldBe(EntryStatus.CheckedIn);
    }

    [Fact]
    public void Without_required_check_in_patients_are_called_in_serial_order()
    {
        var (session, entries) = SessionFixture.WithPatients(3);
        session.CheckIn(entries[2].Id, SessionFixture.Start);

        session.CallNext(null, SessionFixture.Start, Pace).Value.CalledEntryId.ShouldBe(entries[0].Id);
    }

    [Fact]
    public void With_required_check_in_the_first_arrived_patient_is_called()
    {
        var (session, entries) = SessionFixture.WithPatients(3);
        session.SetCheckInRequired(true, SessionFixture.Start);
        session.CheckIn(entries[2].Id, SessionFixture.Start);

        session.CallNext(null, SessionFixture.Start, Pace).Value.CalledEntryId.ShouldBe(entries[2].Id);
    }

    [Fact]
    public void With_required_check_in_nobody_is_called_until_someone_arrives()
    {
        var (session, entries) = SessionFixture.WithPatients(2);
        session.SetCheckInRequired(true, SessionFixture.Start);

        session.CallNext(null, SessionFixture.Start, Pace).Error.ShouldBe(QueueErrors.NobodyArrived);

        session.CheckIn(entries[1].Id, SessionFixture.Start);
        session.CallNext(null, SessionFixture.Start, Pace).Value.CalledEntryId.ShouldBe(entries[1].Id);
    }

    [Fact]
    public void Call_next_still_ends_the_current_consultation_when_nobody_else_has_arrived()
    {
        var (session, entries) = SessionFixture.WithPatients(2);
        session.SetCheckInRequired(true, SessionFixture.Start);
        session.CheckIn(entries[0].Id, SessionFixture.Start);
        session.CallNext(null, SessionFixture.Start, Pace);

        var outcome = session.CallNext(entries[0].Id, SessionFixture.Start.AddMinutes(8), Pace).Value;

        outcome.EndedEntryId.ShouldBe(entries[0].Id);
        outcome.CalledEntryId.ShouldBeNull();
        entries[1].Status.ShouldBe(EntryStatus.Booked);
    }

    [Fact]
    public void Expected_times_put_arrived_patients_first_when_check_in_is_required()
    {
        var (session, entries) = SessionFixture.WithPatients(3, started: false);
        session.SetCheckInRequired(true, SessionFixture.Start);
        session.CheckIn(entries[2].Id, SessionFixture.Start);

        var etas = new QueueEtaCalculator(new FakeTimeProvider(SessionFixture.Start)).Calculate(session);

        etas.Select(e => e.TokenNo).ShouldBe([3, 1, 2]);
        etas.Select(e => e.Ahead).ShouldBe([0, 1, 2]);
        etas[0].Arrived.ShouldBeTrue();
    }

    [Fact]
    public void Changing_the_policy_is_an_event_and_a_closed_session_cannot_change()
    {
        var (session, _) = SessionFixture.WithPatients(1);

        session.SetCheckInRequired(true, SessionFixture.Start).IsSuccess.ShouldBeTrue();
        session.SetCheckInRequired(true, SessionFixture.Start).IsSuccess.ShouldBeTrue(); // no-op, no second event
        session.DomainEvents.OfType<CheckInPolicyChanged>().Count().ShouldBe(1);

        session.Close(SessionFixture.Start, Pace);
        session.SetCheckInRequired(false, SessionFixture.Start).Error.ShouldBe(QueueErrors.InvalidTransition);
    }
}
