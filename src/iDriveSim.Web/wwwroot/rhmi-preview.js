// Schematic 800x480 model of the received RHMI DESCRIPTION and setData texts.
// Not the F20 look: layout, font and colours of the car are not measured.

const card = document.getElementById("rhmi-preview");
const canvas = document.getElementById("rhmi-preview-canvas");
const picker = document.getElementById("rhmi-preview-state");
const statusEl = document.getElementById("rhmi-preview-status");
const exportBtn = document.getElementById("rhmi-preview-png");

const W = 800;
const H = 480;
const ROW = 40;
const TOOLBAR = 72;
const images = new Map();
let model = null;
let lastJson = "";

function sizeOf(graphicId) {
  return model?.graphics?.find((g) => g.id === graphicId) ?? null;
}

function image(url) {
  let entry = images.get(url);
  if (!entry) {
    entry = new Image();
    entry.onload = () => draw();
    entry.src = url;
    images.set(url, entry);
  }
  return entry;
}

function text(ctx, value, x, y, maxWidth, color = "#e6e6e6", font = "16px sans-serif") {
  ctx.fillStyle = color;
  ctx.font = font;
  let shown = value;
  while (shown.length > 1 && ctx.measureText(shown).width > maxWidth) shown = shown.slice(0, -2) + "…";
  ctx.fillText(shown, x, y);
}

function placeholder(ctx, x, y, w, h, label) {
  ctx.strokeStyle = "#8a8f96";
  ctx.setLineDash([4, 4]);
  ctx.strokeRect(x + 0.5, y + 0.5, w - 1, h - 1);
  ctx.setLineDash([]);
  text(ctx, label, x + 4, y + h / 2 + 4, w - 8, "#8a8f96", "11px monospace");
}

// Images are drawn 1:1. Unknown formats or sizes beyond the display become a labelled box.
function drawGraphic(ctx, url, x, y) {
  const id = url.split("/").pop();
  const info = sizeOf(id);
  const known = info && /png|jpeg/.test(info.contentType ?? "") && info.width && info.height;
  if (!known || info.width > W || info.height > H) {
    placeholder(ctx, x, y, 48, 48, info?.width ? `${info.width}×${info.height}` : "?×?");
    return;
  }
  const img = image(url);
  if (img.complete && img.naturalWidth) ctx.drawImage(img, x, y);
  else placeholder(ctx, x, y, info.width, info.height, `${info.width}×${info.height}`);
}

function label(component) {
  if (component.text) return component.text;
  if (component.rows?.length) return component.rows[0];
  if (component.textModel) return `#${component.textModel}`;
  return component.model ? `Modell ${component.model} (kein setData)` : `${component.kind} ${component.id}`;
}

function drawApps(ctx) {
  text(ctx, "Registrierte Apps (AM am_registerApp)", 16, 32, W - 32, "#ffffff", "bold 18px sans-serif");
  const apps = model?.registered ?? [];
  if (!apps.length) text(ctx, "Keine App registriert.", 16, 80, W - 32, "#8a8f96");
  apps.forEach((app, i) => {
    const x = 16 + (i % 4) * 192;
    const y = 56 + Math.floor(i / 4) * 120;
    ctx.strokeStyle = "#3a4048";
    ctx.strokeRect(x + 0.5, y + 0.5, 176, 104);
    if (app.iconUrl) drawGraphic(ctx, app.iconUrl, x + 64, y + 12);
    else placeholder(ctx, x + 64, y + 12, 48, 48, "kein Icon");
    text(ctx, app.label ?? app.appId, x + 8, y + 88, 160);
  });
}

function drawState(ctx, app, state) {
  text(ctx, `${app.appId ?? "?"} · ${state.title ?? (state.textModel ? `#${state.textModel}` : state.kind)}`,
    TOOLBAR + 16, 32, W - TOOLBAR - 32, "#ffffff", "bold 18px sans-serif");
  const toolbar = state.components.filter((c) => c.toolbar);
  toolbar.forEach((c, i) => {
    const y = 8 + i * 56;
    if (y + 48 > H) return;
    ctx.globalAlpha = c.visible ? 1 : 0.35;
    ctx.strokeStyle = "#3a4048";
    ctx.strokeRect(8.5, y + 0.5, TOOLBAR - 16, 48);
    text(ctx, label(c), 12, y + 30, TOOLBAR - 24, "#c8c8c8", "11px sans-serif");
    ctx.globalAlpha = 1;
  });
  let y = 56;
  for (const c of state.components.filter((c) => !c.toolbar)) {
    const rows = c.kind === "list" && c.rows.length ? c.rows : [label(c)];
    for (const row of rows) {
      if (y + ROW > H - 24) return;
      ctx.globalAlpha = c.visible ? (c.enabled ? 1 : 0.6) : 0.35;
      ctx.fillStyle = "#2a2f36";
      ctx.fillRect(TOOLBAR + 8, y, W - TOOLBAR - 16, ROW - 4);
      text(ctx, c.kind, TOOLBAR + 16, y + 23, 96, "#8a8f96", "11px monospace");
      text(ctx, row, TOOLBAR + 120, y + 24, W - TOOLBAR - 140,
        c.text || c.rows.length ? "#e6e6e6" : "#8a8f96");
      ctx.globalAlpha = 1;
      y += ROW;
    }
  }
}

function watermark(ctx, rejected) {
  ctx.save();
  ctx.translate(W / 2, H / 2);
  ctx.rotate(-0.35);
  ctx.textAlign = "center";
  ctx.fillStyle = "rgba(255,255,255,0.12)";
  ctx.font = "bold 44px sans-serif";
  ctx.fillText("Modell, nicht F20-Layout", 0, 0);
  ctx.restore();
  if (rejected) {
    ctx.fillStyle = "rgba(160,30,30,0.85)";
    ctx.fillRect(0, H - 28, W, 28);
    text(ctx, "Vom Simulator abgelehnt (Modellregel). Im Feldtest scheiterten bisher zwei eigene DESCRIPTIONs.",
      12, H - 9, W - 24, "#ffffff", "bold 13px sans-serif");
  }
}

function selection() {
  const [a, s] = (picker.value || "apps").split(":");
  const app = model?.apps?.[Number(a)];
  const state = app?.states?.find((st) => String(st.id) === s);
  return app && state ? { app, state } : null;
}

function draw() {
  if (!canvas) return;
  const ctx = canvas.getContext("2d");
  ctx.fillStyle = "#1c1f24";
  ctx.fillRect(0, 0, W, H);
  const chosen = selection();
  if (chosen) drawState(ctx, chosen.app, chosen.state);
  else drawApps(ctx);
  watermark(ctx, chosen?.app.status === "rejected");
}

function fillPicker() {
  const previous = picker.value;
  picker.replaceChildren(new Option("Apps (AM)", "apps"));
  (model?.apps ?? []).forEach((app, a) => {
    for (const state of app.states) {
      const name = state.title ?? (state.textModel ? `#${state.textModel}` : "");
      const tag = app.status === "rejected" ? " [vom Simulator abgelehnt]" : "";
      picker.add(new Option(`${app.appId ?? "?"} · ${state.kind} ${state.id} ${name}${tag}`, `${a}:${state.id}`));
    }
  });
  picker.value = [...picker.options].some((o) => o.value === previous) ? previous : "apps";
}

async function refresh() {
  if (!card || card.offsetParent === null) return;
  try {
    const res = await fetch("/api/rhmi/preview-model");
    if (!res.ok) return;
    const json = await res.text();
    if (json === lastJson) return;
    lastJson = json;
    model = JSON.parse(json);
    statusEl.textContent = `${model.status} · ${model.display.width}×${model.display.height} · Layout ${model.layoutEvidence}`;
    fillPicker();
    draw();
  } catch {
    /* optional panel */
  }
}

picker?.addEventListener("change", draw);
exportBtn?.addEventListener("click", () => {
  canvas.toBlob((blob) => {
    if (!blob) return;
    const link = document.createElement("a");
    link.href = URL.createObjectURL(blob);
    link.download = "rhmi-modell-800x480.png";
    link.click();
    URL.revokeObjectURL(link.href);
  }, "image/png");
});

if (card) {
  draw();
  refresh();
  setInterval(refresh, 2000);
}
