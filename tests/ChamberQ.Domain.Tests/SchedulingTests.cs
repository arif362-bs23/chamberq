using ChamberQ.Application.Patients;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;

namespace ChamberQ.Domain.Tests;

public sealed class SchedulingTests
{
    private static readonly TimeZoneInfo Dhaka = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");

    [Fact]
    public void A_weekly_sitting_occurs_once_a_week_at_local_time()
    {
        var wednesday = new DateOnly(2026, 12, 2);

        var starts = ScheduleCalendar.Occurrences(DayOfWeek.Sunday, new TimeOnly(17, 0), wednesday, 14, Dhaka).ToList();

        starts.Count.ShouldBe(2);
        starts[0].ShouldBe(new DateTimeOffset(2026, 12, 6, 11, 0, 0, TimeSpan.Zero)); // 5 PM in Dhaka is 11:00 UTC
        starts[1].ShouldBe(starts[0].AddDays(7));
    }

    [Fact]
    public void A_session_that_never_started_is_cancelled_and_its_serials_with_it()
    {
        var (session, entries) = SessionFixture.WithPatients(3, started: false);

        session.Cancel(SessionFixture.Start.AddHours(5)).IsSuccess.ShouldBeTrue();

        session.Status.ShouldBe(SessionStatus.Cancelled);
        entries.ShouldAllBe(e => e.Status == EntryStatus.Cancelled); // not no-shows: not the patients' fault
        session.DomainEvents.OfType<SessionCancelled>().Single().EntryIds.Count.ShouldBe(3);
        session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), SessionFixture.Start).Error.ShouldBe(QueueErrors.BookingClosed);
    }

    [Fact]
    public void A_started_session_cannot_be_cancelled()
    {
        var (session, _) = SessionFixture.WithPatients(1);

        session.Cancel(SessionFixture.Start).Error.ShouldBe(QueueErrors.InvalidTransition);
    }

    [Fact]
    public void A_session_counts_as_forgotten_only_when_late_and_idle()
    {
        var (session, entries) = SessionFixture.WithPatients(2);   // 12:00 to 15:00
        var grace = TimeSpan.FromMinutes(60);
        session.CallNext(null, SessionFixture.Start.AddHours(3).AddMinutes(30), PacePolicy.Default); // still working after the end

        session.IsForgotten(SessionFixture.Start.AddHours(4), grace).ShouldBeFalse();               // 30 min since last call
        session.IsForgotten(SessionFixture.Start.AddHours(4).AddMinutes(31), grace).ShouldBeTrue(); // an hour idle
        _ = entries;
    }

    [Theory]
    [InlineData("child", true)]
    [InlineData("parent", true)]
    [InlineData("self", false)]   // only one "self" per account, created at sign-up
    [InlineData("boss", false)]
    public void Family_relations_are_from_a_fixed_list(string relation, bool valid) =>
        new AddFamilyMemberValidator().Validate(new AddFamilyMember("Ayaan Islam", relation)).IsValid.ShouldBe(valid);
}
