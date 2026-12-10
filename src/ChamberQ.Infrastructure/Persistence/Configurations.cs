using ChamberQ.Domain.Audit;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Notifications;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChamberQ.Infrastructure.Persistence;

internal sealed class OrganizationConfig : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> b)
    {
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.Slug).HasMaxLength(60);
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class ChamberConfig : IEntityTypeConfiguration<Chamber>
{
    public void Configure(EntityTypeBuilder<Chamber> b)
    {
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.TimeZone).HasMaxLength(60);
        b.Property(x => x.Area).HasMaxLength(80);
        b.HasIndex(x => x.Area);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DoctorConfig : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> b)
    {
        b.Property(x => x.FullName).HasMaxLength(100);
        b.Property(x => x.Specialty).HasMaxLength(100);
        b.Property(x => x.RegistrationNo).HasMaxLength(40);
        b.Property(x => x.SpecialtyKey).HasMaxLength(40);
        b.Property(x => x.Qualifications).HasMaxLength(200);
        b.Property(x => x.Bio).HasMaxLength(1000);
        b.Property(x => x.Languages).HasMaxLength(100);
        b.Property(x => x.Gender).HasMaxLength(10);
        b.HasIndex(x => x.SpecialtyKey);
        b.HasIndex(x => x.RegistrationNo).IsUnique();
        b.HasIndex(x => x.UserId).IsUnique();
    }
}

internal sealed class ChamberStaffConfig : IEntityTypeConfiguration<ChamberStaff>
{
    public void Configure(EntityTypeBuilder<ChamberStaff> b)
    {
        b.ToTable("chamber_staff");
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.UserId, x.ChamberId, x.DoctorId }).IsUnique();
        b.HasOne<Chamber>().WithMany().HasForeignKey(x => x.ChamberId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OrganizationMemberConfig : IEntityTypeConfiguration<OrganizationMember>
{
    public void Configure(EntityTypeBuilder<OrganizationMember> b)
    {
        b.Property(x => x.Role).HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuditEntryConfig : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("audit_entries");
        b.Property(x => x.Id).UseIdentityAlwaysColumn();
        b.Property(x => x.Action).HasMaxLength(60);
        b.Property(x => x.Entity).HasMaxLength(40);
        b.Property(x => x.Summary).HasMaxLength(500);
        b.Property(x => x.IpAddress).HasMaxLength(45);
        b.HasIndex(x => new { x.TenantId, x.Id });
    }
}

internal sealed class QueueActivityConfig : IEntityTypeConfiguration<QueueActivity>
{
    public void Configure(EntityTypeBuilder<QueueActivity> b)
    {
        b.ToTable("queue_activities");
        b.Property(x => x.Id).UseIdentityAlwaysColumn();
        b.Property(x => x.Type).HasMaxLength(40);
        b.HasIndex(x => new { x.TenantId, x.SessionId, x.OccurredAt });
        b.HasIndex(x => new { x.TenantId, x.OccurredAt });
    }
}

internal sealed class ChamberScheduleConfig : IEntityTypeConfiguration<ChamberSchedule>
{
    public void Configure(EntityTypeBuilder<ChamberSchedule> b)
    {
        b.ToTable("chamber_schedules");
        b.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Chamber>().WithMany().HasForeignKey(x => x.ChamberId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.IsActive });
    }
}

internal sealed class SubscriptionConfig : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> b)
    {
        b.Property(x => x.PlanKey).HasMaxLength(40);
        b.Property(x => x.Cycle).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.TenantId).IsUnique(); // one subscription per organisation
        b.HasIndex(x => x.Status);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InvoiceConfig : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.Property(x => x.Number).HasMaxLength(30);
        b.Property(x => x.PlanKey).HasMaxLength(40);
        b.Property(x => x.Cycle).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PaymentReference).HasMaxLength(100);
        b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PatientConfig : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> b)
    {
        b.Property(x => x.FullName).HasMaxLength(100);
        b.Property(x => x.Relation).HasMaxLength(20);
        b.HasIndex(x => x.OwnerUserId);
    }
}

internal sealed class SessionConfig : IEntityTypeConfiguration<ConsultationSession>
{
    public void Configure(EntityTypeBuilder<ConsultationSession> b)
    {
        b.ToTable("consultation_sessions");
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.Pace);
        b.Ignore(x => x.Current);
        b.Ignore(x => x.Waiting);
        b.Ignore(x => x.CallOrder);
        b.Ignore(x => x.DomainEvents);
        b.HasMany(x => x.Entries).WithOne().HasForeignKey(e => e.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Chamber>().WithMany().HasForeignKey(x => x.ChamberId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ChamberId, x.ScheduledStart });
        b.HasIndex(x => x.Status);
        // One sitting per doctor, chamber and start time: the scheduler can never open a session twice.
        b.HasIndex(x => new { x.DoctorId, x.ChamberId, x.ScheduledStart }).IsUnique();
        b.HasOne<ChamberSchedule>().WithMany().HasForeignKey(x => x.ScheduleId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class QueueEntryConfig : IEntityTypeConfiguration<QueueEntry>
{
    public void Configure(EntityTypeBuilder<QueueEntry> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Position).HasPrecision(12, 4);
        b.Ignore(x => x.IsWaiting);
        b.Ignore(x => x.HoldsSerial);
        b.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);

        // Business rules the database guarantees even if application code is wrong:
        b.HasIndex(x => new { x.SessionId, x.TokenNo }).IsUnique();
        // "Only one patient called per session" is a DEFERRED exclusion constraint created in the
        // DeferredOneCalledConstraint migration (EF cannot model it). It is checked at commit, because
        // Call next completes the current patient and calls the next one in the same save, and the
        // row order EF uses within that save is not guaranteed.
        b.HasIndex(x => new { x.SessionId, x.PatientId }).IsUnique()
            .HasFilter("status NOT IN ('Cancelled', 'NoShow')").HasDatabaseName("ux_queue_entries_one_active_serial");
        b.HasIndex(x => new { x.SessionId, x.Status, x.Position });
        b.HasIndex(x => new { x.PatientId, x.BookedAt });
    }
}

internal sealed class NotificationConfig : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Title).HasMaxLength(150);
        b.Property(x => x.Body).HasMaxLength(500);
        b.HasIndex(x => new { x.OutboxMessageId, x.UserId, x.Channel }).IsUnique();
        b.HasIndex(x => new { x.QueueEntryId, x.Type });
        b.HasIndex(x => new { x.Type, x.Channel, x.Status, x.SentAt });
    }
}

internal sealed class PushSubscriptionConfig : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> b)
    {
        b.Property(x => x.Endpoint).HasMaxLength(1000);
        b.Property(x => x.P256dh).HasMaxLength(200);
        b.Property(x => x.Auth).HasMaxLength(100);
        b.Property(x => x.Platform).HasMaxLength(20);
        b.HasIndex(x => x.Endpoint).IsUnique();
        b.HasIndex(x => x.UserId);
    }
}

internal sealed class OutboxConfig : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("outbox_messages");
        b.Property(x => x.Type).HasMaxLength(200);
        b.Property(x => x.Payload).HasColumnType("jsonb");
        b.HasIndex(x => x.OccurredAt).HasFilter("processed_at IS NULL").HasDatabaseName("ix_outbox_messages_pending");
    }
}

internal sealed class OtpConfig : IEntityTypeConfiguration<OtpChallenge>
{
    public void Configure(EntityTypeBuilder<OtpChallenge> b)
    {
        b.Property(x => x.RequestedIp).HasMaxLength(45);
        b.HasIndex(x => new { x.PhoneHash, x.CreatedAt });
    }
}
