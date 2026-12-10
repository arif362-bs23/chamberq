using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Billing;
using ChamberQ.Application.Doctors;
using ChamberQ.Application.Platform;
using ChamberQ.Application.Signup;
using ChamberQ.Domain.Billing;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Api.Endpoints;

public sealed record ChangePlanRequest(string PlanKey, BillingCycle Cycle);

public sealed record PaymentRequest(string Reference);

/// <summary>Doctor discovery for patients, doctors' own profiles, subscriptions and the platform console.</summary>
public static class MarketplaceEndpoints
{
    public static void MapMarketplaceEndpoints(this IEndpointRouteBuilder app)
    {
        // ---- Public: what's on sale, the specialty catalogue, sign-up ----
        app.MapGet("/api/plans", (IQueryHandler<ListPlans, IReadOnlyList<PlanView>> h, CancellationToken ct) => h.Ask(new ListPlans(), ct))
            .WithTags("Public").AllowAnonymous();
        app.MapGet("/api/catalogue", (IQueryHandler<GetCatalogue, CatalogueView> h, CancellationToken ct) => h.Ask(new GetCatalogue(), ct))
            .WithTags("Public").AllowAnonymous();

        app.MapPost("/api/signup", async (SignUp body, ICommandHandler<SignUp, Guid> h, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, AppDbContext db, HttpContext http) =>
        {
            var created = await h.HandleAsync(body, http.RequestAborted);
            if (!created.IsSuccess)
            {
                return created.Error!.ToProblem();
            }

            var user = await users.FindByIdAsync(created.Value.ToString());
            await signIn.SignInAsync(user!, isPersistent: false);
            var principal = await signIn.CreateUserPrincipalAsync(user!);
            WebSecurity.IssueXsrfToken(http, principal);
            return Results.Ok(await AccountProfile.DescribeAsync(principal, db, http.RequestAborted));
        }).WithTags("Public").AllowAnonymous().RequireRateLimiting(WebSecurity.SignupPolicy);

        // ---- Patients: find a doctor ----
        var find = app.MapGroup("/api/patient/doctors").WithTags("Patient").RequireAuthorization(Policies.Patient);
        // lat/lng are the patient's position for "nearest first": used for this request only, never stored or logged.
        find.MapGet("", (string? q, string? specialty, string? category, string? gender, string? when, int? maxFee, string? area,
            double? lat, double? lng, string? sort, IQueryHandler<FindDoctors, IReadOnlyList<DoctorCard>> h, CancellationToken ct) =>
            h.Ask(new FindDoctors(Clip(q), specialty, category, gender, when, maxFee, Clip(area), PatientPosition.From(lat, lng), sort), ct));
        find.MapGet("/{doctorId:guid}", (Guid doctorId, double? lat, double? lng, IQueryHandler<GetDoctorProfile, DoctorProfile> h, CancellationToken ct) =>
            h.Ask(new GetDoctorProfile(doctorId, PatientPosition.From(lat, lng)), ct));

        // A doctor's profile picture is public to signed-in users (unlike patients' and staff photos).
        app.MapGet("/api/doctors/{doctorId:guid}/photo", async (Guid doctorId, AppDbContext db, HttpContext http) =>
        {
            var photo = await db.Doctors.AsNoTracking().Where(d => d.Id == doctorId)
                .Join(db.UserPhotos, d => d.UserId, p => p.UserId, (d, p) => p).SingleOrDefaultAsync(http.RequestAborted);
            if (photo is null)
            {
                return TypedResults.NotFound();
            }

            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(photo.Data, photo.ContentType);
        }).WithTags("Patient").RequireAuthorization();

        // ---- Doctors: their own public profile ----
        var doctor = app.MapGroup("/api/doctor").WithTags("Doctor").RequireAuthorization(Policies.Doctor);
        doctor.MapGet("/profile", (IQueryHandler<GetMyDoctorProfile, MyDoctorProfile> h, CancellationToken ct) => h.Ask(new GetMyDoctorProfile(), ct));
        doctor.MapPut("/profile", (DoctorProfileInput body, ICommandHandler<UpdateMyDoctorProfile, Done> h, CancellationToken ct) =>
            h.Send(new UpdateMyDoctorProfile(body), ct));

        // ---- Organisation admins: their subscription ----
        var billing = app.MapGroup("/api/admin/billing").WithTags("Billing").RequireAuthorization(Policies.Admin);
        billing.MapGet("", (IQueryHandler<GetBilling, BillingOverview> h, CancellationToken ct) => h.Ask(new GetBilling(), ct));
        billing.MapPut("/plan", (ChangePlanRequest body, ICommandHandler<ChangePlan, Done> h, CancellationToken ct) =>
            h.Send(new ChangePlan(body.PlanKey, body.Cycle), ct));

        // ---- ChamberQ team: customers, revenue and invoices ----
        var platform = app.MapGroup("/api/platform").WithTags("Platform").RequireAuthorization(Policies.Platform);
        platform.MapGet("/overview", (IQueryHandler<GetPlatformOverview, PlatformOverview> h, CancellationToken ct) => h.Ask(new GetPlatformOverview(), ct));
        platform.MapGet("/invoices", (string? status, IQueryHandler<ListPlatformInvoices, IReadOnlyList<PlatformInvoiceRow>> h, CancellationToken ct) =>
            h.Ask(new ListPlatformInvoices(status), ct));
        platform.MapPost("/invoices/{invoiceId:guid}/payment", (Guid invoiceId, PaymentRequest body, ICommandHandler<RecordPayment, Done> h,
            CancellationToken ct) => h.Send(new RecordPayment(invoiceId, body.Reference), ct));
        platform.MapPost("/organizations/{orgId:guid}/{action}", (Guid orgId, TenantAction action, ICommandHandler<ChangeTenantStatus, Done> h,
            CancellationToken ct) => h.Send(new ChangeTenantStatus(orgId, action), ct));
        platform.MapPost("/billing/run", async (BillingCycleService billingCycle, CancellationToken ct) =>
            Results.Ok(new { changes = await billingCycle.RunAsync(ct) }));
    }

    private static string? Clip(string? value) => value is { Length: > 100 } ? value[..100] : value;
}
