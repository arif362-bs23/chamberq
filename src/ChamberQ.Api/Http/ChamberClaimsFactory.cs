using System.Security.Claims;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChamberQ.Api.Http;

/// <summary>Adds the staff member's organisation to their auth cookie, so tenant filters apply to every query.</summary>
public sealed class ChamberClaimsFactory(
    UserManager<AppUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    IOptions<IdentityOptions> options,
    AppDbContext db)
    : UserClaimsPrincipalFactory<AppUser, IdentityRole<Guid>>(users, roles, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var tenantId = await db.ChamberStaff.IgnoreQueryFilters()
            .Where(cs => cs.UserId == user.Id)
            .OrderBy(cs => cs.Id) // deterministic when someone works for several organisations (switching comes in M3)
            .Select(cs => (Guid?)cs.TenantId)
            .FirstOrDefaultAsync()
            ?? await db.OrganizationMembers.IgnoreQueryFilters()
                .Where(m => m.UserId == user.Id)
                .OrderBy(m => m.Id)
                .Select(m => (Guid?)m.TenantId)
                .FirstOrDefaultAsync();
        if (tenantId is not null)
        {
            identity.AddClaim(new Claim(ChamberClaims.TenantId, tenantId.Value.ToString()));
        }

        if (user.MustChangePassword)
        {
            identity.AddClaim(new Claim(ChamberClaims.MustChangePassword, "true"));
        }

        return identity;
    }
}
