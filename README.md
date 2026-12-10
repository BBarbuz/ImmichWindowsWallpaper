# ImmichWindowsWallpaper

Set your Windows desktop wallpaper from an Immich album. A small system tray app that changes your wallpaper on a schedule using photos from one or more albums on your own [Immich](https://immich.app) server, and keeps working offline.

> **Status: early development.** There is no release yet. The first preview release (0.1.0) is planned after the installer milestone. Not affiliated with the Immich project.

## Install

_Coming soon._

- **winget:** `winget install ImmichWindowsWallpaper`
- **Installer:** `ImmichWindowsWallpaper-Setup-<version>.exe` from [GitHub Releases](../../releases). No administrator rights needed.
- **Portable:** `ImmichWindowsWallpaper-<version>-portable-<arch>.zip`.

Requirements: Windows 11 or Windows 10 22H2, x64 or ARM64. Nothing else to install: the .NET runtime is bundled.

> Windows 10 22H2 is no longer supported by Microsoft (mainstream support ended in October 2025), and .NET 10 does not officially list it. The app is expected to work on it, because it shares its codebase with Windows 10 21H2 LTSC, which .NET 10 supports, but Windows 11 is recommended.

## Features (planned for 1.0)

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

_Will be completed with the first release._ Releases before 1.0 are not code-signed, so Windows may show "Windows protected your PC". Click **More info → Run anyway** and verify the file against `SHA256SUMS.txt` from the release. Installing with winget avoids the browser warning. Releases from 1.0 on are signed (see [CODE_SIGNING.md](CODE_SIGNING.md)).

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet build -c Release
dotnet test
dotnet publish src/ImmichWindowsWallpaper -c Release -r win-x64
```

The app project targets Windows; `ImmichWindowsWallpaper.Core` and its tests also build and run on Linux.

## License

[MIT](LICENSE). Not affiliated with the Immich project.
