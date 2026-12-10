using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Audit;

namespace ChamberQ.Application.Admin;

/// <summary>Adds an audit row to the current unit of work, so it commits (or not) with the change it describes.</summary>
public sealed class AuditTrail(IAppDbContext db, ICurrentUser user, TimeProvider clock)
{
    public void Record(Guid tenantId, string action, string entity, Guid? entityId, string summary) =>
        db.AuditEntries.Add(new AuditEntry(tenantId, user.UserId, action, entity, entityId, summary, user.IpAddress, clock.GetUtcNow()));
}
