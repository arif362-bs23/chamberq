using ChamberQ.Domain.Queue;

namespace ChamberQ.Domain.Tests;

internal static class SessionFixture
{
    public static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public static ConsultationSession Open(int maxPatients = 40, int paceMinutes = 8) =>
        ConsultationSession.Open(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Start, Start.AddHours(3),
            maxPatients, TimeSpan.FromMinutes(paceMinutes)).Value;

    public static (ConsultationSession Session, List<QueueEntry> Entries) WithPatients(int count, bool started = true)
    {
        var session = Open();
        var entries = Enumerable.Range(0, count)
            .Select(_ => session.TakeSerial(Guid.NewGuid(), EntrySource.App, Guid.NewGuid(), Start).Value)
            .ToList();
        if (started)
        {
            session.Start(Start).IsSuccess.ShouldBeTrue();
        }

        session.ClearDomainEvents();
        return (session, entries);
    }
}
