using ChamberQ.Application.Abstractions;

namespace ChamberQ.Api.Http;

public static class Policies
{
    public const string Patient = "patient";
    public const string Staff = "staff";
    public const string Admin = "admin";
    public const string Platform = "platform";
    public const string Doctor = "doctor";

    public static IServiceCollection AddChamberAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(Patient, p => p.RequireAuthenticatedUser().RequireRole(Roles.Patient))
            .AddPolicy(Staff, p => p.RequireAuthenticatedUser().RequireRole(Roles.Doctor, Roles.Assistant))
            .AddPolicy(Platform, p => p.RequireAuthenticatedUser().RequireRole(Roles.PlatformAdmin))
            .AddPolicy(Doctor, p => p.RequireAuthenticatedUser().RequireRole(Roles.Doctor))
            .AddPolicy(Admin, p => p.RequireAuthenticatedUser().RequireRole(Roles.OrgAdmin).RequireClaim(ChamberQ.Infrastructure.Identity.ChamberClaims.TenantId));
        return services;
    }
}
