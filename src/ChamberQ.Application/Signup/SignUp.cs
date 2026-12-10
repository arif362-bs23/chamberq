using System.Text.RegularExpressions;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Admin;
using ChamberQ.Application.Billing;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Signup;

/// <summary>
/// Self-service sign-up for a paying customer: a doctor with their own practice, or a clinic/hospital.
/// Everything starts on a 30-day trial of the chosen plan.
/// </summary>
public sealed record SignUp(
    OrganizationKind Kind,
    string PlanKey,
    BillingCycle Cycle,
    string OrganizationName,
    string FullName,
    string Email,
    string Password,
    string? SpecialtyKey,
    string? RegistrationNo,
    string? ChamberName,
    string? ChamberAddress) : ICommand<Guid>;

public sealed class SignUpValidator : AbstractValidator<SignUp>
{
    public SignUpValidator(PlanCatalog plans)
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Cycle).IsInEnum();
        RuleFor(x => x.PlanKey).Must((cmd, key) => plans.Find(key)?.Audience == cmd.Kind)
            .WithMessage("Choose a plan offered for this kind of organisation.");
        RuleFor(x => x.OrganizationName).NotEmpty().Length(2, 150);
        RuleFor(x => x.FullName).NotEmpty().Length(2, 100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(128);
        When(x => x.Kind == OrganizationKind.Doctor, () =>
        {
            RuleFor(x => x.SpecialtyKey).Must(k => SpecialtyCatalog.Find(k) is not null).WithMessage("Choose your specialty.");
            RuleFor(x => x.RegistrationNo).NotEmpty().Length(3, 40).Matches("^[A-Za-z0-9/-]+$")
                .WithMessage("Enter your BMDC registration number (letters, digits, '-' and '/').");
            RuleFor(x => x.ChamberName).NotEmpty().Length(2, 150);
            RuleFor(x => x.ChamberAddress).NotEmpty().Length(5, 300);
        });
    }
}

public sealed partial class SignUpHandler(IAppDbContext db, IStaffAccounts accounts, ITransactionRunner tx, AuditTrail audit, TimeProvider clock)
    : ICommandHandler<SignUp, Guid>
{
    private static readonly Error DuplicateRegistration = Error.Conflict("signup.registration_taken",
        "A doctor with this registration number already uses ChamberQ. Contact support if this is you.");

    public async Task<Result<Guid>> HandleAsync(SignUp command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var registration = command.RegistrationNo?.Trim().ToUpperInvariant();

        return await tx.RunAsync<Guid>(async () =>
        {
            if (registration is not null && await db.Doctors.AnyAsync(d => d.RegistrationNo == registration, ct))
            {
                return DuplicateRegistration;
            }

            var roles = command.Kind == OrganizationKind.Doctor ? new[] { Roles.OrgAdmin, Roles.Doctor } : new[] { Roles.OrgAdmin };
            var account = await accounts.CreateWithPasswordAsync(command.Email.Trim(), command.FullName.Trim(), command.Password, roles, ct);
            if (!account.IsSuccess)
            {
                return account.Error!;
            }

            var org = new Organization(command.OrganizationName.Trim(), await UniqueSlugAsync(command.OrganizationName, ct), command.Kind);
            db.Organizations.Add(org);
            db.OrganizationMembers.Add(new OrganizationMember(org.Id, account.Value, Roles.OrgAdmin));
            db.Subscriptions.Add(Subscription.StartTrial(org.Id, command.PlanKey, command.Cycle, now));

            if (command.Kind == OrganizationKind.Doctor)
            {
                var specialty = SpecialtyCatalog.Find(command.SpecialtyKey)!;
                var doctor = new Doctor(account.Value, command.FullName.Trim(), specialty.Name, registration!, TimeSpan.FromMinutes(8));
                doctor.SetSpecialty(specialty);
                var chamber = new Chamber(org.Id, command.ChamberName!.Trim(), command.ChamberAddress!.Trim(), "Asia/Dhaka");
                db.Doctors.Add(doctor);
                db.Chambers.Add(chamber);
                db.ChamberStaff.Add(new ChamberStaff(org.Id, account.Value, chamber.Id, doctor.Id, StaffRole.Doctor));
            }

            audit.Record(org.Id, "organization.created", "Organization", org.Id, $"{command.FullName.Trim()} signed up {org.Name} for a free trial");
            await db.SaveChangesAsync(ct);
            return account.Value;
        }, ct);
    }

    private async Task<string> UniqueSlugAsync(string name, CancellationToken ct)
    {
        var baseSlug = NonSlug().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');
        baseSlug = baseSlug.Length == 0 ? "org" : baseSlug[..Math.Min(40, baseSlug.Length)];
        var slug = baseSlug;
        for (var n = 2; await db.Organizations.AnyAsync(o => o.Slug == slug, ct); n++)
        {
            slug = $"{baseSlug}-{n}";
        }

        return slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();
}
