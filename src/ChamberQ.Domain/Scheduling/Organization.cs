using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Scheduling;

/// <summary>A tenant: a hospital group or a chamber network.</summary>
public sealed class Organization : Entity
{
    private Organization() { }

    public Organization(string name, string slug)
    {
        Name = name;
        Slug = slug;
    }

    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;

    /// <summary>Who the customer is: a single doctor's practice or a clinic/hospital.</summary>
    public OrganizationKind Kind { get; private set; } = OrganizationKind.Hospital;

    public Organization(string name, string slug, OrganizationKind kind) : this(name, slug) => Kind = kind;
}

public enum OrganizationKind
{
    Doctor,
    Hospital,
}

public sealed class Chamber : Entity, ITenantOwned
{
    private Chamber() { }

    public Chamber(Guid tenantId, string name, string address, string timeZone)
    {
        TenantId = tenantId;
        Name = name;
        Address = address;
        TimeZone = timeZone;
    }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string TimeZone { get; private set; } = "Asia/Dhaka";

    /// <summary>Default for new sessions: call only patients who have checked in at the desk.</summary>
    public bool RequiresCheckIn { get; private set; }

    public void SetCheckInRequired(bool required) => RequiresCheckIn = required;

    /// <summary>Neighbourhood patients search by, e.g. "Dhanmondi".</summary>
    public string? Area { get; private set; }

    public double? Latitude { get; private set; }

    public double? Longitude { get; private set; }

    public bool HasLocation => Latitude.HasValue && Longitude.HasValue;

    /// <summary>Where the chamber is, so patients can find the nearest one and get directions. Coordinates are both set or both empty.</summary>
    public void SetLocation(string? area, double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
        {
            throw new ArgumentException("Latitude and longitude go together.");
        }

        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude), "Not a valid map position.");
        }

        Area = string.IsNullOrWhiteSpace(area) ? null : area.Trim();
        Latitude = latitude is null ? null : Math.Round(latitude.Value, 6);
        Longitude = longitude is null ? null : Math.Round(longitude.Value, 6);
    }
}

/// <summary>Great-circle distance, good to a few metres at city scale.</summary>
public static class Geo
{
    private const double EarthRadiusKm = 6371.0088;

    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double deg) => deg * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Pow(Math.Sin(dLat / 2), 2) + (Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(dLng / 2), 2));
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}

/// <summary>A doctor has one global identity; organisations link to them through staff and sessions.</summary>
public sealed class Doctor : Entity
{
    private Doctor() { }

    public Doctor(Guid userId, string fullName, string specialty, string registrationNo, TimeSpan defaultPace)
    {
        UserId = userId;
        FullName = fullName;
        Specialty = specialty;
        RegistrationNo = registrationNo;
        DefaultPaceSeconds = (int)defaultPace.TotalSeconds;
    }

    public Guid UserId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string Specialty { get; private set; } = string.Empty;
    public string RegistrationNo { get; private set; } = string.Empty;
    public int DefaultPaceSeconds { get; private set; }

    /// <summary>Key into <see cref="SpecialtyCatalog"/>; <see cref="Specialty"/> holds its display name.</summary>
    public string SpecialtyKey { get; private set; } = "medicine";
    public string? Qualifications { get; private set; }
    public int? PracticeSinceYear { get; private set; }
    public string? Bio { get; private set; }
    public string? Languages { get; private set; }
    public int? ConsultationFee { get; private set; }
    public string? Gender { get; private set; }

    public void Rename(string fullName) => FullName = fullName;

    public int? ExperienceYears(int currentYear) => PracticeSinceYear is { } since ? Math.Max(0, currentYear - since) : null;

    public void SetSpecialty(Specialty specialty)
    {
        SpecialtyKey = specialty.Key;
        Specialty = specialty.Name;
    }

    /// <summary>What patients see on the doctor's profile. The doctor (or their admin) maintains it.</summary>
    public void UpdateProfile(Specialty specialty, string? qualifications, int? practiceSinceYear, string? bio, string? languages,
        int? consultationFee, string? gender)
    {
        SetSpecialty(specialty);
        Qualifications = qualifications;
        PracticeSinceYear = practiceSinceYear;
        Bio = bio;
        Languages = languages;
        ConsultationFee = consultationFee;
        Gender = gender;
    }

    /// <summary>Carries the pace learned in a closed session into the next one.</summary>
    public void LearnFromSession(TimeSpan sessionPace) =>
        DefaultPaceSeconds = (int)Math.Round((0.5 * DefaultPaceSeconds) + (0.5 * sessionPace.TotalSeconds));
}

public enum StaffRole
{
    Doctor,
    Assistant,
    OrgAdmin,
}

/// <summary>Links a user to a chamber (and the doctor they work for) inside one organisation.</summary>
public sealed class ChamberStaff : Entity, ITenantOwned
{
    private ChamberStaff() { }

    public ChamberStaff(Guid tenantId, Guid userId, Guid chamberId, Guid doctorId, StaffRole role)
    {
        TenantId = tenantId;
        UserId = userId;
        ChamberId = chamberId;
        DoctorId = doctorId;
        Role = role;
    }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid ChamberId { get; private set; }
    public Guid DoctorId { get; private set; }
    public StaffRole Role { get; private set; }
}

/// <summary>A person who can hold a serial. Owned by an app user, or by nobody for walk-ins.</summary>
public sealed class Patient : Entity
{
    private Patient() { }

    public Patient(Guid? ownerUserId, string fullName, string relation, DateTimeOffset now)
    {
        OwnerUserId = ownerUserId;
        FullName = fullName;
        Relation = relation;
        CreatedAt = now;
    }

    public Guid? OwnerUserId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string Relation { get; private set; } = "self";
    public DateTimeOffset CreatedAt { get; private set; }

    public void Rename(string fullName) => FullName = fullName;
}
