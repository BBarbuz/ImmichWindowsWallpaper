# Code signing policy

> **Draft.** Releases before 1.0 are not signed. From version 1.0 on, releases are signed as described below,
> after the project is accepted by SignPath Foundation.

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## What is signed

- `ImmichWindowsWallpaper.exe` (x64 and ARM64)
- The installer `ImmichWindowsWallpaper-Setup-<version>.exe` and its uninstaller

Only binaries built from this repository's source code by the GitHub Actions release workflow are signed.
Nothing built on a developer machine is ever signed, and no third-party binaries are signed.

## Team roles

- **Committers and reviewers:** members of this repository with write access.
- **Approvers:** the repository owner ([bbarbuz](https://github.com/bbarbuz)).

Every signing request is manually approved by an approver. All team members use multi-factor authentication
for GitHub and SignPath.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested
by the user or the person installing or operating it.

In practice the app connects only to:

- the Immich server configured by the user, to read albums and download photos;
- GitHub Releases, to check for updates (can be turned off in settings).

The app has no telemetry, analytics or crash reporting.
