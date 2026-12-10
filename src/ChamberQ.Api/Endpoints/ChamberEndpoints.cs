using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Chambers;
using ChamberQ.Application.Queue;
using ChamberQ.Domain.Queue;

namespace ChamberQ.Api.Endpoints;

public sealed record OpenSessionRequest(Guid DoctorId, Guid ChamberId, int StartsInMinutes, int DurationMinutes, int MaxPatients);

public sealed record PauseRequest(int? ResumeInMinutes);

public sealed record ExpectedCurrentRequest(Guid? ExpectedCurrentId);

public sealed record WalkInRequest(string FullName, EntrySource Source);

public sealed record CheckInPolicyRequest(bool Required);

public static class ChamberEndpoints
{
    public static void MapChamberEndpoints(this IEndpointRouteBuilder app)
    {
        var chamber = app.MapGroup("/api/chamber").WithTags("Chamber").RequireAuthorization(Policies.Staff);

        chamber.MapGet("/assignments", (IQueryHandler<GetChamberAssignments, IReadOnlyList<ChamberAssignment>> h, CancellationToken ct) =>
            h.Ask(new GetChamberAssignments(), ct));

        chamber.MapGet("/sessions", (IQueryHandler<ListChamberSessions, IReadOnlyList<ChamberSessionSummary>> h, CancellationToken ct) =>
            h.Ask(new ListChamberSessions(), ct));

        chamber.MapPost("/sessions", (OpenSessionRequest body, ICommandHandler<OpenSession, Guid> h, TimeProvider clock,
            CancellationToken ct) => h.Send(new OpenSession(body.DoctorId, body.ChamberId,
                clock.GetUtcNow().AddMinutes(body.StartsInMinutes), body.DurationMinutes, body.MaxPatients), ct));

        var session = chamber.MapGroup("/sessions/{sessionId:guid}");

        session.MapGet("/queue", (Guid sessionId, IQueryHandler<GetStaffQueue, StaffQueueView> h, CancellationToken ct) =>
            h.Ask(new GetStaffQueue(sessionId), ct));

        session.MapPost("/start", (Guid sessionId, ICommandHandler<ChangeSessionState, Done> h, CancellationToken ct) =>
            h.Send(new ChangeSessionState(sessionId, LifecycleAction.Start, null), ct));

        session.MapPost("/pause", (Guid sessionId, PauseRequest body, ICommandHandler<ChangeSessionState, Done> h,
            CancellationToken ct) => h.Send(new ChangeSessionState(sessionId, LifecycleAction.Pause, body.ResumeInMinutes), ct));

        session.MapPost("/resume", (Guid sessionId, ICommandHandler<ChangeSessionState, Done> h, CancellationToken ct) =>
            h.Send(new ChangeSessionState(sessionId, LifecycleAction.Resume, null), ct));

        session.MapPost("/close", (Guid sessionId, ICommandHandler<ChangeSessionState, Done> h, CancellationToken ct) =>
            h.Send(new ChangeSessionState(sessionId, LifecycleAction.Close, null), ct));

        session.MapPost("/call-next", (Guid sessionId, ExpectedCurrentRequest body, ICommandHandler<CallNext, CallNextOutcome> h,
            CancellationToken ct) => h.Send(new CallNext(sessionId, body.ExpectedCurrentId), ct));

        session.MapPost("/end-current", (Guid sessionId, ExpectedCurrentRequest body, ICommandHandler<EndConsultation, Done> h,
            CancellationToken ct) => body.ExpectedCurrentId is { } current
                ? h.Send(new EndConsultation(sessionId, current), ct)
                : Task.FromResult(QueueErrors.StaleView.ToProblem()));

        session.MapPost("/serials/{serialId:guid}/{action}", (Guid sessionId, Guid serialId, string action,
            ICommandHandler<ChangeSerial, Done> h, CancellationToken ct) => action switch
            {
                "skip" => h.Send(new ChangeSerial(sessionId, serialId, SerialAction.Skip), ct),
                "recall" => h.Send(new ChangeSerial(sessionId, serialId, SerialAction.Recall), ct),
                "check-in" => h.Send(new ChangeSerial(sessionId, serialId, SerialAction.CheckIn), ct),
                "cancel" => h.Send(new ChangeSerial(sessionId, serialId, SerialAction.Cancel), ct),
                _ => Task.FromResult<IResult>(TypedResults.NotFound()),
            });

        session.MapPut("/check-in-policy", (Guid sessionId, CheckInPolicyRequest body, ICommandHandler<SetCheckInPolicy, Done> h,
            CancellationToken ct) => h.Send(new SetCheckInPolicy(sessionId, body.Required), ct));

        session.MapPost("/walk-ins", (Guid sessionId, WalkInRequest body, ICommandHandler<AddWalkIn, int> h,
            CancellationToken ct) => h.Send(new AddWalkIn(sessionId, body.FullName, body.Source), ct));
    }
}
