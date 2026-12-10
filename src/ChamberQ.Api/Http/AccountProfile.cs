using System.Globalization;
using System.Security.Claims;
using ChamberQ.Api.Endpoints;
using ChamberQ.Application.Abstractions;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Api.Http;

/// <summary>
/// One answer to "who is signed in": name, photo and what the account can do. Used by sign-in,
/// the session endpoint and the profile screen, so they never disagree.
/// </summary>
public static class AccountProfile
{
    private static readonly string[] StaffRoles = [Roles.Doctor, Roles.Assistant, Roles.OrgAdmin, Roles.PlatformAdmin];

    public static async Task<SessionInfo> DescribeAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        if (principal.Identity?.IsAuthenticated != true
            || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return new SessionInfo(false, null, null, [], false, null, false);
        }

        var roles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        var name = await NameAsync(userId, roles, db, ct);
        var photoUpdated = await db.UserPhotos.Where(p => p.UserId == userId).Select(p => (DateTimeOffset?)p.UpdatedAt).SingleOrDefaultAsync(ct);

        return new SessionInfo(true, userId, name ?? principal.FindFirstValue(ClaimTypes.Email), roles,
            NeedsProfile: roles.Contains(Roles.Patient) && name is null,
            PhotoVersion: photoUpdated?.UtcTicks.ToString(CultureInfo.InvariantCulture),
            CanChangePassword: IsStaff(roles),
            MustChangePassword: principal.HasClaim(ChamberQ.Infrastructure.Identity.ChamberClaims.MustChangePassword, "true"));
    }

    public static bool IsStaff(IEnumerable<string> roles) => roles.Any(StaffRoles.Contains);

    /// <summary>Doctors and patients keep their names on their own records; other staff on the account.</summary>
    public static async Task<string?> NameAsync(Guid userId, IReadOnlyCollection<string> roles, AppDbContext db, CancellationToken ct)
    {
        if (roles.Contains(Roles.Doctor))
        {
            return await db.Doctors.Where(d => d.UserId == userId).Select(d => d.FullName).SingleOrDefaultAsync(ct);
        }

        if (roles.Contains(Roles.Patient))
        {
            return await db.Patients.Where(p => p.OwnerUserId == userId && p.Relation == "self")
                .OrderBy(p => p.CreatedAt).Select(p => p.FullName).FirstOrDefaultAsync(ct);
        }

        return await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).SingleOrDefaultAsync(ct);
    }
}
