using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Patients;

/// <summary>Someone a patient account can take serials for: themselves or a family member.</summary>
public sealed record PersonOption(Guid PatientId, string Name, string Relation);

public sealed record GetMyPeople : IQuery<IReadOnlyList<PersonOption>>;

public sealed class GetMyPeopleHandler(IAppDbContext db, ICurrentUser user) : IQueryHandler<GetMyPeople, IReadOnlyList<PersonOption>>
{
    public async Task<Result<IReadOnlyList<PersonOption>>> HandleAsync(GetMyPeople query, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var people = await db.Patients.AsNoTracking().Where(p => p.OwnerUserId == userId)
            .OrderBy(p => p.Relation == "self" ? 0 : 1).ThenBy(p => p.CreatedAt)
            .Select(p => new PersonOption(p.Id, p.FullName, p.Relation))
            .ToListAsync(ct);
        return people;
    }
}

public sealed record AddFamilyMember(string FullName, string Relation) : ICommand<PersonOption>;

public sealed class AddFamilyMemberValidator : AbstractValidator<AddFamilyMember>
{
    public static readonly string[] Relations = ["child", "parent", "spouse", "sibling", "other"];

    public AddFamilyMemberValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().Length(2, 100);
        RuleFor(x => x.Relation).Must(r => Relations.Contains(r)).WithMessage("Choose child, parent, spouse, sibling or other.");
    }
}

public sealed class AddFamilyMemberHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<AddFamilyMember, PersonOption>
{
    private const int MaxPeople = 10;
    private static readonly Error TooMany = Error.Validation("family.limit", "An account can hold up to 10 people.");
    private static readonly Error NeedsSelf = Error.Validation("family.self_first", "Add your own name first.");

    public async Task<Result<PersonOption>> HandleAsync(AddFamilyMember command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var people = await db.Patients.Where(p => p.OwnerUserId == userId).Select(p => p.Relation).ToListAsync(ct);
        if (!people.Contains("self"))
        {
            return NeedsSelf;
        }

        if (people.Count >= MaxPeople)
        {
            return TooMany;
        }

        var patient = new Patient(userId, command.FullName.Trim(), command.Relation, clock.GetUtcNow());
        db.Patients.Add(patient);
        await db.SaveChangesAsync(ct);
        return new PersonOption(patient.Id, patient.FullName, patient.Relation);
    }
}
