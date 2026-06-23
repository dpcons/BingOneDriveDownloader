using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace BingOneDriveDownloader;

/// <summary>Uploads and lists files in a OneDrive folder using the Microsoft Graph REST API.</summary>
public sealed class OneDriveService
{
    private const string GraphBase = "https://graph.microsoft.com/v1.0";

    private readonly HttpClient _http;
    private readonly string _accessToken;

    public OneDriveService(HttpClient http, string accessToken)
    {
        _http = http;
        _accessToken = accessToken;
    }

    private HttpRequestMessage Request(HttpMethod method, string url)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        return req;
    }

    /// <summary>
    /// Returns the set of file names already present in the destination folder.
    /// An empty set is returned if the folder does not yet exist.
    /// </summary>
    public async Task<HashSet<string>> ListExistingFileNamesAsync(string folder, CancellationToken ct)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var encoded = EncodePath(folder);
        var url = $"{GraphBase}/me/drive/root:/{encoded}:/children?$select=name&$top=200";

        while (!string.IsNullOrEmpty(url))
        {
            using var req = Request(HttpMethod.Get, url);
            using var res = await _http.SendAsync(req, ct);

            if (res.StatusCode == HttpStatusCode.NotFound)
                return names; // folder not created yet

            await EnsureSuccessAsync(res, "list children", ct);

            var page = await res.Content.ReadFromJsonAsync<DriveChildren>(cancellationToken: ct);
            if (page?.Value is { } items)
                foreach (var item in items)
                    if (!string.IsNullOrEmpty(item.Name))
                        names.Add(item.Name);

            url = page?.NextLink ?? "";
        }

        return names;
    }

    /// <summary>Uploads (creating or replacing) a small file under the destination folder. Parent folders are created automatically.</summary>
    public async Task UploadAsync(string folder, string fileName, byte[] content, CancellationToken ct)
    {
        var encoded = $"{EncodePath(folder)}/{Uri.EscapeDataString(fileName)}";
        var url = $"{GraphBase}/me/drive/root:/{encoded}:/content";

        using var req = Request(HttpMethod.Put, url);
        req.Content = new ByteArrayContent(content);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        using var res = await _http.SendAsync(req, ct);
        await EnsureSuccessAsync(res, $"upload '{fileName}'", ct);
    }

    private static string EncodePath(string folder)
        => string.Join('/', folder
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Uri.EscapeDataString));

    private static async Task EnsureSuccessAsync(HttpResponseMessage res, string action, CancellationToken ct)
    {
        if (res.IsSuccessStatusCode) return;
        var body = await res.Content.ReadAsStringAsync(ct);
        throw new HttpRequestException($"Graph {action} failed ({(int)res.StatusCode} {res.StatusCode}): {body}");
    }

    private sealed class DriveChildren
    {
        [JsonPropertyName("value")]
        public List<DriveItem>? Value { get; set; }

        [JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; set; }
    }

    private sealed class DriveItem
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }
}
