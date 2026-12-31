using System.Security.Claims;
using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Notifications;
using ChamberQ.Application.Profile;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Scheduling;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Api.Endpoints;

public sealed record ProfileDetails(string? Name, string? Phone, string? Email, string? PhotoVersion, bool CanChangePassword);

public sealed record UpdateProfileRequest(string FullName);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>The signed-in user's own account: profile, photo, password and notification list.</summary>
public static class AccountEndpoints
{
    private static readonly Error BadName = Error.Validation("profile.name_invalid", "Enter your name (2 to 100 characters).");
    private static readonly Error BadPhoto = Error.Validation("profile.photo_invalid", "Choose a JPEG, PNG or WebP image smaller than 512 KB.");
    private static readonly Error NoPhoto = Error.NotFound("profile.no_photo", "No profile photo.");
    private static readonly Error NoPassword = Error.Forbidden("account.no_password",
        "You sign in with a code sent to your phone, so there is no password to change.");
    private static readonly Error WrongPassword = Error.Validation("account.wrong_password", "Your current password is incorrect.");
    private static readonly Error LockedOut = Error.Forbidden("auth.locked_out", "Too many failed attempts. Try again in 15 minutes.");

    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/me").WithTags("Account").RequireAuthorization();

        me.MapGet("/profile", async (HttpContext http, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null)
            {
                return TypedResults.Unauthorized();
            }

            var info = await AccountProfile.DescribeAsync(http.User, db, http.RequestAborted);
            return Results.Ok(new ProfileDetails(info.Name, user.PhoneNumber, user.Email, info.PhotoVersion, info.CanChangePassword));
        });

        me.MapPut("/profile", async (UpdateProfileRequest body, HttpContext http, AppDbContext db, ICurrentUser current,
            TimeProvider clock) =>
        {
            var name = body.FullName?.Trim() ?? string.Empty;
            if (name.Length is < 2 or > 100)
            {
                return BadName.ToProblem();
            }

            var userId = current.RequiredUserId;
            var roles = http.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
            if (roles.Contains(Roles.Doctor))
            {
                (await db.Doctors.SingleAsync(d => d.UserId == userId, http.RequestAborted)).Rename(name);
            }
            else if (roles.Contains(Roles.Patient))
            {
                var self = await db.Patients.Where(p => p.OwnerUserId == userId && p.Relation == "self")
                    .OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(http.RequestAborted);
                if (self is null)
                {
                    db.Patients.Add(new Patient(userId, name, "self", clock.GetUtcNow()));
                }
                else
                {
                    self.Rename(name);
                }
            }
            else
            {
                (await db.Users.SingleAsync(u => u.Id == userId, http.RequestAborted)).FullName = name;
            }

            await db.SaveChangesAsync(http.RequestAborted);
            return Results.Ok(await AccountProfile.DescribeAsync(http.User, db, http.RequestAborted));
        });

        // Multipart upload. The XSRF header is already checked by UseApiAntiforgery for every /api write,
        // so the framework's form antiforgery (which expects a hidden form field) is turned off here.
        me.MapPost("/photo", async (IFormFile? photo, AppDbContext db, ICurrentUser current, TimeProvider clock, HttpContext http) =>
        {
            if (photo is null || photo.Length is 0 or > ProfilePhotoRules.MaxBytes)
            {
                return BadPhoto.ToProblem();
            }

            using var buffer = new MemoryStream((int)photo.Length);
            await photo.CopyToAsync(buffer, http.RequestAborted);
            var bytes = buffer.ToArray();
            var contentType = ProfilePhotoRules.DetectContentType(bytes);
            // Photos are shown to other users (doctors' to every patient), so camera metadata such as GPS is removed first.
            var clean = contentType is null ? null : ImageMetadata.Strip(bytes, contentType);
            if (contentType is null || clean is null)
            {
                return BadPhoto.ToProblem();
            }

            bytes = clean;

            var userId = current.RequiredUserId;
            var existing = await db.UserPhotos.SingleOrDefaultAsync(p => p.UserId == userId, http.RequestAborted);
            if (existing is null)
            {
                db.UserPhotos.Add(new UserPhoto { UserId = userId, ContentType = contentType, Data = bytes, UpdatedAt = clock.GetUtcNow() });
            }
            else
            {
                existing.ContentType = contentType;
                existing.Data = bytes;
                existing.UpdatedAt = clock.GetUtcNow();
            }

            await db.SaveChangesAsync(http.RequestAborted);
            return Results.Ok(await AccountProfile.DescribeAsync(http.User, db, http.RequestAborted));
        })
        .DisableAntiforgery()
        .WithMetadata(new RequestSizeLimitAttribute(ProfilePhotoRules.MaxBytes + 16 * 1024));

        me.MapDelete("/photo", async (AppDbContext db, ICurrentUser current, HttpContext http) =>
        {
            var userId = current.RequiredUserId;
            await db.UserPhotos.Where(p => p.UserId == userId).ExecuteDeleteAsync(http.RequestAborted);
            return Results.Ok(await AccountProfile.DescribeAsync(http.User, db, http.RequestAborted));
        });

        // Only the owner can fetch their photo. Served so a browser can never treat it as a page or script.
        me.MapGet("/photo", async (AppDbContext db, ICurrentUser current, HttpContext http) =>
        {
            var userId = current.RequiredUserId;
            var photo = await db.UserPhotos.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId, http.RequestAborted);
            if (photo is null)
            {
                return NoPhoto.ToProblem();
            }

            var headers = http.Response.Headers;
            headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            headers.CacheControl = "private, max-age=31536000, immutable"; // the URL carries ?v=<version>
            return Results.File(photo.Data, photo.ContentType);
        });

        me.MapPost("/password", async (ChangePasswordRequest body, HttpContext http, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null)
            {
                return TypedResults.Unauthorized();
            }

            if (!await users.HasPasswordAsync(user))
            {
                return NoPassword.ToProblem();
            }

            if (await users.IsLockedOutAsync(user))
            {
                return LockedOut.ToProblem();
            }

            if (!await users.CheckPasswordAsync(user, body.CurrentPassword ?? string.Empty))
            {
                await users.AccessFailedAsync(user); // counts towards the normal sign-in lockout
                return WrongPassword.ToProblem();
            }

            var changed = await users.ChangePasswordAsync(user, body.CurrentPassword!, body.NewPassword ?? string.Empty);
            if (!changed.Succeeded)
            {
                return Error.Validation("account.password_rejected", string.Join(" ", changed.Errors.Select(e => e.Description))).ToProblem();
            }

            await users.ResetAccessFailedCountAsync(user);
            if (user.MustChangePassword)
            {
                user.MustChangePassword = false;
                await users.UpdateAsync(user);
            }

            // The security stamp changed: other devices are signed out at their next check (within 5 minutes);
            // this browser gets a fresh cookie so it stays signed in.
            await signIn.RefreshSignInAsync(user);
            var principal = await signIn.CreateUserPrincipalAsync(user);
            return Results.Ok(await AccountProfile.DescribeAsync(principal, db, http.RequestAborted));
        }).RequireRateLimiting(WebSecurity.LoginPolicy);

        me.MapGet("/notifications", (IQueryHandler<GetMyNotifications, NotificationFeed> h, CancellationToken ct) =>
            h.Ask(new GetMyNotifications(), ct));

        me.MapPost("/notifications/read", (ICommandHandler<MarkMyNotificationsRead, Done> h, CancellationToken ct) =>
            h.Send(new MarkMyNotificationsRead(), ct));
    }
}
