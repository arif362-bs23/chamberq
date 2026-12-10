using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Scheduling;

/// <summary>Someone who administers an organisation (not tied to a chamber or doctor).</summary>
public sealed class OrganizationMember : Entity, ITenantOwned
{
    public const string AdminRole = "OrgAdmin";

    private OrganizationMember() { }

    public OrganizationMember(Guid tenantId, Guid userId, string role)
    {
        TenantId = tenantId;
        UserId = userId;
        Role = role;
    }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public string Role { get; private set; } = AdminRole;
}
