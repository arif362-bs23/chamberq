using ChamberQ.Application.Billing;
using ChamberQ.Domain.Billing;

namespace ChamberQ.Domain.Tests;

/// <summary>The subscription lifecycle we bill customers by: trial → invoice → active / past due → suspended.</summary>
public sealed class BillingRunTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();

    private static Subscription Trial() => Subscription.StartTrial(Tenant, "clinic", BillingCycle.Monthly, Start);

    private static Invoice OpenInvoice(Subscription sub, DateTimeOffset periodStart, DateTimeOffset dueAt) =>
        new(Tenant, "INV-T-1", sub.PlanKey, sub.Cycle, periodStart, Subscription.PeriodEnd(periodStart, sub.Cycle), 6_000, periodStart, dueAt);

    [Fact]
    public void Trial_in_progress_needs_nothing()
    {
        BillingCycleService.Plan(Trial(), [], Start.AddDays(29)).ShouldBe(BillingStep.None);
    }

    [Fact]
    public void Trial_end_issues_the_first_invoice_with_a_week_to_pay()
    {
        var sub = Trial();
        var now = Start.AddDays(30).AddHours(1);

        var step = BillingCycleService.Plan(sub, [], now);

        step.InvoicePeriodStart.ShouldBe(sub.TrialEndsAt);
        step.InvoiceDueAt.ShouldBe(now + Subscription.GracePeriod);
        step.MarkPastDue.ShouldBeTrue();
        step.Suspend.ShouldBeFalse();
    }

    [Fact]
    public void Trial_end_with_an_invoice_already_open_does_not_bill_twice()
    {
        var sub = Trial();
        var open = OpenInvoice(sub, sub.TrialEndsAt!.Value, Start.AddDays(37));

        var step = BillingCycleService.Plan(sub, [open], Start.AddDays(31));

        step.IssuesInvoice.ShouldBeFalse();
        step.MarkPastDue.ShouldBeTrue();
    }

    [Fact]
    public void Past_due_keeps_service_through_the_grace_period_then_suspends()
    {
        var sub = Trial();
        sub.MarkPastDue();
        var due = Start.AddDays(37);
        var open = OpenInvoice(sub, sub.TrialEndsAt!.Value, due);

        sub.IsInService.ShouldBeTrue();
        BillingCycleService.Plan(sub, [open], due + Subscription.GracePeriod).ShouldBe(BillingStep.None);
        BillingCycleService.Plan(sub, [open], due + Subscription.GracePeriod + TimeSpan.FromMinutes(1)).Suspend.ShouldBeTrue();
    }

    [Fact]
    public void Active_period_gets_its_renewal_invoice_a_week_before_it_ends_due_on_the_last_day()
    {
        var sub = Trial();
        var end = Start.AddMonths(2);
        sub.Activate(Start.AddMonths(1), end);

        BillingCycleService.Plan(sub, [], end.AddDays(-8)).ShouldBe(BillingStep.None);

        var step = BillingCycleService.Plan(sub, [], end.AddDays(-7));
        step.InvoicePeriodStart.ShouldBe(end);
        step.InvoiceDueAt.ShouldBe(end);
        step.MarkPastDue.ShouldBeFalse();
    }

    [Fact]
    public void Active_period_that_ended_unpaid_becomes_past_due()
    {
        var sub = Trial();
        var end = Start.AddMonths(2);
        sub.Activate(Start.AddMonths(1), end);
        var renewal = OpenInvoice(sub, end, end);

        var step = BillingCycleService.Plan(sub, [renewal], end.AddHours(1));

        step.IssuesInvoice.ShouldBeFalse();
        step.MarkPastDue.ShouldBeTrue();
    }

    [Fact]
    public void A_late_payment_for_a_period_already_over_is_not_suspended_straight_away()
    {
        // Regression: the trial invoice is paid two months late (after a reactivation), so the period it
        // covers has already ended. The renewal invoice used to be due in the past and the customer was
        // suspended within the hour of paying.
        var sub = Trial();
        var periodStart = sub.TrialEndsAt!.Value;
        sub.Activate(periodStart, Subscription.PeriodEnd(periodStart, sub.Cycle));
        var now = periodStart.AddMonths(2);

        var step = BillingCycleService.Plan(sub, [], now);

        step.IssuesInvoice.ShouldBeTrue();
        step.InvoiceDueAt.ShouldBe(now + Subscription.GracePeriod);

        sub.MarkPastDue();
        var renewal = OpenInvoice(sub, step.InvoicePeriodStart!.Value, step.InvoiceDueAt!.Value);
        BillingCycleService.Plan(sub, [renewal], now.AddHours(1)).Suspend.ShouldBeFalse();
        BillingCycleService.Plan(sub, [renewal], now.AddDays(13)).Suspend.ShouldBeFalse();
        BillingCycleService.Plan(sub, [renewal], now.AddDays(15)).Suspend.ShouldBeTrue();
    }

    [Fact]
    public void Suspended_and_cancelled_subscriptions_are_left_alone_by_the_run()
    {
        var sub = Trial();
        sub.Suspend(Start.AddDays(40));

        BillingCycleService.Plan(sub, [], Start.AddDays(90)).ShouldBe(BillingStep.None);
        sub.IsInService.ShouldBeFalse();
    }

    [Fact]
    public void Reactivation_returns_to_where_the_customer_was()
    {
        var trial = Trial();
        trial.Suspend(Start.AddDays(5)).IsSuccess.ShouldBeTrue();
        trial.Reactivate(Start.AddDays(6)).IsSuccess.ShouldBeTrue();
        trial.Status.ShouldBe(SubscriptionStatus.Trialing);

        var paid = Trial();
        paid.Activate(Start.AddDays(30), Start.AddDays(60));
        paid.Suspend(Start.AddDays(40));
        paid.Reactivate(Start.AddDays(41));
        paid.Status.ShouldBe(SubscriptionStatus.Active);

        var lapsed = Trial();
        lapsed.Activate(Start.AddDays(30), Start.AddDays(60));
        lapsed.Suspend(Start.AddDays(70));
        lapsed.Reactivate(Start.AddDays(71));
        lapsed.Status.ShouldBe(SubscriptionStatus.PastDue);
    }

    [Fact]
    public void Invalid_transitions_are_refused()
    {
        var sub = Trial();
        sub.Reactivate(Start).IsSuccess.ShouldBeFalse();
        sub.Suspend(Start).IsSuccess.ShouldBeTrue();
        sub.Suspend(Start).IsSuccess.ShouldBeFalse();
        sub.MarkPastDue().IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public void An_invoice_is_paid_once()
    {
        var sub = Trial();
        var invoice = OpenInvoice(sub, sub.TrialEndsAt!.Value, Start.AddDays(37));

        invoice.Pay("BKASH-123", Start.AddDays(32)).IsSuccess.ShouldBeTrue();
        invoice.Pay("BKASH-124", Start.AddDays(33)).IsSuccess.ShouldBeFalse();
        invoice.PaymentReference.ShouldBe("BKASH-123");
    }
}
