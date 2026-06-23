using Microsoft.Identity.Client;

namespace BingOneDriveDownloader;

/// <summary>
/// Handles delegated authentication against Microsoft Graph for a personal Microsoft account.
/// A persistent file-based MSAL token cache stores the refresh token so that, after a one-time
/// interactive device-code sign-in, every later run can acquire a token silently and unattended.
/// </summary>
public sealed class AuthService
{
    private readonly AuthOptions _options;
    private readonly string _cachePath;
    private readonly IPublicClientApplication _app;
    private static readonly object CacheLock = new();

    public AuthService(AuthOptions options)
    {
        _options = options;
        _cachePath = ResolveCachePath(options.TokenCachePath);

        var authority = $"https://login.microsoftonline.com/{(string.IsNullOrWhiteSpace(options.TenantId) ? "consumers" : options.TenantId)}";

        _app = PublicClientApplicationBuilder
            .Create(options.ClientId)
            .WithAuthority(authority)
            .WithDefaultRedirectUri()
            .Build();

        RegisterTokenCache(_app.UserTokenCache);
    }

    /// <summary>Scopes excluding reserved ones (offline_access/openid/profile are added automatically by MSAL).</summary>
    private string[] GraphScopes => _options.Scopes
        .Where(s => !string.Equals(s, "offline_access", StringComparison.OrdinalIgnoreCase)
                 && !string.Equals(s, "openid", StringComparison.OrdinalIgnoreCase)
                 && !string.Equals(s, "profile", StringComparison.OrdinalIgnoreCase))
        .ToArray();

    /// <summary>Interactive device-code sign-in. Run once (e.g. `--login`) to seed the token cache.</summary>
    public async Task<AuthenticationResult> SignInWithDeviceCodeAsync(CancellationToken ct)
    {
        return await _app.AcquireTokenWithDeviceCode(GraphScopes, callback =>
        {
            Console.WriteLine();
            Console.WriteLine(callback.Message);
            Console.WriteLine();
            return Task.CompletedTask;
        }).ExecuteAsync(ct);
    }

    /// <summary>Acquires a token silently from the persisted cache. Throws if no cached account exists.</summary>
    public async Task<AuthenticationResult> AcquireTokenSilentAsync(CancellationToken ct)
    {
        var accounts = await _app.GetAccountsAsync();
        var account = accounts.FirstOrDefault()
            ?? throw new InvalidOperationException(
                "No cached account found. Run the app once with '--login' to perform an interactive sign-in " +
                "and seed the token cache before scheduling it unattended.");

        return await _app.AcquireTokenSilent(GraphScopes, account).ExecuteAsync(ct);
    }

    private void RegisterTokenCache(ITokenCache cache)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);

        cache.SetBeforeAccess(args =>
        {
            lock (CacheLock)
            {
                args.TokenCache.DeserializeMsalV3(
                    File.Exists(_cachePath) ? File.ReadAllBytes(_cachePath) : null);
            }
        });

        cache.SetAfterAccess(args =>
        {
            if (!args.HasStateChanged) return;
            lock (CacheLock)
            {
                File.WriteAllBytes(_cachePath, args.TokenCache.SerializeMsalV3());
            }
        });
    }

    private static string ResolveCachePath(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return Environment.ExpandEnvironmentVariables(configured);

        // Default: %HOME%\data when running in Azure App Service (persistent), otherwise local app data.
        var home = Environment.GetEnvironmentVariable("HOME");
        var baseDir = !string.IsNullOrWhiteSpace(home)
            ? Path.Combine(home, "data", "bingdownload")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BingOneDriveDownloader");

        return Path.Combine(baseDir, "msalcache.bin");
    }

    public string CachePath => _cachePath;
}
