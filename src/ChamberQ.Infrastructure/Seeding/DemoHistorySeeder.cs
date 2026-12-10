using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ChamberQ.Infrastructure.Seeding;

/// <summary>
/// Development only: 30 days of realistic past sessions so reports have something to show. Every
/// change goes through the domain (Open, TakeSerial, Start, CallNext, Skip, Close) with simulated
/// clock times, so the data and the activity history are exactly what production would record.
/// Deterministic (fixed seed). Turn off with Seed:DemoHistory=false.
/// </summary>
public sealed class DemoHistorySeeder(AppDbContext db, UserManager<AppUser> users, IConfiguration config, TimeProvider clock)
{
    private static readonly string[] FirstNames = ["Rahim", "Karima", "Sajid", "Tania", "Mahbub", "Sumaiya", "Rafiq", "Nasrin", "Imran", "Shirin",
        "Habib", "Nadia", "Tanvir", "Rumana", "Arif", "Farzana", "Kamrul", "Sharmin", "Jahid", "Mitu", "Sohel", "Lipi", "Rakib", "Anika"];
    private static readonly string[] LastNames = ["Uddin", "Begum", "Hasan", "Akter", "Alam", "Islam", "Chowdhury", "Sultana", "Hossain", "Rahman", "Khan", "Sarkar"];

    public async Task SeedAsync(CancellationToken ct)
    {
        if (!config.GetValue("Seed:DemoHistory", true))
        {
            return;
        }

        var today = clock.GetUtcNow();
        if (await db.Doctors.AnyAsync(d => d.RegistrationNo == "DEMO-23456", ct))
        {
            return; // the demo history (and its second doctor) is already there
        }

        var org = await db.Organizations.OrderBy(o => o.Name).FirstOrDefaultAsync(ct);
        var nusrat = await db.Doctors.FirstOrDefaultAsync(d => d.RegistrationNo == "DEMO-12345", ct);
        var greenRoad = await db.Chambers.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Name == "Green Road Chamber", ct);
        var assistant = await users.FindByEmailAsync(DevDataSeeder.AssistantEmail);
        if (org is null || nusrat is null || greenRoad is null || assistant is null)
        {
            return;
        }

        var password = config["Seed:StaffPassword"]!;
        var (shahana, dhanmondi) = await EnsureSecondDoctorAsync(org.Id, password, today);
        var random = new Random(20261202);
        var patients = await CreatePatientPoolAsync(random, today);

        var dhaka = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
        var roster = new[] { (Doctor: nusrat, Chamber: greenRoad, Hour: 17), (Doctor: shahana, Chamber: dhanmondi, Hour: 16) };
        for (var daysAgo = 30; daysAgo >= 1; daysAgo--)
        {
            var localDay = TimeZoneInfo.ConvertTime(today, dhaka).Date.AddDays(-daysAgo);
            if (localDay.DayOfWeek == DayOfWeek.Friday)
            {
                continue; // weekly holiday
            }

            foreach (var (doctor, chamber, hour) in roster)
            {
                var localStart = localDay.AddHours(hour);
                var start = new DateTimeOffset(localStart, dhaka.GetUtcOffset(localStart)).ToUniversalTime();
                SimulateSession(random, org.Id, doctor, chamber, start, patients, assistant.Id);
            }
        }

        await db.SaveChangesAsync(ct);

        // History needs no notifications: mark its outbox messages done so the worker doesn't replay a month.
        await db.OutboxMessages.Where(m => m.ProcessedAt == null).ExecuteUpdateAsync(s => s.SetProperty(m => m.ProcessedAt, today), ct);
    }

    private void SimulateSession(Random random, Guid tenantId, Doctor doctor, Chamber chamber, DateTimeOffset start,
        IReadOnlyList<(Patient Patient, Guid? Owner)> pool, Guid assistantId)
    {
        var pace = PacePolicy.Default;
        var session = ConsultationSession.Open(tenantId, doctor.Id, chamber.Id, start, start.AddHours(4), 40,
            TimeSpan.FromSeconds(doctor.DefaultPaceSeconds)).Value;
        db.Sessions.Add(session);

        // Bookings: app patients the day before, phone bookings that morning, walk-ins during the session.
        var count = random.Next(12, 29);
        var chosen = pool.OrderBy(_ => random.Next()).Take(count).ToList();
        var walkInsAfterStart = new List<(Patient, DateTimeOffset)>();
        foreach (var (patient, owner) in chosen)
        {
            var roll = random.NextDouble();
            if (owner is { } user && roll < 0.55)
            {
                session.TakeSerial(patient.Id, EntrySource.App, user, start.AddMinutes(-random.Next(60, 1800)));
            }
            else if (roll < 0.70)
            {
                session.TakeSerial(patient.Id, EntrySource.Phone, assistantId, start.AddMinutes(-random.Next(30, 360)));
            }
            else
            {
                walkInsAfterStart.Add((patient, start.AddMinutes(random.Next(-20, 100))));
            }
        }

        foreach (var (patient, at) in walkInsAfterStart.Where(w => w.Item2 < start).OrderBy(w => w.Item2))
        {
            session.TakeSerial(patient.Id, EntrySource.WalkIn, assistantId, at);
        }

        // A few cancel before the doctor arrives.
        foreach (var entry in session.Waiting.Where(_ => random.NextDouble() < 0.03).ToList())
        {
            session.CancelSerial(entry.Id, start.AddMinutes(-15));
        }

        var t = start.AddMinutes(random.Next(-5, 25)); // doctors are sometimes late
        session.Start(t);
        var lateWalkIns = new Queue<(Patient, DateTimeOffset)>(walkInsAfterStart.Where(w => w.Item2 >= start).OrderBy(w => w.Item2));
        Guid? current = null;

        while (true)
        {
            while (lateWalkIns.TryPeek(out var next) && next.Item2 <= t)
            {
                lateWalkIns.Dequeue();
                session.TakeSerial(next.Item1.Id, EntrySource.WalkIn, assistantId, next.Item2);
            }

            var called = session.CallNext(current, t, pace);
            if (!called.IsSuccess)
            {
                if (lateWalkIns.TryPeek(out var later))
                {
                    t = later.Item2; // nobody waiting yet: wait for the next walk-in
                    continue;
                }

                break;
            }

            current = called.Value.CalledEntryId;
            if (current is null)
            {
                break;
            }

            if (random.NextDouble() < 0.08)
            {
                session.Skip(current.Value, t.AddMinutes(1)); // not present: becomes a no-show at close
                current = null;
                t = t.AddMinutes(1.5);
                continue;
            }

            t = t.AddMinutes(Math.Clamp(4 + (random.NextDouble() * 6) + (random.NextDouble() < 0.15 ? random.Next(4, 12) : 0), 3, 25));
        }

        session.Close(t.AddMinutes(1), pace);
    }

    private async Task<List<(Patient, Guid?)>> CreatePatientPoolAsync(Random random, DateTimeOffset now)
    {
        var pool = new List<(Patient, Guid?)>();
        for (var i = 0; i < 90; i++)
        {
            var name = $"{FirstNames[random.Next(FirstNames.Length)]} {LastNames[random.Next(LastNames.Length)]}";
            Guid? owner = null;
            if (i % 2 == 0)
            {
                // About half use the app: give them a (fictional, clearly demo) phone account.
                var phone = $"+8801900{i:D6}";
                var user = await users.FindByNameAsync(phone);
                if (user is null)
                {
                    user = new AppUser { UserName = phone, PhoneNumber = phone, PhoneNumberConfirmed = true, CreatedAt = now };
                    await users.CreateAsync(user);
                    await users.AddToRoleAsync(user, Roles.Patient);
                }

                owner = user.Id;
            }

            var patient = new Patient(owner, name, owner is null ? "walk-in" : "self", now.AddDays(-31));
            db.Patients.Add(patient);
            pool.Add((patient, owner));
        }

        await db.SaveChangesAsync();
        return pool;
    }

    private async Task<(Doctor, Chamber)> EnsureSecondDoctorAsync(Guid tenantId, string password, DateTimeOffset now)
    {
        var chamber = await db.Chambers.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Name == "Dhanmondi Demo Chamber")
            ?? new Chamber(tenantId, "Dhanmondi Demo Chamber", "Road 27, Dhanmondi, Dhaka", "Asia/Dhaka");
        if (db.Entry(chamber).State == EntityState.Detached)
        {
            db.Chambers.Add(chamber);
        }

        var doctor = await db.Doctors.FirstOrDefaultAsync(d => d.RegistrationNo == "DEMO-23456");
        if (doctor is null)
        {
            var user = new AppUser { UserName = "doctor2@chamberq.test", Email = "doctor2@chamberq.test", EmailConfirmed = true, FullName = "Dr. Shahana Parvin", CreatedAt = now };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
            }

            await users.AddToRoleAsync(user, Roles.Doctor);
            doctor = new Doctor(user.Id, "Dr. Shahana Parvin", "Paediatrics", "DEMO-23456", TimeSpan.FromMinutes(7));
            db.Doctors.Add(doctor);
            db.ChamberStaff.Add(new ChamberStaff(tenantId, user.Id, chamber.Id, doctor.Id, StaffRole.Doctor));
        }

        await db.SaveChangesAsync();
        return (doctor, chamber);
    }
}
