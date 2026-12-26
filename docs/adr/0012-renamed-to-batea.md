# ADR-0012: The project is called Batea

- Status: Accepted
- Date: 2026-12-25

## Context

The app was called Queueify. Its name is close to Spotify's: it ends in "-ify" too. Spotify's developer policy
(<https://developer.spotify.com/policy>) rejects app names that sound or look confusingly like Spotify, and the app
uses Spotify's search. The desktop app and the web server share one name, so both change together.

Renaming touches many things that people already have: the data folder `%LOCALAPPDATA%\Queueify`, the sync codes
and connect texts that other PCs hold, the browser cookies and the stored secrets, and installed copies that look
for a process called `Queueify` after an update (1.5.2 and 1.5.3).

## Decision

The project and the app are called **Batea**. The download is `Batea-<version>-win-x64.exe`, the repository is
`PAumedes/Batea`, and the web server's settings are `Batea__Name` (the old `Queueify__Name` still works, and
`Batea__` wins when both are set).

Everything that holds saved data, paired devices or the behavior of installed copies keeps its old name. The list
is in [ARCHITECTURE.md](../ARCHITECTURE.md#names-that-stay-queueify). Project folders, namespaces and file names
also keep their names: changing them is a large change without a benefit to users.

## Consequences

- Users see the new name in the app, the window title, the download and the web pages. Their queue, settings,
  sync codes and browser sessions are not touched.
- A user who updates from inside the app keeps the old exe file name. They can rename it, but then must pin it
  to the taskbar again.
- Installed copies 1.5.2 and 1.5.3 update to the new name from inside the app. Versions 1.6.0 and later take
  releases only from `PAumedes/Batea`, so the repository had to be renamed first. Copies of 1.5.1 and older need a
  manual download.
- The old names stay in the code and in the docs for a long time. New contributors will see both names; the
  architecture document says which is which.
- A server keeps its data where it was. A new data folder or volume starts an empty server, so the upgrade
  guide in [HOSTING.md](../HOSTING.md) says to keep the same one.

## Alternatives considered

- **Keep Queueify.** Rejected: the name is too close to Spotify's to be safe for an app that uses Spotify's
  catalog.
- **Rename the code and the saved data too.** Rejected: a large, risky change. It would break the stored secrets,
  the paired PCs and the installed copies, for no change users would notice.
