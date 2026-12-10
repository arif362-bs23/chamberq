using ChamberQ.Application.Doctors;
using ChamberQ.Api.Http;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Admin;

namespace ChamberQ.Api.Endpoints;

public sealed record CheckInDefaultRequest(bool Required);
public sealed record ChamberLocationRequest(string? Area, double? Latitude, double? Longitude);

/// <summary>Organisation administration. Every handler is scoped to the admin's own organisation.</summary>
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").WithTags("Admin").RequireAuthorization(Policies.Admin);

        admin.MapGet("/overview", (IQueryHandler<GetAdminOverview, AdminOverview> h, CancellationToken ct) => h.Ask(new GetAdminOverview(), ct));
        admin.MapGet("/activity", (IQueryHandler<GetRecentActivity, IReadOnlyList<ActivityRow>> h, CancellationToken ct) =>
            h.Ask(new GetRecentActivity(), ct));

        admin.MapGet("/chambers", (IQueryHandler<ListChambers, IReadOnlyList<ChamberRow>> h, CancellationToken ct) => h.Ask(new ListChambers(), ct));
        admin.MapPost("/chambers", (CreateChamber body, ICommandHandler<CreateChamber, Guid> h, CancellationToken ct) => h.Send(body, ct));
        admin.MapPut("/chambers/{chamberId:guid}/location", (Guid chamberId, ChamberLocationRequest body, ICommandHandler<SetChamberLocation, Done> h,
            CancellationToken ct) => h.Send(new SetChamberLocation(chamberId, body.Area, body.Latitude, body.Longitude), ct));
        admin.MapPut("/chambers/{chamberId:guid}/check-in-default", (Guid chamberId, CheckInDefaultRequest body,
            ICommandHandler<SetChamberCheckIn, Done> h, CancellationToken ct) => h.Send(new SetChamberCheckIn(chamberId, body.Required), ct));

        admin.MapGet("/doctors", (IQueryHandler<ListDoctors, IReadOnlyList<DoctorRow>> h, CancellationToken ct) => h.Ask(new ListDoctors(), ct));
        admin.MapPost("/doctors", (CreateDoctor body, ICommandHandler<CreateDoctor, CreatedStaff> h, CancellationToken ct) => h.Send(body, ct));
        admin.MapGet("/doctors/{doctorId:guid}/profile", (Guid doctorId, IQueryHandler<GetDoctorProfileForAdmin, MyDoctorProfile> h, CancellationToken ct) =>
            h.Ask(new GetDoctorProfileForAdmin(doctorId), ct));
        admin.MapPut("/doctors/{doctorId:guid}/profile", (Guid doctorId, DoctorProfileInput body, ICommandHandler<UpdateDoctorProfile, Done> h,
            CancellationToken ct) => h.Send(new UpdateDoctorProfile(doctorId, body), ct));

        admin.MapGet("/assistants", (IQueryHandler<ListAssistants, IReadOnlyList<AssistantRow>> h, CancellationToken ct) =>
            h.Ask(new ListAssistants(), ct));
        admin.MapPost("/assistants", (CreateAssistant body, ICommandHandler<CreateAssistant, CreatedStaff> h, CancellationToken ct) =>
            h.Send(body, ct));

        admin.MapGet("/schedules", (IQueryHandler<ListSchedules, IReadOnlyList<ScheduleRow>> h, CancellationToken ct) =>
            h.Ask(new ListSchedules(), ct));
        admin.MapPost("/schedules", (CreateSchedule body, ICommandHandler<CreateSchedule, int> h, CancellationToken ct) => h.Send(body, ct));
        admin.MapDelete("/schedules/{scheduleId:guid}", (Guid scheduleId, ICommandHandler<RemoveSchedule, Done> h, CancellationToken ct) =>
            h.Send(new RemoveSchedule(scheduleId), ct));

        // ---- Reports: every one takes the same filter (local dates, optional doctor or chamber) ----
        var reports = admin.MapGroup("/reports");
        reports.MapGet("/analytics", (DateOnly from, DateOnly to, Guid? doctorId, Guid? chamberId,
            IQueryHandler<GetAnalytics, AnalyticsReport> h, CancellationToken ct) =>
            h.Ask(new GetAnalytics(new ReportFilter(from, to, doctorId, chamberId)), ct));
        reports.MapGet("/sessions", (DateOnly from, DateOnly to, Guid? doctorId, Guid? chamberId, int? page,
            IQueryHandler<ListSessionReports, SessionReportPage> h, CancellationToken ct) =>
            h.Ask(new ListSessionReports(new ReportFilter(from, to, doctorId, chamberId), page ?? 0, 50), ct));
        reports.MapGet("/sessions/{sessionId:guid}", (Guid sessionId, IQueryHandler<GetSessionReport, SessionReportDetail> h,
            CancellationToken ct) => h.Ask(new GetSessionReport(sessionId), ct));
        reports.MapGet("/patients", (string? search, int? page, IQueryHandler<ListPatientReports, PatientReportPage> h, CancellationToken ct) =>
            h.Ask(new ListPatientReports(search, page ?? 0, 50), ct));
        reports.MapGet("/patients/{patientId:guid}", (Guid patientId, IQueryHandler<GetPatientHistory, PatientHistory> h, CancellationToken ct) =>
            h.Ask(new GetPatientHistory(patientId), ct));
        reports.MapGet("/export/{kind}", async (ReportExport kind, DateOnly from, DateOnly to, Guid? doctorId, Guid? chamberId,
            IQueryHandler<ExportReport, CsvFile> h, CancellationToken ct) =>
        {
            var result = await h.HandleAsync(new ExportReport(kind, new ReportFilter(from, to, doctorId, chamberId)), ct);
            if (!result.IsSuccess)
            {
                return result.Error!.ToProblem();
            }

            // UTF-8 with a byte-order mark so Excel shows Bangla and other non-Latin names correctly.
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(result.Value.Content)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", result.Value.FileName);
        });

        admin.MapPost("/staff/{userId:guid}/reset-password", (Guid userId, ICommandHandler<ResetStaffPassword, CreatedStaff> h,
            CancellationToken ct) => h.Send(new ResetStaffPassword(userId), ct));
    }
}
