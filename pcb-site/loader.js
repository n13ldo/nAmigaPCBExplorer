/* Amiga PCB Explorer — data loader.
   Ports the offline loading done by the WPF explorer and the Amiga Board View
   converters: Gerber-style layer JSON (px, y down) to mm (y up), pin/parts
   inches to mm, per-board alignment by pin-to-flash voting, board extent from
   the TOP/BOT flash group. No network beyond localhost; no external assets. */
"use strict";

const PCB = (() => {
  const MM_PER_IN = 25.4;

  const LAYER_COLORS = {
    TOP: [0xc8, 0x71, 0x37], BOT: [0x4a, 0x86, 0xb8],
    IN1: [0xe0, 0x7b, 0x39], IN2: [0x9c, 0x5a, 0x28],
    VCC: [0xd4, 0xaf, 0x37], GND: [0x8a, 0x9a, 0xa8],
    SST: [0xf2, 0xf2, 0xec], SSB: [0xf2, 0xf2, 0xec],
    SMT: [0x2e, 0x7d, 0x32], SMB: [0x2e, 0x7d, 0x32],
    DRL: [0x30, 0x30, 0x30]
  };
  const DRAW_ORDER = { GND: 0, VCC: 1, IN1: 2, IN2: 3, BOT: 4, SMB: 5, TOP: 6, SMT: 7, SST: 8, SSB: 9, DRL: 10 };
  const isMaskLike = (n) => ["SMT", "SMB", "VCC", "GND"].includes(n);
  const layerColor = (n) => LAYER_COLORS[n] || [0x80, 0x80, 0x80];
  const drawOrder = (n) => DRAW_ORDER[n] ?? 11;

  const FILE_MODE = typeof location !== "undefined" && location.protocol === "file:";
  window.PCB_FILES = window.PCB_FILES || {};
  const fileCache = new Map();

  function loadScript(src) {
    return new Promise((resolve, reject) => {
      const s = document.createElement("script");
      s.src = src;
      s.onload = () => resolve();
      s.onerror = () => reject(new Error("cannot load " + src));
      document.head.appendChild(s);
    });
  }

  // On file:// pages the browser blocks fetch and XHR for sibling files, but not
  // classic <script> loads. make-data-js.js emits one wrapper per JSON file that
  // stores the parsed object in window.PCB_FILES under the same url the loader uses.
  async function fetchJson(url) {
    if (FILE_MODE) {
      const rel = url.replace(/^(\.\.\/)+amigapcb-data\//, "");
      if (!fileCache.has(rel)) fileCache.set(rel, loadScript("data/" + rel + ".js"));
      await fileCache.get(rel);
      const value = window.PCB_FILES[url];
      if (!value) throw new Error("missing local data wrapper for " + url +
        " (run: node pcb-site/make-data-js.js)");
      return value;
    }
    const r = await fetch(url, { cache: "no-cache" });
    if (!r.ok) throw new Error(url + " -> HTTP " + r.status);
    return r.json();
  }

  async function loadIndex(base) {
    const j = await fetchJson(base + "/index.json");
    const boards = (j.data && j.data.boards) || [];
    if (!boards.length) throw new Error("index.json has no boards");
    return boards;
  }

  function align(pinsMm, flashMm) {
    // Deduplicate flashes at 0.01 mm.
    const seen = new Set();
    const fl = [];
    for (const f of flashMm) {
      const k = Math.round(f[0] * 100) + "," + Math.round(f[1] * 100);
      if (!seen.has(k)) { seen.add(k); fl.push(f); }
    }
    if (!fl.length) return [0, 0];

    // Sample pins deterministically, up to 400.
    let sample = pinsMm;
    if (sample.length > 400) {
      sample = [];
      const step = pinsMm.length / 400;
      for (let i = 0; i < 400; i++) sample.push(pinsMm[(i * step) | 0]);
    }

    const q = 0.005 * MM_PER_IN; // 0.127 mm
    const counts = new Map();
    for (const p of sample)
      for (const f of fl) {
        const key = Math.round((f[0] - p[0]) / q) + "," + Math.round((f[1] - p[1]) / q);
        counts.set(key, (counts.get(key) || 0) + 1);
      }

    let best = [0, 0], bestCount = -1;
    for (const [key, c] of counts)
      if (c > bestCount) {
        const [a, b] = key.split(",").map(Number);
        bestCount = c; best = [a * q, b * q];
      }
    return best;
  }

  function buildGrid(items, cell) {
    const grid = new Map();
    for (const it of items) {
      const key = Math.floor(it[0] / cell) + "," + Math.floor(it[1] / cell);
      if (!grid.has(key)) grid.set(key, []);
      grid.get(key).push(it);
    }
    return grid;
  }

  function nearInGrid(grid, x, y, r) {
    const cx = Math.floor(x), cy = Math.floor(y);
    const n = Math.ceil(r) + 1;
    let best = null, bd = r;
    for (let ix = cx - n; ix <= cx + n; ix++)
      for (let iy = cy - n; iy <= cy + n; iy++) {
        const list = grid.get(ix + "," + iy);
        if (!list) continue;
        for (const it of list) {
          const d = Math.hypot(it[0] - x, it[1] - y);
          if (d <= bd) { bd = d; best = it; }
        }
      }
    return best;
  }

  function span(v) {
    const groups = [[v[0]]];
    for (let i = 1; i < v.length; i++) {
      if (v[i] - groups[groups.length - 1][groups[groups.length - 1].length - 1] > 15) groups.push([v[i]]);
      else groups[groups.length - 1].push(v[i]);
    }
    groups.sort((a, b) => b.length - a.length);
    const g = groups[0];
    if (g.length >= 0.8 * v.length) return [g[0], g[g.length - 1]];
    let a = 0, b = v.length - 1;
    while (b - a > 1 && v[a + 1] - v[a] > 10) a++;
    while (b - a > 1 && v[b] - v[b - 1] > 10) b--;
    return [v[a], v[b]];
  }

  function flashExtent(flashes) {
    const seen = new Set();
    const pts = [];
    for (const f of flashes) {
      const k = Math.round(f[0] * 100) + "," + Math.round(f[1] * 100);
      if (!seen.has(k)) { seen.add(k); pts.push(f); }
    }
    if (pts.length < 4) return null;

    const grid = new Map();
    for (const p of pts) {
      const key = Math.floor(p[0] / 10) + "," + Math.floor(p[1] / 10);
      if (!grid.has(key)) grid.set(key, []);
      grid.get(key).push(p);
    }
    const alone = (p) => {
      const cx = Math.floor(p[0] / 10), cy = Math.floor(p[1] / 10);
      for (let i = -1; i <= 1; i++)
        for (let j = -1; j <= 1; j++) {
          const list = grid.get((cx + i) + "," + (cy + j));
          if (!list) continue;
          for (const q of list)
            if (q !== p && Math.hypot(q[0] - p[0], q[1] - p[1]) <= 10) return false;
        }
      return true;
    };
    let kept = pts.filter((p) => !alone(p));
    if (kept.length < 0.9 * pts.length) kept = pts;

    const xs = kept.map((p) => p[0]).sort((a, b) => a - b);
    const ys = kept.map((p) => p[1]).sort((a, b) => a - b);
    const [l, r] = span(xs);
    const [b, t] = span(ys);
    return [l - 2, b - 2, r + 2, t + 2];
  }

  function onCopperPercent(pins, top, bot) {
    const topGrid = buildGrid(top, 1.0);
    const botGrid = buildGrid(bot, 1.0);
    let on = 0;
    for (const pin of pins) {
      const grid = pin.side === "BOT" && !pin.through ? botGrid : topGrid;
      if (nearInGrid(grid, pin.x, pin.y, 0.15)) on++;
    }
    return pins.length ? 100 * on / pins.length : 0;
  }

  async function loadBoard(base, summary) {
    const dir = base + "/boards/" + summary.id;
    const info = (await fetchJson(dir + "/pcb-info.json")).data;
    let partsData = null;
    try { partsData = (await fetchJson(dir + "/parts.json")).data; } catch { partsData = null; }

    const dpi = info.dpi > 0 ? info.dpi : 200;
    const mmPerPx = MM_PER_IN / dpi;

    const board = {
      id: summary.id, name: summary.name, info: summary.info || "", dpi, mmPerPx,
      layers: [], parts: [], pins: [], pinsByNode: new Map(),
      ox: 0, oy: 0, onPad: 0, netTraces: 0, worldBox: [0, 0, 100, 100]
    };

    const alignFlashes = [], topFlashes = [], botFlashes = [], holeFlashes = [];
    const allFlashes = [];
    let aMinX = Infinity, aMinY = Infinity, aMaxX = -Infinity, aMaxY = -Infinity;
    const track = (x, y) => {
      if (x < aMinX) aMinX = x; if (y < aMinY) aMinY = y;
      if (x > aMaxX) aMaxX = x; if (y > aMaxY) aMaxY = y;
    };

    for (const decl of info.layers || []) {
      const declName = String(decl.layer || decl.name || "");
      const name = declName.toUpperCase();
      let ld = null;
      try { ld = (await fetchJson(dir + "/layers/" + declName + ".json")).data.layer; } catch { ld = null; }
      if (!ld) continue;

      // Paths grouped by aperture; one drawing batch per group (all figures
      // inside a single path2D per group).
      const strokeGroups = new Map();
      const traces = [];
      for (const p of ld.paths || []) {
        if (!(p.ap_w > 0) || !p.start) continue;
        const pts = [p.start].concat(p.points || []);
        if (!pts.length) continue;
        const key = Math.round(p.ap_w * 1000) / 1000 + "," + Math.round(p.ap_h * 1000) / 1000;
        if (!strokeGroups.has(key)) strokeGroups.set(key, []);
        strokeGroups.get(key).push(pts);
        // Per-trace record (world mm, y up) for net highlighting.
        traces.push({
          pts: pts.map((pt) => [pt.x * mmPerPx, -pt.y * mmPerPx]),
          penMm: Math.max(p.ap_w, p.ap_h || 0) * mmPerPx,
          e0: -1, e1: -1, net: null
        });
      }
      const strokes = [];
      for (const [key, list] of strokeGroups) {
        const penMm = Math.max(...key.split(",").map(Number)) * mmPerPx;
        strokes.push({ penMm, list });
        for (const pts of list) for (const pt of pts) track(pt.x * mmPerPx, -pt.y * mmPerPx);
      }

      // Flashes as ellipses in mm, y up.
      const fills = [];
      for (const f of ld.flashes || []) {
        const c = [f.x * mmPerPx, -f.y * mmPerPx];
        fills.push({ x: c[0], y: c[1], rx: Math.max(f.ap_w, f.ap_h || 0) * 0.5 * mmPerPx, ry: Math.max(f.ap_h, f.ap_w || 0) * 0.5 * mmPerPx });
        track(c[0], c[1]);
        allFlashes.push(c);
        if (name === "TOP") { alignFlashes.push(c); topFlashes.push(c); }
        else if (name === "BOT") { alignFlashes.push(c); botFlashes.push(c); }
        else if (name === "DRL") holeFlashes.push(c);
      }

      board.layers.push({
        name, color: layerColor(name), mask: isMaskLike(name),
        strokes, fills, traces, netPaths: new Map(), order: drawOrder(name)
      });
    }
    board.layers.sort((a, b) => a.order - b.order);

    // Parts and pins: inches -> mm, y up.
    for (const [key, c] of Object.entries((partsData && partsData.comp) || {})) {
      if (!c) continue;
      const part = {
        ref: c.comp || key, x: c.x * MM_PER_IN, y: c.y * MM_PER_IN,
        side: String(c.layer || "").toUpperCase() === "BOT" ? "BOT" : "TOP",
        partNo: c.partNo || "", status: c.status || "", pins: []
      };
      for (const [pk, p] of Object.entries(c.pins || {})) {
        if (!p) continue;
        part.pins.push({
          ref: part.ref, pinNo: p.pin || pk, node: (p.node || "").trim(),
          netname: (p.netname || "").trim(), x: p.x * MM_PER_IN, y: p.y * MM_PER_IN,
          side: part.side, through: false, offBoard: false
        });
      }
      if (part.pins.length) { board.parts.push(part); board.pins.push(...part.pins); }
    }
    if (!board.pins.length) throw new Error("parts.json lists no pins");

    // Alignment vote, then apply to parts and pins.
    const [ox, oy] = align(board.pins.map((p) => [p.x, p.y]), alignFlashes);
    board.ox = ox; board.oy = oy;
    for (const part of board.parts) { part.x += ox; part.y += oy; }
    for (const pin of board.pins) { pin.x += ox; pin.y += oy; }

    // Through-hole: pin sitting on a drill flash.
    const holeGrid = buildGrid(holeFlashes, 1.0);
    for (const pin of board.pins) pin.through = !!nearInGrid(holeGrid, pin.x, pin.y, 0.2);

    board.onPad = onCopperPercent(board.pins, topFlashes, botFlashes);

    // Net -> trace mapping, mirroring BoardLoader.AssignNets in the WPF app:
    // pins seed nets on the pads/vias they sit on, traces inherit from their
    // endpoints and the label propagates along connected copper until stable.
    const fGrid = new Map();
    allFlashes.forEach((c, i) => {
      const k = Math.floor(c[0]) + "," + Math.floor(c[1]);
      if (!fGrid.has(k)) fGrid.set(k, []);
      fGrid.get(k).push(i);
    });
    const nearIndex = (x, y, r) => {
      const cx = Math.floor(x), cy = Math.floor(y), n = Math.ceil(r) + 1;
      let best = -1, bd = r;
      for (let ix = cx - n; ix <= cx + n; ix++)
        for (let iy = cy - n; iy <= cy + n; iy++) {
          const list = fGrid.get(ix + "," + iy);
          if (!list) continue;
          for (const i of list) {
            const d = Math.hypot(allFlashes[i][0] - x, allFlashes[i][1] - y);
            if (d <= bd) { bd = d; best = i; }
          }
        }
      return best;
    };

    const flashNet = new Array(allFlashes.length).fill(null);
    for (const pin of board.pins) {
      const net = pin.node && pin.node !== "0" ? pin.node : (pin.netname || null);
      if (!net) continue;
      const i = nearIndex(pin.x, pin.y, 0.5);
      if (i >= 0 && flashNet[i] == null) flashNet[i] = net;
    }

    const traces = [];
    for (const layer of board.layers) traces.push(...layer.traces);
    for (const t of traces) {
      t.e0 = nearIndex(t.pts[0][0], t.pts[0][1], 0.5);
      t.e1 = nearIndex(t.pts[t.pts.length - 1][0], t.pts[t.pts.length - 1][1], 0.5);
    }
    for (let pass = 0; pass < 12; pass++) {
      let changed = false;
      for (const t of traces) {
        const n0 = t.e0 >= 0 ? flashNet[t.e0] : null;
        const n1 = t.e1 >= 0 ? flashNet[t.e1] : null;
        if (n0 != null && n1 == null && t.e1 >= 0) { flashNet[t.e1] = n0; changed = true; }
        else if (n1 != null && n0 == null && t.e0 >= 0) { flashNet[t.e0] = n1; changed = true; }
      }
      if (!changed) break;
    }
    let counted = 0;
    for (const layer of board.layers) {
      for (const t of layer.traces) {
        t.net = (t.e0 >= 0 ? flashNet[t.e0] : null) || (t.e1 >= 0 ? flashNet[t.e1] : null);
        if (t.net) {
          counted++;
          if (!layer.netPaths.has(t.net)) layer.netPaths.set(t.net, []);
          layer.netPaths.get(t.net).push(t);
        }
      }
    }
    board.netTraces = counted;

    for (const pin of board.pins) {
      if (!pin.node || pin.node === "0") continue;
      if (!board.pinsByNode.has(pin.node)) board.pinsByNode.set(pin.node, []);
      board.pinsByNode.get(pin.node).push(pin);
    }

    // Board extent from the TOP/BOT flash group; pins off it are set aside.
    const extent = flashExtent(alignFlashes);
    if (extent) {
      const [el, eb, er, et] = extent;
      for (const pin of board.pins) pin.offBoard = pin.x < el || pin.x > er || pin.y < eb || pin.y > et;
      board.parts = board.parts.filter((part) => part.pins.some((p) => !p.offBoard));
      let minX = el, minY = eb, maxX = er, maxY = et;
      for (const pin of board.pins) {
        if (pin.offBoard) continue;
        if (pin.x < minX) minX = pin.x; if (pin.y < minY) minY = pin.y;
        if (pin.x > maxX) maxX = pin.x; if (pin.y > maxY) maxY = pin.y;
      }
      board.worldBox = [minX, minY, maxX - minX, maxY - minY];
    } else {
      let pMinX = Infinity, pMinY = Infinity, pMaxX = -Infinity, pMaxY = -Infinity;
      for (const pin of board.pins) {
        if (pin.x < pMinX) pMinX = pin.x; if (pin.y < pMinY) pMinY = pin.y;
        if (pin.x > pMaxX) pMaxX = pin.x; if (pin.y > pMaxY) pMaxY = pin.y;
      }
      const minX = Math.min(aMinX, pMinX) - 1, minY = Math.min(aMinY, pMinY) - 1;
      const maxX = Math.max(aMaxX, pMaxX) + 1, maxY = Math.max(aMaxY, pMaxY) + 1;
      board.worldBox = [minX, minY, maxX - minX, maxY - minY];
    }

    return board;
  }

  function hitPin(board, x, y, radiusMm) {
    // Linear scan is fine at board scale for hit testing.
    const r = Math.max(radiusMm, 0.4);
    let best = null, bd = r;
    for (const pin of board.pins) {
      if (pin.offBoard) continue;
      const d = Math.hypot(pin.x - x, pin.y - y);
      if (d < bd) { bd = d; best = pin; }
    }
    return best;
  }

  return { loadIndex, loadBoard, hitPin, layerColor, DRAW_ORDER };
})();