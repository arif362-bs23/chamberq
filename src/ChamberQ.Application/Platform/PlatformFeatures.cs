using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Admin;
using ChamberQ.Application.Billing;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Platform;

// The ChamberQ team's own console: every customer organisation, revenue and invoices.
// Endpoints require the PlatformAdmin role; these users belong to no organisation, so no tenant filter applies.

public sealed record TenantRow(Guid OrganizationId, string Name, string Kind, string Plan, string Cycle, string Status, DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEnd, int Doctors, int Chambers, int SerialsLast30Days, int OpenInvoicesBdt, int MonthlyValueBdt, DateTimeOffset? Since);

public sealed record PlatformOverview(int Customers, int Trialing, int Active, int PastDue, int Suspended, int MonthlyRecurringRevenueBdt,
    int OpenInvoicesBdt, int SerialsLast30Days, IReadOnlyList<TenantRow> Tenants);

public sealed record GetPlatformOverview : IQuery<PlatformOverview>;

public sealed class GetPlatformOverviewHandler(IAppDbContext db, PlanCatalog plans, TimeProvider clock) : IQueryHandler<GetPlatformOverview, PlatformOverview>
{
    public async Task<Result<PlatformOverview>> HandleAsync(GetPlatformOverview query, CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddDays(-30);
        var orgs = await db.Organizations.AsNoTracking().ToListAsync(ct);
        var subs = await db.Subscriptions.AsNoTracking().ToDictionaryAsync(s => s.TenantId, ct);
        var doctors = await db.ChamberStaff.AsNoTracking().Where(s => s.Role == StaffRole.Doctor)
            .GroupBy(s => s.TenantId).Select(g => new { g.Key, Count = g.Select(s => s.DoctorId).Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var chambers = await db.Chambers.AsNoTracking().GroupBy(c => c.TenantId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var serials = await db.QueueEntries.AsNoTracking().Where(e => e.BookedAt >= since && e.Status != EntryStatus.Cancelled)
            .GroupBy(e => e.TenantId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var open = await db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Open)
            .GroupBy(i => i.TenantId).Select(g => new { g.Key, Sum = g.Sum(i => i.AmountBdt) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);

        var rows = orgs.Select(o =>
        {
            subs.TryGetValue(o.Id, out var s);
            var plan = s is null ? null : plans.Find(s.PlanKey);
            var paying = s is { Status: SubscriptionStatus.Active or SubscriptionStatus.PastDue };
            return new TenantRow(o.Id, o.Name, o.Kind.ToString(), plan?.Name ?? "None", s?.Cycle.ToString() ?? "", s?.Status.ToString() ?? "None",
                s?.TrialEndsAt, s?.CurrentPeriodEnd, doctors.GetValueOrDefault(o.Id), chambers.GetValueOrDefault(o.Id), serials.GetValueOrDefault(o.Id),
                open.GetValueOrDefault(o.Id), paying && plan is not null ? plan.MonthlyValue(s!.Cycle) : 0, s?.CreatedAt);
        }).OrderBy(r => r.Status == "Suspended" ? 0 : r.Status == "PastDue" ? 1 : 2).ThenBy(r => r.Name).ToList();

        return new PlatformOverview(rows.Count, rows.Count(r => r.Status == "Trialing"), rows.Count(r => r.Status == "Active"),
            rows.Count(r => r.Status == "PastDue"), rows.Count(r => r.Status == "Suspended"), rows.Sum(r => r.MonthlyValueBdt),
            rows.Sum(r => r.OpenInvoicesBdt), rows.Sum(r => r.SerialsLast30Days), rows);
    }
}

public sealed record PlatformInvoiceRow(InvoiceView Invoice, Guid OrganizationId, string Organization);

public sealed record ListPlatformInvoices(string? Status) : IQuery<IReadOnlyList<PlatformInvoiceRow>>;

public sealed class ListPlatformInvoicesHandler(IAppDbContext db, PlanCatalog plans) : IQueryHandler<ListPlatformInvoices, IReadOnlyList<PlatformInvoiceRow>>
{
    public async Task<Result<IReadOnlyList<PlatformInvoiceRow>>> HandleAsync(ListPlatformInvoices query, CancellationToken ct)
    {
        var invoices = db.Invoices.AsNoTracking();
        if (Enum.TryParse<InvoiceStatus>(query.Status, true, out var status))
        {
            invoices = invoices.Where(i => i.Status == status);
        }

        var rows = await invoices.OrderByDescending(i => i.IssuedAt).Take(200)
            .Join(db.Organizations, i => i.TenantId, o => o.Id, (i, o) => new { i, o.Name }).ToListAsync(ct);
        return rows.Select(r => new PlatformInvoiceRow(GetBillingHandler.ToView(r.i, plans), r.i.TenantId, r.Name)).ToList();
    }
}

public sealed record RecordPayment(Guid InvoiceId, string Reference) : ICommand<Done>;

public sealed class RecordPaymentValidator : AbstractValidator<RecordPayment>
{
    public RecordPaymentValidator() => RuleFor(x => x.Reference).NotEmpty().Length(3, 100);
}

/// <summary>Marks an invoice paid (bank or bKash reference) and activates the subscription for the period it covers.</summary>
public sealed class RecordPaymentHandler(IAppDbContext db, AuditTrail audit, TimeProvider clock) : ICommandHandler<RecordPayment, Done>
{
    public async Task<Result<Done>> HandleAsync(RecordPayment command, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == command.InvoiceId, ct);
        if (invoice is null)
        {
            return Error.NotFound("billing.invoice_not_found", "That invoice does not exist.");
        }

        var paid = invoice.Pay(command.Reference.Trim(), clock.GetUtcNow());
        if (!paid.IsSuccess)
        {
            return paid.Error!;
        }

        var sub = await db.Subscriptions.SingleAsync(s => s.TenantId == invoice.TenantId, ct);
        sub.Activate(invoice.PeriodStart, invoice.PeriodEnd);
        audit.Record(invoice.TenantId, "billing.payment_recorded", "Invoice", invoice.Id,
            $"Payment recorded for {invoice.Number} ({invoice.AmountBdt:N0} BDT), reference {invoice.PaymentReference}");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}

public enum TenantAction
{
    Suspend,
    Reactivate,
}

public sealed record ChangeTenantStatus(Guid OrganizationId, TenantAction Action) : ICommand<Done>;

public sealed class ChangeTenantStatusHandler(IAppDbContext db, AuditTrail audit, TimeProvider clock) : ICommandHandler<ChangeTenantStatus, Done>
{
    public async Task<Result<Done>> HandleAsync(ChangeTenantStatus command, CancellationToken ct)
    {
        var sub = await db.Subscriptions.SingleOrDefaultAsync(s => s.TenantId == command.OrganizationId, ct);
        if (sub is null)
        {
            return Error.NotFound("billing.none", "That organisation has no subscription.");
        }

        var now = clock.GetUtcNow();
        var result = command.Action == TenantAction.Suspend ? sub.Suspend(now) : sub.Reactivate(now);
        if (!result.IsSuccess)
        {
            return result.Error!;
        }

        if (command.Action == TenantAction.Reactivate)
        {
            // Otherwise the next billing run would suspend them again straight away for the same overdue invoice.
            var open = await db.Invoices.Where(i => i.TenantId == command.OrganizationId && i.Status == InvoiceStatus.Open).ToListAsync(ct);
            open.ForEach(i => i.ExtendDue(now));
        }

        audit.Record(command.OrganizationId, $"billing.{command.Action.ToString().ToLowerInvariant()}", "Subscription", sub.Id,
            command.Action == TenantAction.Suspend ? "ChamberQ suspended the subscription" : "ChamberQ reactivated the subscription");
        await db.SaveChangesAsync(ct);
        return Done.Value;
    }
}
