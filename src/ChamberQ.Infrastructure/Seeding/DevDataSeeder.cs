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
/// Development-only demo data: one organisation, one chamber, a doctor and an assistant account,
/// and a session starting soon with four walk-in patients. Runs once on an empty database.
/// </summary>
public sealed class DevDataSeeder(
    AppDbContext db,
    UserManager<AppUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    IConfiguration config,
    TimeProvider clock)
{
    public const string DoctorEmail = "doctor@chamberq.test";
    public const string AssistantEmail = "assistant@chamberq.test";
    public const string AdminEmail = "admin@chamberq.test";

    public async Task SeedAsync(CancellationToken ct)
    {
        foreach (var role in new[] { Roles.Patient, Roles.Doctor, Roles.Assistant, Roles.OrgAdmin })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole<Guid>(role));
            }
        }

        var password = config["Seed:StaffPassword"]
            ?? throw new InvalidOperationException("Set Seed:StaffPassword in user-secrets (run scripts/dev-setup.sh).");
        var now = clock.GetUtcNow();

        if (await db.Organizations.AnyAsync(ct))
        {
            await EnsureAdminAsync(password, now, ct); // databases seeded before the admin area existed
            return;
        }

        var org = new Organization("Demo Health Network", "demo");
        var chamber = new Chamber(org.Id, "Green Road Chamber", "House 12, Green Road, Dhaka", "Asia/Dhaka");
        db.AddRange(org, chamber);

        var doctorUser = await CreateStaffAsync(DoctorEmail, password, Roles.Doctor, now);
        var assistantUser = await CreateStaffAsync(AssistantEmail, password, Roles.Assistant, now);

        var doctor = new Doctor(doctorUser.Id, "Dr. Nusrat Ahmed", "Medicine", "DEMO-12345", TimeSpan.FromMinutes(8));
        db.Doctors.Add(doctor);
        db.ChamberStaff.Add(new ChamberStaff(org.Id, doctorUser.Id, chamber.Id, doctor.Id, StaffRole.Doctor));
        db.ChamberStaff.Add(new ChamberStaff(org.Id, assistantUser.Id, chamber.Id, doctor.Id, StaffRole.Assistant));

        var start = now.AddMinutes(15);
        var session = ConsultationSession.Open(org.Id, doctor.Id, chamber.Id, start, start.AddHours(3), 40, TimeSpan.FromMinutes(8)).Value;
        db.Sessions.Add(session);

        foreach (var name in new[] { "Rahim Uddin", "Karima Begum", "Sajid Hasan", "Tania Akter" })
        {
            var patient = new Patient(null, name, "walk-in", now);
            db.Patients.Add(patient);
            session.TakeSerial(patient.Id, EntrySource.WalkIn, assistantUser.Id, now);
        }

        await db.SaveChangesAsync(ct);
        await EnsureAdminAsync(password, now, ct);
    }

    private async Task EnsureAdminAsync(string password, DateTimeOffset now, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(AdminEmail) is not null)
        {
            return;
        }

        var org = await db.Organizations.OrderBy(o => o.Name).FirstAsync(ct);
        var admin = await CreateStaffAsync(AdminEmail, password, Roles.OrgAdmin, now);
        admin.FullName = "Farhana Kabir";
        await users.UpdateAsync(admin);
        db.OrganizationMembers.Add(new OrganizationMember(org.Id, admin.Id, Roles.OrgAdmin));
        await db.SaveChangesAsync(ct);
    }

    private async Task<AppUser> CreateStaffAsync(string email, string password, string role, DateTimeOffset now)
    {
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, CreatedAt = now };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        await users.AddToRoleAsync(user, role);
        return user;
    }
}
