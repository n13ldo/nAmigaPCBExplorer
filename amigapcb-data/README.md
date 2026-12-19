# Amiga PCB Explorer board data

Board data for ten original Commodore Amiga motherboards, made by Chris (Scrat) for the Amiga PCB Explorer at amigapcb.org. The site closed on 15 December 2026.

It is published here by Stefan Skotte under CC BY-SA 4.0 (see `LICENSE`), credited to Chris. Stefan holds the agreement for this data, which passed to him from the last host of a copy of it. Amiga Board View (https://github.com/stefanskotte/amiga-board-view) uses it.

## Boards

| id | Board | Chris's note |
|---|---|---|
| a500r8a | A500 Rev 8A | Last known production revision, stripped-down A500+ board. |
| a600r2a | A600 Rev 2A (beta) | Rev 2 pre-production board, Gayle -02. ATTENTION: Board layout has several issues, use with caution! |
| a1200r1d1 | A1200 Rev 1D.1 (beta) | Common production revision, has half-length clockport header. Mouse port connected via ribbon cable. |
| a1200r2b | A1200 Rev 2B | Late production revision, uses 512k x 8 DRAM chips and Budgie Rev.A. Mouse port on separate panel. |
| a4kr2 | A4000D Rev 2 | Early production revision, NiCd battery. |
| a4k | A4000D Rev B | Most common board revision with NiCd battery. |
| a4ktr4 | A4000T Rev.4 (Beta) | Last production revision. Board has minor issues with the current code base. |
| cd32r3 | CD32 Rev 3 (beta) | First production revision. |
| cd32r4 | CD32 Rev 4.1 (beta) | Late production revision, also known as the "French version". |
| a2386 | A2386sx Rev 1.0 (beta) | A2386SX bridge board. No netlist. |

## Files

The files are exactly as the Explorer served them, as JSON.

- `index.json`: the board list.
- `boards/<id>/board.json`: name and notes.
- `boards/<id>/pcb-info.json`: size (inches), layer list, 200 dpi.
- `boards/<id>/parts.json`: parts, with each pin's position (inches) and net name from the netlist. An empty net name means none was recorded.
- `boards/<id>/layers/<LAYER>.json`: the layer's artwork in pixels at 200 dpi, as paths (aperture width, start and points) and flashes (pads, vias, holes).
  - `TOP` and `BOT` are copper; `VCC`, `GND`, `IN1` and `IN2` are inner layers.
  - `SMT` and `SMB` are solder mask; `SST` and `SSB` are silkscreen; `DRL` holds the drills.

Nothing here has been checked against a physical board by the publisher. Measure before you cut or bridge.
