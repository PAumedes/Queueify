# Batea

[![CI](https://github.com/PAumedes/Batea/actions/workflows/ci.yml/badge.svg)](https://github.com/PAumedes/Batea/actions/workflows/ci.yml)

A "listen later" queue for the albums your magazines recommend. Type what the magazine says (or click
it on a photo of the page), press Enter, press Enter again. Batea finds the album on Tidal and
Spotify, saves it to your queue and opens it in the official app when you want to listen. Tick it when
you've heard it, rate it, move on.

Batea was called Queueify until version 1.5.3.

![The queue, with the Add albums panel on the left](docs/images/queue.png)

## Features

- One search box for **Tidal and Spotify** at once; the best match is highlighted, Enter adds it
- **Magazine photos**: drop a photo of the page and click the artist and the album instead of typing
  (Windows' built-in text recognition, offline and free)
- A queue and a Listened list with ratings, filters, order, cover view and "Surprise me"
- The **same queue on all your PCs**, through your own free Google Firebase project
- **English and Spanish**, light and dark, keyboard shortcuts everywhere, a quick tour and full Help (F1)
- **One exe**, no installer; optionally portable (a `Data` folder next to the exe)

## Download

1. Download `Batea-<version>-win-x64.exe` (about 18 MB) from the [latest release](https://github.com/PAumedes/Batea/releases/latest).
2. Put it in a folder of its own (say `Documents\Batea`) and run it from there.

**Coming from Queueify?** Your queue, settings and sync codes stay as they are: the data folder keeps its old
name, `%LOCALAPPDATA%\Queueify`. Versions 1.5.2 and 1.5.3 update to Batea from inside the app. Versions 1.5.1 and
older: download `Batea-<version>-win-x64.exe` by hand, use it in place of the old exe and delete the old one.
If the old exe was pinned to the taskbar, pin the new one.

Windows 10 (version 2004 or later) or Windows 11, 64-bit. Nothing else to install. Windows SmartScreen may
warn the first time because the app isn't signed: *More info → Run anyway*. The first start of each
version takes a moment longer, behind a small loading screen: the exe unpacks the app into `%LOCALAPPDATA%\Queueify\app` (about 70 MB)
and runs it from there. The copy of the previous version is removed by itself.

**Updates**: when a new version is out, a dot appears on Help, and Help → About offers it. *Update and restart*
downloads it, checks it against the release and puts it in place of your exe, under the same name. Help →
About → *Check for updates* asks right away; *Skip this version* stops one version from being offered at start; Settings → Updates turns off the check at start. (From 1.3.0 or
earlier, download 1.4.0 by hand once.)

Your queue, keys and layout live in `%LOCALAPPDATA%\Queueify` (Help → *Open data folder*). To move to a new
version by hand, replace the exe. An update keeps the name of your exe. You can rename it: the queue, the
portable `Data` folder and updates don't depend on the name. A taskbar pin does: it starts the exe you
downloaded by its path, so pin again after renaming. Pinned to the taskbar, Batea starts that exe rather than
its unpacked copy.

**Portable mode**: if there's a `Data` folder next to the exe that is empty or has Batea's files in it,
Batea keeps everything there instead, so a copy on a USB stick carries its queue along. To switch an
existing queue to portable mode, close Batea and move the files from `%LOCALAPPDATA%\Queueify` into
that `Data` folder. (A `Data` folder with other files in it, like your own, is left alone.)

**Coming from 1.2.0?** Replace the exe. 1.2.0 left an unpacked copy in `%TEMP%\.net\Queueify` that you can
delete.

**Coming from 1.1.0 (a zip with many files)?** Don't put the new exe in the old folder: it won't start
there. Either make a new folder with the new exe and your old `Data` folder next to it (portable), or move
what's inside your old `Data` folder into `%LOCALAPPDATA%\Queueify`. Then delete the old folder.

## First steps

Batea searches with free developer keys of your own (one service is enough; both is best). Open
**Settings** (gear at the bottom of the left bar):

- **Tidal**: create an app at <https://developer.tidal.com/dashboard>, paste its Client ID and Client
  secret into the Tidal card and click *Save and test*.
- **Spotify** (the account that owns the app needs Premium): create an app at
  <https://developer.spotify.com/dashboard> with Redirect URI `http://127.0.0.1:8888/callback` (required
  but unused) and *Web API* ticked, then paste its keys into the Spotify card.

*Save and test* runs a real search, so "Connected" means the keys work. Settings also has the app Play
opens, the country (only countries where both services work), text recognition languages, theme,
language and **Reset layout**.

![Settings](docs/images/settings.png)

## Same queue on several PCs

Click **Sync** in the left bar. On the first PC you connect a free Google Firebase project (Spark plan, no
credit card; the dialog lists every step), then paste the sync code on your other PCs. Changes go up a moment after you make them and come down when you switch back
to the window; when two PCs change the same album, the newest change wins.

Keep the sync code private: anyone who has it can see and change your queue. Someone who only knows your
Firebase project ID can't read your queue, but could use up its free daily quota; see [SECURITY.md](SECURITY.md). If you published security
rules from an earlier version, copy them again from the Sync dialog and publish them in Firebase.

**Or a Batea web server.** If you run the web app ([ADR-0010](docs/adr/0010-web-app-and-shared-queue.md)),
make a token in its Settings → Connect a PC, click **Sync**, choose *Connect to a Batea web server* and
paste the connect text (`queueify-web|https://…|token`). The server is then the shared queue, also for your
phone. A PC syncs with one place at a time: to switch between Firebase and a web server, disconnect first
(the queue stays on the PC and the other copy isn't touched). The token stays on that PC; revoke it in the web
app to cut that PC off. The address must be https (plain http only for `localhost`), and the app never follows a
redirect to another host.

## Web app (from your phone)

`Queueify.Web` is the same queue as a website you can host yourself: sign in with a password or a passkey,
add an album from your phone the moment someone recommends it, and see it on your PCs. On a phone the
**Add** page is the first thing you see after signing in, and the site installs to the home screen (PWA).
It has the same pages as the desktop app (To listen, Listened, Magazine photo, Help, Settings), English and
Rioplatense Spanish and light, dark or system theme (both under the *Language and theme* button; the
language otherwise follows the browser). Registration shows the password rules before you type.
The Spotify and Tidal keys stay on the server and are never sent to the browser.

```powershell
dotnet run --project Queueify.Web          # then open the address it prints
```

The first account that registers owns the server; after that registration is closed unless the server's
configuration sets `Batea:AllowRegistration` to `true`. Data lives under `Batea:DataDir`
(default `App_Data` beside the app: one folder per user, the Data Protection keys and `identity.db`, the account
database, created on first run; back the whole folder up as one). Design notes are in [docs/WEB_DESIGN.md](docs/WEB_DESIGN.md),
the decision in [ADR-0010](docs/adr/0010-web-app-and-shared-queue.md). To host it (Docker, a home PC behind a tunnel, a free VM) see [docs/HOSTING.md](docs/HOSTING.md). A forgotten password is reset on the server: [how](docs/HOSTING.md#forgotten-password).

## Magazine photos

Take the photo with your phone, get it onto the PC (Phone Link, WhatsApp Web, OneDrive…) and drop it into
the window, paste it with Ctrl+V or use *Open photo*. Click the artist line, then the album line.

For accents and ñ, install Spanish text recognition once per PC: *Install Spanish* on the photo page, or
Settings → *Text recognition*, which also installs English, Portuguese, French, Italian and German.
Windows asks for an administrator's permission. If anything goes wrong (permission declined, no
internet, updates managed by an organization), Batea says what happened and how to go on.

## Web version: photos, settings and your data

The web app (`Queueify.Web`, see [ADR-0010](docs/adr/0010-web-app-and-shared-queue.md)) has the same Help,
Settings and Magazine photo pages.

- **Magazine photo**: choose, take (phones open the camera), drop or paste a photo, then tap the artist and the
  album; *Search* opens the Add page with them. Photos are read by Tesseract in Spanish and English, then
  discarded: nothing is stored. Run the server with the `tesseract` program installed (`apt install
  tesseract-ocr`, or the Windows installer; `Ocr:TesseractPath` if it isn't on the PATH). The models download
  once, checked against a checksum; to manage them yourself set `Ocr:TessdataPath`
  ([ADR-0011](docs/adr/0011-web-ocr.md)). Limits live in the `Ocr` section: `MaxBytes`, `MaxPixels`,
  `Timeout`, `MaxConcurrent`.
- **Settings**: Spotify and Tidal keys are write-only (the page says *Configured* or *Not configured* and never shows
  them again), with a *Test keys* button; Play app, country, theme, language, reading language, the link to
  connect a PC, how to sign out everywhere, and *Delete my data*.
- **Your data**: download the queue as JSON or CSV; import the desktop's `queueify.db` (in
  `%LOCALAPPDATA%\Queueify`) or an exported JSON. Albums keep their identity, so importing twice never duplicates
  anything and an album you deleted on the web stays deleted.

Test it: `dotnet test --project Queueify.Web.Tests`. The real-engine test runs when `QUEUEIFY_TESSERACT` and
`QUEUEIFY_TESSDATA` are set.

## Privacy

Batea has no servers and no telemetry. It talks to Tidal and Spotify (searches, with your keys), to
your own Firebase project (only if you turn on sync) and to Windows Update (only when you install a text
recognition language). Your keys are stored unencrypted in `settings.json` in the data folder, like the
rest of your data, so treat that folder as private. See [SECURITY.md](SECURITY.md).

## Contributing

Start with [CONTRIBUTING.md](CONTRIBUTING.md): building, the test suites and the workflow (test-first,
Conventional Commits, pull requests with adversarial review). Design documents live in [`docs/`](docs/):

- [Architecture](docs/ARCHITECTURE.md) · [Engineering principles](docs/ENGINEERING.md) ·
  [Testing](docs/TESTING.md) · [Releasing](docs/RELEASING.md)
- [Decision records](docs/adr/README.md) · [Agent workflow](docs/AGENT_WORKFLOW.md)

## License

[GPL-3.0-or-later](LICENSE). Spotify and Tidal are trademarks of their owners; Batea isn't affiliated
with either. Their logos in the app come from [Simple Icons](https://simpleicons.org) (CC0).
The web app decodes photos with [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT) and Tesseract
(Apache-2.0, run as a separate program); both are permissive and need no license key to build a release
([ADR-0011](docs/adr/0011-web-ocr.md)).
