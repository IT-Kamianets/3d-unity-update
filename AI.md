# AI.md: 3d-unity-update (for coding agents)

`com.itkamianets.3d-unity-update` is the self-update of games released on GitHub, for the IT-Kamianets 3D Engine: it asks the game's
repository for its latest release and, on Windows, downloads the installer, checks it and runs it silently; Android
and iOS open the store or release page. Not to be confused with this repository's own release flow: that one
releases the package, while `AutoUpdater` updates a game. It depends on no other package of ours; `package.json`
declares `com.unity.modules.unitywebrequest` and `com.unity.modules.jsonserialize`. Namespace and assembly
`ITKamianets.Engine.Update` (Runtime); edit-mode tests in `ITKamianets.Engine.Update.Tests`. Unity 6000.6. Version
in `package.json`.

## Public API by file

| File | Public API |
| --- | --- |
| `Runtime/AutoUpdater.cs` | `enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }`. `sealed class AutoUpdater : MonoBehaviour`. Fields: `Repo` (`owner/name` of the game's GitHub repository), `WindowsAssetSuffix` (`-Setup.exe`), `AndroidAssetSuffix` (`.apk`), `StoreUrl`, `TimeoutSeconds` (8), `StallSeconds` (30), `RequiredPublisher`, `UserAgent` (`ITKP-Updater`). Read-only: `State`, `Latest` (`ReleaseInfo`), `Progress`, `Error`, `CurrentVersion` (`Application.version`), `Available`, `CanInstallQuietly`. Event `Changed`. Methods: `Check()`, `CheckRoutine()`, `Install()`, `Cancel()`. |
| `Runtime/ReleaseInfo.cs` | `sealed class ReleaseInfo` (the GitHub release JSON): `tag_name`, `name`, `body`, `html_url`, `prerelease`, `draft`, `assets` (`Asset`: `name`, `browser_download_url`, `size`, `digest`); `FromJson(string)`, `FindAsset(suffix)`, `Version` (the tag without a leading `v`). |
| `Runtime/SemVer.cs` | static `SemVer`: `TryParse(text, out major, out minor, out patch[, out prerelease])`, `IsNewer(latest, current)`. |
| `Runtime/UpdateVerifier.cs` | static `UpdateVerifier`: `IsTrustedDownloadUrl(url, repo)`, `IsRepoName(repo)`, `SafeFileName(assetName, suffix)`, `ParseSha256(digest)`, `Sha256Hex(Stream)`, `CheckContent(file, expectedSize, digest)`, `CheckSignature(path, publisher)` (Windows Authenticode). |
| `Runtime/ITKamianets.Engine.Update.asmdef` | The Runtime assembly, no references. |
| `Tests/Editor/UpdateTests.cs` | Edit-mode tests for version compare, release parsing and the verifier. |

## Usage rules

- Put `AutoUpdater` on a GameObject, set `Repo` (`owner/name`), call `Check()`, and show `State` and `Progress` from the
  `Changed` event. `Install()` only acts when the state is `Available`.
- The game version is the Unity `bundleVersion`; the release tag must be `v<bundleVersion>`. A game that publishes a
  release with another tag scheme is never "newer" correctly.
- Set `RequiredPublisher` as soon as the installers are signed; leave it empty only while they are not.
- Offline is normal: `Check()` ends in `Failed` with a message and the game goes on. Do not show it as an error to
  the player.
- Keep the package free of game code and of other `3d-unity-*` packages.

## Traps

- Drafts and pre-releases are ignored; `1.0.0` is newer than `1.0.0-beta`.
- On Windows the installer is only run when it is verified (github.com URL of `Repo`, plain file name, size and
  SHA-256 digest GitHub reports, and the signature when `RequiredPublisher` is set). Anything unverifiable opens the
  release page instead. Do not loosen these checks.
- A release that was tried once (`PlayerPrefs` key `ITKamianets.Update.AttemptedTag`) opens its page instead of
  installing again; use `CanInstallQuietly` before offering a silent install.
- The installer runs with `/SILENT /SUPPRESSMSGBOXES /NOCANCEL /CLOSEAPPLICATIONS` and the game quits; the installer
  must have a fixed `AppId` and start the game again.
- Android opens `StoreUrl`, else the release `.apk` (if trusted), else the release page; iOS and others open
  `StoreUrl` or the release page. There is no in-app APK install.
- Disabling or destroying the updater aborts a download; `Cancel()` returns the state to `Available`.
- Every visible file or folder in this package needs its `.meta` with a unique guid, committed. Create C# files
  in Unity (it writes the `.meta`), or copy the guid format by hand and check with
  `node .release/check-package.mjs`. Never rename a file without its `.meta`: references use the guid.

## Verification honesty

CI does not run Unity (no license): C# is not compiled and `Tests/` do not run there. CI checks the changeset,
`package.json`, the `.meta` pairs and the release step. Compile and run the Test Runner (EditMode and PlayMode)
in Unity 6000.6 before opening a pull request and say so in it.

## Releasing

Not by hand. Add `.changeset/<topic>.md`; the owner merges; the "chore(release): publish" pull request bumps
`package.json` and writes `CHANGELOG.md`; merging it creates the tag `v<version>` and a GitHub release.
See `AGENTS.md` and `CONTRIBUTING.md`.
