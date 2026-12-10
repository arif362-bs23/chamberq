using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Scheduling;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ChamberQ.Infrastructure.Seeding;

/// <summary>
/// Development only: a platform admin, a subscription for every organisation, complete doctor profiles,
/// and a set of demo doctors across specialties with weekly schedules, so patient search has variety.
/// Idempotent: each part checks before it adds.
/// </summary>
public sealed class MarketplaceSeeder(AppDbContext db, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, IConfiguration config,
    TimeProvider clock)
{
    public const string PlatformEmail = "platform@chamberq.test";

    private static readonly (string Name, string Specialty, string Quals, int Since, string Gender, int Fee, string Reg, DayOfWeek[] Days, int Hour)[] Demo =
    [
        ("Dr. Fahmida Rahman", "gynaecology", "MBBS, FCPS (Obstetrics and Gynaecology)", 2008, "female", 1000, "DEMO-30001", [DayOfWeek.Saturday, DayOfWeek.Monday, DayOfWeek.Wednesday], 16),
        ("Dr. Anisul Haque", "cardiology", "MBBS, MD (Cardiology)", 2004, "male", 1200, "DEMO-30002", [DayOfWeek.Sunday, DayOfWeek.Tuesday, DayOfWeek.Thursday], 18),
        ("Dr. Sabrina Chowdhury", "dermatology", "MBBS, DDV, FCPS (Dermatology)", 2012, "female", 800, "DEMO-30003", [DayOfWeek.Saturday, DayOfWeek.Tuesday], 17),
        ("Dr. Mizanur Rahman", "orthopaedics", "MBBS, MS (Orthopaedics)", 2009, "male", 1000, "DEMO-30004", [DayOfWeek.Sunday, DayOfWeek.Wednesday], 15),
        ("Dr. Tahmina Akter", "endocrinology", "MBBS, FCPS (Medicine), MD (Endocrinology)", 2010, "female", 1000, "DEMO-30005", [DayOfWeek.Monday, DayOfWeek.Thursday], 17),
        ("Dr. Rezaul Karim", "ent", "MBBS, FCPS (ENT)", 2011, "male", 700, "DEMO-30006", [DayOfWeek.Saturday, DayOfWeek.Wednesday], 18),
        ("Dr. Nazia Sultana", "psychiatry", "MBBS, MD (Psychiatry)", 2014, "female", 1500, "DEMO-30007", [DayOfWeek.Tuesday, DayOfWeek.Thursday], 16),
        ("Dr. Kamrul Hasan", "gastroenterology", "MBBS, MD (Gastroenterology)", 2007, "male", 1200, "DEMO-30008", [DayOfWeek.Sunday, DayOfWeek.Monday], 19),
    ];

    public async Task SeedAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var password = config["Seed:StaffPassword"]!;
        await EnsurePlatformAdminAsync(password, now);
        await EnsureSubscriptionsAsync(now, ct);
        await CompleteExistingProfilesAsync(ct);
        await AddDemoDoctorsAsync(password, now, ct);
        await db.SaveChangesAsync(ct);
        await EnsureChamberLocationsAsync(ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Real Dhaka neighbourhoods (approximate points) so "nearest first" and directions have something to show.</summary>
    private static readonly (string Chamber, string Address, string Area, double Lat, double Lng)[] Places =
    [
        ("Green Road Chamber", "House 12, Green Road, Dhaka", "Green Road", 23.7516, 90.3870),
        ("Dhanmondi Demo Chamber", "Road 27, Dhanmondi, Dhaka", "Dhanmondi", 23.7542, 90.3735),
        ("Uttara Demo Chamber", "Sector 7, Uttara, Dhaka", "Uttara", 23.8740, 90.3985),
        ("Mirpur Demo Chamber", "Section 10, Mirpur, Dhaka", "Mirpur", 23.8069, 90.3687),
        ("Gulshan Demo Chamber", "Gulshan Avenue, Gulshan 2, Dhaka", "Gulshan", 23.7949, 90.4143),
    ];

    /// <summary>Which demo doctors also sit at the extra chambers, and when (a doctor in two chambers is common).</summary>
    private static readonly (string Chamber, string Reg, DayOfWeek Day, int Hour)[] ExtraSittings =
    [
        ("Uttara Demo Chamber", "DEMO-30002", DayOfWeek.Saturday, 10), ("Uttara Demo Chamber", "DEMO-30005", DayOfWeek.Sunday, 10),
        ("Uttara Demo Chamber", "DEMO-30008", DayOfWeek.Wednesday, 10), ("Uttara Demo Chamber", "DEMO-12345", DayOfWeek.Thursday, 10),
        ("Mirpur Demo Chamber", "DEMO-30001", DayOfWeek.Sunday, 10), ("Mirpur Demo Chamber", "DEMO-30004", DayOfWeek.Monday, 10),
        ("Mirpur Demo Chamber", "DEMO-30006", DayOfWeek.Tuesday, 10), ("Mirpur Demo Chamber", "DEMO-23456", DayOfWeek.Saturday, 10),
        ("Gulshan Demo Chamber", "DEMO-30003", DayOfWeek.Monday, 11), ("Gulshan Demo Chamber", "DEMO-30007", DayOfWeek.Saturday, 11),
        ("Gulshan Demo Chamber", "DEMO-30002", DayOfWeek.Monday, 11),
    ];

    /// <summary>Regular weekly hours for the two original demo doctors at their home chambers.</summary>
    private static readonly (string Chamber, string Reg, DayOfWeek Day, int Hour)[] RegularSittings =
    [
        ("Green Road Chamber", "DEMO-12345", DayOfWeek.Saturday, 17), ("Green Road Chamber", "DEMO-12345", DayOfWeek.Sunday, 17),
        ("Green Road Chamber", "DEMO-12345", DayOfWeek.Tuesday, 17),
        ("Dhanmondi Demo Chamber", "DEMO-23456", DayOfWeek.Sunday, 16), ("Dhanmondi Demo Chamber", "DEMO-23456", DayOfWeek.Tuesday, 16),
        ("Dhanmondi Demo Chamber", "DEMO-23456", DayOfWeek.Thursday, 16),
    ];

    private async Task EnsureChamberLocationsAsync(CancellationToken ct)
    {
        var chambers = await db.Chambers.IgnoreQueryFilters().ToListAsync(ct);
        var tenantId = chambers.FirstOrDefault(c => c.Name == "Green Road Chamber")?.TenantId;
        if (tenantId is null)
        {
            return;
        }

        foreach (var (name, address, area, lat, lng) in Places)
        {
            var chamber = chambers.FirstOrDefault(c => c.Name == name);
            if (chamber is null)
            {
                chamber = new Chamber(tenantId.Value, name, address, "Asia/Dhaka");
                db.Chambers.Add(chamber);
                chambers.Add(chamber);
            }

            if (!chamber.HasLocation)
            {
                chamber.SetLocation(area, lat, lng);
            }
        }

        var regs = ExtraSittings.Select(x => x.Reg).Concat(RegularSittings.Select(x => x.Reg)).Distinct().ToList();
        var doctors = await db.Doctors.Where(d => regs.Contains(d.RegistrationNo)).ToListAsync(ct);
        var linked = await db.ChamberStaff.IgnoreQueryFilters().Where(s => s.Role == StaffRole.Doctor)
            .Select(s => new { s.ChamberId, s.DoctorId }).ToListAsync(ct);
        foreach (var (chamberName, reg, day, hour) in ExtraSittings)
        {
            var chamber = chambers.First(c => c.Name == chamberName);
            var doctor = doctors.FirstOrDefault(d => d.RegistrationNo == reg);
            if (doctor is null || linked.Any(l => l.ChamberId == chamber.Id && l.DoctorId == doctor.Id))
            {
                continue;
            }

            db.ChamberStaff.Add(new ChamberStaff(chamber.TenantId, doctor.UserId, chamber.Id, doctor.Id, StaffRole.Doctor));
            db.Schedules.Add(new ChamberSchedule(chamber.TenantId, doctor.Id, chamber.Id, day, new TimeOnly(hour, 0), 180, 30));
            linked.Add(new { ChamberId = chamber.Id, DoctorId = doctor.Id });
        }

        var existing = await db.Schedules.IgnoreQueryFilters().Select(s => new { s.DoctorId, s.ChamberId, s.Day }).ToListAsync(ct);
        foreach (var (chamberName, reg, day, hour) in RegularSittings)
        {
            var chamber = chambers.First(c => c.Name == chamberName);
            var doctor = doctors.FirstOrDefault(d => d.RegistrationNo == reg);
            if (doctor is not null && !existing.Any(e => e.DoctorId == doctor.Id && e.ChamberId == chamber.Id && e.Day == day))
            {
                db.Schedules.Add(new ChamberSchedule(chamber.TenantId, doctor.Id, chamber.Id, day, new TimeOnly(hour, 0), 180, 40));
            }
        }
    }

    private async Task EnsurePlatformAdminAsync(string password, DateTimeOffset now)
    {
        if (!await roles.RoleExistsAsync(Roles.PlatformAdmin))
        {
            await roles.CreateAsync(new IdentityRole<Guid>(Roles.PlatformAdmin));
        }

        if (await users.FindByEmailAsync(PlatformEmail) is null)
        {
            var user = new AppUser { UserName = PlatformEmail, Email = PlatformEmail, EmailConfirmed = true, FullName = "ChamberQ Operations", CreatedAt = now };
            await users.CreateAsync(user, password);
            await users.AddToRoleAsync(user, Roles.PlatformAdmin);
        }
    }

    /// <summary>Organisations created before billing get a paid Hospital plan for the current month.</summary>
    private async Task EnsureSubscriptionsAsync(DateTimeOffset now, CancellationToken ct)
    {
        var withSub = await db.Subscriptions.IgnoreQueryFilters().Select(s => s.TenantId).ToListAsync(ct);
        foreach (var org in await db.Organizations.Where(o => !withSub.Contains(o.Id)).ToListAsync(ct))
        {
            var sub = Subscription.StartTrial(org.Id, org.Kind == OrganizationKind.Doctor ? "solo" : "hospital", BillingCycle.Monthly, now);
            sub.Activate(now.AddDays(-5), now.AddDays(25));
            db.Subscriptions.Add(sub);
        }
    }

    private async Task CompleteExistingProfilesAsync(CancellationToken ct)
    {
        foreach (var d in await db.Doctors.Where(d => d.Qualifications == null).ToListAsync(ct))
        {
            var key = d.SpecialtyKey != "medicine" ? d.SpecialtyKey : SpecialtyCatalog.KeyFor(d.Specialty);
            var (quals, since, gender, fee, bio) = d.RegistrationNo switch
            {
                "DEMO-12345" => ("MBBS, FCPS (Medicine)", 2006, "female", 800,
                    "Consultant in internal medicine with a special interest in diabetes and high blood pressure."),
                "DEMO-23456" => ("MBBS, DCH, FCPS (Paediatrics)", 2011, "female", 700,
                    "Child specialist caring for newborns to teenagers, including vaccination and growth problems."),
                _ => ((string?)null, (int?)null, (string?)null, (int?)null, (string?)null),
            };
            d.UpdateProfile(SpecialtyCatalog.Find(key)!, quals, since, bio, "Bangla, English", fee, gender);
        }
    }

    private async Task AddDemoDoctorsAsync(string password, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Doctors.AnyAsync(d => d.RegistrationNo == "DEMO-30001", ct))
        {
            return;
        }

        var chambers = await db.Chambers.IgnoreQueryFilters().OrderBy(c => c.Name).ToListAsync(ct);
        if (chambers.Count == 0)
        {
            return;
        }

        var i = 0;
        foreach (var (name, key, quals, since, gender, fee, reg, days, hour) in Demo)
        {
            var chamber = chambers[i++ % chambers.Count];
            var email = $"{reg.ToLowerInvariant()}@chamberq.test";
            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = name, CreatedAt = now };
            await users.CreateAsync(user, password);
            await users.AddToRoleAsync(user, Roles.Doctor);

            var specialty = SpecialtyCatalog.Find(key)!;
            var doctor = new Doctor(user.Id, name, specialty.Name, reg, TimeSpan.FromMinutes(9));
            doctor.UpdateProfile(specialty, quals, since, $"Experienced {specialty.Name.Split(' ')[0].ToLowerInvariant()} specialist. Sees patients at {chamber.Name}.",
                "Bangla, English", fee, gender);
            db.Doctors.Add(doctor);
            db.ChamberStaff.Add(new ChamberStaff(chamber.TenantId, user.Id, chamber.Id, doctor.Id, StaffRole.Doctor));
            foreach (var day in days)
            {
                db.Schedules.Add(new ChamberSchedule(chamber.TenantId, doctor.Id, chamber.Id, day, new TimeOnly(hour, 0), 180, 30));
            }
        }
    }
}
