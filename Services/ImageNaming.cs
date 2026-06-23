using System.Text.RegularExpressions;

namespace BingOneDriveDownloader;

/// <summary>
/// Helpers for the Bing image naming convention.
/// Bing file names look like <c>&lt;ImageName&gt;_&lt;MARKET&gt;&lt;identifier&gt;.jpg</c>, e.g.
/// <c>Fujisan_EN-US6479372200.jpg</c>. The same photo published on different national portals
/// keeps the same <c>&lt;ImageName&gt;</c> but gets a different market code (EN-US, FR-CA, ROW…)
/// and a per-country numeric identifier. Therefore the real discriminator for "is this the same
/// image?" is <c>&lt;ImageName&gt;</c> alone.
/// </summary>
public static partial class ImageNaming
{
    // Matches the trailing "_<MARKET><digits>" suffix, where MARKET is either "XX-YY" or a
    // 3-4 letter code such as "ROW".
    [GeneratedRegex(@"_(?:[A-Za-z]{2}-[A-Za-z]{2}|[A-Za-z]{3,4})\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex MarketSuffixRegex();

    /// <summary>
    /// Returns the market-independent image key used for deduplication, e.g.
    /// "Fujisan_EN-US6479372200.jpg" -> "fujisan". Accepts either a full file name (with or
    /// without extension) or a raw urlbase name.
    /// </summary>
    public static string GetImageKey(string fileNameOrName)
    {
        if (string.IsNullOrWhiteSpace(fileNameOrName))
            return string.Empty;

        var name = Path.GetFileNameWithoutExtension(fileNameOrName.Trim());
        var match = MarketSuffixRegex().Match(name);
        var baseName = match.Success ? name[..match.Index] : name;
        return baseName.ToLowerInvariant();
    }
}
