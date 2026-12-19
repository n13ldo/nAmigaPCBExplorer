/* Generates pcb-site/data/**.js wrappers so the site also works when opened
   directly as file:// (browsers block fetch/XHR there but allow <script>).
   Each wrapper stores the parsed JSON in window.PCB_FILES under the relative
   url the loader requests, e.g. "../amigapcb-data/boards/a4k/parts.json".
   Run: node pcb-site/make-data-js.js  (from the Workspace root or anywhere). */
"use strict";
const fs = require("fs");
const path = require("path");

const here = __dirname;
const dataDir = path.resolve(here, "..", "amigapcb-data");
const outDir = path.join(here, "data");

function rel(url) { return url.replace(/^(\.\.\/)+amigapcb-data\//, ""); }

function walk(dir) {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, entry.name);
    if (entry.isDirectory()) out.push(...walk(p));
    else if (entry.isFile() && entry.name.endsWith(".json")) out.push(p);
  }
  return out;
}

const files = walk(dataDir);
let written = 0, bytes = 0;
for (const file of files) {
  const r = path.relative(dataDir, file).split(path.sep).join("/");
  const text = fs.readFileSync(file, "utf8");
  JSON.parse(text); // fail loudly on a broken source file
  const dest = path.join(outDir, r + ".js");
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  fs.writeFileSync(dest, "window.PCB_FILES[" + JSON.stringify("../amigapcb-data/" + r) + "] = " + text + ";\n");
  written++;
  bytes += text.length;
}
console.log("wrote " + written + " wrappers, " + (bytes / 1048576).toFixed(1) + " MiB of data under " + outDir);