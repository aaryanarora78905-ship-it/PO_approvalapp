using System.Text.RegularExpressions;

namespace POApprovalAPI.Services;

/// <summary>
/// Product-based HSN descriptions for GSTR-1 table 12 (max 30 characters).
/// Uses the company's own product names from the working sheet rather than generic GST tariff text,
/// and falls back to the ERP Commodity name for any other HSN. User edits in HsnOverrideService take priority.
/// </summary>
public static class HsnDescriptions
{
    public const int MaxLength = 30;

    private static readonly Dictionary<string, string> ByHsn = new(StringComparer.Ordinal)
    {
        ["39159029"] = "PP Wastage/Scrap",
        ["39199090"] = "PP TAPE",
        ["39201019"] = "LD/LLDPE FILM",
        ["392310"] = "LD/LLDPE BAGS",
        ["39232999"] = "FIBC Bag",
        ["39235090"] = "B-LOCK",
        ["39269080"] = "PP Woven Fabrics",
        ["44152000"] = "WOODEN PALLETS",
        ["540239"] = "POLYSTER YARN",
        ["540263"] = "FILLER CORD",
        ["54026930"] = "PP FABRILLATED YARN",
        ["56039400"] = "NON WOVEN FABRIC",
        ["58079010"] = "Tyvek Labels",
        ["63053200"] = "FIBC Bag",
        ["73063090"] = "MS PIPE",
        ["73181600"] = "Stores & Spares",
        ["84529099"] = "Stitching Spares",
        ["998852"] = "Job Work Income",
    };

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Brackets = new(@"\s*\([^)]*\)", RegexOptions.Compiled);

    public static string For(string hsn, string fallbackName)
    {
        var digits = new string((hsn ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length > 0 && ByHsn.TryGetValue(digits, out var text))
            return Shorten(text);
        return Shorten(fallbackName);
    }

    /// <summary>Single-spaced, ≤30 chars; drops bracketed text first and cuts on a word boundary.</summary>
    public static string Shorten(string? text)
    {
        var s = Spaces.Replace((text ?? "").Trim(), " ");
        if (s.Length <= MaxLength) return s;
        var noBrackets = Spaces.Replace(Brackets.Replace(s, ""), " ").Trim();
        if (noBrackets.Length > 0) s = noBrackets;
        if (s.Length <= MaxLength) return s;
        var cut = s[..(MaxLength + 1)];
        var space = cut.LastIndexOf(' ');
        s = space >= MaxLength / 2 ? cut[..space] : s[..MaxLength];
        return s.TrimEnd(' ', '-', ',', '/', '&', '.', '(');
    }
}
