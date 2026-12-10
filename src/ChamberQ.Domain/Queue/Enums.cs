namespace ChamberQ.Domain.Queue;

public enum SessionStatus
{
    Scheduled,
    Open,
    InProgress,
    Paused,
    Closed,
    Cancelled,
}

public enum EntryStatus
{
    Booked,
    CheckedIn,
    Called,
    Completed,
    Skipped,
    Cancelled,
    NoShow,
}

public enum EntrySource
{
    App,
    WalkIn,
    Phone,
}
