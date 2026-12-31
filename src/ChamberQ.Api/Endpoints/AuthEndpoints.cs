using System.Security.Claims;
using System.Security.Cryptography;
using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Api.Endpoints;

/// <summary>Who is signed in, as the PWA needs it for the navbar and routing.</summary>
public sealed record SessionInfo(bool Authenticated, Guid? UserId, string? Name, IReadOnlyList<string> Roles, bool NeedsProfile,
    string? PhotoVersion, bool CanChangePassword, bool MustChangePassword = false);

public sealed record OtpRequest(string Phone);

public sealed record OtpVerifyRequest(string Phone, string Code);

public sealed record StaffLoginRequest(string Email, string Password);

public static class AuthEndpoints
{
    private static readonly Error BadPhone = Error.Validation("auth.phone_invalid", "Enter a valid mobile number, for example 01712 345678.");
    private static readonly Error BadCode = Error.Validation("auth.code_invalid", "The code is wrong or has expired. Request a new one.");
    private static readonly AppUser TimingDummy = new();
    private static readonly Lazy<string> TimingDummyHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(TimingDummy, Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))));
    private static readonly Error BadLogin = Error.Validation("auth.login_failed", "The email or password is incorrect.");
    private static readonly Error LockedOut = Error.Forbidden("auth.locked_out", "Too many failed attempts. Try again in 15 minutes.");

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        // Also (re)issues the XSRF cookie; the PWA calls this on start-up.
        auth.MapGet("/session", async (HttpContext http, AppDbContext db) =>
        {
            WebSecurity.IssueXsrfToken(http);
            return TypedResults.Ok(await DescribeAsync(http.User, db, http.RequestAborted));
        });

        auth.MapPost("/otp", async (OtpRequest request, OtpService otp, HttpContext http) =>
        {
            if (!PhoneNumber.TryNormalize(request.Phone, out var phone))
            {
                return BadPhone.ToProblem();
            }

            await otp.RequestAsync(phone, http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted);
            return TypedResults.Accepted((string?)null); // identical answer for known and unknown numbers
        }).RequireRateLimiting(WebSecurity.OtpRequestPolicy);

        auth.MapPost("/otp/verify", async (OtpVerifyRequest request, OtpService otp, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, AppDbContext db, TimeProvider clock, HttpContext http) =>
        {
            if (!PhoneNumber.TryNormalize(request.Phone, out var phone) || request.Code is not { Length: 6 }
                || !request.Code.All(char.IsAsciiDigit))
            {
                return BadCode.ToProblem();
            }

            if (!await otp.VerifyAsync(phone, request.Code, http.RequestAborted))
            {
                return BadCode.ToProblem();
            }

            var user = await users.FindByNameAsync(phone);
            if (user is null)
            {
                user = new AppUser { UserName = phone, PhoneNumber = phone, PhoneNumberConfirmed = true, CreatedAt = clock.GetUtcNow() };
                var created = await users.CreateAsync(user);
                if (!created.Succeeded)
                {
                    return BadCode.ToProblem();
                }

                await users.AddToRoleAsync(user, Roles.Patient);
            }

            await signIn.SignInAsync(user, new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = clock.GetUtcNow().AddDays(30),
            });
            var principal = await signIn.CreateUserPrincipalAsync(user);
            WebSecurity.IssueXsrfToken(http, principal);
            return TypedResults.Ok(await DescribeAsync(principal, db, http.RequestAborted));
        }).RequireRateLimiting(WebSecurity.OtpVerifyPolicy);

        auth.MapPost("/staff/login", async (StaffLoginRequest request, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, AppDbContext db, HttpContext http) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
            {
                return BadLogin.ToProblem();
            }

            var user = await users.FindByEmailAsync(request.Email.Trim());
            if (user is null || !(await users.IsInRoleAsync(user, Roles.Doctor) || await users.IsInRoleAsync(user, Roles.Assistant)
                || await users.IsInRoleAsync(user, Roles.OrgAdmin) || await users.IsInRoleAsync(user, Roles.PlatformAdmin)))
            {
                // Spend the same time as a real password check, so the response time doesn't reveal which emails are accounts.
                users.PasswordHasher.VerifyHashedPassword(TimingDummy, TimingDummyHash.Value, request.Password);
                return BadLogin.ToProblem();
            }

            var result = await signIn.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true);
            if (result.IsLockedOut)
            {
                return LockedOut.ToProblem();
            }

            if (!result.Succeeded)
            {
                return BadLogin.ToProblem();
            }

            var principal = await signIn.CreateUserPrincipalAsync(user);
            WebSecurity.IssueXsrfToken(http, principal);
            return TypedResults.Ok(await DescribeAsync(principal, db, http.RequestAborted));
        }).RequireRateLimiting(WebSecurity.LoginPolicy);

        auth.MapPost("/logout", async (SignInManager<AppUser> signIn, HttpContext http) =>
        {
            await signIn.SignOutAsync();
            WebSecurity.IssueXsrfToken(http, new ClaimsPrincipal(new ClaimsIdentity()));
            return TypedResults.NoContent();
        });
    }

    private static Task<SessionInfo> DescribeAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        AccountProfile.DescribeAsync(principal, db, ct);
}
