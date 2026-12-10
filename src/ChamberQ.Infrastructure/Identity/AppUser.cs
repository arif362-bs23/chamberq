using Microsoft.AspNetCore.Identity;

namespace ChamberQ.Infrastructure.Identity;

/// <summary>Patients sign in by phone (UserName = E.164 phone); staff by email and password.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public AppUser() => Id = Guid.CreateVersion7();

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Display name for staff who are not doctors (doctors and patients keep theirs on their own records).</summary>
    public string? FullName { get; set; }

    /// <summary>Set for accounts created or reset by an admin: the user must choose their own password first.</summary>
    public bool MustChangePassword { get; set; }
}

/// <summary>
/// A profile photo. Stored in PostgreSQL rather than on disk: no file paths to attack, and every
/// replica can serve it. Only the owner can read it.
/// </summary>
public sealed class UserPhoto
{
    public Guid UserId { get; set; }
    public required string ContentType { get; set; }
    public required byte[] Data { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>The organisation the current staff user acts for; null for patients and background jobs.</summary>
public interface ICurrentTenant
{
    Guid? TenantId { get; }
}

public sealed class SystemContext : ICurrentTenant, Application.Abstractions.ICurrentUser
{
    public Guid? TenantId => null;

    public Guid? UserId => null;
}

public static class ChamberClaims
{
    public const string TenantId = "tenant_id";
    public const string MustChangePassword = "must_change_password";
}
