<#
.SYNOPSIS
  Test instalatora (M6): czysta instalacja, aktualizacja na działającą kopię, deinstalacja i wersja przenośna.
  Działa w CI (windows-latest) i w Windows Sandbox (Windows PowerShell 5.1).

.EXAMPLE
  ./installer/tests/Test-Installer.ps1 -Installer dist/ImmichWindowsWallpaper-Setup-0.1.0-x64.exe -Portable dist/ImmichWindowsWallpaper-0.1.0-portable-x64.zip -ExpectedVersion 0.1.0
#>
param(
    [Parameter(Mandatory = $true)][string]$Installer,
    [string]$Portable,
    [string]$ExpectedVersion
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$AppName = 'ImmichWindowsWallpaper'
$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\$AppName"
$Exe = Join-Path $InstallDir "$AppName.exe"
$DataDir = Join-Path $env:LOCALAPPDATA $AppName
$Shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$AppName.lnk"
$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8C3F2B71-5E4A-4D9B-A6C2-1F7E9D3B5A40}_is1'
$RunKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$ProtocolCommandKey = 'HKCU:\Software\Classes\immich-wallpaper\shell\open\command'
$LogDir = Join-Path ([IO.Path]::GetTempPath()) 'iww-installer-test'
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

$script:Failures = New-Object System.Collections.Generic.List[string]

function Check([bool]$Condition, [string]$Message) {
    if ($Condition) { Write-Host "OK    $Message" } else { Write-Host "FAIL  $Message"; $script:Failures.Add($Message) }
}

function Get-RegValue([string]$Key, [string]$Name) {
    $item = Get-ItemProperty -Path $Key -Name $Name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$Name
}

# Zawsze liczba (StrictMode nie pozwala na .Count na pojedynczym obiekcie ani na `$null).
function Get-AppProcessCount { return @(Get-Process -Name $AppName -ErrorAction SilentlyContinue).Count }

function Wait-Until([scriptblock]$Condition, [int]$Seconds = 30) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return [bool](& $Condition)
}

# Start-Process -Wait w PowerShell 7 czeka też na procesy potomne (aplikację uruchomioną przez instalator), więc WaitForExit.
function Invoke-Silent([string]$File, [string]$Label) {
    $log = Join-Path $LogDir "$Label.log"
    $process = Start-Process -FilePath $File -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$log`"" -PassThru
    $process.WaitForExit()
    Check ($process.ExitCode -eq 0) "${Label}: exit code 0 (got $($process.ExitCode), log $log)"
}

Write-Host "== Fresh install"
Check (-not (Test-Path $Exe)) 'not installed before the test'
Invoke-Silent $Installer 'install'
Check (Test-Path $Exe) "DIST-1: $Exe exists"
Check (@(Get-ChildItem $InstallDir -Filter '*.exe' | Where-Object Name -ne 'unins000.exe').Count -eq 1) 'DIST-1: one program file'
if ($ExpectedVersion) {
    $productVersion = (Get-Item $Exe).VersionInfo.ProductVersion
    Check ($productVersion.StartsWith($ExpectedVersion)) "program version $productVersion starts with $ExpectedVersion"
    Check ((Get-RegValue $UninstallKey 'DisplayVersion') -eq $ExpectedVersion) 'DIST-2: Installed apps shows the version'
}
Check (Test-Path $UninstallKey) 'DIST-2: entry in Installed apps (HKCU)'
Check (Test-Path $Shortcut) "DIST-2: Start menu shortcut $Shortcut"
if (Test-Path $Shortcut) {
    $target = (New-Object -ComObject WScript.Shell).CreateShortcut($Shortcut).TargetPath
    Check ($target -eq $Exe) "DIST-2: shortcut points to the program ($target)"
    $shell = New-Object -ComObject Shell.Application
    $aumid = $shell.Namespace((Split-Path $Shortcut)).ParseName((Split-Path $Shortcut -Leaf)).ExtendedProperty('System.AppUserModel.ID')
    Check ($aumid -eq 'BBarbuz.ImmichWindowsWallpaper') "DIST-2: shortcut has the app id for notifications ($aumid)"
}
Check ((Get-RegValue $RunKey $AppName) -eq "`"$Exe`"") 'DIST-2: autostart on by default'
Check ((Get-RegValue $ProtocolCommandKey '(default)') -eq "`"$Exe`" `"%1`"") 'OFF-4: immich-wallpaper: link registered'
Check ((Get-AppProcessCount) -eq 0) 'silent fresh install does not start the app'

Write-Host "== Start the app"
Start-Process -FilePath $Exe | Out-Null
Check (Wait-Until { (Get-AppProcessCount) -eq 1 } 15) 'app is running'
Check (Wait-Until { Test-Path (Join-Path $DataDir 'settings.json') } 15) "UPD-3: data in $DataDir, separate from the program"
$before = @(Get-Process -Name $AppName -ErrorAction SilentlyContinue)
Start-Sleep -Seconds 3

# Użytkownik wyłączył autostart: aktualizacja nie może go włączyć z powrotem.
Remove-ItemProperty -Path $RunKey -Name $AppName -ErrorAction SilentlyContinue

Write-Host "== Update over the running app (DIST-3)"
Invoke-Silent $Installer 'update'
$oldGone = Wait-Until { -not (Get-Process -Id $before[0].Id -ErrorAction SilentlyContinue) } 10
Check $oldGone 'DIST-3: the running copy was closed'
Check (Wait-Until { (Get-AppProcessCount) -eq 1 } 15) 'DIST-3: the app runs again after a silent update'
Check ($null -eq (Get-RegValue $RunKey $AppName)) 'update keeps autostart off when the user turned it off'
Check (Test-Path (Join-Path $DataDir 'settings.json')) 'UPD-3: settings survive the update'
Start-Sleep -Seconds 3

Write-Host "== Uninstall (DIST-4)"
# Autostart włączony z poziomu aplikacji (kreator) też ma zniknąć.
New-ItemProperty -Path $RunKey -Name $AppName -Value "`"$Exe`"" -PropertyType String -Force | Out-Null
$uninstaller = Join-Path $InstallDir 'unins000.exe'
Check (Test-Path $uninstaller) 'uninstaller exists'
Invoke-Silent $uninstaller 'uninstall'
# Deinstalator Inno kopiuje się do folderu tymczasowego i działa dalej po zakończeniu pierwszego procesu.
Check (Wait-Until { -not (Test-Path $Exe) } 60) 'DIST-4: program removed'
Check (Wait-Until { -not (Test-Path $UninstallKey) } 30) 'DIST-4: Installed apps entry removed'
Check ((Get-AppProcessCount) -eq 0) 'DIST-4: app closed'
Check (-not (Test-Path $Shortcut)) 'DIST-4: Start menu shortcut removed'
Check ($null -eq (Get-RegValue $RunKey $AppName)) 'DIST-4: autostart removed'
Check (-not (Test-Path 'HKCU:\Software\Classes\immich-wallpaper')) 'DIST-4: link registration removed'
Check (Test-Path (Join-Path $DataDir 'settings.json')) 'DIST-4: silent uninstall keeps settings and cache'

if ($Portable) {
    Write-Host "== Portable ZIP"
    $portableDir = Join-Path $LogDir 'portable'
    Remove-Item $portableDir -Recurse -Force -ErrorAction SilentlyContinue
    Expand-Archive -Path $Portable -DestinationPath $portableDir
    $portableExe = Join-Path $portableDir "$AppName.exe"
    Check (Test-Path $portableExe) 'portable: program in the ZIP'
    Check (Test-Path (Join-Path $portableDir 'portable')) 'portable: marker file in the ZIP'
    Start-Process -FilePath $portableExe | Out-Null
    Check (Wait-Until { Test-Path (Join-Path $portableDir 'data\settings.json') } 15) 'portable: data next to the program'
    Start-Sleep -Seconds 2
    $exit = Start-Process -FilePath $portableExe -ArgumentList '--exit' -PassThru
    $exit.WaitForExit()
    Check ($exit.ExitCode -eq 0) "--exit closes the running copy (exit code $($exit.ExitCode))"
    Check (Wait-Until { (Get-AppProcessCount) -eq 0 } 10) 'portable: app closed'
}

Write-Host ''
if ($script:Failures.Count -gt 0) {
    Write-Host "$($script:Failures.Count) check(s) failed. Installer logs: $LogDir"
    Get-ChildItem $LogDir -Filter '*.log' | ForEach-Object {
        Write-Host "== $($_.Name) (last 40 lines)"
        Get-Content $_.FullName -Tail 40 | Write-Host
    }
    exit 1
}

Write-Host 'All installer checks passed.'
