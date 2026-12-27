# Changelog

All notable changes to this package are documented in this file. Since 0.2.0 the entries are written by
[Changesets](https://github.com/changesets/changesets) when the release pull request is merged; do not edit
the new sections by hand. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/) and
the package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## 0.3.0

### Minor Changes

- [#2](https://github.com/IT-Kamianets/3d-unity-update/pull/2) [`541743a`](https://github.com/IT-Kamianets/3d-unity-update/commit/541743a4f90bc8389d032a2b6fd9ec6333269a81) Thanks [@DmytroHoncharUA](https://github.com/DmytroHoncharUA)! - Needs Unity 6000.7 or newer (was 6000.6). The API did not change.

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
