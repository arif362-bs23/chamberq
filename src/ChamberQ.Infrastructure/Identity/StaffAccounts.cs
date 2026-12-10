using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Security;
using ChamberQ.Domain.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Infrastructure.Identity;

/// <summary>Staff accounts for admins: created with a one-time password that must be changed at first sign-in.</summary>
public sealed class StaffAccounts(UserManager<AppUser> users, TimeProvider clock) : IStaffAccounts
{
    private static readonly Error EmailTaken = Error.Conflict("account.email_taken", "An account with this email already exists.");
    private static readonly Error NotFound = Error.NotFound("account.not_found", "That account does not exist.");

    public async Task<Result<NewStaffAccount>> CreateAsync(string email, string fullName, string role, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(email) is not null)
        {
            return EmailTaken;
        }

        var password = TemporaryPassword.Generate();
        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            MustChangePassword = true,
            CreatedAt = clock.GetUtcNow(),
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return Error.Validation("account.invalid", string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await users.AddToRoleAsync(user, role);
        return new NewStaffAccount(user.Id, password);
    }

    public async Task<Result<string>> ResetPasswordAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return NotFound;
        }

        var password = TemporaryPassword.Generate();
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var reset = await users.ResetPasswordAsync(user, token, password); // also rotates the security stamp: old sessions end
        if (!reset.Succeeded)
        {
            return Error.Validation("account.invalid", string.Join(" ", reset.Errors.Select(e => e.Description)));
        }

        user.MustChangePassword = true;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return password;
    }

    public async Task<Result<Guid>> CreateWithPasswordAsync(string email, string fullName, string password, IReadOnlyList<string> roles, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(email) is not null)
        {
            return EmailTaken;
        }

        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = false, FullName = fullName, CreatedAt = clock.GetUtcNow() };
        var created = await users.CreateAsync(user, password); // Identity's password rules apply
        if (!created.Succeeded)
        {
            return Error.Validation("account.invalid", string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await users.AddToRolesAsync(user, roles);
        return user.Id;
    }

    public async Task<IReadOnlyDictionary<Guid, StaffAccountInfo>> DescribeAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await users.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new StaffAccountInfo(u.Id, u.Email, u.FullName, u.MustChangePassword, u.LockoutEnd != null && u.LockoutEnd > now))
            .ToDictionaryAsync(u => u.UserId, ct);
    }
}
