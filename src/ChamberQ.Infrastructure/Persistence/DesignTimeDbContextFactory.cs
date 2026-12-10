using ChamberQ.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ChamberQ.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to build the model for migrations; it never connects.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            // `migrations add` never connects; `migrations remove` checks the database, so it can be pointed
            // at one with ConnectionStrings__Default (e.g. taken from user-secrets).
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? "Host=localhost;Database=chamberq_design")
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, new SystemContext());
    }
}
