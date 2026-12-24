# Releasing

Decision: [ADR-0006](adr/0006-release-from-conventional-commits.md).

## What a release is

A tag `vX.Y.Z` on `main`. Pushing it runs `.github/workflows/release.yml`, which tests, builds
`Queueify-X.Y.Z-win-x64.exe` (`tools\package.ps1`) and creates the GitHub release with the notes from
`CHANGELOG.md`. Tags with a suffix (`v1.2.0-rc.1`) become pre-releases.

## Versions

SemVer on what users notice (after a pre-release such as `1.2.0-rc.1`, the next release is `1.2.0`):

- **major**: something users rely on changes or goes away (a data format other PCs can't read, a removed
  setting)
- **minor**: new features
- **patch**: fixes only

The version lives in `<Version>` of `Queueify\Queueify.csproj` and `Queueify.Core\Queueify.Core.csproj`;
the About section shows it.

## Cutting a release

1. `main` is green in CI and the UI suites pass locally against `tools\package.ps1`'s build.
2. `tools\release.ps1 -Preview`: read the changelog as a user would. Reword bad commit subjects before
   releasing.
3. `tools\release.ps1` (or `-Version 1.2.0-rc.1`). It writes the new `CHANGELOG.md` section and the
   version, commits `chore(release): vX.Y.Z` and creates the tag, locally. It never pushes.
4. Check with `git show vX.Y.Z`, then `git push origin main vX.Y.Z`. Only the maintainer can push to `main`
   directly (the branch rule lets admins bypass it), so the release commit and its tag arrive together.
5. The release workflow publishes the exe. Download it once and run it from an empty folder.

The app updates itself from the latest release ([ADR-0009](adr/0009-update-from-github-releases.md)): it
looks for the asset `Queueify-X.Y.Z-win-x64.exe` in `https://github.com/PAumedes/Queueify/releases/download/`
and its SHA-256 digest. Never rename the asset or publish it elsewhere; pre-releases are never offered.

The one planned exception is the project's next name, Batea: versions after 1.5.1 also accept
`Batea-X.Y.Z-win-x64.exe` and `https://github.com/PAumedes/Batea/releases/download/`. Publish such a version from
this repository first, and rename the repository or the asset only afterwards: 1.5.1 and earlier can't follow, and
have to download the renamed version by hand. Never create another repository called Queueify: GitHub would stop
redirecting the old address, which every installed version asks.

If the security rules (`tools/firestore.rules`) changed, say in the release notes that users must copy
and publish them again (Sync → Copy security rules).

For **1.2.0**, the first release as a single exe, put this at the top of the published notes (`gh release edit v1.2.0 --notes-file ...`):
> Coming from 1.1.0? Don't put the new exe in the old folder; it won't start there. Move what's inside your
> old `Data` folder into `%LOCALAPPDATA%\Queueify` (or keep a `Data` folder next to the new exe), then delete
> the old folder.

## Self-check of the download

`tools\package.ps1` already fails when the download is over its size budget, doesn't start, keeps its data in
the wrong place or would break a taskbar pin ([ADR-0008](adr/0008-native-aot-and-a-starter-exe.md)). By hand:

- Run it from an empty folder: it starts and keeps its data in `%LOCALAPPDATA%\Queueify`, not next to itself (`package.ps1` checks this too).
- Runs on a PC without the .NET or Windows App SDK runtimes installed (it's self-contained).
- Album covers show in the queue and in search results, and the settings lists show names (the parts
  compiling ahead of time could break).
- Start the previous version's exe, then the new one: the old unpacked copy in `%LOCALAPPDATA%\Queueify\app`
  goes away once the old one is closed.
