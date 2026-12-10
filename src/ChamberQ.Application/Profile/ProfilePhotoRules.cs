namespace ChamberQ.Application.Profile;

/// <summary>
/// Upload rules for profile photos. The type is decided from the file's own bytes, never from its
/// name or the browser's Content-Type, and only three image formats are accepted.
/// </summary>
public static class ProfilePhotoRules
{
    public const int MaxBytes = 512 * 1024;

    private static ReadOnlySpan<byte> Jpeg => [0xFF, 0xD8, 0xFF];
    private static ReadOnlySpan<byte> Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <returns>"image/jpeg", "image/png" or "image/webp"; null for anything else.</returns>
    public static string? DetectContentType(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Jpeg))
        {
            return "image/jpeg";
        }

        if (data.StartsWith(Png))
        {
            return "image/png";
        }

        // RIFF....WEBP
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
