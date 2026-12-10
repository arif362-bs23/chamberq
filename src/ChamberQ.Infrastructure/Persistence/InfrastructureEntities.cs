namespace ChamberQ.Infrastructure.Persistence;

/// <summary>A committed domain event waiting to be processed (transactional outbox, ADR-005).</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

/// <summary>A one-time sign-in code. Only HMACs are stored: neither the phone nor the code can be read back.</summary>
public sealed class OtpChallenge
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required byte[] PhoneHash { get; init; }
    public required byte[] CodeHash { get; init; }
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public string? RequestedIp { get; init; }
}
