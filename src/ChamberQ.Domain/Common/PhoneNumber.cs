using System.Text.RegularExpressions;

namespace ChamberQ.Domain.Common;

/// <summary>Normalises phone input to E.164. Bangladeshi mobile formats are accepted without the country code.</summary>
public static partial class PhoneNumber
{
    public static bool TryNormalize(string? input, out string e164)
    {
        e164 = string.Empty;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 25)
        {
            return false;
        }

        var compact = Separators().Replace(input.Trim(), string.Empty);
        var bangladesh = BangladeshMobile().Match(compact);
        if (bangladesh.Success)
        {
            e164 = "+880" + bangladesh.Groups["local"].Value;
            return true;
        }

        if (International().IsMatch(compact))
        {
            e164 = compact;
            return true;
        }

        return false;
    }

    [GeneratedRegex(@"[\s\-()]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^(?:\+?880|0)(?<local>1[3-9]\d{8})$")]
    private static partial Regex BangladeshMobile();

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex International();
}
