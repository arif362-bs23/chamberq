using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Chambers;

/// <summary>Opens an ad-hoc session (weekly schedules generate these automatically in a later milestone).</summary>
public sealed record OpenSession(Guid DoctorId, Guid ChamberId, DateTimeOffset StartsAt, int DurationMinutes, int MaxPatients)
    : ICommand<Guid>;

public sealed class OpenSessionValidator : AbstractValidator<OpenSession>
{
    public OpenSessionValidator(TimeProvider clock)
    {
        RuleFor(x => x.DoctorId).NotEmpty();
        RuleFor(x => x.ChamberId).NotEmpty();
        RuleFor(x => x.DurationMinutes).InclusiveBetween(15, 720);
        RuleFor(x => x.MaxPatients).InclusiveBetween(1, 300);
        RuleFor(x => x.StartsAt)
            .Must(at => at > clock.GetUtcNow().AddHours(-12) && at < clock.GetUtcNow().AddDays(14))
            .WithMessage("The start time must be within the next 14 days.");
    }
}

public sealed class OpenSessionHandler(IAppDbContext db, ICurrentUser user, Billing.Entitlements entitlements) : ICommandHandler<OpenSession, Guid>
{
    private static readonly Error NotAssigned = Error.Forbidden("chamber.not_assigned", "You are not assigned to this doctor at this chamber.");

    public async Task<Result<Guid>> HandleAsync(OpenSession command, CancellationToken ct)
    {
        var userId = user.RequiredUserId;
        var link = await db.ChamberStaff
            .Where(cs => cs.UserId == userId && cs.DoctorId == command.DoctorId && cs.ChamberId == command.ChamberId)
            .Select(cs => new { cs.TenantId })
            .FirstOrDefaultAsync(ct);
        if (link is null)
        {
            return NotAssigned;
        }

        var inService = await entitlements.EnsureInServiceAsync(link.TenantId, ct);
        if (!inService.IsSuccess)
        {
            return inService.Error!;
        }

        var pace = await db.Doctors.Where(d => d.Id == command.DoctorId).Select(d => d.DefaultPaceSeconds).SingleAsync(ct);
        var requiresCheckIn = await db.Chambers.Where(c => c.Id == command.ChamberId).Select(c => c.RequiresCheckIn).SingleAsync(ct);
        var opened = ConsultationSession.Open(link.TenantId, command.DoctorId, command.ChamberId, command.StartsAt,
            command.StartsAt.AddMinutes(command.DurationMinutes), command.MaxPatients, TimeSpan.FromSeconds(pace), requiresCheckIn);
        if (!opened.IsSuccess)
        {
            return opened.Error!;
        }

        db.Sessions.Add(opened.Value);
        await db.SaveChangesAsync(ct);
        return opened.Value.Id;
    }
}
