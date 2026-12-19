# Amiga PCB Explorer — WPF

A native WPF board viewer that does what the old amigapcb.org explorer did, reading the
board data from the forked `amigapcb-data` repository. **No WebView, no network** — every
byte comes from local JSON files. Real WPF vector rendering throughout.

## Data

- Board data: Chris (Scrat), Amiga PCB Explorer, published by Stefan Kotte under
  **CC BY-SA 4.0** — github.com/stefanskotte/amigapcb-data (local fork: `amigapcb-data/`).
- The app reads `index.json`, and per board: `pcb-info.json`, `parts.json` and
  `layers/<NAME>.json` — the raw formats, exactly as published.

The viewer replicates the coordinate handling of the reference converter
(`amiga-board-view/tools/amigapcb_board.py`):

- Layer artwork: pixels at the board's dpi → mm, y flipped (`px/dpi*25.4, −py/dpi*25.4`).
- Parts: inches → mm (`in*25.4`).
- Per-board alignment offset: each sampled pin votes for the shift that lands it on a
  flashed pad/via of the TOP or BOT layer, quantised to 0.005 in; the most common shift
  wins. The offset differs from board to board (it is shown in the Board panel).
- Pins that land off the board extent (registration marks / data slips) are set aside,
  exactly like the converter; the extent itself is the largest group of TOP/BOT flashes
  with lone marks dropped and 15 mm gaps split.
- "Pins on copper" is a sanity metric: a pin counts when a flashed pad or via on its own
  side lies within 0.15 mm of it (bottom non-through-hole pins count against BOT).

## Features

- Board list for all 10 boards from the index.
- Vector rendering of every layer (stroked paths with their aperture widths, flashed
  pads/vias/drills), with per-layer visibility toggles.
- Zoom (mouse wheel), pan (drag), Fit button.
- Part labels and optional part boxes.
- Click a pin: shows reference, pin number, net name, node, through-hole state and side;
  every pin sharing the node is highlighted (the net).
- Search: by part reference (with or without the `X` prefix) or by net name / node.

## Build and run

Requires the .NET SDK (9 or 10) and Windows.

```powershell
cd AmigaPcbExplorer
dotnet run
```

The data folder is found automatically (a sibling `amigapcb-data` folder is searched for
upwards from the executable), or via the `AMIGAPCB_DATA` environment variable, or as a
command-line argument; a folder picker is offered otherwise and the choice is remembered.

Self-test without a window (loads every board and prints alignment statistics):

```powershell
dotnet run -- --selftest [path-to-amigapcb-data]
```

## Known limits

- Power planes (VCC/GND) are not traced as copper regions, as in the original data; their
  nets still come from the pin lists.
- The A500 netlist has known quirks in the source data (copied-down names on node-0 pins);
  names are shown as published.
- No schematic is available for any board (`has_schematic` is absent in the data).