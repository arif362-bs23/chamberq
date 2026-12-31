using ChamberQ.Domain.Queue;

namespace ChamberQ.Domain.Tests;

public sealed class ConsultationSessionTests
{
    private static readonly PacePolicy Pace = PacePolicy.Default;

    [Fact]
    public void Serials_are_numbered_in_order_and_capacity_is_enforced()
    {
        var session = SessionFixture.Open(maxPatients: 2);
        var now = SessionFixture.Start;

        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), now).Value.TokenNo.ShouldBe(1);
        session.TakeSerial(Guid.NewGuid(), EntrySource.WalkIn, Guid.NewGuid(), now).Value.TokenNo.ShouldBe(2);
        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), now).Error.ShouldBe(QueueErrors.SessionFull);
    }

    [Fact]
    public void Booking_and_cancelling_in_a_loop_cannot_fill_a_session()
    {
        // Regression: capacity used to be checked against the next serial number, which cancellations never give back.
        var session = SessionFixture.Open(maxPatients: 2);
        var now = SessionFixture.Start;
        for (var i = 0; i < 5; i++)
        {
            var someone = Guid.NewGuid();
            var serial = session.TakeSerial(someone, EntrySource.App, someone, now).Value;
            session.CancelSerial(serial.Id, now).IsSuccess.ShouldBeTrue();
        }

        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), now).Value.TokenNo.ShouldBe(6); // numbers never reused
        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), now).IsSuccess.ShouldBeTrue();
        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), now).Error.ShouldBe(QueueErrors.SessionFull);
    }

    [Fact]
    public void A_patient_who_keeps_cancelling_cannot_book_again_in_the_app_but_staff_can_add_them()
    {
        var session = SessionFixture.Open();
        var patient = Guid.NewGuid();
        for (var i = 0; i < ConsultationSession.MaxRebookingsPerPatient; i++)
        {
            var serial = session.TakeSerial(patient, EntrySource.App, patient, SessionFixture.Start).Value;
            session.CancelSerial(serial.Id, SessionFixture.Start);
        }

        session.TakeSerial(patient, EntrySource.App, patient, SessionFixture.Start).Error.ShouldBe(QueueErrors.TooManyCancellations);
        session.TakeSerial(patient, EntrySource.Phone, Guid.NewGuid(), SessionFixture.Start).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_patient_cannot_hold_two_serials_in_one_session()
    {
        var session = SessionFixture.Open();
        var patient = Guid.NewGuid();

        session.TakeSerial(patient, EntrySource.App, patient, SessionFixture.Start).IsSuccess.ShouldBeTrue();
        session.TakeSerial(patient, EntrySource.App, patient, SessionFixture.Start).Error.ShouldBe(QueueErrors.AlreadyHasSerial);
    }

    [Fact]
    public void Call_next_requires_a_started_session()
    {
        var (session, _) = SessionFixture.WithPatients(2, started: false);

        session.CallNext(null, SessionFixture.Start, Pace).Error.ShouldBe(QueueErrors.SessionNotInProgress);
    }

    [Fact]
    public void Call_next_ends_the_current_consultation_and_calls_the_next_patient()
    {
        var (session, entries) = SessionFixture.WithPatients(3);
        var t0 = SessionFixture.Start;

        session.CallNext(null, t0, Pace).Value.CalledEntryId.ShouldBe(entries[0].Id);
        var outcome = session.CallNext(entries[0].Id, t0.AddMinutes(10), Pace).Value;

        outcome.EndedEntryId.ShouldBe(entries[0].Id);
        outcome.CalledEntryId.ShouldBe(entries[1].Id);
        entries[0].Status.ShouldBe(EntryStatus.Completed);
        entries[1].Status.ShouldBe(EntryStatus.Called);
        session.Entries.Count(e => e.Status == EntryStatus.Called).ShouldBe(1);
        session.DomainEvents.OfType<ConsultationEnded>().Single().EntryId.ShouldBe(entries[0].Id);
        session.DomainEvents.OfType<PatientCalled>().Select(e => e.EntryId).ShouldBe([entries[0].Id, entries[1].Id]);
    }

    [Fact]
    public void Call_next_from_a_stale_screen_is_rejected_and_changes_nothing()
    {
        var (session, entries) = SessionFixture.WithPatients(3);
        session.CallNext(null, SessionFixture.Start, Pace);
        var version = session.QueueVersion;

        // A second operator still sees "nobody in consultation" and taps Call next.
        session.CallNext(null, SessionFixture.Start.AddSeconds(1), Pace).Error.ShouldBe(QueueErrors.StaleView);

        session.QueueVersion.ShouldBe(version);
        entries[0].Status.ShouldBe(EntryStatus.Called);
        entries[1].Status.ShouldBe(EntryStatus.Booked);
    }

    [Fact]
    public void Ending_the_last_consultation_leaves_nobody_called()
    {
        var (session, entries) = SessionFixture.WithPatients(1);
        session.CallNext(null, SessionFixture.Start, Pace);

        var outcome = session.CallNext(entries[0].Id, SessionFixture.Start.AddMinutes(5), Pace).Value;

        outcome.CalledEntryId.ShouldBeNull();
        session.Current.ShouldBeNull();
        session.CallNext(null, SessionFixture.Start.AddMinutes(6), Pace).Error.ShouldBe(QueueErrors.QueueEmpty);
    }

    [Fact]
    public void A_skipped_patient_who_arrives_is_recalled_to_the_front()
    {
        var (session, entries) = SessionFixture.WithPatients(3);
        session.CallNext(null, SessionFixture.Start, Pace);
        session.Skip(entries[0].Id, SessionFixture.Start.AddMinutes(1)).IsSuccess.ShouldBeTrue();

        session.Recall(entries[0].Id, SessionFixture.Start.AddMinutes(2)).IsSuccess.ShouldBeTrue();

        session.Waiting.First().Id.ShouldBe(entries[0].Id);
        session.CallNext(null, SessionFixture.Start.AddMinutes(3), Pace).Value.CalledEntryId.ShouldBe(entries[0].Id);
    }

    [Fact]
    public void Pausing_is_refused_while_a_patient_is_in_consultation()
    {
        var (session, entries) = SessionFixture.WithPatients(2);
        session.CallNext(null, SessionFixture.Start, Pace);

        session.Pause(null, SessionFixture.Start).Error.ShouldBe(QueueErrors.ConsultationRunning);
        session.EndCurrent(entries[0].Id, SessionFixture.Start.AddMinutes(8), Pace).IsSuccess.ShouldBeTrue();
        session.Pause(SessionFixture.Start.AddMinutes(30), SessionFixture.Start.AddMinutes(8)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Closing_completes_the_current_patient_and_marks_the_rest_as_no_shows()
    {
        var (session, entries) = SessionFixture.WithPatients(3);
        session.CallNext(null, SessionFixture.Start, Pace);
        session.CallNext(entries[0].Id, SessionFixture.Start.AddMinutes(8), Pace);
        session.Skip(entries[1].Id, SessionFixture.Start.AddMinutes(9));

        session.Close(SessionFixture.Start.AddMinutes(10), Pace).IsSuccess.ShouldBeTrue();

        session.Status.ShouldBe(SessionStatus.Closed);
        entries.Select(e => e.Status).ShouldBe([EntryStatus.Completed, EntryStatus.NoShow, EntryStatus.NoShow]);
        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), SessionFixture.Start).Error.ShouldBe(QueueErrors.BookingClosed);
    }

    [Fact]
    public void Every_change_bumps_the_queue_version()
    {
        var (session, entries) = SessionFixture.WithPatients(2);
        var before = session.QueueVersion;

        session.CallNext(null, SessionFixture.Start, Pace);
        session.CallNext(entries[0].Id, SessionFixture.Start.AddMinutes(8), Pace);

        session.QueueVersion.ShouldBe(before + 3); // called, ended, called
    }
}
