const panelHu = document.getElementById("panel-hu");
const panelDebug = document.getElementById("panel-debug");
const stateEl = document.getElementById("debug-state");
const eventsEl = document.getElementById("debug-events");
const eventCountEl = document.getElementById("debug-event-count");
const noteEl = document.getElementById("debug-note");
const liveEl = document.getElementById("debug-live");
const pauseBtn = document.getElementById("debug-pause");
const clearBtn = document.getElementById("debug-clear");
const refreshBtn = document.getElementById("debug-refresh");

let paused = false;
let clearedAfter = null;
let pollTimer = null;
let lastSeenIds = new Set();
let lastLiveFrameFetch = 0;
const liveImg = document.getElementById("rhmi-live-img");
const liveMeta = document.getElementById("rhmi-live-meta");

function setTab(name) {
  const isHu = name === "hu";
  panelHu.hidden = !isHu;
  panelDebug.hidden = isHu;
  panelHu.classList.toggle("is-active", isHu);
  panelDebug.classList.toggle("is-active", !isHu);
  document.querySelectorAll(".tab").forEach((btn) => {
    const on = btn.dataset.tab === name;
    btn.classList.toggle("is-active", on);
    btn.setAttribute("aria-selected", on ? "true" : "false");
  });
  if (!isHu) {
    refreshDebug();
    scanHardware();
  }
}

document.querySelectorAll(".tab").forEach((btn) => {
  btn.addEventListener("click", () => setTab(btn.dataset.tab));
});

function fmtTime(iso) {
  try {
    return new Date(iso).toLocaleTimeString("de-DE", {
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      fractionalSecondDigits: 3,
      hour12: false
    });
  } catch {
    return iso ?? "";
  }
}

function kv(rows) {
  stateEl.innerHTML = "";
  for (const [k, v] of rows) {
    const dt = document.createElement("dt");
    dt.textContent = k;
    const dd = document.createElement("dd");
    dd.textContent = v == null || v === "" ? "—" : String(v);
    stateEl.append(dt, dd);
  }
}

function renderState(state) {
  const nav = state?.navigation ?? {};
  const media = state?.media ?? {};
  kv([
    ["Last update", state?.lastUpdate ? fmtTime(state.lastUpdate) : "—"],
    ["Screen", nav.currentScreenId],
    ["Selected", nav.selectedItemId],
    ["Focus index", nav.focusIndex],
    ["Active source", media.activeSourceId],
    ["AAIdrive", media.aaidriveConnected ? "connected (FIELD overlay)" : "off (lab list)"],
    ["Sources", Array.isArray(media.sources) ? media.sources.length : "—"],
    ["Session", "lab-singleton (process)"]
  ]);
}

async function sendDebugCommand(action) {
  try {
    const res = await fetch("/api/commands", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ action })
    });
    const body = await res.json();
    if (!res.ok) {
      noteEl.textContent = body.detail ?? body.error ?? `Fehler ${res.status}`;
      return;
    }
    noteEl.textContent = `OK: ${body.applied}`;
    refreshDebug();
  } catch (err) {
    noteEl.textContent = `Command fehlgeschlagen: ${err.message}`;
  }
}

function renderEvents(events) {
  const filtered = clearedAfter
    ? events.filter((e) => new Date(e.timestamp) > clearedAfter)
    : events;
  const menuInputs = filtered.filter((e) => e.eventType === "phone-menu-input");
  const shown = filtered.filter((e) => e.eventType !== "phone-menu-input");
  eventCountEl.textContent = `(${shown.length})`;
  eventsEl.innerHTML = "";

  if (shown.length === 0 && menuInputs.length === 0) {
    const empty = document.createElement("p");
    empty.className = "muted";
    empty.textContent = "Keine DiagnosticEvents (noch). Controller-Actions erzeugen welche.";
    eventsEl.appendChild(empty);
    return;
  }

  if (menuInputs.length > 0) {
    const last = menuInputs[menuInputs.length - 1];
    const summary = document.createElement("div");
    summary.className = "event-row is-summary";
    summary.innerHTML = `
      <span class="ev-ts"></span>
      <span class="ev-type"></span>
      <span class="ev-detail"></span>
    `;
    summary.querySelector(".ev-ts").textContent = fmtTime(last.timestamp);
    summary.querySelector(".ev-type").textContent = `phone-menu-input ×${menuInputs.length}`;
    summary.querySelector(".ev-detail").textContent = "Fortschritt zusammengefasst";
    eventsEl.appendChild(summary);
  }

  const newestFirst = [...shown].reverse();
  for (const ev of newestFirst.slice(0, 120)) {
    const row = document.createElement("div");
    row.className = "event-row";
    if (ev.id && !lastSeenIds.has(ev.id)) {
      row.classList.add("is-new");
      lastSeenIds.add(ev.id);
    }
    const trans =
      ev.stateBefore || ev.stateAfter
        ? `${ev.stateBefore ?? "·"} → ${ev.stateAfter ?? "·"}`
        : "";
    row.innerHTML = `
      <span class="ev-ts"></span>
      <span class="ev-type"></span>
      <span class="ev-detail"></span>
    `;
    row.querySelector(".ev-ts").textContent = fmtTime(ev.timestamp);
    row.querySelector(".ev-type").textContent = ev.eventType ?? "?";
    const detail = [trans, ev.trigger, ev.reason, ev.payloadSummary]
      .filter(Boolean)
      .join(" · ");
    row.querySelector(".ev-detail").textContent = detail;
    eventsEl.appendChild(row);
  }
}

async function refreshRhmiLiveFrame() {
  const now = Date.now();
  if (now - lastLiveFrameFetch < 1000 || !liveImg || !liveMeta) return;
  lastLiveFrameFetch = now;
  try {
    const res = await fetch("/api/rhmi/live-frame");
    if (res.status === 404) {
      liveImg.hidden = true;
      liveMeta.textContent = "Kein Frame — Telefon setData oder POST /api/lab/inject-frame";
      return;
    }
    if (!res.ok) return;
    const frame = await res.json();
    if (!frame?.base64) return;
    liveImg.hidden = false;
    liveImg.src = `data:${frame.contentType || "image/jpeg"};base64,${frame.base64}`;
    const fps = frame.framesPerSecond != null ? ` · ~${frame.framesPerSecond.toFixed(1)} Hz` : "";
    liveMeta.textContent = `H${frame.handle ?? "?"} M${frame.modelId ?? "?"} · ${frame.byteLength} B · ${frame.width ?? "?"}×${frame.height ?? "?"}${fps}`;
  } catch {
    /* optional panel */
  }
}

async function refreshDebug() {
  if (paused && noteEl.dataset.force !== "1") {
    liveEl.textContent = "○ paused";
    liveEl.classList.add("is-paused");
    return;
  }
  try {
    const [stateRes, diagRes] = await Promise.all([
      fetch("/api/state"),
      fetch("/api/diagnostics")
    ]);
    refreshRhmiLiveFrame();
    if (!stateRes.ok) throw new Error(`/api/state ${stateRes.status}`);
    if (!diagRes.ok) throw new Error(`/api/diagnostics ${diagRes.status}`);
    const state = await stateRes.json();
    const events = await diagRes.json();
    renderState(state);
    renderEvents(Array.isArray(events) ? events : []);
    liveEl.textContent = paused ? "○ paused" : "● live";
    liveEl.classList.toggle("is-paused", paused);
    noteEl.textContent =
      "GET /api/state + /api/diagnostics · BCL JSONL separat via listen --log-dir";
    noteEl.classList.remove("error");
  } catch (err) {
    noteEl.textContent = `Debug API: ${err.message}`;
    noteEl.classList.add("error");
  } finally {
    delete noteEl.dataset.force;
  }
}

pauseBtn.addEventListener("click", () => {
  paused = !paused;
  pauseBtn.textContent = paused ? "Resume" : "Pause";
  liveEl.textContent = paused ? "○ paused" : "● live";
  liveEl.classList.toggle("is-paused", paused);
  if (!paused) refreshDebug();
});

clearBtn.addEventListener("click", () => {
  clearedAfter = new Date();
  lastSeenIds = new Set();
  renderEvents([]);
  noteEl.textContent = "Event-View geleert (Core-Buffer bleibt).";
});

refreshBtn.addEventListener("click", () => {
  noteEl.dataset.force = "1";
  refreshDebug();
});

document.getElementById("debug-aaidrive-on")?.addEventListener("click", () =>
  sendDebugCommand("AaidriveConnected"));
document.getElementById("debug-aaidrive-off")?.addEventListener("click", () =>
  sendDebugCommand("AaidriveDisconnected"));

pollTimer = setInterval(() => {
  if (!panelDebug.hidden) refreshDebug();
}, 1500);

const hwStatus = document.getElementById("bt-hardware-status");
const hwKv = document.getElementById("bt-hardware-kv");
const hwSerial = document.getElementById("bt-hardware-serial");
const hwScan = document.getElementById("bt-hardware-scan");
const hwPin = document.getElementById("bt-hardware-pin");
let hwBusy = false;

function hwRow(label, value) {
  const dt = document.createElement("dt");
  dt.textContent = label;
  const dd = document.createElement("dd");
  dd.textContent = value == null || value === "" ? "—" : String(value);
  hwKv.append(dt, dd);
}

function renderHardware(report) {
  const selected = Array.isArray(report?.adapters)
    ? report.adapters.find((item) => item.selected)
    : null;
  const others = Array.isArray(report?.adapters)
    ? report.adapters.filter((item) => !item.selected)
    : [];
  hwStatus.textContent = report?.summary || report?.error || "";
  hwStatus.classList.toggle("hw-ok", report?.ok === true);
  hwStatus.classList.toggle("hw-bad", report?.ok !== true);
  hwKv.replaceChildren();
  hwRow("Adresse", report?.configuredAddress);
  hwRow("Gefunden", report?.selectedPresent ? "ja" : "nein");
  hwRow("hci-Index", selected ? `hci${selected.index}` : "—");
  hwRow("Name", selected?.name);
  hwRow("Klasse", selected ? `${selected.deviceClass} · soll ${report.expectedClass}` : report?.expectedClass);
  hwRow("USB-Port", selected?.usbPort ? `${selected.usbPort} (ändert sich)` : "—");
  hwRow("Bridge", report?.bridge);
  if (others.length > 0) {
    hwRow("Weitere", others.map((item) => `hci${item.index} ${item.address} ${item.name}`).join(" · "));
  }
  if (report?.error && report.error !== report.summary) {
    hwRow("Fehler", report.error);
  }
  hwSerial.replaceChildren();
  const serial = Array.isArray(report?.serial) ? report.serial : [];
  if (serial.length === 0) {
    return;
  }
  const title = document.createElement("li");
  title.className = "muted";
  title.textContent = "Serielle USB-Geräte auf dem Host, stabiler Name. Die tty-Nummer kann sich ändern.";
  hwSerial.append(title);
  for (const entry of serial) {
    const li = document.createElement("li");
    li.textContent = `${entry.tty || "—"} ← ${entry.id}`;
    hwSerial.append(li);
  }
}

async function hardwareRequest(pin) {
  if (hwBusy) return;
  hwBusy = true;
  hwScan.disabled = true;
  hwPin.disabled = true;
  hwStatus.textContent = pin ? "setze Klasse…" : "scanne…";
  hwStatus.classList.remove("hw-ok", "hw-bad");
  try {
    const res = await fetch(pin ? "/api/bluetooth/hardware/pin" : "/api/bluetooth/hardware", {
      method: pin ? "POST" : "GET",
      cache: "no-store"
    });
    const report = await res.json();
    renderHardware(report);
  } catch (err) {
    renderHardware({ ok: false, summary: err.message, error: err.message });
  } finally {
    hwBusy = false;
    hwScan.disabled = false;
    hwPin.disabled = false;
  }
}

function scanHardware() {
  return hardwareRequest(false);
}

hwScan?.addEventListener("click", () => scanHardware());
hwPin?.addEventListener("click", () => hardwareRequest(true));
