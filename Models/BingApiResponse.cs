using System.Globalization;
using System.Text.Json.Serialization;

namespace BingOneDriveDownloader;

/// <summary>Root object returned by https://www.bing.com/HPImageArchive.aspx?format=js .</summary>
public sealed class BingApiResponse
{
    [JsonPropertyName("images")]
    public List<BingImage> Images { get; set; } = new();
}

public sealed class BingImage
{
    /// <summary>e.g. "/th?id=OHR.Fujisan_EN-US6479372200" (no resolution / extension).</summary>
    [JsonPropertyName("urlbase")]
    public string UrlBase { get; set; } = "";

    /// <summary>Date the image stops being the wallpaper, formatted yyyyMMdd.</summary>
    [JsonPropertyName("enddate")]
    public string EndDate { get; set; } = "";

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("copyright")]
    public string? Copyright { get; set; }

    /// <summary>Parses <see cref="EndDate"/> (yyyyMMdd) into a date, or null if unparseable.</summary>
    public DateOnly? EndDateParsed =>
        DateOnly.TryParseExact(EndDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
}

/// <summary>A single Bing image normalized into a download/upload work item.</summary>
public sealed record BingImageItem(string FileName, string ImageKey, string DownloadUrl, DateOnly EndDate, string? Title);
