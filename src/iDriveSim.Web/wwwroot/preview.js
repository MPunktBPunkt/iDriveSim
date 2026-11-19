const listEl = document.getElementById("source-list");
const titleEl = document.getElementById("screen-title");
const clockEl = document.getElementById("clock");
const statusTagEl = document.getElementById("status-tag");
const backHintEl = document.getElementById("back-hint");
const emptyEl = document.getElementById("empty-msg");
const noteEl = document.getElementById("api-note");

const ICONS = {
  star: `<svg viewBox="0 0 24 24"><path d="M12 3.5l2.6 5.3 5.9.9-4.2 4.1 1 5.8L12 16.8 6.7 19.6l1-5.8L3.5 9.7l5.9-.9z"/></svg>`,
  radio: `<svg viewBox="0 0 24 24"><rect x="4" y="8" width="16" height="11" rx="1.5"/><path d="M7 8V6.5A2.5 2.5 0 0 1 9.5 4H14"/><circle cx="9" cy="13.5" r="1.5"/><path d="M13 12h4M13 15h3"/></svg>`,
  disc: `<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="2.2"/></svg>`,
  usb: `<svg viewBox="0 0 24 24"><path d="M12 3v11"/><path d="M9 6h6"/><path d="M12 14v3a3 3 0 0 0 3 3h1"/><circle cx="8" cy="10" r="1.4"/><circle cx="16" cy="12" r="1.4"/></svg>`,
  "bluetooth-music": `<svg viewBox="0 0 24 24"><path d="M7 7l10 5-10 5V7z"/><path d="M17 8v8"/><path d="M14 17.5a2.5 2.5 0 1 0 0 .01"/><path d="M7 7l5-3v6"/></svg>`,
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

function iconFor(name) {
  return ICONS[name] ?? ICONS.default;
}

function renderScreen(screen) {
  if (!screen) {
    listEl.innerHTML = "";
    emptyEl.hidden = false;
    backHintEl.hidden = true;
    return;
  }

  emptyEl.hidden = true;
  titleEl.textContent = screen.title ?? "Media/Radio";
  statusTagEl.textContent = screen.status ?? "";
  const showBack = Boolean(screen.navigationHints?.showBack ?? screen.parentScreenId);
  backHintEl.hidden = !showBack;

  listEl.innerHTML = "";
  for (const item of screen.items ?? []) {
    const li = document.createElement("li");
    const selected = item.id === screen.selectedItemId;
    const active = item.status === "active";
    if (selected) li.classList.add("selected");
    if (active) li.classList.add("is-active");

    li.innerHTML = `
      <span class="active-mark">${active ? CHECK : ""}</span>
      <span class="item-icon">${iconFor(item.icon)}</span>
      <span class="label"></span>
    `;
    li.querySelector(".label").textContent = item.label;
    listEl.appendChild(li);
  }
}

async function refresh() {
  try {
    const res = await fetch("/api/screens/current");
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
setInterval(refresh, 4000);
