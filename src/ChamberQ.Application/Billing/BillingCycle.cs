using System.Globalization;
using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Billing;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Billing;

/// <summary>What one billing run does to one subscription. Pure, so the rules are unit-tested (BillingRunTests).</summary>
public sealed record BillingStep(DateTimeOffset? InvoicePeriodStart, DateTimeOffset? InvoiceDueAt, bool MarkPastDue, bool Suspend)
{
    public static readonly BillingStep None = new(null, null, false, false);

    public bool IssuesInvoice => InvoicePeriodStart is not null;

    public bool ChangesAnything => IssuesInvoice || MarkPastDue || Suspend;
}

/// <summary>
/// Moves every subscription through its billing life, once an hour in the background:
/// trial ends → first invoice (7 days to pay) → paid: active; unpaid past grace: suspended.
/// Active periods get their renewal invoice 7 days before they end.
/// </summary>
public sealed class BillingCycleService(IAppDbContext db, PlanCatalog plans, TimeProvider clock)
{
    /// <param name="open">This subscription's open invoices.</param>
    public static BillingStep Plan(Subscription sub, IReadOnlyList<Invoice> open, DateTimeOffset now)
    {
        var oldestDue = open.Count > 0 ? open.Min(i => i.DueAt) : (DateTimeOffset?)null;

        switch (sub.Status)
        {
            case SubscriptionStatus.Trialing when sub.TrialEndsAt is { } trialEnd && trialEnd <= now:
                return open.Count == 0
                    ? new BillingStep(trialEnd, now + Subscription.GracePeriod, true, false)
                    : new BillingStep(null, null, true, false);

            case SubscriptionStatus.Active when sub.CurrentPeriodEnd is { } end:
                var renew = open.Count == 0 && end - now <= Subscription.GracePeriod;
                // A payment recorded late can leave the paid period already over. Its renewal invoice then
                // gets a fresh week to pay; a due date in the past would suspend a customer who just paid.
                var due = end > now ? end : now + Subscription.GracePeriod;
                return new BillingStep(renew ? end : null, renew ? due : null, now > end, false);

            case SubscriptionStatus.PastDue when oldestDue is { } dueAt && dueAt + Subscription.GracePeriod < now:
                return new BillingStep(null, null, false, true);

            default:
                return BillingStep.None;
        }
    }

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var subscriptions = await db.Subscriptions.Where(s => s.Status != SubscriptionStatus.Cancelled).ToListAsync(ct);
        var openByTenant = (await db.Invoices.Where(i => i.Status == InvoiceStatus.Open).ToListAsync(ct)).ToLookup(i => i.TenantId);
        var nextNumber = await db.Invoices.CountAsync(ct) + 1;
        var changes = 0;

        foreach (var sub in subscriptions)
        {
            var step = Plan(sub, openByTenant[sub.TenantId].ToList(), now);
            if (!step.ChangesAnything)
            {
                continue;
            }

            if (step.IssuesInvoice)
            {
                var plan = plans.Get(sub.PlanKey);
                var number = $"INV-{now.Year}-{nextNumber++.ToString("D6", CultureInfo.InvariantCulture)}";
                db.Invoices.Add(new Invoice(sub.TenantId, number, sub.PlanKey, sub.Cycle, step.InvoicePeriodStart!.Value,
                    Subscription.PeriodEnd(step.InvoicePeriodStart.Value, sub.Cycle), plan.Price(sub.Cycle), now, step.InvoiceDueAt!.Value));
            }

            if (step.MarkPastDue)
            {
                sub.MarkPastDue();
            }

            if (step.Suspend)
            {
                sub.Suspend(now);
            }

            changes++;
        }

        await db.SaveChangesAsync(ct);
        return changes;
    }
}
