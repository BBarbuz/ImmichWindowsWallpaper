<#
.SYNOPSIS
  Uruchamia test instalatora w Windows Sandbox (czysty Windows w tej samej wersji co komputer): M6 „Gotowe, gdy”.

.DESCRIPTION
  Wymaga Windows 10/11 Pro, Enterprise lub Education z włączoną funkcją „Windows Sandbox”.
  Skrypt kopiuje instalator, ZIP i test do folderu wymiany, tworzy plik .wsb i otwiera Sandbox.
  W Sandboxie test uruchamia się sam; wynik jest w oknie PowerShell i w pliku result.txt w folderze wymiany.

.EXAMPLE
  ./installer/sandbox/Start-SandboxTest.ps1 -Installer .\ImmichWindowsWallpaper-Setup-0.1.0-x64.exe -Portable .\ImmichWindowsWallpaper-0.1.0-portable-x64.zip
#>
param(
    [Parameter(Mandatory = $true)][string]$Installer,
    [string]$Portable,
    [string]$ExpectedVersion
)

$ErrorActionPreference = 'Stop'

$sandboxExe = Join-Path $env:SystemRoot 'System32\WindowsSandbox.exe'
if (-not (Test-Path $sandboxExe)) {
    throw 'Windows Sandbox is not enabled. Turn it on in "Turn Windows features on or off" (Windows Sandbox) and restart.'
}

$share = Join-Path $env:USERPROFILE 'ImmichWindowsWallpaper-SandboxTest'
Remove-Item $share -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $share | Out-Null
Copy-Item $Installer (Join-Path $share 'setup.exe')
Copy-Item (Join-Path $PSScriptRoot '..\tests\Test-Installer.ps1') $share
$arguments = "-Installer C:\Test\setup.exe"
if ($Portable) {
    Copy-Item $Portable (Join-Path $share 'portable.zip')
    $arguments += ' -Portable C:\Test\portable.zip'
}
if ($ExpectedVersion) { $arguments += " -ExpectedVersion $ExpectedVersion" }

$runner = @"
Start-Transcript -Path C:\Test\result.txt
& C:\Test\Test-Installer.ps1 $arguments
Stop-Transcript
"@
Set-Content -Path (Join-Path $share 'run.ps1') -Value $runner -Encoding UTF8

$wsb = Join-Path $share 'InstallerTest.wsb'
@"
<Configuration>
  <Networking>Disable</Networking>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$share</HostFolder>
      <SandboxFolder>C:\Test</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>powershell.exe -NoExit -ExecutionPolicy Bypass -File C:\Test\run.ps1</Command>
  </LogonCommand>
</Configuration>
"@ | Set-Content -Path $wsb -Encoding UTF8

Write-Host "Starting Windows Sandbox. The result will also be in $share\result.txt"
Start-Process $wsb
