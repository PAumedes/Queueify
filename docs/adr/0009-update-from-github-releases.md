# ADR-0009: Update from GitHub releases, inside the app

- Status: Accepted
- Date: 2026-10-14

## Context

Updating meant noticing a new release, downloading it and replacing the exe by hand, keeping its name so a
taskbar pin still works. The download is a single exe ([ADR-0008](0008-native-aot-and-a-starter-exe.md)),
and while the app runs nothing has that exe open: the starter unpacks the app, starts it and exits.

## Decision

- At each start (unless turned off in Settings → Updates) and from **Help → About → Check for updates**, the
  app asks GitHub's API for the latest release (`api.github.com/repos/PAumedes/Queueify/releases/latest`, which
  skips drafts and pre-releases). It's offered only when its version is higher and it has an asset named
  `Queueify-<version>-win-x64.exe` under `https://github.com/PAumedes/Queueify/releases/download/` with a
  `sha256:` digest (GitHub computes one for every release asset).
- Found at start, it shows as a dot on Help (an InfoBadge, as Windows' guidance suggests for updates;
  Narrator reads "Help, new version available"); the offer itself, and everything that follows, is in Help →
  About, never over the pages. (1.4.0's first design put a bar under every page title: too big, and in the
  way.) Nothing is downloaded until the user clicks
  **Update and restart**. Then the exe is downloaded next to the one the user started, always into a new
  file (`<exe>.download`; a file already there is removed first, and if it can't be, nothing is updated; at
  most 256 MB; a download that sends nothing for 30 s gives up, a slow one doesn't, and **Cancel** stops
  either), and its SHA-256 compared with GitHub's. The new exe then replaces the old one in one step
  (MoveFileEx with REPLACE_EXISTING): the name is never free for a file someone else drops in the folder,
  no other name next to the exe is written (one could be a link to the user's files), and if it fails the
  exe is as it was. There's no backup copy: the old version is always on the releases page. A read-only exe
  is updated too.
- The app then restarts through the new exe, and its window stays (saying so) until the new version's
  window is open: the first start of a version unpacks for a few seconds. It waits for the starter however
  long that takes, so there are never two windows; if the new exe doesn't start (its starter says why),
  the bar says so and offers to download it again.
- A failed update says why in plain words and offers **Try again** and the release page.
- When the folder can't be written to, or the app wasn't started from a download (a build folder), the bar
  offers the release page instead.
- `QUEUEIFY_UPDATE_SERVER` points the check at a server on this PC (loopback `http` only, anything else is
  ignored), for the UI tests (`tests\ui\Queueify.UpdateUiTests.ps1`).

## Consequences

- One request to GitHub per start: GitHub sees the address and that Queueify is starting, nothing else;
  the setting turns it off. GitHub allows 60 unauthenticated requests an hour per address, plenty for a few
  starts a day.
- A closed offer comes back at the next start; **Skip this version** keeps that version from being offered at
  start (Check for updates still finds it, and a newer one is offered again).
- The release's asset name and its digest are now a contract: renaming the asset, or publishing it somewhere
  else, breaks updating for everyone on older versions ([RELEASING.md](../RELEASING.md)).
- Versions after 1.5.1 also accept the project's next name, Batea, in the asset's name and in the repository's
  address (same owner), so the rename can reach installed copies through a normal update.
- The trust is GitHub's: the digest comes from the same API as the download link, over HTTPS. It catches a
  broken or tampered download, not a release published by someone who took over the maintainer's account.
  Signing the exe would cover that (see ADR-0008 about where a signature would go).
- The downloaded exe has no "downloaded from the internet" mark, so SmartScreen doesn't ask again.
- 1.3.0 and earlier can't update themselves: 1.4.0 has to be downloaded once by hand.

## Alternatives considered

- **A separate updater exe**: not needed, since the exe isn't in use while the app runs.
- **Only a notice with a link**: simpler, but leaves the rename-and-keep-the-name dance to the user.
- **Checking once a day**: more state to keep for little saving.
