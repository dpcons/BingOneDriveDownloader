<#
.SYNOPSIS
    Publishes BingOneDriveDownloader and packages it as an Azure WebJob zip.

.DESCRIPTION
    Produces a self-contained win-x64 build (no .NET runtime required on the App Service),
    adds a run.cmd entry point, and zips everything into a deployable WebJob archive.

    Deploy the resulting zip via: App Service -> WebJobs -> Add
      Name: BingOneDriveDownloader   Type: Triggered   Scale: Single Instance

.EXAMPLE
    .\publish.ps1
    .\publish.ps1 -Runtime win-x64 -OutputZip .\dist\BingOneDriveDownloader-webjob.zip
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime       = "win-x64",
    [string]$PublishDir    = ".\publish",
    [string]$OutputZip     = ".\BingOneDriveDownloader-webjob.zip"
)

$ErrorActionPreference = "Stop"
$projectDir = $PSScriptRoot
Push-Location $projectDir
try {
    Write-Host "==> Cleaning previous output..." -ForegroundColor Cyan
    if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }
    if (Test-Path $OutputZip)  { Remove-Item $OutputZip  -Force }

    Write-Host "==> Publishing ($Configuration, $Runtime, self-contained)..." -ForegroundColor Cyan
    dotnet publish -c $Configuration -r $Runtime --self-contained true `
        -p:PublishSingleFile=false `
        -o $PublishDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

    # Azure WebJob entry point. Runs the default (download + upload) mode.
    $runCmd = "@echo off`r`nBingOneDriveDownloader.exe %*`r`n"
    Set-Content -Path (Join-Path $PublishDir "run.cmd") -Value $runCmd -Encoding ASCII -NoNewline
    Write-Host "==> Added run.cmd entry point." -ForegroundColor Cyan

    Write-Host "==> Creating zip $OutputZip ..." -ForegroundColor Cyan
    Compress-Archive -Path (Join-Path $PublishDir "*") -DestinationPath $OutputZip -Force

    $size = "{0:N1} MB" -f ((Get-Item $OutputZip).Length / 1MB)
    Write-Host ""
    Write-Host "Done. WebJob package: $OutputZip ($size)" -ForegroundColor Green
    Write-Host "Reminder: configure Auth__ClientId and seed the token cache before scheduling." -ForegroundColor Yellow
}
finally {
    Pop-Location
}
