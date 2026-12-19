/* Amiga PCB Explorer — canvas viewer for the local site.
   Draws the loaded board like the original Amiga PCB Explorer: layers with
   their colours, silkscreen labels, pin/net highlighting, zoom and pan. */
"use strict";

(() => {
  const DATA_BASE = "../amigapcb-data";
  const DEFAULT_VISIBLE = ["TOP", "BOT", "SST", "DRL"];

  const cv = document.getElementById("cv");
  const ctx = cv.getContext("2d");
  const statusEl = document.getElementById("status");
  const titleEl = document.getElementById("title");
  const layerList = document.getElementById("layerList");
  const boardPick = document.getElementById("boardPick");
  const searchEl = document.getElementById("search");
  const aboutEl = document.getElementById("aboutBox");

  let board = null;
  let boards = [];
  const visible = new Set(DEFAULT_VISIBLE);
  let showLabels = true;

  // View: world centre + pan in screen px + zoom (screen px per mm) + view rotation.
  let zoom = 3, panX = 0, panY = 0, cx = 0, cy = 0, rot = 0;
  const RAD = Math.PI / 180;

  // Persisted view preferences: label toggle and per-board layer visibility.
  const VIEW_KEY = "napcb-view";
  function loadView() {
    try { return JSON.parse(localStorage.getItem(VIEW_KEY)) || {}; } catch { return {}; }
  }
  function saveView(patch) {
    try {
      const cur = loadView();
      localStorage.setItem(VIEW_KEY, JSON.stringify(Object.assign(cur, patch)));
    } catch { /* file:// or private mode: best effort */ }
  }
  let selectedNode = null, selectedPin = null;

  // Highlighted trace groups: each selected net gets its own contrasting
  // colour, cycling so overlapping selections stay distinguishable.
  const PALETTE = ["#ffd54f", "#00e5ff", "#ff4081", "#76ff03", "#e040fb", "#ff6e40"];
  let paletteIndex = 0;
  const highlightGroups = [];

  function fit() {
    const [minX, minY, w0, h0] = board.worldBox;
    // A quarter-turn swaps which screen axis the long board dimension rides on.
    let w = w0, h = h0;
    if (rot === 90 || rot === 270) { w = h0; h = w0; }
    cx = minX + w0 / 2; cy = minY + h0 / 2;
    panX = 0; panY = 0;
    const W = cv.clientWidth || 1200, H = cv.clientHeight || 700;
    zoom = Math.max(0.2, Math.min(W / Math.max(w, 1), H / Math.max(h, 1)) * 0.94);
    draw();
  }

  function focus(x, y, z) {
    cx = x; cy = y; panX = 0; panY = 0;
    if (z) zoom = Math.min(200, Math.max(0.2, z));
    draw();
  }

  // Base screen coords (no pan, no rotation); pan and rotation are applied as a
  // canvas transform in draw(), so hit maths stays consistent with rendering.
  const sx = (wx) => (wx - cx) * zoom + cv.clientWidth / 2;
  const sy = (wy) => cv.clientHeight / 2 - (wy - cy) * zoom;

  // Screen px -> base coords (undo pan, then undo rotation about the centre).
  function baseAt(px, py) {
    const W = cv.clientWidth, H = cv.clientHeight;
    let qx = px - panX, qy = py - panY;
    if (rot) {
      const t = rot * RAD, dx = qx - W / 2, dy = qy - H / 2;
      qx = W / 2 + dx * Math.cos(t) + dy * Math.sin(t);
      qy = H / 2 - dx * Math.sin(t) + dy * Math.cos(t);
    }
    return [qx, qy];
  }

  // Screen px -> world mm (y up).
  function worldAt(px, py) {
    const [bx, by] = baseAt(px, py);
    return [(bx - cv.clientWidth / 2) / zoom + cx, cy - (by - cv.clientHeight / 2) / zoom];
  }

  function rgba(color, alpha) {
    return `rgba(${color[0]},${color[1]},${color[2]},${alpha})`;
  }

  function draw() {
    if (!board) return;
    const W = cv.clientWidth, H = cv.clientHeight;
    if (cv.width !== W || cv.height !== H) { cv.width = W; cv.height = H; }
    ctx.fillStyle = "#141414";
    ctx.fillRect(0, 0, W, H);

    // Pan lives in screen space; rotation turns the view about the centre.
    ctx.save();
    ctx.translate(panX, panY);
    if (rot) {
      ctx.translate(W / 2, H / 2);
      ctx.rotate(rot * RAD);
      ctx.translate(-W / 2, -H / 2);
    }

    for (const layer of board.layers) {
      if (!visible.has(layer.name)) continue;
      const alpha = layer.mask ? 190 / 255 : 1;
      ctx.strokeStyle = rgba(layer.color, alpha);
      ctx.fillStyle = rgba(layer.color, alpha);
      for (const g of layer.strokes) {
        ctx.lineWidth = Math.max(g.penMm, 0.75 / zoom) * zoom;
        ctx.lineJoin = "round";
        ctx.lineCap = "round";
        const path = new Path2D();
        for (const pts of g.list) {
          path.moveTo(sx(worldX(pts[0])), sy(worldY(pts[0])));
          for (let i = 1; i < pts.length; i++) path.lineTo(sx(worldX(pts[i])), sy(worldY(pts[i])));
        }
        ctx.stroke(path);
      }
      for (const f of layer.fills) {
        const rx = Math.max(f.rx * zoom, 0.4), ry = Math.max(f.ry * zoom, 0.4);
        ctx.beginPath();
        ctx.ellipse(sx(f.x), sy(f.y), rx, ry, 0, 0, Math.PI * 2);
        ctx.fill();
      }
    }

    // Highlighted trace groups, drawn over the copper in their own colour.
    ctx.lineJoin = "round";
    ctx.lineCap = "round";
    for (const g of highlightGroups) {
      ctx.strokeStyle = g.color;
      for (const layer of board.layers) {
        if (!visible.has(layer.name) || !layer.netPaths) continue;
        const paths = layer.netPaths.get(g.net);
        if (!paths) continue;
        for (const t of paths) {
          ctx.lineWidth = Math.max(t.penMm, 1.2 / zoom) * zoom;
          ctx.beginPath();
          ctx.moveTo(sx(t.pts[0][0]), sy(t.pts[0][1]));
          for (let i = 1; i < t.pts.length; i++) ctx.lineTo(sx(t.pts[i][0]), sy(t.pts[i][1]));
          ctx.stroke();
        }
      }
    }

    // Selected net highlight and pin crosshair.
    if (selectedNode && board.pinsByNode.has(selectedNode)) {
      const grp = highlightGroups.find((g) => g.net === selectedNode);
      ctx.strokeStyle = grp ? grp.color : "#ffd54f";
      ctx.lineWidth = 1.5;
      for (const pin of board.pinsByNode.get(selectedNode)) {
        const r = Math.max(1.4, 4 / zoom);
        ctx.beginPath();
        ctx.arc(sx(pin.x), sy(pin.y), r * zoom, 0, Math.PI * 2);
        ctx.stroke();
      }
    }
    if (selectedPin) {
      ctx.strokeStyle = "#e53935";
      ctx.lineWidth = 1;
      const x = sx(selectedPin.x), y = sy(selectedPin.y);
      ctx.beginPath();
      ctx.moveTo(x - 8, y); ctx.lineTo(x + 8, y);
      ctx.moveTo(x, y - 8); ctx.lineTo(x, y + 8);
      ctx.stroke();
    }

    // Part labels in screen space.
    if (showLabels) {
      ctx.font = "10px Consolas, monospace";
      ctx.lineWidth = 3;
      ctx.strokeStyle = "rgba(0,0,0,0.85)";
      ctx.fillStyle = "#f2f2ec";
      for (const part of board.parts) {
        const x = sx(part.x), y = sy(part.y);
        if (x < -40 || x > W + 40 || y < -20 || y > H + 20) continue;
        if (rot) {
          // Keep labels upright: place at the rotated anchor, undo the turn.
          ctx.save();
          ctx.translate(x, y);
          ctx.rotate(-rot * RAD);
          ctx.strokeText(part.ref, 4, -4);
          ctx.fillText(part.ref, 4, -4);
          ctx.restore();
        } else {
          ctx.strokeText(part.ref, x + 4, y - 4);
          ctx.fillText(part.ref, x + 4, y - 4);
        }
      }
    }
    ctx.restore();
  }

  // Layer JSON stores px, y down; world is mm, y up.
  const worldX = (p) => p.x * board.mmPerPx;
  const worldY = (p) => -p.y * board.mmPerPx;

  function setStatus(text) { statusEl.textContent = text; }

  function buildLayerPanel() {
    layerList.innerHTML = "";
    for (const layer of board.layers) {
      const label = document.createElement("label");
      const cb = document.createElement("input");
      cb.type = "checkbox";
      cb.checked = visible.has(layer.name);
      cb.addEventListener("change", () => {
        if (cb.checked) visible.add(layer.name); else visible.delete(layer.name);
        if (board) {
          const v = loadView();
          v.layers = v.layers || {};
          v.layers[board.id] = [...visible];
          saveView(v);
        }
        draw();
      });
      label.appendChild(cb);
      label.appendChild(document.createTextNode(" " + layer.name));
      layerList.appendChild(label);
    }
  }

  async function loadBoardById(id) {
    const summary = boards.find((b) => b.id === id);
    if (!summary) throw new Error("no board " + id);
    setStatus("loading " + summary.name + " …");
    board = await PCB.loadBoard(DATA_BASE, summary);
    titleEl.textContent = "Amiga PCB Explorer — " + board.name;
    selectedNode = null; selectedPin = null;
    highlightGroups.length = 0; paletteIndex = 0;
    // Restore this board's persisted layer visibility, if saved.
    const sv = loadView();
    const savedLayers = sv.layers && sv.layers[board.id];
    if (Array.isArray(savedLayers) && savedLayers.length) {
      visible.clear();
      for (const n of savedLayers) visible.add(n);
    }
    buildLayerPanel();
    aboutEl.textContent = `${board.name}. ${board.info} DPI ${board.dpi}. ` +
      `Alignment (${board.ox.toFixed(2)}, ${board.oy.toFixed(2)}) mm, ` +
      `on-copper ${board.onPad.toFixed(1)}%, net-mapped traces ${board.netTraces}.`;
    fit();
    setStatus(`Loaded ${board.name} from ${DATA_BASE} — offline. ` +
      `on-copper ${board.onPad.toFixed(1)}% · click a pin for its net.`);
    if (location.hash) applyHash();
  }

  function getParam(name) {
    const sp = new URLSearchParams(location.search);
    if (sp.has(name)) return sp.get(name);
    const h = location.hash.startsWith("#") ? location.hash.slice(1) : location.hash;
    const hp = new URLSearchParams(h);
    return hp.has(name) ? hp.get(name) : null;
  }

  function applyHash() {
    const bid = getParam("board"), part = getParam("part"), signal = getParam("signal");
    if (part && board) {
      const p = board.parts.find((q) => q.ref.toUpperCase() === part.toUpperCase());
      if (p) { focus(p.x, p.y, Math.max(zoom, 6)); selectedPin = p.pins[0] || null; draw(); }
    }
    if (signal && board && board.pinsByNode.has(signal)) {
      selectedNode = signal;
      if (!highlightGroups.some((g) => g.net === signal))
        highlightGroups.push({ net: signal, color: PALETTE[paletteIndex++ % PALETTE.length] });
      draw();
    }
  }

  // Interaction.
  let dragging = false, lastX = 0, lastY = 0, moved = false;
  cv.addEventListener("mousedown", (e) => { dragging = true; moved = false; lastX = e.clientX; lastY = e.clientY; cv.style.cursor = "grabbing"; });
  window.addEventListener("mouseup", (e) => {
    if (dragging && !moved) handleClick(e);
    dragging = false; cv.style.cursor = "grab";
  });
  window.addEventListener("mousemove", (e) => {
    if (!dragging) return;
    const dx = e.clientX - lastX, dy = e.clientY - lastY;
    if (Math.abs(dx) + Math.abs(dy) > 2) moved = true;
    panX += dx; panY += dy; lastX = e.clientX; lastY = e.clientY;
    draw();
  });
  cv.addEventListener("wheel", (e) => {
    e.preventDefault();
    const rect = cv.getBoundingClientRect();
    const px = e.clientX - rect.left, py = e.clientY - rect.top;
    const [w0x, w0y] = worldAt(px, py);
    const factor = e.deltaY < 0 ? 1.15 : 1 / 1.15;
    zoom = Math.min(200, Math.max(0.2, zoom * factor));
    // Keep the world point under the cursor fixed: screen = pan + centre + R(base - centre).
    const W = cv.clientWidth, H = cv.clientHeight;
    const nbx = (w0x - cx) * zoom + W / 2, nby = H / 2 - (w0y - cy) * zoom;
    if (rot) {
      const t = rot * RAD, dx = nbx - W / 2, dy = nby - H / 2;
      panX = px - (W / 2 + dx * Math.cos(t) - dy * Math.sin(t));
      panY = py - (H / 2 + dx * Math.sin(t) + dy * Math.cos(t));
    } else {
      panX = px - nbx;
      panY = py - nby;
    }
    draw();
  }, { passive: false });

  function handleClick(e) {
    const rect = cv.getBoundingClientRect();
    const px = e.clientX - rect.left, py = e.clientY - rect.top;
    const [x, y] = worldAt(px, py);
    const pin = PCB.hitPin(board, x, y, Math.max(0.4, 6 / zoom));
    if (!pin) { selectedNode = null; selectedPin = null; draw(); setStatus(statusText()); return; }
    selectedPin = pin;
    selectedNode = pin.node && pin.node !== "0" ? pin.node : null;

    // Toggle the trace highlight for this pin's net: same net again removes it,
    // a different net joins with the next colour.
    let note = "";
    if (selectedNode) {
      const idx = highlightGroups.findIndex((g) => g.net === selectedNode);
      if (idx >= 0) {
        highlightGroups.splice(idx, 1);
        note = "  highlight off";
      } else {
        highlightGroups.push({ net: selectedNode, color: PALETTE[paletteIndex++ % PALETTE.length] });
        note = `  traces highlighted (${highlightGroups.length} group${highlightGroups.length > 1 ? "s" : ""})`;
      }
    }
    draw();
    setStatus(statusText() + `  pin ${pin.ref}.${pin.pinNo}` +
      (pin.node ? `  net ${pin.node}${pin.netname ? " (" + pin.netname + ")" : ""}` +
        (board.pinsByNode.has(pin.node) ? `  (${board.pinsByNode.get(pin.node).length} pins)` : "") : "") +
      (pin.through ? "  through-hole" : "") + note);
  }

  function statusText() {
    return board ? `Loaded ${board.name} — offline. on-copper ${board.onPad.toFixed(1)}%` : "";
  }

  searchEl.addEventListener("keydown", (e) => {
    if (e.key !== "Enter" || !board) return;
    const q = searchEl.value.trim().toUpperCase();
    if (!q) return;
    const part = board.parts.find((p) => p.ref.toUpperCase() === q)
      || board.parts.find((p) => p.ref.toUpperCase().startsWith(q));
    if (part) focus(part.x, part.y, Math.max(zoom, 6));
    else setStatus(`No part ${q} on ${board.name}.`);
  });

  document.getElementById("fitBtn").addEventListener("click", () => fit());
  document.getElementById("clearBtn").addEventListener("click", () => {
    highlightGroups.length = 0;
    selectedNode = null; selectedPin = null;
    draw();
    setStatus("Highlights cleared." + (board ? " " + statusText() : ""));
  });
  document.getElementById("labelBtn").addEventListener("click", (e) => {
    showLabels = !showLabels;
    e.target.textContent = "Labels: " + (showLabels ? "on" : "off");
    saveView({ labels: showLabels });
    draw();
  });
  document.getElementById("rotLBtn").addEventListener("click", () => {
    rot = (rot + 270) % 360;
    draw();
    setStatus(`View rotated 90° left (${rot}°).` + (board ? " " + statusText() : ""));
  });

  document.getElementById("rotRBtn").addEventListener("click", () => {
    rot = (rot + 90) % 360;
    draw();
    setStatus(`View rotated 90° right (${rot}°).` + (board ? " " + statusText() : ""));
  });
  boardPick.addEventListener("change", () => {
    location.hash = "#board=" + boardPick.value;
    loadBoardById(boardPick.value);
  });

  function resizeObserver() {
    if (board) draw();
  }
  window.addEventListener("resize", resizeObserver);

  // Restore the persisted label toggle before the first draw.
  const savedView = loadView();
  if (typeof savedView.labels === "boolean") showLabels = savedView.labels;
  document.getElementById("labelBtn").textContent = "Labels: " + (showLabels ? "on" : "off");

  (async () => {
    try {
      boards = await PCB.loadIndex(DATA_BASE);
      for (const b of boards) {
        const opt = document.createElement("option");
        opt.value = b.id;
        opt.textContent = b.name + (b.experimental === "1" ? " (beta)" : "");
        boardPick.appendChild(opt);
      }
      const initial = getParam("board") || (boards[0] && boards[0].id);
      boardPick.value = initial;
      await loadBoardById(initial);
    } catch (err) {
      setStatus("Error: " + err.message);
      aboutEl.textContent = String(err);
    }
  })();
})();