# Builds BlueGuard and runs it as a registered development package, like Visual Studio's deploy (F5)
# but from any terminal or editor. Needs Windows Developer Mode.
#
#   ./build/Start-Dev.ps1             build, register, launch
#   ./build/Start-Dev.ps1 -NoBuild    re-register and launch the last build
param(
    [ValidateSet("x64", "ARM64")]
    [string] $Platform = $(if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { "ARM64" } else { "x64" }),
    [ValidateSet("Debug", "Release")]
    [string] $Configuration = "Debug",
    [switch] $NoBuild,
    [switch] $NoLaunch
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$rid = if ($Platform -eq "ARM64") { "win-arm64" } else { "win-x64" }

if (-not $NoBuild) {
    dotnet build (Join-Path $root "BlueGuard/BlueGuard.csproj") --configuration $Configuration -p:Platform=$Platform
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
}

# The build lists every packaged file in its recipe; lay them out as the package would.
$out = Join-Path $root "artifacts/bin/BlueGuard/$($Configuration.ToLower())_$rid"
$recipe = Get-Content (Join-Path $out "BlueGuard.build.appxrecipe") -Raw
$layout = Join-Path $out "AppX"
$files = [regex]::Matches($recipe, '<AppxPackagedFile Include="([^"]+)">\s*<PackagePath>([^<]+)</PackagePath>') |
    ForEach-Object { [pscustomobject]@{ Source = $_.Groups[1].Value; Path = $_.Groups[2].Value } }
# A running development instance holds its files open.
Get-Process BlueGuard -ErrorAction SilentlyContinue | Where-Object Path -Like "$layout\*" | Stop-Process -Force
Start-Sleep -Milliseconds 500
$copied = 0
foreach ($file in $files) {
    $destination = Join-Path $layout $file.Path
    $source = Get-Item $file.Source
    $existing = Get-Item $destination -ErrorAction SilentlyContinue
    if ($existing -and $existing.Length -eq $source.Length -and $existing.LastWriteTime -ge $source.LastWriteTime) { continue }
    New-Item (Split-Path $destination) -ItemType Directory -Force | Out-Null
    Copy-Item $source $destination -Force
    $copied++
}
Write-Host "Updated $copied of $($files.Count) files in $layout"

# Re-registering needs a newer version each time; only the layout's copy is bumped, so app data is kept.
$installed = Get-AppxPackage NiclasRogulski.BlueGuard
if ($installed -and ([version] $installed.Version).Major -gt 0) {
    throw "BlueGuard $($installed.Version) from the Store is installed; uninstall it to run a development build."
}
$revision = if ($installed) { ([version] $installed.Version).Revision + 1 } else { 1 }
$manifestSource = [regex]::Match($recipe, '<AppXManifest Include="([^"]+)"').Groups[1].Value
$manifest = Join-Path $layout "AppxManifest.xml"
(Get-Content $manifestSource -Raw) -replace '(<Identity[^>]*?Version=")[^"]+"', "`${1}0.0.0.$revision`"" |
    Set-Content $manifest -NoNewline -Encoding utf8

Add-AppxPackage -Register $manifest -ForceApplicationShutdown
$package = Get-AppxPackage NiclasRogulski.BlueGuard
Write-Host "Registered $($package.PackageFullName)"

if (-not $NoLaunch) {
    Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!App"
}
