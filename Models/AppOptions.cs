namespace BingOneDriveDownloader;

/// <summary>Strongly-typed application configuration bound from appsettings.json / environment variables.</summary>
public sealed class AppOptions
{
    public BingOptions Bing { get; set; } = new();
    public OneDriveOptions OneDrive { get; set; } = new();
    public AuthOptions Auth { get; set; } = new();
}

public sealed class BingOptions
{
    /// <summary>How many days back to keep images for (Bing serves the last ~8 days per market).</summary>
    public int LookbackDays { get; set; } = 8;

    /// <summary>Requested image resolution suffix, e.g. 1920x1080 or UHD.</summary>
    public string Resolution { get; set; } = "1920x1080";

    /// <summary>Delay between Bing/Graph network calls to stay polite and avoid throttling.</summary>
    public int RequestDelayMs { get; set; } = 250;

    /// <summary>Bing markets to enumerate. Each market exposes its own set of daily images.</summary>
    public List<string> Markets { get; set; } = new();
}

public sealed class OneDriveOptions
{
    /// <summary>Destination folder relative to the OneDrive root, e.g. Immagini/BingDownload/Images.</summary>
    public string DestinationFolder { get; set; } = "Immagini/BingDownload/Images";
}

public sealed class AuthOptions
{
    /// <summary>Application (client) ID of the Azure AD app registration.</summary>
    public string ClientId { get; set; } = "";

    /// <summary>Authority audience. Use "consumers" for personal Microsoft accounts.</summary>
    public string TenantId { get; set; } = "consumers";

    /// <summary>Delegated scopes requested from Microsoft Graph.</summary>
    public List<string> Scopes { get; set; } = new() { "Files.ReadWrite", "offline_access" };

    /// <summary>
    /// Path to the persisted MSAL token cache. When empty, a default under the app data folder is used.
    /// In Azure App Service set this to a path under %HOME%\data (e.g. D:\home\data\bingdownload\msalcache.bin)
    /// so the cache survives restarts and silent token refresh keeps working.
    /// </summary>
    public string TokenCachePath { get; set; } = "";
}
