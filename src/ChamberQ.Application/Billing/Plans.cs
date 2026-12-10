using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Scheduling;

namespace ChamberQ.Application.Billing;

/// <summary>A plan as sold. Prices and limits come from configuration (Billing:Plans), so sales can change them without a release.</summary>
public sealed class PlanDefinition
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public OrganizationKind Audience { get; set; }
    public string Tagline { get; set; } = string.Empty;
    public int MonthlyPriceBdt { get; set; }
    public int AnnualPriceBdt { get; set; }
    public int MaxDoctors { get; set; }
    public int MaxChambers { get; set; }
    public int SmsPerMonth { get; set; }
    public string Support { get; set; } = string.Empty;
    public List<string> Features { get; set; } = [];

    public int Price(BillingCycle cycle) => cycle == BillingCycle.Annual ? AnnualPriceBdt : MonthlyPriceBdt;

    /// <summary>Monthly recurring revenue for one subscription on this plan.</summary>
    public int MonthlyValue(BillingCycle cycle) => cycle == BillingCycle.Annual ? AnnualPriceBdt / 12 : MonthlyPriceBdt;
}

public sealed class BillingOptions
{
    public List<PlanDefinition> Plans { get; set; } = [];

    /// <summary>Shown on invoices until online payment is connected.</summary>
    public string PaymentInstructions { get; set; } =
        "Pay by bank transfer or bKash and quote the invoice number as the reference. [Add your account and bKash merchant numbers in Billing:PaymentInstructions.]";
}

/// <summary>The plans on sale. Defaults are proposals for the Bangladesh market; override them in configuration.</summary>
public sealed class PlanCatalog
{
    private static readonly string[] Shared = ["Live queue and expected times", "Push notifications with SMS backup", "Weekly schedules",
        "Reports and CSV exports", "Audit log"];

    public PlanCatalog(BillingOptions options)
    {
        Plans = options.Plans.Count > 0 ? options.Plans : Defaults();
        PaymentInstructions = options.PaymentInstructions;
    }

    public IReadOnlyList<PlanDefinition> Plans { get; }

    public string PaymentInstructions { get; }

    public PlanDefinition? Find(string? key) => Plans.FirstOrDefault(p => p.Key == key);

    public PlanDefinition Get(string key) => Find(key) ?? throw new InvalidOperationException($"Unknown plan '{key}'.");

    private static List<PlanDefinition> Defaults() =>
    [
        new()
        {
            Key = "solo", Name = "Solo Doctor", Audience = OrganizationKind.Doctor, Tagline = "For a doctor running their own chambers",
            MonthlyPriceBdt = 1_500, AnnualPriceBdt = 15_000, MaxDoctors = 1, MaxChambers = 3, SmsPerMonth = 300, Support = "Email support",
            Features = [.. Shared, "Your public doctor profile"],
        },
        new()
        {
            Key = "clinic", Name = "Clinic", Audience = OrganizationKind.Hospital, Tagline = "For clinics and diagnostic centres",
            MonthlyPriceBdt = 6_000, AnnualPriceBdt = 60_000, MaxDoctors = 10, MaxChambers = 3, SmsPerMonth = 2_000, Support = "Email and phone support",
            Features = [.. Shared, "Assistants and admin accounts", "Doctor performance reports"],
        },
        new()
        {
            Key = "hospital", Name = "Hospital", Audience = OrganizationKind.Hospital, Tagline = "For hospitals and chamber networks",
            MonthlyPriceBdt = 18_000, AnnualPriceBdt = 180_000, MaxDoctors = 50, MaxChambers = 10, SmsPerMonth = 10_000, Support = "Priority support",
            Features = [.. Shared, "Assistants and admin accounts", "Doctor performance reports", "Multiple branches"],
        },
    ];
}
