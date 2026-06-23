# BingOneDriveDownloader

A .NET 10 console application that fetches **all available Bing daily images** across many
markets within a configurable lookback window and uploads the new ones to a folder in your
**personal OneDrive** via the Microsoft Graph API. Designed to run unattended as an
**Azure WebJob**, scheduled daily.

It reproduces the file-naming convention of the original `BingWallpaper` tool, e.g.
`Fujisan_EN-US6479372200.jpg`. The same photo published on different national portals shares
the image name but gets a different market code and identifier (`Fujisan_FR-CA…`,
`Fujisan_ROW…`), so deduplication is performed on the **market-independent image name** — each
distinct photo is stored only once (like the original `PreventDuplicates`, but smarter).

---

## How it works

1. Calls `https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=8&mkt={market}` for each
   configured market. Bing exposes only the **last ~8 days** per market, but different markets
   feature different images, so iterating markets yields many distinct images per day.
2. Derives the file name from each image's `urlbase`
   (`/th?id=OHR.Fujisan_EN-US6479372200` → `Fujisan_EN-US6479372200.jpg`) and builds the
   download URL `https://www.bing.com{urlbase}_{resolution}.jpg`.
3. Filters images whose end date is within `Bing:LookbackDays`.
4. Deduplicates by **image name** (the part before `_<MARKET><identifier>`), so the same photo
   from different national portals counts as one image.
5. Lists the destination OneDrive folder, derives the same image key from the existing file
   names, and uploads only the images that are genuinely **new**.

---

## Authentication (personal Microsoft account)

Personal OneDrive does **not** support app-only (client-credentials) authentication, so the app
uses **delegated** auth with MSAL:

- You sign in **once interactively** with `--login` (device-code flow).
- MSAL stores a refresh token in a persistent file token cache.
- Every later run calls `AcquireTokenSilent`, refreshing the token automatically — no user
  interaction required.

### 1. Register an app

1. Go to **Azure Portal → Microsoft Entra ID → App registrations → New registration**.
2. Name: `BingOneDriveDownloader`.
3. **Supported account types**: *Personal Microsoft accounts only* (or *Accounts in any org
   directory and personal Microsoft accounts*).
4. Leave redirect URI empty (device-code flow needs none). Register.
5. Copy the **Application (client) ID**.
6. **Authentication → Advanced settings → Allow public client flows → Yes.** Save.
7. **API permissions → Add a permission → Microsoft Graph → Delegated permissions →**
   add `Files.ReadWrite` and `offline_access`. (No admin consent needed for a personal account.)

### 2. Configure

Edit `appsettings.json` (or set environment variables / App Service settings):

```json
{
  "Bing":      { "LookbackDays": 8, "Resolution": "1920x1080", "Markets": [ "en-US", "..." ] },
  "OneDrive":  { "DestinationFolder": "Immagini/BingDownload/Images" },
  "Auth":      { "ClientId": "<your-client-id>", "TenantId": "consumers" }
}
```

Every setting can be overridden with environment variables using `__` (double underscore):
`Auth__ClientId`, `Bing__LookbackDays`, `OneDrive__DestinationFolder`, `Auth__TokenCachePath`, …

---

## Run locally

```powershell
# One-time interactive sign-in (seeds the token cache)
dotnet run -c Release -- --login

# Preview which images would be downloaded (no auth, no upload)
dotnet run -c Release -- --list

# Normal run: download new images and upload to OneDrive
dotnet run -c Release
```

`--login` prints a code and a URL (https://microsoft.com/devicelogin). After you sign in, the
token cache is written (path is printed). Subsequent normal runs are fully unattended.

---

## Deploy as an Azure WebJob

A WebJob runs inside an **Azure App Service** (Windows). The App Service `%HOME%\data` folder is
**persistent**, which is where the token cache lives so silent refresh keeps working.

### 1. Publish

The included `publish.ps1` script produces a ready-to-deploy WebJob package:

```powershell
.\publish.ps1
```

It performs a **self-contained win-x64** publish (no .NET runtime required on the App Service),
adds a `run.cmd` entry point, and creates `BingOneDriveDownloader-webjob.zip`.

Optional parameters:

```powershell
.\publish.ps1 -Configuration Release -Runtime win-x64 `
              -PublishDir .\publish -OutputZip .\BingOneDriveDownloader-webjob.zip
```

If you prefer a framework-dependent build (smaller zip, but the App Service must have the
.NET 10 runtime installed), run `dotnet publish -c Release -o publish` manually instead.

### 2. Seed the token cache for Azure

The WebJob can't sign in interactively, so seed the cache first, then deploy it:

1. Run `--login` locally to produce `msalcache.bin` (path printed by the command).
2. In the Azure Portal open **App Service → Advanced Tools (Kudu) → Debug console**.
3. Create `D:\home\data\bingdownload\` and upload your local `msalcache.bin` into it.
4. In **App Service → Configuration → Application settings** add:
   - `Auth__TokenCachePath = D:\home\data\bingdownload\msalcache.bin`
   - `Auth__ClientId = <your-client-id>`
   (Any other setting you want to override can go here too.)

> The app rewrites this file on every silent refresh, so the cache stays valid indefinitely as
> long as the account keeps signing in at least every ~90 days.

### 3. Deploy the WebJob

Upload `BingOneDriveDownloader-webjob.zip` (produced by `publish.ps1`) via
**App Service → WebJobs → Add**:
- Name: `BingOneDriveDownloader`
- File: the zip
- Type: **Triggered**
- Scale: **Single Instance**

### 4. Schedule it daily

Two options:

- **Bundled CRON (`settings.job`)** — already set to `0 0 7 * * *` (07:00 daily). Requires the
  App Service to be **Always On** (Basic tier or higher). Edit the CRON to change the time.
- **Azure Portal schedule** — when adding the WebJob choose *Triggered → Scheduled* and set the
  recurrence in the portal instead.

Run logs are visible under **WebJobs → (select job) → Logs**.

---

## Configuration reference

| Setting                      | Default                          | Description                                            |
|------------------------------|----------------------------------|--------------------------------------------------------|
| `Bing:LookbackDays`          | `8`                              | Keep images whose end date is within this many days.   |
| `Bing:Resolution`            | `1920x1080`                      | Image resolution suffix (`1920x1080`, `UHD`, …).       |
| `Bing:RequestDelayMs`        | `250`                            | Delay between network calls (throttling-friendly).     |
| `Bing:Markets`               | 17 markets                       | Bing markets to enumerate.                             |
| `OneDrive:DestinationFolder` | `Immagini/BingDownload/Images`   | Folder under the OneDrive root (auto-created).         |
| `Auth:ClientId`              | *(required)*                     | App registration client ID.                            |
| `Auth:TenantId`              | `consumers`                      | Use `consumers` for personal Microsoft accounts.       |
| `Auth:TokenCachePath`        | `%HOME%\data\bingdownload\…`     | Persistent MSAL token-cache file path.                 |

## Exit codes

| Code | Meaning                                              |
|------|------------------------------------------------------|
| `0`  | Success (including "nothing new to upload").         |
| `1`  | Fatal error, or every attempted upload failed.       |
| `2`  | `Auth:ClientId` not configured.                      |
| `130`| Cancelled (Ctrl+C).                                  |
