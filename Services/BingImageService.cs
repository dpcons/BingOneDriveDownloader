using System.Net.Http.Json;

namespace BingOneDriveDownloader;

/// <summary>
/// Enumerates Bing daily images across the configured markets and within the lookback window,
/// reproducing the naming convention used by the original BingWallpaper tool.
/// </summary>
public sealed class BingImageService
{
    private const string ApiBase = "https://www.bing.com/HPImageArchive.aspx";
    private const string Host = "https://www.bing.com";
    private const string IdPrefix = "/th?id=OHR.";
    private const int MaxImagesPerRequest = 8; // Bing caps n at 8.

    private readonly HttpClient _http;
    private readonly BingOptions _options;

    public BingImageService(HttpClient http, BingOptions options)
    {
        _http = http;
        _options = options;
    }

    /// <summary>
    /// Returns the distinct set of images available across all markets whose end date is within
    /// the configured lookback window. Deduplicated by file name.
    /// </summary>
    public async Task<IReadOnlyList<BingImageItem>> GetImagesAsync(CancellationToken ct)
    {
        var minDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-Math.Max(0, _options.LookbackDays));
        var n = Math.Clamp(_options.LookbackDays + 1, 1, MaxImagesPerRequest);
        // Deduplicate by market-independent image key: the same photo from different national
        // portals shares the image name but differs in market code + identifier.
        var byKey = new Dictionary<string, BingImageItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var market in _options.Markets.Where(m => !string.IsNullOrWhiteSpace(m)))
        {
            BingApiResponse? response;
            try
            {
                var url = $"{ApiBase}?format=js&idx=0&n={n}&mkt={Uri.EscapeDataString(market.Trim())}";
                response = await _http.GetFromJsonAsync<BingApiResponse>(url, ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  [warn] market '{market}' failed: {ex.Message}");
                continue;
            }

            if (response is null) continue;

            foreach (var image in response.Images)
            {
                var item = ToItem(image);
                if (item is null) continue;
                if (item.EndDate < minDate) continue;
                byKey.TryAdd(item.ImageKey, item);
            }

            if (_options.RequestDelayMs > 0)
                await Task.Delay(_options.RequestDelayMs, ct);
        }

        return byKey.Values
            .OrderByDescending(i => i.EndDate)
            .ThenBy(i => i.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Downloads the raw image bytes for the given item.</summary>
    public async Task<byte[]> DownloadAsync(BingImageItem item, CancellationToken ct)
        => await _http.GetByteArrayAsync(item.DownloadUrl, ct);

    /// <summary>
    /// Converts a raw Bing image into a work item, e.g.
    /// urlbase "/th?id=OHR.Fujisan_EN-US6479372200" -> name "Fujisan_EN-US6479372200.jpg"
    /// and download URL "https://www.bing.com/th?id=OHR.Fujisan_EN-US6479372200_1920x1080.jpg".
    /// </summary>
    private BingImageItem? ToItem(BingImage image)
    {
        if (string.IsNullOrWhiteSpace(image.UrlBase)) return null;
        if (image.EndDateParsed is not { } endDate) return null;

        var name = image.UrlBase.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase)
            ? image.UrlBase[IdPrefix.Length..]
            : image.UrlBase.TrimStart('/');

        name = SanitizeFileName(name);
        if (string.IsNullOrWhiteSpace(name)) return null;

        var downloadUrl = $"{Host}{image.UrlBase}_{_options.Resolution}.jpg";
        return new BingImageItem($"{name}.jpg", ImageNaming.GetImageKey(name), downloadUrl, endDate, image.Title);
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }
}
