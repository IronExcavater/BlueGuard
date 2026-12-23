# Captures the settings window and tray menu in every language that has a listing in store/listings, as the
# raw material for build/store_listings.py. Builds and registers the Debug package, then runs its
# --store-capture mode once per language; a settings window shows for a few seconds each time.
#
#   ./build/Capture-StoreScreens.ps1               every language
#   ./build/Capture-StoreScreens.ps1 ar-sa,de-de   some
#   ./build/Capture-StoreScreens.ps1 -NoBuild      with the build that's already registered
param(
    [string[]] $Languages,
    [switch] $NoBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$Languages = $Languages -split "," # pwsh -File passes a list as one string
if (-not $Languages) { $Languages = (Get-ChildItem (Join-Path $root "store/listings/*.toml")).BaseName }

# Registering closes a running development build, so it's started again at the end.
$wasRunning = [bool](Get-Process BlueGuard -ErrorAction SilentlyContinue)
if (-not $NoBuild) { & (Join-Path $PSScriptRoot "Start-Dev.ps1") -NoLaunch }
$package = Get-AppxPackage NiclasRogulski.BlueGuard
$exe = Join-Path $package.InstallLocation "BlueGuard.exe"

try {
    foreach ($language in $Languages) {
        $out = Join-Path $root "artifacts/store/captures/$language"
        Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
        New-Item $out -ItemType Directory | Out-Null
        # Started inside the package, for its identity; that gives no process to wait on, so it's found by its
        # command line. The app's languages share the listings' codes, whatever their case.
        Invoke-CommandInDesktopPackage -PackageFamilyName $package.PackageFamilyName -AppId App -Command $exe `
            -Args "--store-capture $language `"$out`"" -PreventBreakaway
        $deadline = (Get-Date).AddSeconds(30)
        do {
            Start-Sleep -Milliseconds 300
            $running = Get-Process BlueGuard -ErrorAction SilentlyContinue | Where-Object CommandLine -Like "*--store-capture*"
            if ((Get-Date) -gt $deadline) {
                $running | Stop-Process -Force
                throw "Capturing $language timed out"
            }
        } while ($running -or -not (Get-ChildItem $out))
        if (Test-Path "$out/error.txt") { throw "Capturing $language failed: $(Get-Content "$out/error.txt" -Raw)" }
        Write-Host "captured $language"
    }
}
finally {
    if ($wasRunning -and -not (Get-Process BlueGuard -ErrorAction SilentlyContinue)) {
        Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!App"
    }
}
