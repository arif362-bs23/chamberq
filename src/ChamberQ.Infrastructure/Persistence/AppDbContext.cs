using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Audit;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Notifications;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using ChamberQ.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentTenant tenant)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IAppDbContext, IDataProtectionKeyContext
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Chamber> Chambers => Set<Chamber>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<ChamberStaff> ChamberStaff => Set<ChamberStaff>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<ConsultationSession> Sessions => Set<ConsultationSession>();
    public DbSet<QueueEntry> QueueEntries => Set<QueueEntry>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();
    public DbSet<UserPhoto> UserPhotos => Set<UserPhoto>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<QueueActivity> QueueActivities => Set<QueueActivity>();
    public DbSet<ChamberSchedule> Schedules => Set<ChamberSchedule>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Read per query by the tenant filters, so each request sees only its own organisation.</summary>
    private Guid? CurrentTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Ids are created by the domain (UUID v7), not the database. Without this, EF treats a new
        // child added to a loaded aggregate (e.g. a serial) as an existing row and issues an UPDATE.
        foreach (var entity in builder.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType)))
        {
            builder.Entity(entity.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
        }

        builder.Entity<AppUser>().ToTable("app_users").Property(u => u.FullName).HasMaxLength(100);
        builder.Entity<UserPhoto>(b =>
        {
            b.ToTable("user_photos");
            b.HasKey(p => p.UserId);
            b.Property(p => p.ContentType).HasMaxLength(20);
            b.HasOne<AppUser>().WithOne().HasForeignKey<UserPhoto>(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<IdentityRole<Guid>>().ToTable("app_roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("app_user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("app_user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("app_user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("app_user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("app_role_claims");

        ApplyTenantFilter<Chamber>(builder);
        ApplyTenantFilter<ChamberStaff>(builder);
        ApplyTenantFilter<ConsultationSession>(builder);
        ApplyTenantFilter<QueueEntry>(builder);
        ApplyTenantFilter<OrganizationMember>(builder);
        ApplyTenantFilter<AuditEntry>(builder);
        ApplyTenantFilter<QueueActivity>(builder);
        ApplyTenantFilter<ChamberSchedule>(builder);
        ApplyTenantFilter<Subscription>(builder);
        ApplyTenantFilter<Invoice>(builder);
    }

    private void ApplyTenantFilter<T>(ModelBuilder builder) where T : class, ITenantOwned =>
        builder.Entity<T>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
}
