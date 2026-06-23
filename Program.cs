using Microsoft.Extensions.Configuration;
using BingOneDriveDownloader;

// ---------------------------------------------------------------------------
// BingOneDriveDownloader
//   default : silently acquire a token, fetch recent Bing images across markets
//             and upload new ones to the configured OneDrive folder.
//   --login : one-time interactive device-code sign-in to seed the token cache.
// ---------------------------------------------------------------------------

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddEnvironmentVariables()                 // overrides via App Service settings (e.g. Bing__LookbackDays)
    .Build();

var options = config.Get<AppOptions>() ?? new AppOptions();

if (!args.Any(a => string.Equals(a, "--list", StringComparison.OrdinalIgnoreCase)) &&
    (string.IsNullOrWhiteSpace(options.Auth.ClientId) ||
     options.Auth.ClientId.StartsWith("REPLACE", StringComparison.OrdinalIgnoreCase)))
{
    Console.Error.WriteLine("ERROR: Auth:ClientId is not configured. Set it in appsettings.json or the Auth__ClientId app setting.");
    return 2;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var auth = new AuthService(options.Auth);
var isLogin = args.Any(a => string.Equals(a, "--login", StringComparison.OrdinalIgnoreCase));
var isList = args.Any(a => string.Equals(a, "--list", StringComparison.OrdinalIgnoreCase));

try
{
    if (isList)
    {
        using var listHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        listHttp.DefaultRequestHeaders.UserAgent.ParseAdd("BingOneDriveDownloader/1.0");
        var listImages = await new BingImageService(listHttp, options.Bing).GetImagesAsync(cts.Token);
        Console.WriteLine($"Found {listImages.Count} distinct image(s) within the lookback window:");
        foreach (var img in listImages)
            Console.WriteLine($"  {img.EndDate}  {img.FileName}  ({img.Title})");
        return 0;
    }

    if (isLogin)
    {
        Console.WriteLine("Starting interactive device-code sign-in...");
        var result = await auth.SignInWithDeviceCodeAsync(cts.Token);
        Console.WriteLine($"Signed in as {result.Account?.Username}. Token cache written to:");
        Console.WriteLine($"  {auth.CachePath}");
        return 0;
    }

    return await RunAsync(options, auth, cts.Token);
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled.");
    return 130;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"FATAL: {ex.Message}");
    return 1;
}

static async Task<int> RunAsync(AppOptions options, AuthService auth, CancellationToken ct)
{
    Console.WriteLine($"[{DateTimeOffset.Now:u}] BingOneDriveDownloader starting.");
    Console.WriteLine($"  Markets       : {options.Bing.Markets.Count}");
    Console.WriteLine($"  LookbackDays  : {options.Bing.LookbackDays}");
    Console.WriteLine($"  Destination   : {options.OneDrive.DestinationFolder}");

    var token = await auth.AcquireTokenSilentAsync(ct);
    Console.WriteLine($"  Authenticated : {token.Account?.Username}");

    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("BingOneDriveDownloader/1.0");

    var bing = new BingImageService(http, options.Bing);
    var drive = new OneDriveService(http, token.AccessToken);

    var existingNames = await drive.ListExistingFileNamesAsync(options.OneDrive.DestinationFolder, ct);
    // Compare by market-independent image key so the same photo from a different national portal
    // (different file name) is recognised as already present.
    var existingKeys = existingNames.Select(ImageNaming.GetImageKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
    Console.WriteLine($"  Existing files: {existingNames.Count} ({existingKeys.Count} distinct images)");

    var images = await bing.GetImagesAsync(ct);
    Console.WriteLine($"  Found {images.Count} distinct image(s) within the lookback window.");

    int uploaded = 0, skipped = 0, failed = 0;

    foreach (var image in images)
    {
        ct.ThrowIfCancellationRequested();

        if (existingKeys.Contains(image.ImageKey))
        {
            skipped++;
            continue;
        }

        try
        {
            var bytes = await bing.DownloadAsync(image, ct);
            await drive.UploadAsync(options.OneDrive.DestinationFolder, image.FileName, bytes, ct);
            existingKeys.Add(image.ImageKey);
            uploaded++;
            Console.WriteLine($"  + {image.FileName} ({bytes.Length / 1024} KB) [{image.EndDate}] {image.Title}");
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine($"  ! {image.FileName} failed: {ex.Message}");
        }

        if (options.Bing.RequestDelayMs > 0)
            await Task.Delay(options.Bing.RequestDelayMs, ct);
    }

    Console.WriteLine($"[{DateTimeOffset.Now:u}] Done. Uploaded {uploaded}, skipped {skipped}, failed {failed}.");
    return failed > 0 && uploaded == 0 ? 1 : 0;
}
