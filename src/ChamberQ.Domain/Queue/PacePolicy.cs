namespace ChamberQ.Domain.Queue;

/// <summary>
/// Learns a doctor's time per patient with an exponentially weighted moving average.
/// The actual duration is clamped first, so one forgotten tap or one very short visit
/// cannot swing everyone's expected time.
/// </summary>
public sealed record PacePolicy(double Alpha, TimeSpan MinDuration, double MaxFactor)
{
    public static PacePolicy Default { get; } = new(Alpha: 0.3, MinDuration: TimeSpan.FromMinutes(2), MaxFactor: 3);

    public TimeSpan Learn(TimeSpan currentPace, TimeSpan actual)
    {
        var max = TimeSpan.FromSeconds(Math.Max(currentPace.TotalSeconds * MaxFactor, MinDuration.TotalSeconds));
        var clamped = actual < MinDuration ? MinDuration : actual > max ? max : actual;
        var learned = (Alpha * clamped.TotalSeconds) + ((1 - Alpha) * currentPace.TotalSeconds);
        return TimeSpan.FromSeconds(Math.Round(learned));
    }
}
