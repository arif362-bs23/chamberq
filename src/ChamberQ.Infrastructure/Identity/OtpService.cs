using System.Security.Cryptography;
using System.Text;
using ChamberQ.Application.Abstractions;
using ChamberQ.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChamberQ.Infrastructure.Identity;

public sealed class SecurityOptions
{
    /// <summary>Base64 secret (at least 32 bytes) for HMACs of phone numbers and codes. Never commit it.</summary>
    public string HashingKey { get; set; } = string.Empty;
}

/// <summary>
/// Phone sign-in codes. Six digits from a CSPRNG, stored only as HMACs, valid 5 minutes,
/// 5 guesses per code, 3 codes per phone per 15 minutes. Callers always answer the same way,
/// so the endpoint cannot be used to discover which numbers are registered.
/// </summary>
public sealed class OtpService(AppDbContext db, ISmsSender sms, IOptions<SecurityOptions> options, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RequestWindow = TimeSpan.FromMinutes(15);
    private const int MaxRequestsPerWindow = 3;
    private const int MaxAttempts = 5;

    public async Task RequestAsync(string phoneE164, string? ip, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var phoneHash = Hash(phoneE164);
        var since = now - RequestWindow;
        var recent = await db.OtpChallenges.CountAsync(c => c.PhoneHash == phoneHash && c.CreatedAt > since, ct);
        if (recent >= MaxRequestsPerWindow)
        {
            return;
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        db.OtpChallenges.Add(new OtpChallenge
        {
            PhoneHash = phoneHash,
            CodeHash = Hash($"{phoneE164}:{code}"),
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
            RequestedIp = ip,
        });
        await db.SaveChangesAsync(ct);
        await sms.SendAsync(phoneE164, $"Your ChamberQ code is {code}. It expires in 5 minutes. Do not share it.", ct);
    }

    public async Task<bool> VerifyAsync(string phoneE164, string code, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var phoneHash = Hash(phoneE164);
        var challenge = await db.OtpChallenges.AsNoTracking()
            .Where(c => c.PhoneHash == phoneHash && c.ConsumedAt == null && c.ExpiresAt > now)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new { c.Id, c.CodeHash })
            .FirstOrDefaultAsync(ct);
        if (challenge is null)
        {
            return false;
        }

        // Each guess claims one attempt in a single UPDATE, so parallel requests can't all slip under the limit.
        var claimed = await db.OtpChallenges
            .Where(c => c.Id == challenge.Id && c.ConsumedAt == null && c.Attempts < MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Attempts, c => c.Attempts + 1), ct);
        if (claimed == 0 || !CryptographicOperations.FixedTimeEquals(challenge.CodeHash, Hash($"{phoneE164}:{code}")))
        {
            return false;
        }

        // Only one request can consume the code, even if the right code arrives twice at once.
        var consumed = await db.OtpChallenges
            .Where(c => c.Id == challenge.Id && c.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAt, now), ct);
        return consumed == 1;
    }

    private byte[] Hash(string value) =>
        HMACSHA256.HashData(Convert.FromBase64String(options.Value.HashingKey), Encoding.UTF8.GetBytes(value));
}

public sealed class UserDirectory(AppDbContext db) : IUserDirectory
{
    public Task<string?> GetPhoneAsync(Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.PhoneNumber).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetPhotoVersionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        await db.UserPhotos.AsNoTracking().Where(p => userIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.UpdatedAt.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture), ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetPhonesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id) && u.PhoneNumber != null)
            .ToDictionaryAsync(u => u.Id, u => u.PhoneNumber!, ct);
}
