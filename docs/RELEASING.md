# Releasing

Decision: [ADR-0006](adr/0006-release-from-conventional-commits.md).

## What a release is

A tag `vX.Y.Z` on `main`, and a GitHub release with `Queueify-X.Y.Z-win-x64.exe` and the notes from
`CHANGELOG.md`. `.github/workflows/release.yml` makes both. It runs when a change to `CHANGELOG.md` reaches
`main`, or when a tag is pushed by hand. It tests and builds the exe (`tools\package.ps1`), and only then
publishes the release, creating the tag too if it doesn't exist yet. Tags with a suffix (`v1.2.0-rc.1`) become
pre-releases.

## Versions

SemVer on what users notice (after a pre-release such as `1.2.0-rc.1`, the next release is `1.2.0`):

- **major**: something users rely on changes or goes away (a data format other PCs can't read, a removed
  setting)
- **minor**: new features
- **patch**: fixes only

The version lives in `<Version>` of three project files: `Queueify\Queueify.csproj`,
`Queueify.Core\Queueify.Core.csproj` and `Queueify.Launcher\Queueify.Launcher.csproj`. The About section
shows it.

## Cutting a release

The usual way is GitHub Actions. Nothing is tagged or published until the release pull request is merged.

1. `main` is green in CI.
2. In the Actions tab, run **Prepare release** with *Use workflow from* set to `main`. Leave the version empty
   to take it from the commits, or type `X.Y.Z` or `X.Y.Z-rc.N`. The run pushes the release commit to a
   `release/vX.Y.Z` branch. It creates no tag.
3. Read the changelog in the run's summary, as a user would. Then open the pull request yourself from the link
   there: one opened with the workflow's token doesn't start CI. To reword an entry, edit `CHANGELOG.md` on
   the release branch, keeping the `## [X.Y.Z]` heading and each entry's commit hash. If `tools/firestore.rules`
   changed, add to that version's section that users must copy and publish the rules again.
4. Wait for **CI** and **UI tests** on that pull request. The UI tests are not a required check
   ([TESTING.md](TESTING.md#ui-tests-on-github)).
5. Merge it. The merge puts the new `CHANGELOG.md` on `main`, which starts **Release**.
6. **Release** builds the merged commit and runs the tests. If they pass, it creates the tag `vX.Y.Z` and the
   GitHub release with the exe and the notes.
7. Download the exe once and check it, as in the [self-check](#self-check-of-the-download).

Without Actions, from a Windows PC: `tools\release.ps1 -Preview`, then `tools\release.ps1` (or
`-Version 1.2.0-rc.1`), which writes the changelog and the version, commits `chore(release): vX.Y.Z` and
tags it, locally. It never pushes. Check with `git show vX.Y.Z`, then `git push origin main vX.Y.Z`. Only the
maintainer can push to `main` directly (the branch rule lets admins bypass it), so the release commit and its
tag arrive together. Run the UI suites locally against `tools\package.ps1`'s build first.

## When something goes wrong

- **The release branch already exists.** Prepare release stops when `release/vX.Y.Z` is on the remote. To
  publish that release, merge its pull request (open it first if there is none). Otherwise, close it, delete
  the branch and run Prepare release again.
- **Prepare release says the last version isn't published yet.** That check applies when no version is typed.
  Wait for that version's Release run to finish; if it failed, see the entries below. Don't type a version to
  get past this: the new changelog would list that version's changes again. Type one only when giving up on the
  unpublished version, and delete its section from `CHANGELOG.md` in the release pull request.
- **Other changes reached `main` while the release pull request was open.** The Release run stops before it
  builds, and prints the lines missing from the changelog. Add them to that version's section in a pull request;
  merging it starts the release again. To avoid this, close the release pull request, delete the branch and
  prepare again before merging.
- **The build failed after the merge, for a passing reason** (a timeout, a download). Nothing is tagged yet.
  Re-run the failed jobs.
- **The build failed because of a real bug.** Fix it in a pull request that also adds a line to that version's
  section, with the same text as the commit's subject. For a squash merge, use the pull request's title instead:
  it's the easier way, since with a merge commit every commit needs its own line. A line is `- **scope:** text`,
  with the scope part only when there is one; the commit hash is optional. `Get-UnlistedCommits` in
  `tools\release.ps1` is what checks it. Merging starts the release again.
- **A release pushed from a PC failed.** Its tag exists already, so merging a fix releases nothing. Re-run the
  failed jobs, or fix the bug and release the next patch version.
- **GitHub refuses to create the tag.** This may happen if a workflow file changed on `main` during the build.
  It has not been seen yet. If it happens, push the tag by hand, on the commit the build ran on.

## What installed copies expect

The app updates itself from the latest release ([ADR-0009](adr/0009-update-from-github-releases.md)): it
looks for the asset `Queueify-X.Y.Z-win-x64.exe` in `https://github.com/PAumedes/Queueify/releases/download/`
and its SHA-256 digest. Never rename the asset or publish it elsewhere; pre-releases are never offered.

The project's next name is Batea. Versions after 1.5.1 also accept `Batea-X.Y.Z-win-x64.exe` from
`https://github.com/PAumedes/Batea/releases/download/`. First publish at least one version after 1.5.1 from
this repository under the `Queueify-` name, so installed copies learn the new names. Rename the repository or
the asset only afterwards: copies still on 1.5.1 or earlier can't follow, and have to download the renamed
version by hand. The repository must be named exactly `Batea`, with the same capitals, because the updater
compares the address exactly. Renamed versions keep the process name `Queueify.exe` (`AssemblyName` in
`Queueify\Queueify.csproj`, also written in `Queueify.Launcher\Program.cs`) for as long as older copies may
update to them. The version that updates to one waits for a window of a process with that name
(`NewQueueifyWindow` in `Queueify\MainWindow.Updates.cs`, called from `RestartAppAsync` in
`Queueify\MainWindow.Photo.cs`). Under another name it waits up to a minute beside the new copy. Never create
another repository called Queueify: GitHub would stop redirecting the old address, which every installed
version asks.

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
