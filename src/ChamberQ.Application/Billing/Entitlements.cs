using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Billing;

public sealed record Usage(int Doctors, int Chambers);

/// <summary>
/// The one place that answers "may this organisation do this?" from its subscription and plan.
/// Every booking, session, doctor and chamber creation asks here.
/// </summary>
public sealed class Entitlements(IAppDbContext db, PlanCatalog plans)
{
    public static Error LimitReached(string what, int limit, string plan) =>
        Error.Forbidden("billing.limit", $"Your {plan} plan includes up to {limit} {what}. Upgrade the plan on the Billing page to add more.");

    public async Task<Subscription?> SubscriptionAsync(Guid tenantId, CancellationToken ct) =>
        await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

    public async Task<Usage> UsageAsync(Guid tenantId, CancellationToken ct) => new(
        await db.ChamberStaff.Where(s => s.TenantId == tenantId && s.Role == StaffRole.Doctor).Select(s => s.DoctorId).Distinct().CountAsync(ct),
        await db.Chambers.CountAsync(c => c.TenantId == tenantId, ct));

    /// <summary>Organisations without a subscription row (created before billing existed) are treated as in service.</summary>
    public async Task<Result> EnsureInServiceAsync(Guid tenantId, CancellationToken ct)
    {
        var sub = await SubscriptionAsync(tenantId, ct);
        return sub is null || sub.IsInService ? Result.Success() : BillingErrors.Suspended;
    }

    public async Task<Result> EnsureCanAddDoctorAsync(Guid tenantId, CancellationToken ct) => await EnsureWithinAsync(tenantId,
        (usage, plan) => usage.Doctors < plan.MaxDoctors ? null : LimitReached("doctors", plan.MaxDoctors, plan.Name), ct);

    public async Task<Result> EnsureCanAddChamberAsync(Guid tenantId, CancellationToken ct) => await EnsureWithinAsync(tenantId,
        (usage, plan) => usage.Chambers < plan.MaxChambers ? null : LimitReached("chambers", plan.MaxChambers, plan.Name), ct);

    /// <summary>Tenants that may take bookings right now (for listings and the scheduler).</summary>
    public async Task<HashSet<Guid>> TenantsOutOfServiceAsync(CancellationToken ct) =>
        (await db.Subscriptions.AsNoTracking()
            .Where(s => s.Status == SubscriptionStatus.Suspended || s.Status == SubscriptionStatus.Cancelled)
            .Select(s => s.TenantId).ToListAsync(ct)).ToHashSet();

    private async Task<Result> EnsureWithinAsync(Guid tenantId, Func<Usage, PlanDefinition, Error?> rule, CancellationToken ct)
    {
        var sub = await SubscriptionAsync(tenantId, ct);
        if (sub is null)
        {
            return Result.Success();
        }

        if (!sub.IsInService)
        {
            return BillingErrors.Suspended;
        }

        var plan = plans.Find(sub.PlanKey);
        return plan is null ? Result.Success() : rule(await UsageAsync(tenantId, ct), plan) is { } error ? error : Result.Success();
    }
}
