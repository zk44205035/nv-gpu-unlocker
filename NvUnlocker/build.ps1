# One-click build script (requires .NET 8 SDK)
# Usage: powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot

Write-Host "=== Locate .NET SDK ===" -ForegroundColor Cyan
$candidates = @()
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnetCmd) { $candidates += $dotnetCmd.Source }
if (Test-Path 'D:\dotnet\dotnet.exe') { $candidates += 'D:\dotnet\dotnet.exe' }

$dotnet = $null
foreach ($cand in $candidates) {
    $sdks = & $cand --list-sdks 2>$null
    if ($LASTEXITCODE -eq 0 -and $sdks) { $dotnet = $cand; break }
}
if (-not $dotnet) {
    Write-Host "No .NET 8 SDK found. Install one first: https://dotnet.microsoft.com/download/dotnet/8.0" -ForegroundColor Red
    exit 1
}
if ($dotnet -eq 'D:\dotnet\dotnet.exe') {
    $env:DOTNET_ROOT = 'D:\dotnet'
    $env:PATH = "D:\dotnet;$env:PATH"
    Write-Host "Using SDK at D:\dotnet"
}
& $dotnet --list-sdks

Write-Host "`n=== Restore ===" -ForegroundColor Cyan
& $dotnet restore .\NvUnlocker.csproj
if ($LASTEXITCODE -ne 0) { Write-Host "Restore failed" -ForegroundColor Red; exit 1 }

Write-Host "`n=== Publish (single-file, self-contained win-x64) ===" -ForegroundColor Cyan
& $dotnet publish .\NvUnlocker.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o .\publish
if ($LASTEXITCODE -ne 0) { Write-Host "Publish failed" -ForegroundColor Red; exit 1 }

Write-Host "`n=== Done ===" -ForegroundColor Green
Write-Host "EXE: $PWD\publish\NvUnlocker.exe"
Write-Host "Distribute the whole publish folder (Assets must sit next to the exe)."
