# Builds BlueGuard's x64 and arm64 MSIX packages at a release version.
#
#   Signed sideload packages (GitHub releases): -CertificatePath, with the password in $env:PFX_PASSWORD.
#   Store bundle (Partner Center signs it):     -Bundle, which leaves one unsigned .msixbundle.
#
# The manifest is stamped with the version only for the build and restored afterwards.
param(
    [Parameter(Mandatory)] [string] $Version,  # 1.2.0.0, or a tag like v1.2.0.0
    [string] $OutDir = (Join-Path (Split-Path $PSScriptRoot -Parent) "artifacts/package"),
    [string] $CertificatePath,
    [switch] $Bundle
)

$ErrorActionPreference = "Stop"
$Version = $Version.TrimStart("v")
if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "Version must look like 1.2.0.0, not '$Version'" }
if ($CertificatePath -and -not $env:PFX_PASSWORD) { throw "Set PFX_PASSWORD for $CertificatePath" }

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "BlueGuard/BlueGuard.csproj"
$manifestPath = Join-Path $root "BlueGuard/Package.appxmanifest"
$original = [IO.File]::ReadAllBytes($manifestPath)
New-Item $OutDir -ItemType Directory -Force | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

try {
    [xml] $manifest = Get-Content $manifestPath -Raw
    $manifest.Package.Identity.Version = $Version
    $manifest.Save($manifestPath)

    $packages = foreach ($target in @(
        @{ Platform = "x64"; Runtime = "x64" },
        @{ Platform = "ARM64"; Runtime = "arm64" }
    )) {
        $signing = @(if ($CertificatePath) {
            "-p:AppxPackageSigningEnabled=true", "-p:PackageCertificateKeyFile=$CertificatePath", "-p:PackageCertificatePassword=$env:PFX_PASSWORD"
        } else {
            "-p:AppxPackageSigningEnabled=false"
        })
        # AppxBundle=Never: one package holding every language and scale. A per-arch bundle would split
        # those into resource packs, which the bundle step below doesn't carry.
        dotnet publish $project --configuration Release --runtime "win-$($target.Runtime)" --self-contained true `
            -p:Platform=$($target.Platform) -p:GenerateAppxPackageOnBuild=true `
            -p:AppxBundle=Never `
            -p:PublishReadyToRun=false -p:PublishTrimmed=false @signing | Out-Host  # not into $packages
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $($target.Platform)" }

        $name = "BlueGuard_${Version}_$($target.Runtime).msix"
        # Signed builds land in AppPackages, unsigned ones in bin.
        $built = Get-ChildItem (Join-Path $root "artifacts/AppPackages"), (Join-Path $root "artifacts/bin/BlueGuard") `
                -Recurse -Filter $name -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (-not $built) { throw "dotnet publish didn't produce $name" }
        $destination = Join-Path $OutDir $name
        Copy-Item $built.FullName $destination -Force
        if ($CertificatePath -and -not (Get-AuthenticodeSignature $destination).SignerCertificate) {
            throw "$name was not signed"
        }
        $destination
    }

    if ($Bundle) {
        # One bundle replaces both architectures in Partner Center at once.
        $makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" |
            Sort-Object FullName -Descending | Select-Object -First 1
        if (-not $makeappx) { throw "makeappx.exe not found; install the Windows SDK" }
        $staging = Join-Path ([IO.Path]::GetTempPath()) "BlueGuard-bundle-$Version"
        Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue
        New-Item $staging -ItemType Directory | Out-Null
        Move-Item $packages $staging
        & $makeappx.FullName bundle /d $staging /p (Join-Path $OutDir "BlueGuard_$Version.msixbundle") /bv $Version /o | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "makeappx bundle failed" }
        Remove-Item $staging -Recurse -Force
    }
}
finally {
    [IO.File]::WriteAllBytes($manifestPath, $original)
}

Get-ChildItem $OutDir | Format-Table Name, @{ n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } } -AutoSize
