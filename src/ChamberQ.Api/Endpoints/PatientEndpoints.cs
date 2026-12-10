using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Patients;
using ChamberQ.Application.Queue;

namespace ChamberQ.Api.Endpoints;

public sealed record TakeSerialRequest(Guid? PatientId);

public static class PatientEndpoints
{
    public static void MapPatientEndpoints(this IEndpointRouteBuilder app)
    {
        var patient = app.MapGroup("/api/patient").WithTags("Patient").RequireAuthorization(Policies.Patient);

        patient.MapPut("/profile", (SaveProfile body, ICommandHandler<SaveProfile, Done> h, CancellationToken ct) =>
            h.Send(body, ct));

        patient.MapGet("/people", (IQueryHandler<GetMyPeople, IReadOnlyList<PersonOption>> h, CancellationToken ct) =>
            h.Ask(new GetMyPeople(), ct));

        patient.MapPost("/people", (AddFamilyMember body, ICommandHandler<AddFamilyMember, PersonOption> h, CancellationToken ct) =>
            h.Send(body, ct));

        patient.MapGet("/sessions", (IQueryHandler<ListBookableSessions, IReadOnlyList<OpenSessionSummary>> h, CancellationToken ct) =>
            h.Ask(new ListBookableSessions(), ct));

        patient.MapPost("/sessions/{sessionId:guid}/serials", (Guid sessionId, TakeSerialRequest body,
            ICommandHandler<TakeSerial, TakenSerial> h, CancellationToken ct) =>
            h.Send(new TakeSerial(sessionId, body.PatientId), ct));

        patient.MapGet("/serials", (IQueryHandler<GetMySerials, IReadOnlyList<MySerial>> h, CancellationToken ct) =>
            h.Ask(new GetMySerials(), ct));

        patient.MapDelete("/serials/{serialId:guid}", (Guid serialId, ICommandHandler<CancelMySerial, Done> h, CancellationToken ct) =>
            h.Send(new CancelMySerial(serialId), ct));

        // Anyone taking part in the session (patients with a serial, or its staff) may read the public view.
        app.MapGet("/api/sessions/{sessionId:guid}/queue", (Guid sessionId,
            IQueryHandler<GetPublicQueue, PublicQueueView> h, CancellationToken ct) =>
            h.Ask(new GetPublicQueue(sessionId), ct)).WithTags("Queue").RequireAuthorization();
    }
}
