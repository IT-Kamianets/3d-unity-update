# Breaking changes

What games must change when they move to a new version of this package. Newest first. While the package is
`0.x`, a breaking change is a `minor` bump; list it here in the same pull request.

## 0.3.0

Needs Unity 6000.7 or newer. Upgrade the project first, or stay on the previous tag. No API was removed.

## 0.2.0

None that games must act on beyond these behaviour changes (see `CHANGELOG.md`):

- The Windows installer is checked before it runs: a github.com release URL of the repository in `Repo`, a plain
  file name, and the size and SHA-256 digest GitHub reports. With `RequiredPublisher` set it must also carry a valid
  Authenticode signature. Anything that cannot be checked opens the release page instead of installing.
- Downloads go to a private `Updates` folder (not the temporary folder).
- A release that was tried once is not installed again on every start: use `CanInstallQuietly` to decide.
- `AutoUpdater.UserAgent` (default `ITKP-Updater`) replaces the fixed Temnorid name.
- Engine dependencies are declared in `package.json`.

## 0.1.0

First release; nothing to migrate.
