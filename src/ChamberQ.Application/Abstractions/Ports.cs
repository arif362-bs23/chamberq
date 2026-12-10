using ChamberQ.Domain.Audit;
using ChamberQ.Domain.Billing;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Notifications;
using ChamberQ.Domain.Queue;
using ChamberQ.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace ChamberQ.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Organization> Organizations { get; }
    DbSet<Chamber> Chambers { get; }
    DbSet<Doctor> Doctors { get; }
    DbSet<ChamberStaff> ChamberStaff { get; }
    DbSet<Patient> Patients { get; }
    DbSet<ConsultationSession> Sessions { get; }
    DbSet<QueueEntry> QueueEntries { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<PushSubscription> PushSubscriptions { get; }
    DbSet<OrganizationMember> OrganizationMembers { get; }
    DbSet<AuditEntry> AuditEntries { get; }
    DbSet<QueueActivity> QueueActivities { get; }
    DbSet<ChamberSchedule> Schedules { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<Invoice> Invoices { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>The organisation a staff member or admin acts for; null for patients and background jobs.</summary>
    Guid? TenantId { get; }

    string? IpAddress => null;

    Guid RequiredUserId => UserId ?? throw new InvalidOperationException("No signed-in user.");
}

public sealed record NewStaffAccount(Guid UserId, string TemporaryPassword);

public sealed record StaffAccountInfo(Guid UserId, string? Email, string? FullName, bool MustChangePassword, bool LockedOut);

/// <summary>Creates and maintains staff sign-in accounts (implemented with ASP.NET Core Identity).</summary>
public interface IStaffAccounts
{
    Task<Result<NewStaffAccount>> CreateAsync(string email, string fullName, string role, CancellationToken ct);

    Task<Result<string>> ResetPasswordAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, StaffAccountInfo>> DescribeAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>Self sign-up: an account with the password the person chose, in the given roles.</summary>
    Task<Result<Guid>> CreateWithPasswordAsync(string email, string fullName, string password, IReadOnlyList<string> roles, CancellationToken ct);
}

/// <summary>Runs work in one database transaction: committed only if the result is a success.</summary>
public interface ITransactionRunner
{
    Task<Result<T>> RunAsync<T>(Func<Task<Result<T>>> work, CancellationToken ct);
}

/// <summary>
/// Runs a queue command against one session under a row lock in a single transaction (ADR-012).
/// Saves and commits only when the action succeeds; domain events go to the outbox in the same commit.
/// </summary>
public interface ISessionWorkspace
{
    Task<Result<T>> ExecuteAsync<T>(Guid sessionId, Func<ConsultationSession, Task<Result<T>>> action, CancellationToken ct);
}

public interface IRealtimePublisher
{
    Task QueueUpdatedAsync(Queue.PublicQueueView view, CancellationToken ct);

    Task NotifyUserAsync(Guid userId, InAppNotification notification, CancellationToken ct);
}

public sealed record InAppNotification(Guid Id, string Type, string Title, string Body, Guid? SerialId, bool Urgent, DateTimeOffset At);

public enum PushOutcome
{
    Sent,
    Gone,
    Failed,
}

public sealed record PushMessage(Guid NotificationId, string Title, string Body, bool Urgent, string Url);

public interface IPushSender
{
    Task<PushOutcome> SendAsync(PushSubscription subscription, PushMessage message, CancellationToken ct);
}

public interface ISmsSender
{
    Task<bool> SendAsync(string phoneE164, string text, CancellationToken ct);
}

public interface IUserDirectory
{
    Task<string?> GetPhoneAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, string>> GetPhonesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>Photo version per user (for doctors' public profile pictures); users without a photo are absent.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetPhotoVersionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}

public static class Roles
{
    public const string Patient = "Patient";
    public const string Doctor = "Doctor";
    public const string Assistant = "Assistant";
    public const string OrgAdmin = OrganizationMember.AdminRole;
    public const string PlatformAdmin = "PlatformAdmin";
}
