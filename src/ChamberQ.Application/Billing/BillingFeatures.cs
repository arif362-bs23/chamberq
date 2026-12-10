using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Admin;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Common;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Billing;

public sealed record PlanView(string Key, string Name, string Audience, string Tagline, int MonthlyPriceBdt, int AnnualPriceBdt, int MaxDoctors,
    int MaxChambers, int SmsPerMonth, string Support, IReadOnlyList<string> Features)
{
    public static PlanView From(PlanDefinition p) => new(p.Key, p.Name, p.Audience.ToString(), p.Tagline, p.MonthlyPriceBdt, p.AnnualPriceBdt,
        p.MaxDoctors, p.MaxChambers, p.SmsPerMonth, p.Support, p.Features);
}

public sealed record InvoiceView(Guid Id, string Number, string Plan, string Cycle, DateTimeOffset PeriodStart, DateTimeOffset PeriodEnd, int AmountBdt,
    string Status, DateTimeOffset IssuedAt, DateTimeOffset DueAt, DateTimeOffset? PaidAt, string? PaymentReference);

public sealed record BillingOverview(string Status, PlanView Plan, string Cycle, DateTimeOffset? TrialEndsAt, DateTimeOffset? CurrentPeriodEnd,
    int DoctorsUsed, int ChambersUsed, IReadOnlyList<InvoiceView> Invoices, string PaymentInstructions, IReadOnlyList<PlanView> AvailablePlans);

/// <summary>Public: the plans on sale (pricing page and sign-up).</summary>
public sealed record ListPlans : IQuery<IReadOnlyList<PlanView>>;

public sealed class ListPlansHandler(PlanCatalog plans) : IQueryHandler<ListPlans, IReadOnlyList<PlanView>>
{
    public Task<Result<IReadOnlyList<PlanView>>> HandleAsync(ListPlans query, CancellationToken ct) =>
        Task.FromResult<Result<IReadOnlyList<PlanView>>>(plans.Plans.Select(PlanView.From).ToList());
}

public sealed record GetBilling : IQuery<BillingOverview>;

public sealed class GetBillingHandler(IAppDbContext db, ICurrentUser user, PlanCatalog plans, Entitlements entitlements)
    : IQueryHandler<GetBilling, BillingOverview>
{
    public async Task<Result<BillingOverview>> HandleAsync(GetBilling query, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var sub = await entitlements.SubscriptionAsync(tenant.Value, ct);
        if (sub is null)
        {
            return Error.NotFound("billing.none", "This organisation has no subscription yet. Contact ChamberQ sales.");
        }

        var plan = plans.Get(sub.PlanKey);
        var usage = await entitlements.UsageAsync(tenant.Value, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.TenantId == tenant.Value).OrderByDescending(i => i.IssuedAt).Take(24).ToListAsync(ct);
        return new BillingOverview(sub.Status.ToString(), PlanView.From(plan), sub.Cycle.ToString(), sub.TrialEndsAt, sub.CurrentPeriodEnd,
            usage.Doctors, usage.Chambers, invoices.Select(i => ToView(i, plans)).ToList(), plans.PaymentInstructions,
            plans.Plans.Where(p => p.Audience == plan.Audience).Select(PlanView.From).ToList());
    }

    public static InvoiceView ToView(Invoice i, PlanCatalog plans) => new(i.Id, i.Number, plans.Find(i.PlanKey)?.Name ?? i.PlanKey, i.Cycle.ToString(),
        i.PeriodStart, i.PeriodEnd, i.AmountBdt, i.Status.ToString(), i.IssuedAt, i.DueAt, i.PaidAt, i.PaymentReference);
}

public sealed record ChangePlan(string PlanKey, BillingCycle Cycle) : ICommand<Done>;

public sealed class ChangePlanValidator : AbstractValidator<ChangePlan>
{
    public ChangePlanValidator()
    {
        RuleFor(x => x.PlanKey).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Cycle).IsInEnum();
    }
}

/// <summary>Takes effect for the next invoice. A smaller plan is refused while usage is above its limits.</summary>
public sealed class ChangePlanHandler(IAppDbContext db, ICurrentUser user, PlanCatalog plans, Entitlements entitlements, AuditTrail audit)
    : ICommandHandler<ChangePlan, Done>
{
    public async Task<Result<Done>> HandleAsync(ChangePlan command, CancellationToken ct)
    {
        var tenant = AdminErrors.Tenant(user);
        if (!tenant.IsSuccess)
        {
            return tenant.Error!;
        }

        var sub = await db.Subscriptions.SingleOrDefaultAsync(s => s.TenantId == tenant.Value, ct);
        var target = plans.Find(command.PlanKey);
        if (sub is null || target is null || target.Audience != plans.Get(sub.PlanKey).Audience)
        {
            return Error.Validation("billing.plan", "Choose one of the plans offered for your organisation.");
        }

        var usage = await entitlements.UsageAsync(tenant.Value, ct);
        if (usage.Doctors > target.MaxDoctors || usage.Chambers > target.MaxChambers)
        {
            return Error.Conflict("billing.downgrade", $"The {target.Name} plan allows {target.MaxDoctors} doctors and {target.MaxChambers} chambers; "
                + $"you have {usage.Doctors} and {usage.Chambers}. Remove some first, or choose a larger plan.");
        }

        sub.ChangePlan(target.Key, command.Cycle);
        audit.Record(tenant.Value, "billing.plan_changed", "Subscription", sub.Id, $"Changed the plan to {target.Name} ({command.Cycle.ToString().ToLowerInvariant()})");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}
