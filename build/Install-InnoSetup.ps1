<#
.SYNOPSIS
  Instaluje Inno Setup 6 na maszynie CI, jeśli go brakuje (obraz windows-latest go nie zawiera).
#>
$ErrorActionPreference = 'Stop'

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    choco install innosetup --no-progress -y
    if ($LASTEXITCODE -ne 0) { throw "choco install innosetup failed ($LASTEXITCODE)" }
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if (-not $iscc) { throw 'ISCC.exe not found after installation.' }
Write-Host "Inno Setup: $iscc ($((Get-Item $iscc).VersionInfo.ProductVersion))"
