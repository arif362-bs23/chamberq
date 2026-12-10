using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Billing;

public enum SubscriptionStatus
{
    /// <summary>Free trial: everything works.</summary>
    Trialing,
    Active,
    /// <summary>An invoice is overdue: everything still works during the grace period.</summary>
    PastDue,
    /// <summary>Grace period over: no new serials or sessions until paid. Nothing is deleted.</summary>
    Suspended,
    Cancelled,
}

public enum BillingCycle
{
    Monthly,
    Annual,
}

public static class BillingErrors
{
    public static readonly Error InvalidTransition = Error.Conflict("billing.invalid_transition", "That change isn't possible for this subscription.");
    public static readonly Error AlreadyPaid = Error.Conflict("billing.already_paid", "This invoice is already paid.");
    public static readonly Error Suspended = Error.Forbidden("billing.suspended",
        "This organisation's subscription is suspended. Ask its administrator to pay the open invoice.");
}

/// <summary>One organisation's plan and where it is in the billing lifecycle.</summary>
public sealed class Subscription : Entity, ITenantOwned
{
    public static readonly TimeSpan TrialLength = TimeSpan.FromDays(30);
    public static readonly TimeSpan GracePeriod = TimeSpan.FromDays(7);

    private Subscription() { }

    public Guid TenantId { get; private set; }
    public string PlanKey { get; private set; } = string.Empty;
    public BillingCycle Cycle { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? TrialEndsAt { get; private set; }
    public DateTimeOffset? CurrentPeriodStart { get; private set; }
    public DateTimeOffset? CurrentPeriodEnd { get; private set; }
    public DateTimeOffset? SuspendedAt { get; private set; }

    /// <summary>Everyone starts with a 30-day trial of the plan they chose.</summary>
    public static Subscription StartTrial(Guid tenantId, string planKey, BillingCycle cycle, DateTimeOffset now) => new()
    {
        TenantId = tenantId,
        PlanKey = planKey,
        Cycle = cycle,
        Status = SubscriptionStatus.Trialing,
        CreatedAt = now,
        TrialEndsAt = now + TrialLength,
    };

    /// <summary>Service is provided: trial, paid, or overdue but within grace.</summary>
    public bool IsInService => Status is SubscriptionStatus.Trialing or SubscriptionStatus.Active or SubscriptionStatus.PastDue;

    public DateTimeOffset NextPeriodStart(DateTimeOffset now) => CurrentPeriodEnd ?? TrialEndsAt ?? now;

    public static DateTimeOffset PeriodEnd(DateTimeOffset start, BillingCycle cycle) =>
        cycle == BillingCycle.Annual ? start.AddYears(1) : start.AddMonths(1);

    public void ChangePlan(string planKey, BillingCycle cycle)
    {
        PlanKey = planKey;
        Cycle = cycle;
    }

    /// <summary>A paid invoice covers a period: the subscription is active until its end.</summary>
    public void Activate(DateTimeOffset periodStart, DateTimeOffset periodEnd)
    {
        Status = SubscriptionStatus.Active;
        CurrentPeriodStart = periodStart;
        CurrentPeriodEnd = periodEnd;
        SuspendedAt = null;
    }

    public Result MarkPastDue()
    {
        if (Status is not (SubscriptionStatus.Trialing or SubscriptionStatus.Active))
        {
            return BillingErrors.InvalidTransition;
        }

        Status = SubscriptionStatus.PastDue;
        return Result.Success();
    }

    public Result Suspend(DateTimeOffset now)
    {
        if (Status is SubscriptionStatus.Suspended or SubscriptionStatus.Cancelled)
        {
            return BillingErrors.InvalidTransition;
        }

        Status = SubscriptionStatus.Suspended;
        SuspendedAt = now;
        return Result.Success();
    }

    /// <summary>Platform team lifts a suspension (for example after a payment arrangement).</summary>
    public Result Reactivate(DateTimeOffset now)
    {
        if (Status != SubscriptionStatus.Suspended)
        {
            return BillingErrors.InvalidTransition;
        }

        // Back to where they were: a paid period still running, the trial (the billing run invoices it when it ends), or payment due.
        Status = CurrentPeriodEnd switch
        {
            { } end when end > now => SubscriptionStatus.Active,
            null => SubscriptionStatus.Trialing,
            _ => SubscriptionStatus.PastDue,
        };
        SuspendedAt = null;
        return Result.Success();
    }
}

public enum InvoiceStatus
{
    Open,
    Paid,
    Void,
}

/// <summary>A bill for one period of one plan. Amounts are whole Bangladeshi taka.</summary>
public sealed class Invoice : Entity, ITenantOwned
{
    private Invoice() { }

    public Invoice(Guid tenantId, string number, string planKey, BillingCycle cycle, DateTimeOffset periodStart, DateTimeOffset periodEnd,
        int amountBdt, DateTimeOffset issuedAt, DateTimeOffset dueAt)
    {
        TenantId = tenantId;
        Number = number;
        PlanKey = planKey;
        Cycle = cycle;
        PeriodStart = periodStart;
        PeriodEnd = periodEnd;
        AmountBdt = amountBdt;
        IssuedAt = issuedAt;
        DueAt = dueAt;
        Status = InvoiceStatus.Open;
    }

    public Guid TenantId { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public string PlanKey { get; private set; } = string.Empty;
    public BillingCycle Cycle { get; private set; }
    public DateTimeOffset PeriodStart { get; private set; }
    public DateTimeOffset PeriodEnd { get; private set; }
    public int AmountBdt { get; private set; }
    public InvoiceStatus Status { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public string? PaymentReference { get; private set; }

    /// <summary>A fresh grace period, e.g. when the platform team reactivates a customer on a payment arrangement.</summary>
    public void ExtendDue(DateTimeOffset dueAt)
    {
        if (Status == InvoiceStatus.Open && dueAt > DueAt)
        {
            DueAt = dueAt;
        }
    }

    public Result Pay(string reference, DateTimeOffset now)
    {
        if (Status != InvoiceStatus.Open)
        {
            return BillingErrors.AlreadyPaid;
        }

        Status = InvoiceStatus.Paid;
        PaidAt = now;
        PaymentReference = reference;
        return Result.Success();
    }
}
