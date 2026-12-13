# ImmichWindowsWallpaper

Set your Windows desktop wallpaper from an Immich album. A small system tray app that changes your wallpaper on a schedule using photos from one or more albums on your own [Immich](https://immich.app) server, and keeps working offline.

> **Status: preview.** [0.1.0](../../releases/tag/v0.1.0) is the first preview release. It has all the features listed below, but it is not code-signed yet and has been tested on only a few PCs. Bug reports are welcome (see [Reporting a problem](#reporting-a-problem)). Not affiliated with the Immich project.

## Install

Download from the [latest release](../../releases/latest).

**Which file?** Most PCs need the **x64 installer**, `ImmichWindowsWallpaper-Setup-<version>-x64.exe`. Use the `arm64` files only on Windows on ARM (for example laptops with a Snapdragon processor). You can check in **Settings → System → About → System type**: "x64-based processor" or "ARM-based processor".

- **Installer:** `ImmichWindowsWallpaper-Setup-<version>-x64.exe` (or `-arm64.exe` for ARM PCs) from [GitHub Releases](../../releases). No administrator rights needed: it installs for your user only into `%LOCALAPPDATA%\Programs\ImmichWindowsWallpaper`, adds a Start menu shortcut and starts the app with Windows (you can turn that off during setup or later in the settings). Updates install over the running app and keep your settings.
- **Portable:** `ImmichWindowsWallpaper-<version>-portable-<arch>.zip`. Unzip anywhere and run `ImmichWindowsWallpaper.exe`; settings, cache and logs stay in a `data` folder next to it (the file named `portable` switches this on). The API key is encrypted for your Windows account, so after moving the folder to another PC or user you sign in again. Notifications in the portable version have no buttons, and updates open the release page instead of installing.
- **winget:** `winget install ImmichWindowsWallpaper` _(coming soon)_.

Uninstall from **Settings → Apps → Installed apps**. Your previous wallpaper comes back, and you are asked whether to delete settings and cached photos (kept by default; a silent uninstall such as `winget uninstall` always keeps them).

Requirements: Windows 11 or Windows 10 22H2, x64 or ARM64. Nothing else to install: the .NET runtime is bundled.

> Windows 10 22H2 is no longer supported by Microsoft (mainstream support ended in October 2025), and .NET 10 does not officially list it. The app is expected to work on it, because it shares its codebase with Windows 10 21H2 LTSC, which .NET 10 supports, but Windows 11 is recommended.

## Getting started

1. Run the installer. Windows may show a SmartScreen warning first; see [below](#windows-shows-a-smartscreen-warning).
2. The setup wizard opens. Enter your Immich server address, for example `http://192.168.1.10:2283`. Use `https://` only if your server really has HTTPS.
3. Sign in with your Immich email and password, or paste an API key.
4. Pick one or more albums (and/or favorites) and the interval. The first photos download and the wallpaper changes within a few seconds.

The app runs in the notification area next to the clock; the icon may be hidden under the **^** arrow. Right-click it for the next or previous photo, pause and settings; double-click it for the next photo.

## Features

- Photos from one or more Immich albums, including albums shared with you, and/or your favorite photos.
- Interval from 1 minute to 24 hours, random order without repeats.
- Works offline: photos come from a local cache, so the wallpaper keeps changing without a network, after sleep, hibernation and restart.
- Several addresses for one server (LAN, Tailscale, public). The app picks the highest one on your list that answers on the current network, without location permission. An address can be limited to one network (for example the LAN address only at home); the network is recognized by its Windows profile and router, not by the Wi-Fi name, which would need location access.
- Option not to download new photos on a metered connection (on by default); the wallpaper keeps changing from the cache.
- Sign in with email and password (the app creates a limited API key and never stores your password) or paste an API key.
- Setup wizard: server address, sign-in, albums with cover thumbnails, interval. From download to your first wallpaper in about two minutes.
- Tray menu: next and previous photo, open the current photo in Immich, skip a photo forever, pause, status, and exit with your previous wallpaper restored.
- Quiet when things go wrong: one notification after a week without the server (adjustable, or off), when the server rejects the API key, when an album disappears or when the server certificate changes, with a gray dot on the tray icon after a day offline. Never a stream of errors.
- Respects Windows: if you switch the desktop background to a slideshow or Windows Spotlight, the app pauses and offers a one-click way back; a wallpaper locked by policy is left alone.
- Update check once a day on GitHub Releases (can be turned off); the installed version downloads the installer, verifies its checksum and installs it silently.
- Settings saved instantly, without an Apply button. Diagnostics window and log export (API keys removed) for bug reports.
- Polish and English UI, light and dark theme following Windows, High-DPI and full keyboard support.
- No telemetry. The app only talks to your Immich server and, optionally, to GitHub Releases to check for updates.

## Known issues in 0.1.0

- The ARM64 version is built automatically, but it has not been run on a real ARM PC yet.
- If you run the installer from a window that runs as administrator (for example PowerShell opened with "Run as administrator") while the app is running, setup waits about 30 seconds before it closes the app. Installing by double-clicking the file is not affected.

## Reporting a problem

Open an [issue](../../issues) and attach:

- the diagnostics report: tray icon → **Settings… → Advanced → Diagnostics… → Copy**;
- the logs: **Settings… → Advanced → Export logs…** (API keys and passwords are removed), or the files in `%LOCALAPPDATA%\ImmichWindowsWallpaper\logs`.

## Supported Immich versions

Immich 2.0 or newer. Tested with 2.4.1 and 3.4.2.

## API key permissions

The app needs only these API key permissions:

- `album.read`
- `asset.read`
- `asset.view`

It never needs write or delete permissions. When you sign in with email and password, the app creates such a key for you (named `ImmichWindowsWallpaper – <computer name>`), signs out and forgets the password. If you use SSO/OAuth, create the key yourself in Immich (**Account Settings → API Keys → New API Key**), select the three permissions above and paste the key into the app.

Because the key cannot download original files, the "High" quality uses the full-size image only when the server generates one (for example for RAW or HEIC photos); otherwise it uses the server preview.

## Windows shows a SmartScreen warning

Releases before 1.0 are not code-signed, so your browser may warn about the download and Windows may show "Windows protected your PC" when you run it. Click **More info → Run anyway**.

Before that, you can check that the file is exactly the one built by GitHub Actions from this repository:

- Compare its checksum with `SHA256SUMS.txt` from the same release. In PowerShell: `Get-FileHash .\ImmichWindowsWallpaper-Setup-0.1.0-x64.exe` must print the same SHA256 value as the line for that file.
- Or, with the [GitHub CLI](https://cli.github.com): `gh attestation verify .\ImmichWindowsWallpaper-Setup-0.1.0-x64.exe --repo BBarbuz/ImmichWindowsWallpaper`.

Installing with winget avoids the browser warning. Releases from 1.0 on are signed (see [CODE_SIGNING.md](CODE_SIGNING.md)).

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet build -c Release
dotnet test
dotnet publish src/ImmichWindowsWallpaper -c Release -r win-x64
```

The app project targets Windows; `ImmichWindowsWallpaper.Core` and its tests also build and run on Linux.

The installer and the portable ZIP are built with [Inno Setup 6](https://jrsoftware.org/isinfo.php) (Windows):

```powershell
./build/Build-Package.ps1 -Rid win-x64 -Version 0.1.0
```

The files are written to `dist`. Releases are built by GitHub Actions from a `v<version>` tag (see [docs/RELEASING.md](docs/RELEASING.md)).

## License

[MIT](LICENSE). Not affiliated with the Immich project.
