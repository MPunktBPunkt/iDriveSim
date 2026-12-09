export function createCaptureView() {
  const el = (id) => document.getElementById(`capture-${id}`);
  let paused = false;
  let loaded = [];
  const cleared = new Set();
  let generation = 0;
  let starting = false;

  const keyOf = (event) => `${event.utc}|${event.layer}|${event.name}|${event.detail}`;
  const visible = (events) => events.filter((event) => {
    if (cleared.has(keyOf(event))) return false;
    const direction = el("direction").value;
    const layer = el("layer").value;
    return (!direction || event.direction === direction) && (!layer || event.layer === layer);
  });

  function render(events) {
    const shown = visible(events).slice().sort((a, b) => (a.utc < b.utc ? 1 : a.utc > b.utc ? -1 : 0));
    el("count").textContent = `(${shown.length} von ${events.length})`;
    const rows = shown.map((event) => {
      const row = document.createElement("div");
      const detail = [event.name, event.detail].filter(Boolean).join(" · ");
      for (const text of [event.utc, event.layer ?? "", detail]) {
        const cell = document.createElement("span");
        cell.textContent = text;
        row.appendChild(cell);
      }
      return row;
    });
    el("events").replaceChildren(...rows);
  }

  function applyStatus(status) {
    const recording = status.state === "recording";
    el("start").disabled = recording || starting;
    el("stop").disabled = !recording;
    el("issue").textContent = status.dropped > 0
      ? `Datenlücken (${status.dropped}): ${status.issue ?? ""}`
      : (status.issue ?? "");
  }

  async function readEvents() {
    const response = await fetch("/api/capture/events", { method: "GET" });
    return response.json();
  }

  async function refresh() {
    const gen = ++generation;
    const status = await (await fetch("/api/capture/status", { method: "GET" })).json();
    if (gen !== generation) return;
    applyStatus(status);
    if (!paused) {
      loaded = await readEvents();
      if (gen !== generation) return;
    }
    render(loaded);
    if (status.state === "partial" || status.state === "complete") {
      const report = await fetch("/api/capture/report", { method: "GET" });
      if (gen !== generation) return;
      el("report").textContent = report.status === 204 ? "" : await report.text();
    }
  }

  el("start").addEventListener("click", async () => {
    if (starting || el("start").disabled) return;
    starting = true;
    el("start").disabled = true;
    generation += 1;
    try {
      const status = await (await fetch("/api/capture/start", {
        method: "POST",
        headers: { "X-iDriveSim-Capture": "1" }
      })).json();
      applyStatus(status);
    } finally {
      starting = false;
      if (!el("stop").disabled) el("start").disabled = true;
    }
  });

  el("stop").addEventListener("click", async () => {
    generation += 1;
    const status = await (await fetch("/api/capture/stop", {
      method: "POST",
      headers: { "X-iDriveSim-Capture": "1" }
    })).json();
    applyStatus(status);
    if (!paused) loaded = await readEvents();
    render(loaded);
    if (status.state === "partial" || status.state === "complete") {
      el("report").textContent = await (await fetch("/api/capture/report", { method: "GET" })).text();
    }
  });

  el("label").addEventListener("input", () => {
    el("mark").disabled = el("label").value.trim().length === 0;
  });
  el("mark").disabled = true;

  el("marker-form").addEventListener("submit", async (event) => {
    event.preventDefault();
    await fetch("/api/capture/marker", {
      method: "POST",
      headers: { "X-iDriveSim-Capture": "1", "Content-Type": "application/json" },
      body: JSON.stringify({ label: el("label").value })
    });
    el("label").value = "";
    el("mark").disabled = true;
  });

  for (const name of ["direction", "layer"]) {
    el(name).addEventListener("change", () => render(loaded));
  }

  return {
    refresh,
    setPaused(value) { paused = value; },
    clear() {
      for (const event of loaded) cleared.add(keyOf(event));
      render(loaded);
    }
  };
}

if (typeof document !== "undefined" && document.getElementById("capture-start")) {
  const view = createCaptureView();
  view.refresh().catch(() => {});
  setInterval(() => view.refresh().catch(() => {}), 1000);
}
