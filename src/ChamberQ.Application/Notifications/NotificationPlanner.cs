using System.Globalization;
using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Eta;
using ChamberQ.Domain.Notifications;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Notifications;

public sealed record NotificationIntent(Guid UserId, Guid? QueueEntryId, NotificationType Type, string Title, string Body, bool Urgent);

public sealed class NotificationOptions
{
    /// <summary>Send "your turn is near" when this many patients are ahead.</summary>
    public int NearTurnAhead { get; set; } = 2;
}

/// <summary>
/// The notification policy: decides who hears about a queue event and what it says.
/// Channels only deliver; nothing else in the system composes notification text.
/// </summary>
public sealed class NotificationPlanner(IAppDbContext db, IQueueEtaCalculator eta, NotificationOptions options)
{
    public async Task<IReadOnlyList<NotificationIntent>> PlanAsync(ISessionEvent domainEvent, CancellationToken ct)
    {
        var session = await db.Sessions.AsNoTracking().Include(s => s.Entries)
            .SingleOrDefaultAsync(s => s.Id == domainEvent.SessionId, ct);
        if (session is null)
        {
            return [];
        }

        var info = await db.Doctors.AsNoTracking().Where(d => d.Id == session.DoctorId)
            .Select(d => new
            {
                Doctor = d.FullName,
                Zone = db.Chambers.Where(c => c.Id == session.ChamberId).Select(c => c.TimeZone).Single(),
                Chamber = db.Chambers.Where(c => c.Id == session.ChamberId).Select(c => c.Name).Single(),
            })
            .SingleAsync(ct);
        var owners = await db.Patients.AsNoTracking()
            .Where(p => p.OwnerUserId != null && session.Entries.Select(e => e.PatientId).Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.OwnerUserId!.Value, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(info.Zone);
        var etas = eta.Calculate(session);
        string Clock(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, zone).ToString("h:mm tt", CultureInfo.InvariantCulture);

        var intents = new List<NotificationIntent>();

        void To(Guid patientId, Guid? entryId, NotificationType type, string title, string body, bool urgent = false)
        {
            if (owners.TryGetValue(patientId, out var userId))
            {
                intents.Add(new NotificationIntent(userId, entryId, type, title, body, urgent));
            }
        }

        void AllWaiting(NotificationType type, string title, Func<EntryEta, string> body, bool urgent)
        {
            foreach (var e in etas)
            {
                var entry = session.Entries.Single(x => x.Id == e.EntryId);
                To(entry.PatientId, entry.Id, type, title, body(e), urgent);
            }
        }

        switch (domainEvent)
        {
            case SerialTaken taken:
                To(taken.PatientId, taken.EntryId, NotificationType.SerialConfirmed, $"Serial {taken.TokenNo} confirmed",
                    $"{info.Doctor} at {info.Chamber}, starting {Clock(session.ScheduledStart)}.");
                break;

            case SessionStarted:
                AllWaiting(NotificationType.SessionStarted, $"{info.Doctor} has started",
                    e => $"Serial {e.TokenNo}: your expected time is around {Clock(e.Eta)}."
                        + (session.RequiresCheckIn && !e.Arrived ? " Tell the assistant when you arrive." : string.Empty),
                    urgent: false);
                break;

            case SessionPaused paused:
                AllWaiting(NotificationType.SessionPaused, $"{info.Doctor} is on a short break",
                    e => paused.ResumeExpectedAt is { } back
                        ? $"Back around {Clock(back)}. Your expected time is now around {Clock(e.Eta)}."
                        : "We will update your expected time when the doctor is back.", urgent: true);
                break;

            case SessionCancelled cancelled:
                foreach (var entry in session.Entries.Where(e => cancelled.EntryIds.Contains(e.Id)))
                {
                    To(entry.PatientId, entry.Id, NotificationType.SessionCancelled, $"{info.Doctor}'s session is cancelled",
                        $"Serial {entry.TokenNo} on {Clock(session.ScheduledStart)} is cancelled. Please take a serial for another session.", true);
                }

                break;

            case PatientCalled called:
                To(called.PatientId, called.EntryId, NotificationType.Called, $"Serial {called.TokenNo}, please come in",
                    $"{info.Doctor} is calling you now.", urgent: true);
                await AddNearTurnAsync(etas, session, To, Clock, ct);
                break;

            case ConsultationEnded ended:
                To(ended.PatientId, ended.EntryId, NotificationType.ThankYou, "Thank you for your visit",
                    $"Thank you for visiting {info.Doctor} today. Get well soon.");
                await AddNearTurnAsync(etas, session, To, Clock, ct);
                break;

            default:
                break;
        }

        return intents;
    }

    private async Task AddNearTurnAsync(IReadOnlyList<EntryEta> etas, ConsultationSession session,
        Action<Guid, Guid?, NotificationType, string, string, bool> to, Func<DateTimeOffset, string> clock, CancellationToken ct)
    {
        var near = etas.FirstOrDefault(e => e.Ahead == options.NearTurnAhead);
        if (near is null)
        {
            return;
        }

        var alreadySent = await db.Notifications.AnyAsync(n => n.QueueEntryId == near.EntryId && n.Type == NotificationType.NearTurn, ct);
        if (alreadySent)
        {
            return;
        }

        var entry = session.Entries.Single(x => x.Id == near.EntryId);
        var action = session.RequiresCheckIn && !near.Arrived
            ? "Come to the chamber and tell the assistant you have arrived, or you will not be called."
            : "Please be near the chamber.";
        to(entry.PatientId, entry.Id, NotificationType.NearTurn, "Your turn is near",
            $"Serial {near.TokenNo}: {near.Ahead} patients before you, around {clock(near.Eta)}. {action}", true);
    }
}
