# Changelog

## 0.2.0

Fixes from the November 2026 code review:

- The Windows installer is checked before it runs: github.com release URL of this repository only, a plain file name, the size and SHA-256 digest GitHub reports, and (with `RequiredPublisher`) a valid Authenticode signature. Anything that cannot be checked opens the release page instead. Downloads go to a private `Updates` folder and the file stays locked until the installer starts.
- Downloads stop when they stall (`StallSeconds`); `Cancel()` stops one; leaving or destroying the updater aborts it.
- If the installer cannot be started (some scripting backends), the release page opens.
- A release that was tried once is not installed again on every start (`CanInstallQuietly`); `1.0.0` is newer than `1.0.0-beta`.
- `AutoUpdater.UserAgent` (default `ITKP-Updater`) replaces the fixed Temnorid name.
- Engine dependencies are declared in `package.json`, so a registry resolves the whole tree.

## 0.1.0

- `AutoUpdater`, `ReleaseInfo`, `SemVer`: check the latest GitHub release, silent installer update on Windows, release or store page on Android and iOS.
