using ChamberQ.Domain.Queue;

namespace ChamberQ.Application.Eta;

public sealed record EntryEta(Guid EntryId, int TokenNo, int Ahead, DateTimeOffset Eta, bool Arrived);

public interface IQueueEtaCalculator
{
    IReadOnlyList<EntryEta> Calculate(ConsultationSession session);
}

/// <summary>
/// The single expected-time calculation used by REST snapshots, hub broadcasts, the ticker and
/// notification wording (ADR-011). Pure apart from the injected clock.
/// </summary>
public sealed class QueueEtaCalculator(TimeProvider clock) : IQueueEtaCalculator
{
    private static readonly TimeSpan MinRemaining = TimeSpan.FromMinutes(1);
    private static readonly long RoundingTicks = TimeSpan.FromMinutes(5).Ticks;

    public IReadOnlyList<EntryEta> Calculate(ConsultationSession session)
    {
        var now = clock.GetUtcNow();
        var pace = session.Pace;

        var cursor = session.Status switch
        {
            SessionStatus.InProgress when session.Current?.CalledAt is { } calledAt
                => now + Max(pace - (now - calledAt), MinRemaining),
            SessionStatus.InProgress => now,
            SessionStatus.Paused => Max(now, session.ResumeExpectedAt ?? now),
            _ => Max(now, session.ScheduledStart),
        };

        var result = new List<EntryEta>();
        var ahead = 0;
        foreach (var entry in session.CallOrder)
        {
            result.Add(new EntryEta(entry.Id, entry.TokenNo, ahead, RoundUp(cursor), entry.Status == EntryStatus.CheckedIn));
            cursor += pace;
            ahead++;
        }

        return result;
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset RoundUp(DateTimeOffset value)
    {
        var remainder = value.UtcTicks % RoundingTicks;
        var rounded = remainder == 0 ? value.UtcTicks : value.UtcTicks + (RoundingTicks - remainder);
        return new DateTimeOffset(rounded, TimeSpan.Zero);
    }
}
