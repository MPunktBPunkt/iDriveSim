const listEl = document.getElementById("source-list");
const titleEl = document.getElementById("screen-title");
const clockEl = document.getElementById("clock");
const statusTagEl = document.getElementById("status-tag");
const backHintEl = document.getElementById("back-hint");
const emptyEl = document.getElementById("empty-msg");
const noteEl = document.getElementById("api-note");
const galleryEl = document.getElementById("phone-graphics");
const galleryGrid = document.getElementById("phone-graphics-grid");
const galleryCount = document.getElementById("phone-graphics-count");
let galleryKey = "";
let phoneMusic = null;
const stageEl = document.querySelector(".stage");
const huEl = document.getElementById("hu");
/** Faster poll while HU auto-pairs (server Tick settles success/fail). */
let pollMs = 4000;
let pollHandle = null;

const ICONS = {
  star: `<svg viewBox="0 0 24 24"><path d="M12 3.5l2.6 5.3 5.9.9-4.2 4.1 1 5.8L12 16.8 6.7 19.6l1-5.8L3.5 9.7l5.9-.9z"/></svg>`,
  radio: `<svg viewBox="0 0 24 24"><rect x="4" y="8" width="16" height="11" rx="1.5"/><path d="M7 8V6.5A2.5 2.5 0 0 1 9.5 4H14"/><circle cx="9" cy="13.5" r="1.5"/><path d="M13 12h4M13 15h3"/></svg>`,
  disc: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="2.2"/></svg>`,
  usb: `<svg viewBox="0 0 24 24"><path d="M12 3v11"/><path d="M9 6h6"/><path d="M12 14v3a3 3 0 0 0 3 3h1"/><circle cx="8" cy="10" r="1.4"/><circle cx="16" cy="12" r="1.4"/></svg>`,
  "bluetooth-music": `<svg viewBox="0 0 24 24"><path d="M7 7l10 5-10 5V7z"/><path d="M17 8v8"/><path d="M14 17.5a2.5 2.5 0 1 0 0 .01"/><path d="M7 7l5-3v6"/></svg>`,
  bluetooth: `<svg viewBox="0 0 24 24"><path d="M7 7l10 5-10 5V7z"/><path d="M17 7l-4 3 4 3"/><path d="M7 12h4"/></svg>`,
  "screen-mirroring": `<svg viewBox="0 0 24 24"><rect x="3" y="5" width="18" height="11" rx="1.5"/><path d="M8 19h8"/><path d="M12 16v3"/></svg>`,
  spotify: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8"/><path d="M8 11c2.5-1 5.5-1 8 .3M8.5 14c2-.7 4.2-.7 6.2.2M9 16.8c1.4-.4 3-.4 4.4.15"/></svg>`,
  youtube: `<svg viewBox="0 0 24 24"><rect x="3" y="7" width="18" height="10" rx="2"/><path d="M11 10l5 2-5 2V10z"/></svg>`,
  sound: `<svg viewBox="0 0 24 24"><path d="M4 10v4h3l4 3V7L7 10H4z"/><path d="M16 9a4 4 0 0 1 0 6"/><path d="M18.5 7a7 7 0 0 1 0 10"/></svg>`,
  devices: `<svg viewBox="0 0 24 24"><rect x="7" y="3" width="10" height="18" rx="1.5"/><path d="M11 18h2"/></svg>`,
  customize: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="3"/><path d="M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6l1.4 1.4M17 17l1.4 1.4M18.4 5.6L17 7M7 17l-1.4 1.4"/></svg>`,
  contacts: `<svg viewBox="0 0 24 24"><circle cx="12" cy="8" r="3.5"/><path d="M5 19c1.8-3.2 4-4.5 7-4.5S17.2 15.8 19 19"/></svg>`,
  "recent-calls": `<svg viewBox="0 0 24 24"><path d="M12 7v5l3 2"/><circle cx="12" cy="12" r="8"/></svg>`,
  dial: `<svg viewBox="0 0 24 24"><rect x="6" y="3" width="12" height="18" rx="2"/><circle cx="12" cy="17" r="1"/></svg>`,
  assistance: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8"/><path d="M12 10v5M12 7.5h.01"/></svg>`,
  messages: `<svg viewBox="0 0 24 24"><path d="M5 6h14v10H8l-3 3V6z"/></svg>`,
  // FIELD fm-senderliste: Büste · zwei Achtelnoten mit Balken (icon-fill: CSS setzt sonst fill:none)
  artist: `<svg class="icon-fill" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="7" r="3.4"/><path d="M4.8 20.2c1.1-4.6 3.6-6.7 7.2-6.7s6.1 2.1 7.2 6.7z"/></svg>`,
  track: `<svg class="icon-fill" viewBox="0 0 24 24" aria-hidden="true"><rect x="7" y="6.6" width="1.7" height="10.2" rx="0.3"/><rect x="15.3" y="5.4" width="1.7" height="10.2" rx="0.3"/><path d="M7 6.6h10.2l-.4 2.1H7.4z"/><ellipse cx="5.8" cy="17.2" rx="2.6" ry="1.95" transform="rotate(-30 5.8 17.2)"/><ellipse cx="14.1" cy="16" rx="2.6" ry="1.95" transform="rotate(-30 14.1 16)"/></svg>`,
  "star-plus": `<svg viewBox="0 0 24 24"><path d="M12 3.5l2.2 4.5 5 .7-3.6 3.5.9 5-4.5-2.4L7.5 17.2l.9-5L4.8 8.7l5-.7z"/><path d="M19 4v4M17 6h4"/></svg>`,
  note: `<svg viewBox="0 0 24 24"><path d="M9 18V6l10-2v12"/><circle cx="7" cy="18" r="2"/><circle cx="17" cy="16" r="2"/></svg>`,
  apps: `<svg viewBox="0 0 24 24"><path d="M5 7h14M5 12h14M5 17h10"/></svg>`,
  search: `<svg viewBox="0 0 24 24"><circle cx="11" cy="11" r="6"/><path d="M16 16l4 4"/></svg>`,
  broadcast: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="2"/><path d="M8.5 8.5a5 5 0 0 0 0 7M15.5 8.5a5 5 0 0 1 0 7M6 6a8.5 8.5 0 0 0 0 12M18 6a8.5 8.5 0 0 1 0 12"/></svg>`,
  shuffle: `<svg viewBox="0 0 24 24"><path d="M4 7h3l10 10h3M4 17h3l4-4M14 7h6M17 4l3 3-3 3"/></svg>`,
  back: `<svg viewBox="0 0 24 24"><path d="M14 6l-6 6 6 6"/><path d="M8 6v12"/></svg>`,
  audible: `<svg viewBox="0 0 24 24"><path d="M4 10v4M8 7v10M12 4v16M16 7v10M20 10v4"/></svg>`,
  tire: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="3"/><path d="M12 4v3M12 17v3M4 12h3M17 12h3"/></svg>`,
  oil: `<svg viewBox="0 0 24 24"><path d="M8 4h8v3l2 3v8a4 4 0 0 1-4 4h-4a4 4 0 0 1-4-4V10l2-3V4z"/><path d="M10 4v3h4"/></svg>`,
  warning: `<svg viewBox="0 0 24 24"><path d="M12 4l9 16H3L12 4z"/><path d="M12 10v4M12 16.5h.01"/></svg>`,
  wrench: `<svg viewBox="0 0 24 24"><path d="M14 6a4 4 0 0 0-5.5 5.5L4 16l4 4 4.5-4.5A4 4 0 0 0 18 8l-3 3-2-2 3-3z"/></svg>`,
  "skip-back": `<svg viewBox="0 0 24 24"><path d="M6 6v12M18 6l-8 6 8 6V6z"/></svg>`,
  "skip-forward": `<svg viewBox="0 0 24 24"><path d="M18 6v12M6 6l8 6-8 6V6z"/></svg>`,
  "spotify-logo": `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="10"/><path d="M7.2 10c2.6-.9 5.4-.7 8 .7M7.6 13c2.1-.6 4.4-.5 6.5.5M8.2 15.7c1.6-.4 3.3-.3 4.8.4"/></svg>`,
  phone: `<svg viewBox="0 0 24 24"><path d="M8 3h3l1 5-2 1a12 12 0 0 0 5 5l1-2 5 1v3a2 2 0 0 1-2 2A14 14 0 0 1 6 5a2 2 0 0 1 2-2z"/></svg>`,
  globe: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8"/><path d="M4 12h16M12 4a14 14 0 0 1 0 16M12 4a14 14 0 0 0 0 16"/></svg>`,
  car: `<svg viewBox="0 0 24 24"><path d="M4 14l2-5h12l2 5"/><path d="M3 14h18v4H3z"/><circle cx="7.5" cy="18" r="1.5"/><circle cx="16.5" cy="18" r="1.5"/></svg>`,
  "messages-stack": `<svg viewBox="0 0 24 24"><rect x="5" y="6" width="12" height="9" rx="1"/><path d="M8 15v3l3-3h6a1 1 0 0 0 1-1V8"/></svg>`,
  default: `<svg viewBox="0 0 24 24"><rect x="5" y="5" width="14" height="14" rx="2"/></svg>`
};

const CHECK = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3"><path d="M5 13l4 4L19 7"/></svg>`;

function tickClock() {
  const now = new Date();
  clockEl.textContent = now.toLocaleTimeString("de-DE", {
    hour: "2-digit",
    minute: "2-digit",
    hour12: false
  });
}

function escapeAttr(value) {
  return String(value).replace(/[&"<>]/g, (ch) => ({
    "&": "&amp;",
    "\"": "&quot;",
    "<": "&lt;",
    ">": "&gt;"
  })[ch]);
}

function iconFor(name) {
  if (typeof name === "string" && (name.startsWith("/api/phone-graphics/") || name.startsWith("data:"))) {
    return `<img class="phone-icon" alt="" src="${escapeAttr(name)}">`;
  }
  return ICONS[name] ?? ICONS.default;
}

function paintArt(root, tagText, artworkUrl) {
  const box = root.querySelector(".np-art");
  if (!box) return;
  if (artworkUrl) {
    box.innerHTML = `<img class="np-cover" alt="" src="${escapeAttr(artworkUrl)}">`;
    return;
  }
  const tag = box.querySelector(".np-art-tag");
  if (tag) tag.textContent = tagText ?? "";
}

function kindLabel(kind) {
  switch (kind) {
    case "icon": return "Icon";
    case "cover": return "Cover";
    case "resource": return "Ressource";
    default: return "Grafik";
  }
}

function renderGallery(items) {
  const list = items ?? [];
  const key = list.map((item) => `${item.id}|${item.label}|${item.kind}`).join("\n");
  if (key === galleryKey) return;
  galleryKey = key;
  if (list.length === 0) {
    galleryEl.hidden = true;
    galleryGrid.innerHTML = "";
    return;
  }
  galleryEl.hidden = false;
  galleryCount.textContent = String(list.length);
  galleryGrid.innerHTML = "";
  for (const item of list) {
    const li = document.createElement("li");
    li.className = "phone-graphic";
    const img = document.createElement("img");
    img.alt = "";
    img.src = `/api/phone-graphics/${encodeURIComponent(item.id)}`;
    const label = document.createElement("span");
    label.className = "phone-graphic-label";
    label.textContent = item.label || kindLabel(item.kind);
    const kind = document.createElement("span");
    kind.className = "phone-graphic-kind";
    kind.textContent = kindLabel(item.kind);
    li.append(img, label, kind);
    galleryGrid.appendChild(li);
  }
}

function renderScreen(screen) {
  if (!screen) {
    listEl.innerHTML = "";
    emptyEl.hidden = false;
    backHintEl.hidden = true;
    listEl.classList.remove("now-playing", "tiles", "spotify-now-playing", "app-shell", "dial-pad", "vehicle-status", "messages");
    stageEl?.classList.remove("stage-tiles");
    huEl?.classList.remove("hu-tiles", "hu-spotify");
    return;
  }

  emptyEl.hidden = true;
  titleEl.textContent = screen.layout === "tiles" ? "" : (screen.title ?? "Media/Radio");
  statusTagEl.textContent = screen.status ?? "";
  const showBack = Boolean(screen.navigationHints?.showBack ?? screen.parentScreenId);
  backHintEl.hidden = !showBack || screen.layout === "tiles";

  listEl.innerHTML = "";
  const isNowPlaying = screen.layout === "now-playing";
  const isAppShell = screen.layout === "app-shell" || screen.layout === "spotify-now-playing";
  const isTiles = screen.layout === "tiles";
  const isDialog = screen.layout === "dialog";
  const isDial = screen.layout === "dial-pad";
  const isVehicle = screen.layout === "vehicle-status";
  const isMessages = screen.layout === "messages";
  listEl.classList.toggle("now-playing", isNowPlaying);
  listEl.classList.toggle("app-shell", isAppShell);
  listEl.classList.toggle("spotify-now-playing", isAppShell);
  listEl.classList.toggle("tiles", isTiles);
  listEl.classList.toggle("dialog", isDialog);
  listEl.classList.toggle("dial-pad", isDial);
  listEl.classList.toggle("vehicle-status", isVehicle);
  listEl.classList.toggle("messages", isMessages);
  stageEl?.classList.toggle("stage-tiles", isTiles);
  huEl?.classList.toggle("hu-tiles", isTiles);
  huEl?.classList.toggle("hu-dialog", isDialog);
  huEl?.classList.toggle("hu-spotify", isAppShell);

  setPairingPoll(isDialog && screen.id === "bluetooth.connecting");

  if (isTiles) {
    renderTiles(screen);
    return;
  }

  if (isDialog && (screen.id === "bluetooth.connecting" || screen.id === "bluetooth.new-device-hint")) {
    renderBluetoothDialog(screen);
    return;
  }

  if (screen.id === "spotify.now-playing" || screen.id === "audible.now-playing") {
    backHintEl.hidden = true;
    if (screen.status === screen.title) statusTagEl.textContent = "";
    renderSpotifyPhoto(screen);
    return;
  }

  if (isDial) {
    renderDialPad(screen);
    return;
  }

  if (isVehicle) {
    renderVehicleStatus(screen);
    return;
  }

  if (isMessages) {
    renderMessages(screen);
    return;
  }

  if (isAppShell) {
    renderSpotifyNowPlaying(screen);
    return;
  }

  if (isNowPlaying) {
    const track = (screen.items ?? []).find((i) => i.type === "track");
    const artist = screen.subtitle ?? track?.secondaryLabel ?? "";
    const title = track?.label ?? "";
    const art = track?.status ?? "";
    const wrap = document.createElement("li");
    wrap.className = "np-card";
    wrap.innerHTML = `
      <div class="np-art"><span class="np-art-tag"></span></div>
      <div class="np-artist"></div>
      <div class="np-title"></div>
    `;
    paintArt(wrap, art, track?.metadata?.artwork);
    wrap.querySelector(".np-artist").textContent = artist;
    wrap.querySelector(".np-title").textContent = title;
    listEl.appendChild(wrap);
    return;
  }

  for (const item of screen.items ?? []) {
    const li = document.createElement("li");
    const selected = item.id === screen.selectedItemId;
    const active = item.status === "active";
    const meta = item.type === "meta-artist" || item.type === "meta-track";
    const section = item.type === "section";
    if (selected) li.classList.add("selected");
    if (active) li.classList.add("is-active");
    if (meta) li.classList.add("meta-row");
    if (section) li.classList.add("section-row");

    const caps = capabilityIcons(item.metadata);
    const radio = item.type === "radio";
    const mark = radio
      ? (active ? "●" : "○")
      : (!meta && !section && active ? CHECK : "");
    if (radio) li.classList.add("radio-row");
    if (item.secondaryLabel) li.classList.add("value-row");
    // Always 3 columns: mark | icon | label (+ optional caps)
    li.innerHTML = `
      <span class="active-mark">${mark}</span>
      <span class="item-icon">${section ? "" : iconFor(item.icon)}</span>
      <span class="label"></span>
      <span class="item-value"></span>
      <span class="cap-icons">${caps}</span>
    `;
    li.querySelector(".label").textContent = item.label;
    li.querySelector(".item-value").textContent = item.secondaryLabel ?? "";
    listEl.appendChild(li);
  }
}

function renderSpotifyPhoto(screen) {
  const nav = (screen.items ?? []).filter((i) => i.type === "nav");
  const track = (screen.items ?? []).find((i) => i.type === "track");
  const meta = { ...(track?.metadata ?? {}) };
  const audibleScreen = screen.id === "audible.now-playing";
  const liveAudible = audibleScreen && phoneMusic && isPhoneSpine(phoneMusic)
    && (phoneMusic.artist || phoneMusic.trackTitle);
  const phoneForShell = phoneMusic && (!audibleScreen || liveAudible || musicBelongsToAudible(phoneMusic));
  if (phoneForShell) {
    if (liveAudible || !meta.position) {
      if (phoneMusic.position) meta.position = phoneMusic.position;
    }
    if (liveAudible || !meta.duration) {
      if (phoneMusic.duration) meta.duration = phoneMusic.duration;
    }
    if (liveAudible || meta.progress == null) {
      if (phoneMusic.progress != null) meta.progress = String(phoneMusic.progress);
    }
    if (liveAudible || !meta.artwork) {
      if (phoneMusic.artworkUrl) meta.artwork = phoneMusic.artworkUrl;
    }
  }
  const railIcon = {
    "spotify.nav.apps": "apps",
    "spotify.nav.browse": "search",
    "spotify.nav.now-playing": "note",
    "spotify.nav.actions": "broadcast",
    "spotify.nav.shuffle": "shuffle",
    "spotify.nav.back": "back"
  };
  const wrap = document.createElement("li");
  wrap.className = "spotify-shell spotify-photo";
  wrap.innerHTML = `
    <ul class="spotify-rail"></ul>
    <div class="spotify-back" aria-hidden="true">&lt;</div>
    <div class="spotify-stage">
      <div class="spotify-cover-row">
        <div class="np-art"><span class="np-art-tag"></span></div>
        <span class="spotify-mark">${iconFor(screen.id === "audible.now-playing" ? "audible" : "spotify-logo")}</span>
      </div>
      <div class="spotify-meta-line"><span class="item-icon">${iconFor("artist")}</span><span class="np-artist"></span></div>
      <div class="spotify-meta-line"><span class="item-icon">${iconFor("track")}</span><span class="np-title"></span></div>
      <div class="spotify-times"><span class="spotify-pos"></span><span class="spotify-dur"></span></div>
      <div class="spotify-progress"><span></span></div>
    </div>
  `;
  const rail = wrap.querySelector(".spotify-rail");
  for (const item of nav) {
    const li = document.createElement("li");
    if (item.id === screen.selectedItemId) li.classList.add("selected");
    li.innerHTML = `<span class="item-icon">${iconFor(railIcon[item.id] || item.icon)}</span>`;
    li.querySelector(".item-icon").setAttribute("title", item.label ?? "");
    rail.appendChild(li);
  }
  paintArt(wrap, "", meta.artwork);
  const liveArtist = liveAudible ? (phoneMusic.artist || "") : "";
  const liveTitle = liveAudible ? (phoneMusic.trackTitle || "") : "";
  wrap.querySelector(".np-artist").textContent = liveArtist || screen.subtitle || track?.secondaryLabel || "";
  wrap.querySelector(".np-title").textContent = liveTitle || track?.label || "";
  wrap.querySelector(".spotify-pos").textContent = meta.position ?? "";
  wrap.querySelector(".spotify-dur").textContent = meta.duration ?? "";
  const fraction = progressFraction(meta.progress, meta.position, meta.duration);
  const npDisplay = meta.npDisplay || "cover";
  wrap.classList.add(`np-display-${npDisplay}`);
  wrap.querySelector(".spotify-progress > span").style.width = `${Math.round(fraction * 100)}%`;
  const stage = wrap.querySelector(".spotify-stage");
  if (stage) {
    stage.classList.toggle("np-emphasis-progress", npDisplay === "progress");
    stage.classList.toggle("np-emphasis-metadata", npDisplay === "metadata");
    stage.classList.toggle("np-emphasis-cover", npDisplay === "cover");
  }
  wrap.querySelector(".spotify-back").addEventListener("click", () => sendAction("Back"));
  listEl.appendChild(wrap);
}

function progressFraction(raw, position, duration) {
  const parsed = Number(raw);
  if (Number.isFinite(parsed)) {
    if (parsed > 1 && parsed <= 100) return parsed / 100;
    return Math.min(Math.max(parsed, 0), 1);
  }
  const start = clockToSeconds(position);
  const end = clockToSeconds(duration);
  if (start == null || end == null || end <= 0) return 0;
  return Math.min(Math.max(start / end, 0), 1);
}

function clockToSeconds(value) {
  if (!value || !/^\d+:\d{2}$/.test(value)) return null;
  const [minutes, seconds] = value.split(":").map(Number);
  return minutes * 60 + seconds;
}

function musicBelongsToAudible(music) {
  const id = String(music.sourceId || "").toLowerCase();
  const header = String(music.headerTitle || "").toLowerCase();
  return id.includes("audible") || header === "audible";
}

function isPhoneSpine(music) {
  const id = String(music.sourceId || "");
  const header = String(music.headerTitle || "");
  return id.startsWith("app.") || header === "Handy-Musik" || musicBelongsToAudible(music);
}

function renderDialPad(screen) {
  const wrap = document.createElement("li");
  wrap.className = "dial-pad-card";
  wrap.innerHTML = `
    <div class="dial-number"></div>
    <div class="dial-stage">
      <div class="dial-ring"></div>
      <ul class="dial-recents"></ul>
    </div>
  `;
  wrap.querySelector(".dial-number").textContent = screen.subtitle || "–";
  const ring = wrap.querySelector(".dial-ring");
  const recents = wrap.querySelector(".dial-recents");
  const pos = {
    "dial.7": [18, 8],
    "dial.8": [50, 2],
    "dial.9": [82, 8],
    "dial.6": [8, 28],
    "dial.star": [92, 28],
    "dial.5": [4, 50],
    "dial.hash": [96, 50],
    "dial.4": [8, 72],
    "dial.plus": [92, 72],
    "dial.3": [22, 90],
    "dial.2": [42, 98],
    "dial.1": [62, 98],
    "dial.0": [82, 90],
    "dial.call": [50, 50],
    "dial.delete": [72, 50]
  };
  for (const item of screen.items ?? []) {
    if (String(item.id).startsWith("dial.recent")) {
      const li = document.createElement("li");
      if (item.id === screen.selectedItemId) li.classList.add("selected");
      li.textContent = item.label;
      recents.appendChild(li);
      continue;
    }
    const spot = pos[item.id] || [50, 50];
    const key = document.createElement("span");
    key.className = "dial-key";
    if (item.id === "dial.call") key.classList.add("dial-call");
    if (item.id === "dial.delete") key.classList.add("dial-delete");
    if (item.id === screen.selectedItemId) key.classList.add("selected");
    key.style.left = `${spot[0]}%`;
    key.style.top = `${spot[1]}%`;
    key.textContent = item.id === "dial.call" ? "" : (item.id === "dial.delete" ? "⌫" : item.label);
    if (item.id === "dial.call") key.innerHTML = iconFor("phone");
    ring.appendChild(key);
  }
  listEl.appendChild(wrap);
}

function renderVehicleStatus(screen) {
  const wrap = document.createElement("li");
  wrap.className = "vehicle-status-card";
  const rails = (screen.items ?? []).filter((item) => item.type === "rail");
  const pressures = (screen.items ?? []).filter((item) => item.type === "pressure");
  const footer = (screen.items ?? []).find((item) => item.id === "vehicle.tires.settings");
  wrap.innerHTML = `
    <ul class="vehicle-rail"></ul>
    <div class="vehicle-body">
      <p class="vehicle-caption"></p>
      <div class="tire-board">
        <span class="tire-unit">Druck (bar)</span>
        <span class="tire-fl"></span>
        <span class="tire-fr"></span>
        <span class="tire-car">${iconFor("car")}</span>
        <span class="tire-rl"></span>
        <span class="tire-rr"></span>
      </div>
      <div class="vehicle-footer"></div>
    </div>
  `;
  wrap.querySelector(".vehicle-caption").textContent = screen.subtitle || "";
  const byCorner = {};
  pressures.forEach((item, index) => {
    const corner = item.metadata?.corner || "";
    const slot = corner.includes("vorne links") ? "fl"
      : corner.includes("vorne rechts") ? "fr"
      : corner.includes("hinten links") ? "rl"
      : corner.includes("hinten rechts") ? "rr"
      : ["fl", "fr", "rl", "rr"][index];
    byCorner[slot] = item.label;
  });
  wrap.querySelector(".tire-fl").textContent = byCorner.fl || "";
  wrap.querySelector(".tire-fr").textContent = byCorner.fr || "";
  wrap.querySelector(".tire-rl").textContent = byCorner.rl || "";
  wrap.querySelector(".tire-rr").textContent = byCorner.rr || "";
  const rail = wrap.querySelector(".vehicle-rail");
  for (const item of rails) {
    const li = document.createElement("li");
    if (item.id === screen.selectedItemId) li.classList.add("selected");
    if (item.id.endsWith(".pressure")) li.classList.add("is-page");
    li.innerHTML = `<span class="item-icon">${iconFor(item.icon)}</span>`;
    li.title = item.label;
    rail.appendChild(li);
  }
  const foot = wrap.querySelector(".vehicle-footer");
  if (footer) {
    foot.textContent = footer.label;
    if (footer.id === screen.selectedItemId) foot.classList.add("selected");
  }
  listEl.appendChild(wrap);
}

function renderMessages(screen) {
  const hero = (screen.items ?? []).find((item) => item.type === "hero");
  const note = (screen.items ?? []).find((item) => item.type === "note");
  const wrap = document.createElement("li");
  wrap.className = "messages-card";
  wrap.innerHTML = `
    <div class="messages-hero"></div>
    <p class="messages-note"></p>
  `;
  wrap.querySelector(".messages-hero").textContent = hero?.label ?? "0";
  wrap.querySelector(".messages-note").textContent = note?.label ?? "";
  listEl.appendChild(wrap);
}

function renderSpotifyNowPlaying(screen) {
  const nav = (screen.items ?? []).filter((i) => i.type === "nav");
  const track = (screen.items ?? []).find((i) => i.type === "track");
  const wrap = document.createElement("li");
  wrap.className = "spotify-shell";
  wrap.innerHTML = `
    <ul class="spotify-nav"></ul>
    <div class="spotify-np">
      <div class="np-art"><span class="np-art-tag"></span></div>
      <div class="np-artist"></div>
      <div class="np-title"></div>
    </div>
  `;
  const navEl = wrap.querySelector(".spotify-nav");
  for (const item of nav) {
    const li = document.createElement("li");
    if (item.id === screen.selectedItemId) li.classList.add("selected");
    li.innerHTML = `<span class="label"></span>`;
    li.querySelector(".label").textContent = item.label;
    navEl.appendChild(li);
  }
  const liveShell = (screen.id === "youtube.now-playing" || screen.id === "audible.now-playing")
    && phoneMusic && isPhoneSpine(phoneMusic)
    && (phoneMusic.artist || phoneMusic.trackTitle);
  const artist = liveShell
    ? (phoneMusic.artist || screen.subtitle || track?.secondaryLabel || "")
    : (screen.subtitle ?? track?.secondaryLabel ?? "");
  const title = liveShell
    ? (phoneMusic.trackTitle || track?.label || "")
    : (track?.label ?? "");
  paintArt(wrap, track?.status ?? "", liveShell ? (phoneMusic.artworkUrl || track?.metadata?.artwork || "") : (track?.metadata?.artwork || ""));
  wrap.querySelector(".np-artist").textContent = artist;
  wrap.querySelector(".np-title").textContent = title;
  listEl.appendChild(wrap);
}

function capabilityIcons(metadata) {
  if (!metadata) return "";
  const parts = [];
  if (metadata.capPhone === "1") parts.push(iconFor("phone"));
  if (metadata.capMusic === "1") parts.push(iconFor("note"));
  if (metadata.capScreen === "1") parts.push(iconFor("screen-mirroring"));
  return parts.map((svg) => `<span class="cap-icon">${svg}</span>`).join("");
}

function renderTiles(screen) {
  const items = screen.items ?? [];
  const selectedId = screen.selectedItemId;
  let focus = items.findIndex((i) => i.id === selectedId);
  if (focus < 0) focus = 0;
  // FIELD: focused tile flush left, next tile to its right (peek)
  const visible = items.slice(focus, focus + 2);
  const wrap = document.createElement("li");
  wrap.className = "tile-rail";
  if (focus === 0) wrap.classList.add("at-start");

  const rightBtn = screen.navigationHints?.showRight
    ? `<button type="button" class="tile-chevron tile-chevron-right" data-action="Right" aria-label="Rechts">&gt;</button>`
    : "";
  const leftBtn = screen.navigationHints?.showLeft
    ? `<button type="button" class="tile-chevron tile-chevron-left" data-action="Left" aria-label="Links">&lt;</button>`
    : "";

  wrap.innerHTML = `
    ${leftBtn}
    <div class="tile-pair"></div>
    ${rightBtn}
  `;
  const pair = wrap.querySelector(".tile-pair");
  for (const item of visible) {
    const md = item.metadata ?? {};
    const focused = item.id === selectedId;
    const card = document.createElement("article");
    card.className = `tile${focused ? " is-focused" : ""}${focused ? "" : " is-peek"}`;
    card.dataset.id = item.id;
    const liveTrack = md.kind === "media" && phoneMusic
      && (phoneMusic.artist || phoneMusic.trackTitle);
    const line1 = liveTrack
      ? (phoneMusic.artist || md.line1 || item.secondaryLabel || "")
      : (md.line1 || item.secondaryLabel || "");
    const line2 = liveTrack
      ? (phoneMusic.trackTitle || md.line2 || "")
      : (md.line2 || "");
    const artworkUrl = liveTrack ? (phoneMusic.artworkUrl || md.artworkUrl || "") : (md.artworkUrl || "");
    const hero = md.hero
      ? `<div class="tile-hero">${escapeHtml(md.hero)}</div>`
      : artworkUrl
        ? `<div class="tile-art tile-art-photo"><img alt="" src="${escapeAttr(artworkUrl)}"></div>`
        : !liveTrack && md.artwork
          ? `<div class="tile-art"><span>${escapeHtml(md.artwork)}</span></div>`
          : md.kind === "connecteddrive"
            ? `<div class="tile-hero globe-hero">${iconFor("globe")}</div>`
            : "";
    const line1Icon = md.kind === "media" ? iconFor("artist") : "";
    const line2Icon = md.kind === "media" ? iconFor("track") : "";
    card.innerHTML = `
      <header class="tile-head">
        <span class="item-icon">${iconFor(item.icon)}</span>
        <span class="tile-title"></span>
      </header>
      <div class="tile-body">
        ${line1 ? `<div class="tile-line">${line1Icon ? `<span class="item-icon">${line1Icon}</span>` : ""}<span class="tile-line-text"></span></div>` : ""}
        ${line2 ? `<div class="tile-line">${line2Icon ? `<span class="item-icon">${line2Icon}</span>` : ""}<span class="tile-line-text"></span></div>` : ""}
        ${hero}
      </div>
    `;
    card.querySelector(".tile-title").textContent = item.label;
    const texts = card.querySelectorAll(".tile-line-text");
    if (texts[0] && line1) texts[0].textContent = line1;
    if (texts[1] && line2) texts[1].textContent = line2;
    pair.appendChild(card);
  }
  listEl.appendChild(wrap);
  wrap.querySelectorAll("[data-action]").forEach((btn) => {
    btn.addEventListener("click", () => sendAction(btn.dataset.action));
  });
}

function escapeHtml(s) {
  return String(s)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}

function renderBluetoothDialog(screen) {
  const status = (screen.items ?? []).find((i) => i.type === "status");
  const actionItem = (screen.items ?? []).find((i) => i.type === "action");
  const isHint = screen.id === "bluetooth.new-device-hint";
  const wrap = document.createElement("li");
  wrap.className = "bt-dialog";
  wrap.innerHTML = `
    <p class="bt-status"></p>
    <p class="bt-peer"></p>
    <button type="button" class="bt-cancel"></button>
  `;
  wrap.querySelector(".bt-status").textContent =
    status?.label ?? (isHint ? "Hinweis" : "Verbindung wird aufgebaut...");
  wrap.querySelector(".bt-peer").textContent = isHint
    ? (screen.subtitle ?? "")
    : (screen.subtitle ?? status?.secondaryLabel ?? "");
  const btn = wrap.querySelector(".bt-cancel");
  btn.textContent = actionItem?.label ?? (isHint ? "OK" : "Abbrechen");
  btn.addEventListener("click", () => sendAction(isHint ? "Press" : "Back"));
  listEl.appendChild(wrap);
}

function setPairingPoll(active) {
  const next = active ? 400 : 4000;
  if (next === pollMs && pollHandle) return;
  pollMs = next;
  if (pollHandle) clearInterval(pollHandle);
  pollHandle = setInterval(refresh, pollMs);
}

async function refresh() {
  try {
    const res = await fetch("/api/screens/current");
    try {
      const stateRes = await fetch("/api/state");
      if (stateRes.ok) {
        const state = await stateRes.json();
        phoneMusic = state.media?.nowPlaying ?? state.media?.phoneSession?.music ?? null;
      }
    } catch {
      /* playback times stay on the screen payload */
    }
    try {
      const graphicsRes = await fetch("/api/phone-graphics");
      if (graphicsRes.ok && galleryEl) renderGallery(await graphicsRes.json());
    } catch {
      /* gallery is optional next to the screen */
    }
    if (res.status === 404) {
      renderScreen(null);
      noteEl.textContent = "Aktueller Screen hat noch keinen Projector.";
      noteEl.classList.add("error");
      return;
    }
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const screen = await res.json();
    renderScreen(screen);
    noteEl.textContent = "Live über /api/screens/current · Commands → HuRuntime";
    noteEl.classList.remove("error");
  } catch (err) {
    renderScreen(null);
    noteEl.textContent = `API nicht erreichbar: ${err.message}`;
    noteEl.classList.add("error");
  }
}

async function sendAction(action) {
  noteEl.textContent = `Sende ${action}…`;
  try {
    const res = await fetch("/api/commands", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ action })
    });
    const body = await res.json();
    if (!res.ok) {
      noteEl.textContent = body.detail ?? body.error ?? `Fehler ${res.status}`;
      noteEl.classList.add("error");
      return;
    }
    renderScreen(body.screen);
    noteEl.textContent = `OK: ${body.applied}`;
    noteEl.classList.remove("error");
  } catch (err) {
    noteEl.textContent = `Command fehlgeschlagen: ${err.message}`;
    noteEl.classList.add("error");
  }
}

document.querySelectorAll("[data-action]").forEach((btn) => {
  btn.addEventListener("click", () => sendAction(btn.dataset.action));
});

window.addEventListener("keydown", (ev) => {
  const map = {
    ArrowDown: "RotateClockwise",
    ArrowUp: "RotateCounterClockwise",
    Enter: "Press",
    Escape: "Back",
    m: "Media",
    M: "Media"
  };
  const action = map[ev.key];
  if (!action) return;
  ev.preventDefault();
  sendAction(action);
});

tickClock();
setInterval(tickClock, 15_000);
refresh();
setPairingPoll(false);

(function initVehiclePanel() {
  const posEl = document.getElementById("cds-position");
  const scale = document.getElementById("cds-timescale");
  const scaleVal = document.getElementById("cds-timescale-val");
  const speed = document.getElementById("cds-speed");
  const speedVal = document.getElementById("cds-speed-val");
  if (!posEl || !scale) return;

  scale.addEventListener("input", () => { scaleVal.textContent = scale.value; });
  speed?.addEventListener("input", () => {
    speedVal.textContent = speed.value;
    postControl({ speedKmh: Number(speed.value), throttle: Number(speed.value) > 0 });
  });

  async function cdsPost(path, body) {
    const res = await fetch(path, { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify(body) });
    if (!res.ok) throw new Error(await res.text());
    return res.json();
  }
  async function postControl(extra) {
    await cdsPost("/api/lab/cds/control", { release: false, ...extra });
    await refreshCds();
  }
  async function refreshCds() {
    try {
      const snap = await fetch("/api/lab/cds").then((r) => (r.ok ? r.json() : null));
      if (!snap?.scenario) { posEl.textContent = "Position: — (kein Szenario)"; return; }
      const gps = snap.values?.["navigation.GPSPosition"];
      let lat = "?", lon = "?", head = "?";
      if (gps) {
        const o = JSON.parse(gps).GPSPosition ?? JSON.parse(gps);
        lat = o.latitude?.toFixed(5) ?? "?";
        lon = o.longitude?.toFixed(5) ?? "?";
      }
      const ext = snap.values?.["navigation.GPSExtendedInfo"];
      if (ext) {
        const b = JSON.parse(ext).GPSExtendedInfo ?? JSON.parse(ext);
        head = b.heading?.toFixed(0) ?? "?";
      }
      posEl.textContent = `Szenario ${snap.scenario.name} · ${snap.scenario.speedKmh?.toFixed?.(0) ?? "?"} km/h · ${lat}° / ${lon}° · ${head}°`;
    } catch {
      posEl.textContent = "CDS-Lab API nicht erreichbar (nur localhost).";
    }
  }

  document.getElementById("cds-start")?.addEventListener("click", async () => {
    await cdsPost("/api/lab/cds/scenario", { name: document.getElementById("cds-scenario").value, speed: Number(scale.value) });
    await refreshCds();
  });
  document.getElementById("cds-pause")?.addEventListener("click", () => cdsPost("/api/lab/cds/scenario", { action: "pause" }));
  document.getElementById("cds-resume")?.addEventListener("click", () => cdsPost("/api/lab/cds/scenario", { action: "resume" }));
  document.getElementById("cds-stop")?.addEventListener("click", () => cdsPost("/api/lab/cds/scenario", { action: "stop" }));
  document.getElementById("cds-release")?.addEventListener("click", () => cdsPost("/api/lab/cds/control", { release: true }));
  const brake = document.getElementById("cds-brake");
  const clutch = document.getElementById("cds-clutch");
  brake?.addEventListener("pointerdown", () => postControl({ brake: true }));
  brake?.addEventListener("pointerup", () => postControl({ brake: false }));
  clutch?.addEventListener("pointerdown", () => postControl({ clutch: true }));
  clutch?.addEventListener("pointerup", () => postControl({ clutch: false }));
  setInterval(refreshCds, 2000);
  refreshCds();
})();
