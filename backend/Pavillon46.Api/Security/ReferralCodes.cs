using System.Text.RegularExpressions;

namespace Pavillon46.Api.Security;

/// <summary>
/// Members' referral codes: "P46-" and a few characters ("P46-7KQ"). Codes made before December
/// 2026 started "PAV-"; they keep their characters and read as the same code, in any case, so a
/// code already shared ("PAV-7KQ", "pav-7kq") keeps working forever.
/// </summary>
/// <remarks>
/// Stored codes are renamed lazily rather than in one pass at boot: the member and applicant
/// stores hand every code out in its P46- form (<see cref="Canonical"/>), and the next save of
/// that row, for whatever reason, writes it so. Nothing is written just to rename, so the rename
/// cannot race a member's own save on Azure Table Storage (whose plain upserts replace the whole
/// row) or the JSONL fallback, and a deploy cannot half-finish it. Lookups and the uniqueness
/// check of a new code compare codes by <see cref="Same"/>, which ignores the prefix, so a new
/// P46- code can never take the characters of an old PAV- one.
/// </remarks>
public static partial class ReferralCodes
{
    public const string Prefix = "P46-";
    public const string LegacyPrefix = "PAV-";

    /// <summary>
    /// "P46-" and the characters, upper-cased, for a P46- or PAV- code ("pav-7kq" → "P46-7KQ");
    /// anything else trimmed but otherwise unchanged; "" for nothing.
    /// </summary>
    public static string Canonical(string? code)
    {
        var c = (code ?? "").Trim();
        if (c.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            return Prefix + c[Prefix.Length..].ToUpperInvariant();
        if (c.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase))
            return Prefix + c[LegacyPrefix.Length..].ToUpperInvariant();
        return c;
    }

    [GeneratedRegex(@"\bPAV-([A-Z0-9]{3,8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Legacy();

    /// <summary>A text with its old codes as they are written now ("who has pav-7kq" → "who has P46-7kq").</summary>
    public static string InText(string text) => Legacy().Replace(text, Prefix + "$1");

    /// <summary>
    /// Whether two codes are the same code: the same characters after "P46-" or "PAV-", in any
    /// case. A code typed without its prefix ("7KQ") is not a match.
    /// </summary>
    public static bool Same(string? a, string? b)
    {
        var x = Canonical(a).ToUpperInvariant();
        return x.Length > 0 && string.Equals(x, Canonical(b).ToUpperInvariant(), StringComparison.Ordinal);
    }
}
