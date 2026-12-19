# nAmigaPCBExplorer

Two native C# desktop implementations of the retired **Amiga PCB Explorer**
(amigapcb.org by Chris "Scrat"), plus a localhost browser viewer that re-implements
the original site. The WPF project is the original Windows implementation; the
Avalonia project — a port contributed by **Martin Conley** — re-implements the same
viewer for Windows, macOS and Linux, so the app is no longer Windows-only. Both are
fully offline: no network calls at runtime — boards come from the embedded dataset
(WPF) or a local `amigapcb-data/` folder (Avalonia).

## Contents

| Folder | What it is |
|---|---|
| `AmigaPcbExplorer/` | WPF desktop app (Windows): vector PCB rendering from layer paths/flashes, per-board alignment, layer toggles, part outlines and labels, rotate-left/rotate-right view rotation, click-a-pin net→trace highlighting with a cycling palette, light/dark theme, custom titlebar, first-run attribution dialog, embedded board data, single-file publish profile. |
| `AmigaPcbExplorer.Avalonia/` | Avalonia desktop app (Windows/macOS/Linux), port by Martin Conley: the same viewer with standard OS window controls, board/layer selection, vector artwork, zoom/pan, labels, part boxes, pin inspection, part/net search, coloured net highlights, light/dark preference, canvas rotation, headless self-test and render checks. |
| `Tests/` | Framework-free unit tests for the WPF project (loader maths, alignment, net assignment, view rotation, settings round-trip). |
| `scripts/` | `build.py` — self-contained macOS/Linux distribution packaging of the Avalonia app. |
| `Licenses/` | Third-party licence texts shipped inside the packaged builds. |
| `pcb-site/` | Vanilla JS + canvas viewer (`explorer.html`) and home page (`index.html`). Runs over `http://127.0.0.1:8123` against `amigapcb-data/`, or over `file://` after generating the data wrapper scripts. |
| `amigapcb-data/` | Board data for 10 boards (a1200r1d1, a1200r2b, a2386, a4k, a4kr2, a4ktr4, a500r8a, a600r2a, cd32r3, cd32r4). Copied **unmodified** from the source repository; licensed CC BY-SA 4.0 (see its `LICENSE`). |

## Build and run the apps

WPF (Windows single-file release):

```
dotnet build AmigaPcbExplorer/AmigaPcbExplorer.csproj
dotnet publish AmigaPcbExplorer/AmigaPcbExplorer.csproj -p:PublishProfile=SingleFile
```

Produces `AmigaPcbExplorer/bin/publish/singlefile/nAmigaPCBExplorer.exe`
(self-contained, ~69 MB). The board data is embedded in the exe, so the single file
runs with no external folder; an external `amigapcb-data/` (argument,
`AMIGAPCB_DATA`, walk-up or saved config) still takes precedence when present.
Regenerate the embedded copy after data changes with
`pwsh AmigaPcbExplorer/tools/embed-data.ps1`.

Avalonia (Windows, macOS, Linux):

```
dotnet run --project AmigaPcbExplorer.Avalonia -- amigapcb-data
```

macOS and Linux self-contained packages of the Avalonia app:

```
python3 scripts/build.py            # osx-arm64 osx-x64 linux-x64 linux-arm64
```

Requires the .NET SDK. Each package carries its own runtime and a copy of the board
data folder — no SDK, account or internet connection is needed to run it. macOS
packages are ad-hoc signed, not Developer ID signed or notarised: if macOS blocks a
downloaded copy, use System Settings → Privacy & Security → Open Anyway. Linux needs
a graphical desktop (X11/XWayland) plus the system libraries Avalonia/.NET require
(typically `libx11-6 libice6 libsm6 libfontconfig1 libxext6 libxrender1` on Ubuntu).
Each package includes a launcher script and, on Linux, a `.desktop` template to edit
or install.

The macOS and Linux packages attached to the GitHub releases were built and signed
by **Martin Conley**: Developer ID signing by Viora Mobile Ltd with hardened
runtime and a secure timestamp, and the macOS packages are **notarised by Apple**.
The ad-hoc-signed packages produced by `scripts/build.py` remain available from
source.

Headless verification, no display required:

```
dotnet run --project AmigaPcbExplorer.Avalonia -- --selftest amigapcb-data
dotnet run --project AmigaPcbExplorer.Avalonia -- --render amigapcb-data out.png
dotnet run --project Tests/UnitTests          # WPF unit tests
```

## Run the site

```
python -m http.server 8123 --bind 127.0.0.1     # from the repository root
```

Then open `http://127.0.0.1:8123/pcb-site/index.html`.

For `file://` use, generate the wrapper scripts once (they are generated artefacts
and are not committed):

```
node pcb-site/make-data-js.js
```

## Changes

- **0.1.4** — Cross-platform release. Added the `AmigaPcbExplorer.Avalonia` project: a
  Windows/macOS/Linux implementation of the viewer built on Avalonia, contributed by
  Martin Conley and merged into the solution alongside the untouched WPF project, so the
  app is no longer Windows-only. The Avalonia app gains canvas rotate-left/rotate-right
  buttons (90° per click, rotation about the view centre, labels kept upright) with the
  view-rotation maths corrected (Avalonia's `Matrix.CreateRotation` takes radians) and
  drag-to-pan following the cursor under rotation. The window title shows the app
  version, and the right-hand info panel is merged into the left sidebar (single panel). Both
  projects now carry the same product version. Packaging: self-contained macOS/Linux
  distributions via `scripts/build.py`, headless self-test and render checks, and a data
  folder next to the packaged binary. The released macOS and Linux packages were built
  and signed by Martin Conley; the macOS packages are notarised by Apple.
- **0.1.3** — Render performance: board artwork is rasterised once per view state and blitted
  while panning; labels, highlight traces and brushes are cached instead of rebuilt per frame;
  wheel zoom blits a scaled copy and sharpens when it settles.
- **0.1.2** — Embedded board data: the single-file exe carries `amigapcb-data` inside it
  (`AmigaPcbExplorer/Assets/amigapcb-data.zip`, regenerated by
  `AmigaPcbExplorer/tools/embed-data.ps1`), so the release runs with no external folder.
- **0.1.1** — Added canvas rotation (rotate-left / rotate-right buttons in the WPF app and the
  browser viewer); MVVM code layout (view-model driven windows, `Views/` folder for WPF XAML,
  persisted label/box options).
- **0.1.0** — Initial release: WPF board viewer, localhost browser viewer, single-file publish.

## Attribution

- Original site and board data: **Amiga PCB Explorer** by Chris "Scrat", amigapcb.org (retired).
- Avalonia cross-platform port: **Martin Conley** (external contribution, merged into this
  repository alongside the WPF implementation).
- Data source: <https://github.com/n13ldo/amigapcb-data> — CC BY-SA 4.0.
- Browser viewer concept: <https://github.com/n13ldo/amiga-board-view> (GPL-3.0); the viewer
  and the WPF app in this repository are independent re-implementations, not forks of its code.
- License text: <https://creativecommons.org/licenses/by-sa/4.0/>

## Licence

- **Code** in this repository (desktop app, site scripts, build tooling): MIT — see `LICENSE`.
- **Data** (`amigapcb-data/`): CC BY-SA 4.0 — see `amigapcb-data/LICENSE`. The data is
  shared unmodified; any adapted data derivatives must remain CC BY-SA 4.0.
- **Changes marked:** this repository adds a new WPF implementation, an Avalonia port
  (Martin Conley) and a new browser viewer; the board data JSON files are byte-identical
  to the source repository; the
  `pcb-site/data/*.js` file-mode wrappers are generated by `make-data-js.js` and excluded.