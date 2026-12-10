<#
.SYNOPSIS
  Buduje paczki jednej architektury: plik .exe (single-file), instalator Inno Setup i ZIP przenośny (M6).

.EXAMPLE
  ./build/Build-Package.ps1 -Rid win-x64 -Version 0.1.0
  Wynik w folderze dist: ImmichWindowsWallpaper-Setup-0.1.0-x64.exe i ImmichWindowsWallpaper-0.1.0-portable-x64.zip.
#>
param(
    [Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64')][string]$Rid,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')][string]$Version,
    [string]$OutputDir = 'dist'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path $PSScriptRoot -Parent
$arch = $Rid.Substring(4)
$appName = 'ImmichWindowsWallpaper'
$publishDir = Join-Path $root "publish/$Rid"
$output = if ([IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $root $OutputDir }
New-Item -ItemType Directory -Force -Path $output | Out-Null

# 1. Single-file, self-contained (ustawione w pliku projektu dla publikacji z RID).
dotnet publish (Join-Path $root "src/$appName") -c Release -r $Rid -o $publishDir "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$files = @(Get-ChildItem $publishDir -File | Where-Object Extension -ne '.pdb')
$files | Format-Table Name, Length | Out-String | Write-Host
if ($files.Count -ne 1 -or $files[0].Name -ne "$appName.exe") {
    throw "Expected exactly one file ($appName.exe), got: $($files.Name -join ', ')"
}
$exe = $files[0].FullName

# 2. Instalator (DIST-1–4).
$iscc = Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $iscc) {
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) { throw 'Inno Setup 6 (ISCC.exe) not found. Install it from https://jrsoftware.org/isdl.php or with "choco install innosetup".' }

$fileVersion = ($Version -split '[-+]')[0] + '.0'
& $iscc "/DAppVersion=$Version" "/DFileVersion=$fileVersion" "/DArch=$arch" "/DSourceExe=$exe" "/O$output" (Join-Path $root 'installer/ImmichWindowsWallpaper.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }
$installer = Join-Path $output "$appName-Setup-$Version-$arch.exe"
if (-not (Test-Path $installer)) { throw "Installer not found: $installer" }

# 3. Wersja przenośna: plik-znacznik „portable” obok .exe trzyma dane w folderze data obok programu.
$staging = Join-Path $root "publish/portable-$Rid"
Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $staging | Out-Null
Copy-Item $exe $staging
Set-Content -Path (Join-Path $staging 'portable') -Encoding utf8 -Value @(
    'This file makes ImmichWindowsWallpaper portable: settings, cache and logs are kept in the "data" folder next to the program.',
    'Ten plik włącza wersję przenośną: ustawienia, bufor i logi są w folderze „data” obok programu.'
)
$zip = Join-Path $output "$appName-$Version-portable-$arch.zip"
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip

Get-ChildItem $output -File | Format-Table Name, Length | Out-String | Write-Host
[pscustomobject]@{ Exe = $exe; Installer = $installer; Portable = $zip }
