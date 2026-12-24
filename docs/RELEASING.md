# Releasing

Decision: [ADR-0006](adr/0006-release-from-conventional-commits.md).

## What a release is

A tag `vX.Y.Z` on `main`, and a GitHub release with `Queueify-X.Y.Z-win-x64.exe` and the notes from
`CHANGELOG.md`. `.github/workflows/release.yml` makes both: it runs when a change to `CHANGELOG.md` reaches
`main`, or when a tag is pushed by hand. It tests, builds the exe (`tools\package.ps1`), and only then creates
the tag and the release. Tags with a suffix (`v1.2.0-rc.1`) become pre-releases.

## Versions

SemVer on what users notice (after a pre-release such as `1.2.0-rc.1`, the next release is `1.2.0`):

- **major**: something users rely on changes or goes away (a data format other PCs can't read, a removed
  setting)
- **minor**: new features
- **patch**: fixes only

The version lives in `<Version>` of `Queueify\Queueify.csproj` and `Queueify.Core\Queueify.Core.csproj`;
the About section shows it.

## Cutting a release

The usual way is GitHub Actions. Nothing is tagged or published until the release pull request is merged.

1. `main` is green in CI.
2. In the Actions tab, run **Prepare release** with *Use workflow from* set to `main`. Leave the version empty
   to take it from the commits, or type `X.Y.Z` or `X.Y.Z-rc.N`. The run pushes the release commit to a
   `release/vX.Y.Z` branch. It creates no tag.
3. Read the changelog in the run's summary, as a user would. Open the pull request from the link there, by
   hand: a pull request opened with the workflow's token doesn't start CI.
4. Wait for **CI** and **UI tests** on that pull request. The UI tests are not a required check
   ([TESTING.md](TESTING.md#ui-tests-on-github)).
5. Merge it. The merge puts the new `CHANGELOG.md` on `main`, which starts **Release**.
6. **Release** builds the merged commit and runs the tests. If they pass, it creates the tag `vX.Y.Z` and the
   GitHub release with the exe and the notes.
7. Download the exe once and check it, as below.

Without Actions, from a Windows PC: `tools\release.ps1 -Preview`, then `tools\release.ps1` (or
`-Version 1.2.0-rc.1`), which writes the changelog and the version, commits `chore(release): vX.Y.Z` and
tags it, locally. It never pushes. Check with `git show vX.Y.Z`, then `git push origin main vX.Y.Z`. Only the
maintainer can push to `main` directly (the branch rule lets admins bypass it), so the release commit and its
tag arrive together. Run the UI suites locally against `tools\package.ps1`'s build first.

## When something goes wrong

- **The release branch already exists.** Prepare release stops when `release/vX.Y.Z` is on the remote. Merge
  its pull request, or close it and delete the branch, then run Prepare release again.
- **Prepare release says the last version isn't published yet.** That check applies when no version is typed.
  Wait for that version's Release run to finish, or type the version in.
- **The Release run failed after the merge.** Nothing is tagged or published. If the cause was on the
  runner (a timeout, a download), re-run the failed jobs. If it's a real bug, fix it in a pull request that
  also changes `CHANGELOG.md`, adding the fix to that version's section: a change to that file is what starts
  the release.
- **Other changes reached `main` before the release pull request was merged.** They ship in the release but
  are missing from its changelog. Close the pull request, delete the branch, and run Prepare release again.

The app updates itself from the latest release ([ADR-0009](adr/0009-update-from-github-releases.md)): it
looks for the asset `Queueify-X.Y.Z-win-x64.exe` in `https://github.com/PAumedes/Queueify/releases/download/`
and its SHA-256 digest. Never rename the asset or publish it elsewhere; pre-releases are never offered.

The one planned exception is the project's next name, Batea: versions after 1.5.1 also accept
`Batea-X.Y.Z-win-x64.exe` and `https://github.com/PAumedes/Batea/releases/download/`. Publish such a version
from this repository first, and rename the repository or the asset only afterwards: 1.5.1 and earlier can't
follow, and have to download the renamed version by hand. The repository must be named exactly `Batea`, with
the same capitals, because the updater compares the address exactly. The first renamed version should keep the
unpacked app's process name, `Queueify.exe` (`AssemblyName` in `Queueify\Queueify.csproj`): the version that
updates to it waits for a window of a process with that name (`NewQueueifyWindow` in
`Queueify\MainWindow.Updates.cs`, called from `RestartAppAsync` in `Queueify\MainWindow.Photo.cs`). A process
with another name would make it wait a minute beside the new copy. Never create another repository called
Queueify: GitHub would stop redirecting the old address, which every installed version asks.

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
