using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Queue;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Chambers;

public enum LifecycleAction
{
    Start,
    Pause,
    Resume,
    Close,
}

public sealed record ChangeSessionState(Guid SessionId, LifecycleAction Action, int? ResumeInMinutes) : ICommand<Done>;

public sealed class ChangeSessionStateValidator : AbstractValidator<ChangeSessionState>
{
    public ChangeSessionStateValidator()
    {
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.ResumeInMinutes).InclusiveBetween(1, 240).When(x => x.ResumeInMinutes.HasValue);
    }
}

public sealed class ChangeSessionStateHandler(SessionOperator op, IAppDbContext db, TimeProvider clock, PacePolicy pace)
    : ICommandHandler<ChangeSessionState, Done>
{
    public Task<Result<Done>> HandleAsync(ChangeSessionState command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return command.Action switch
        {
            LifecycleAction.Start => op.RunAsync(command.SessionId, s => s.Start(now), ct),
            LifecycleAction.Pause => op.RunAsync(command.SessionId,
                s => s.Pause(command.ResumeInMinutes is { } m ? now.AddMinutes(m) : null, now), ct),
            LifecycleAction.Resume => op.RunAsync(command.SessionId, s => s.Resume(now), ct),
            LifecycleAction.Close => op.RunAsync<Done>(command.SessionId, async s =>
            {
                var closed = s.Close(now, pace);
                if (!closed.IsSuccess)
                {
                    return closed.Error!;
                }

                // Carry today's learned pace into the doctor's next session.
                var doctor = await db.Doctors.SingleAsync(d => d.Id == s.DoctorId, ct);
                doctor.LearnFromSession(s.Pace);
                return Done.Value;
            }, ct),
            _ => Task.FromResult<Result<Done>>(QueueErrors.InvalidTransition),
        };
    }
}

public sealed record CallNext(Guid SessionId, Guid? ExpectedCurrentId) : ICommand<CallNextOutcome>;

public sealed class CallNextHandler(SessionOperator op, TimeProvider clock, PacePolicy pace)
    : ICommandHandler<CallNext, CallNextOutcome>
{
    public Task<Result<CallNextOutcome>> HandleAsync(CallNext command, CancellationToken ct) =>
        op.RunAsync(command.SessionId,
            s => Task.FromResult(s.CallNext(command.ExpectedCurrentId, clock.GetUtcNow(), pace)), ct);
}

public sealed record EndConsultation(Guid SessionId, Guid ExpectedCurrentId) : ICommand<Done>;

public sealed class EndConsultationHandler(SessionOperator op, TimeProvider clock, PacePolicy pace)
    : ICommandHandler<EndConsultation, Done>
{
    public Task<Result<Done>> HandleAsync(EndConsultation command, CancellationToken ct) =>
        op.RunAsync(command.SessionId, s => s.EndCurrent(command.ExpectedCurrentId, clock.GetUtcNow(), pace), ct);
}

public enum SerialAction
{
    Skip,
    Recall,
    CheckIn,
    Cancel,
}

public sealed record ChangeSerial(Guid SessionId, Guid SerialId, SerialAction Action) : ICommand<Done>;

public sealed class ChangeSerialValidator : AbstractValidator<ChangeSerial>
{
    public ChangeSerialValidator() => RuleFor(x => x.Action).IsInEnum();
}

public sealed class ChangeSerialHandler(SessionOperator op, TimeProvider clock) : ICommandHandler<ChangeSerial, Done>
{
    public Task<Result<Done>> HandleAsync(ChangeSerial command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return op.RunAsync(command.SessionId, s => command.Action switch
        {
            SerialAction.Skip => s.Skip(command.SerialId, now),
            SerialAction.Recall => s.Recall(command.SerialId, now),
            SerialAction.CheckIn => s.CheckIn(command.SerialId, now),
            SerialAction.Cancel => s.CancelSerial(command.SerialId, now),
            _ => QueueErrors.InvalidTransition,
        }, ct);
    }
}

/// <summary>An assistant adds a patient who has no app (walk-in or phone booking).</summary>
public sealed record AddWalkIn(Guid SessionId, string FullName, EntrySource Source) : ICommand<int>;

public sealed class AddWalkInValidator : AbstractValidator<AddWalkIn>
{
    public AddWalkInValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().Length(2, 100);
        RuleFor(x => x.Source).Must(s => s is EntrySource.WalkIn or EntrySource.Phone)
            .WithMessage("Source must be WalkIn or Phone.");
    }
}

public sealed class AddWalkInHandler(SessionOperator op, IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<AddWalkIn, int>
{
    public Task<Result<int>> HandleAsync(AddWalkIn command, CancellationToken ct) =>
        op.RunAsync<int>(command.SessionId, s =>
        {
            var now = clock.GetUtcNow();
            var patient = new Patient(null, command.FullName.Trim(), "walk-in", now);
            db.Patients.Add(patient);
            var taken = s.TakeSerial(patient.Id, command.Source, user.RequiredUserId, now);
            return Task.FromResult<Result<int>>(taken.IsSuccess ? taken.Value.TokenNo : taken.Error!);
        }, ct);
}

/// <summary>
/// The chamber's check-in policy: applies to this session now and becomes the chamber's default for
/// sessions opened later.
/// </summary>
public sealed record SetCheckInPolicy(Guid SessionId, bool Required) : ICommand<Done>;

public sealed class SetCheckInPolicyHandler(SessionOperator op, IAppDbContext db, TimeProvider clock)
    : ICommandHandler<SetCheckInPolicy, Done>
{
    public Task<Result<Done>> HandleAsync(SetCheckInPolicy command, CancellationToken ct) =>
        op.RunAsync<Done>(command.SessionId, async s =>
        {
            var changed = s.SetCheckInRequired(command.Required, clock.GetUtcNow());
            if (!changed.IsSuccess)
            {
                return changed.Error!;
            }

            var chamber = await db.Chambers.SingleAsync(c => c.Id == s.ChamberId, ct);
            chamber.SetCheckInRequired(command.Required);
            return Done.Value;
        }, ct);
}

public sealed record GetStaffQueue(Guid SessionId) : IQuery<StaffQueueView>;

public sealed class GetStaffQueueHandler(Security.SessionAccess access, ICurrentUser user, QueueViewService views)
    : IQueryHandler<GetStaffQueue, StaffQueueView>
{
    public async Task<Result<StaffQueueView>> HandleAsync(GetStaffQueue query, CancellationToken ct)
    {
        if (!await access.CanOperateAsync(user.RequiredUserId, query.SessionId, ct))
        {
            return QueueErrors.SessionNotFound;
        }

        var view = await views.GetStaffAsync(query.SessionId, ct);
        return view is null ? QueueErrors.SessionNotFound : view;
    }
}
