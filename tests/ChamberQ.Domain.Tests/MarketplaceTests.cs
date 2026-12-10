using ChamberQ.Application.Billing;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Scheduling;

namespace ChamberQ.Domain.Tests;

public sealed class SpecialtyCatalogTests
{
    [Theory]
    [InlineData("diabetes", "endocrinology")]
    [InlineData("Diabetes", "medicine")]
    [InlineData("back pain", "orthopaedics")]
    [InlineData("child fever", "paediatrics")]
    [InlineData("pregnancy", "gynaecology")]
    [InlineData("acne", "dermatology")]
    [InlineData("heart", "cardiology")]
    public void Health_problems_lead_to_the_right_specialists(string problem, string expected) =>
        SpecialtyCatalog.MatchKeys(problem).ShouldContain(expected);

    [Fact]
    public void Every_specialty_belongs_to_a_known_category_and_has_unique_key()
    {
        SpecialtyCatalog.All.Select(s => s.Key).ShouldBeUnique();
        SpecialtyCatalog.All.ShouldAllBe(s => SpecialtyCatalog.Categories.Contains(s.Category) && s.Conditions.Count > 0);
    }

    [Fact]
    public void Very_short_searches_match_nothing() => SpecialtyCatalog.MatchKeys("a").ShouldBeEmpty();

    [Fact]
    public void Experience_is_counted_from_the_year_practice_began()
    {
        var d = new Doctor(Guid.NewGuid(), "Dr. Test", "Medicine", "T-1", TimeSpan.FromMinutes(8));
        d.UpdateProfile(SpecialtyCatalog.Find("cardiology")!, "MBBS", 2010, null, null, 1000, "female");

        d.ExperienceYears(2026).ShouldBe(16);
        d.Specialty.ShouldBe("Cardiology (heart)");
    }
}

public sealed class SubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_customer_gets_a_30_day_trial_with_service()
    {
        var sub = Subscription.StartTrial(Guid.NewGuid(), "solo", BillingCycle.Monthly, Now);

        sub.Status.ShouldBe(SubscriptionStatus.Trialing);
        sub.TrialEndsAt.ShouldBe(Now.AddDays(30));
        sub.IsInService.ShouldBeTrue();
    }

    [Fact]
    public void Overdue_keeps_service_but_suspension_stops_it_until_payment()
    {
        var sub = Subscription.StartTrial(Guid.NewGuid(), "clinic", BillingCycle.Monthly, Now);

        sub.MarkPastDue().IsSuccess.ShouldBeTrue();
        sub.IsInService.ShouldBeTrue();
        sub.Suspend(Now).IsSuccess.ShouldBeTrue();
        sub.IsInService.ShouldBeFalse();

        sub.Activate(Now, Subscription.PeriodEnd(Now, BillingCycle.Monthly));
        sub.Status.ShouldBe(SubscriptionStatus.Active);
        sub.CurrentPeriodEnd.ShouldBe(Now.AddMonths(1));
    }

    [Fact]
    public void An_invoice_can_only_be_paid_once()
    {
        var invoice = new Invoice(Guid.NewGuid(), "INV-2026-000001", "solo", BillingCycle.Annual, Now, Now.AddYears(1), 15_000, Now, Now.AddDays(7));

        invoice.Pay("BKASH-9X2", Now).IsSuccess.ShouldBeTrue();
        invoice.Pay("BKASH-9X2", Now).Error.ShouldBe(BillingErrors.AlreadyPaid);
    }

    [Fact]
    public void Default_plans_cover_doctors_and_hospitals_and_annual_saves_two_months()
    {
        var plans = new PlanCatalog(new BillingOptions()).Plans;

        plans.ShouldContain(p => p.Audience == OrganizationKind.Doctor);
        plans.ShouldContain(p => p.Audience == OrganizationKind.Hospital);
        plans.ShouldAllBe(p => p.AnnualPriceBdt == p.MonthlyPriceBdt * 10);
    }

    [Fact]
    public void Reactivating_mid_trial_returns_to_the_trial_not_payment_due()
    {
        var sub = Subscription.StartTrial(Guid.NewGuid(), "solo", BillingCycle.Monthly, Now);
        sub.Suspend(Now.AddDays(3)).IsSuccess.ShouldBeTrue();
        sub.Reactivate(Now.AddDays(4)).IsSuccess.ShouldBeTrue();
        sub.Status.ShouldBe(SubscriptionStatus.Trialing);
        sub.IsInService.ShouldBeTrue();
    }

    [Fact]
    public void Extending_an_open_invoice_only_moves_its_due_date_later()
    {
        var invoice = new Invoice(Guid.NewGuid(), "INV-2026-000002", "solo", BillingCycle.Monthly, Now, Now.AddMonths(1), 1_500, Now, Now.AddDays(7));
        invoice.ExtendDue(Now.AddDays(3));
        invoice.DueAt.ShouldBe(Now.AddDays(7));
        invoice.ExtendDue(Now.AddDays(20));
        invoice.DueAt.ShouldBe(Now.AddDays(20));
        invoice.Pay("bkash-1", Now.AddDays(21)).IsSuccess.ShouldBeTrue();
        invoice.ExtendDue(Now.AddDays(40));
        invoice.DueAt.ShouldBe(Now.AddDays(20));
    }
}
