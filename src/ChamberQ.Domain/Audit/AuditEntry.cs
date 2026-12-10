using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Audit;

/// <summary>
/// One administrative action: who did what to which record, when and from where. Rows are only ever
/// added, never changed (enforced by database privileges in production).
/// </summary>
public sealed class AuditEntry : ITenantOwned
{
    private AuditEntry() { }

    public AuditEntry(Guid tenantId, Guid? actorUserId, string action, string entity, Guid? entityId, string summary,
        string? ipAddress, DateTimeOffset now)
    {
        TenantId = tenantId;
        ActorUserId = actorUserId;
        Action = action;
        Entity = entity;
        EntityId = entityId;
        Summary = summary;
        IpAddress = ipAddress;
        OccurredAt = now;
    }

    public long Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string Entity { get; private set; } = string.Empty;
    public Guid? EntityId { get; private set; }
    public string Summary { get; private set; } = string.Empty;
    public string? IpAddress { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
}
