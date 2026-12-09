// node --test tests/iDriveSim.Web.Tests/CaptureView.test.mjs (no npm dependencies)
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { createCaptureView } from "../../src/iDriveSim.Web/wwwroot/capture.js";

const html = await readFile(new URL("../../src/iDriveSim.Web/wwwroot/index.html", import.meta.url), "utf8");
class Element {
  children = [];
  handlers = {};
  value = "";
  textContent = "";
  classList = { toggle() {} };
  get options() { return this.children; }
  replaceChildren(...children) { this.children = children; }
  appendChild(child) { this.children.push(child); }
  addEventListener(name, fn) { this.handlers[name] = fn; }
  emit(name) { return this.handlers[name]({ preventDefault() {} }); }
}

function setup(fetch) {
  const elements = new Map([...html.matchAll(/id="(capture-[^"]+)"/g)].map(([, id]) => [id, new Element()]));
  globalThis.document = { getElementById: id => elements.get(id), createElement: () => new Element() };
  globalThis.window = { self: 1, top: 1 };
  globalThis.Option = class { constructor(text, value) { this.text = text; this.value = value; } };
  globalThis.fetch = fetch;
  return { view: createCaptureView(), el: key => elements.get(`capture-${key}`) };
}

const status = (state, runId = "test-run") => ({
  state, runId, hci: "unavailable", bridge: state === "recording" ? "recording" : "stopped",
  dropped: 2, directory: "/local/test", issue: "Kein Monitor"
});
const events = [
  { utc: "2026-01-05T10:00:00Z", layer: "BCL", direction: "RX", name: "Open", detail: "before" },
  { utc: "2026-01-05T10:00:01Z", layer: "Etch", direction: "TX", name: "Reply", detail: "<demo>" }
];

test("Filter, Pause und Clear sind lokal; Endereignisse und Bericht bleiben nach Stopp lesbar", async () => {
  let state = "recording", count = 1;
  const posts = [];
  const { el, view } = setup(async (url, opts) => {
    const route = url.split("/").pop();
    if (opts.method === "POST") {
      posts.push(route);
      assert.equal(opts.headers["X-iDriveSim-Capture"], "1");
    }
    if (route === "stop") state = "partial";
    if (route === "report") return new Response("# Auswertung\nFehlende Quelle: HCI");
    if (route === "events") return Response.json(events.slice(0, count));
    if (route === "marker") {
      assert.deepEqual(JSON.parse(opts.body), { label: "Handy startet" });
      return new Response(null, { status: 204 });
    }
    return Response.json(status(state));
  });
  await view.refresh();
  assert.equal(el("start").disabled, true);
  assert.equal(el("stop").disabled, false);
  assert.equal(el("count").textContent, "(1 von 1)");
  el("label").value = "Handy startet";
  el("label").emit("input");
  await el("marker-form").emit("submit");
  assert.equal(el("mark").disabled, true);
  view.setPaused(true);
  view.clear();
  count = 2;
  await el("stop").emit("click");
  assert.match(el("report").textContent, /Fehlende Quelle/);
  assert.match(el("issue").textContent, /Datenlücken.*Kein Monitor/);
  assert.equal(el("count").textContent, "(0 von 1)");
  view.setPaused(false);
  await view.refresh();
  assert.equal(el("count").textContent, "(1 von 2)");
  assert.match(el("events").children[0].children[2].textContent, /<demo>/);
  el("direction").value = "RX";
  el("direction").emit("change");
  assert.equal(el("count").textContent, "(0 von 2)");
  el("direction").value = "";
  el("layer").value = "Etch";
  el("layer").emit("change");
  assert.equal(el("count").textContent, "(1 von 2)");
  assert.equal(el("stop").disabled, true);
  assert.equal(el("start").disabled, false);
  assert.deepEqual(posts, ["marker", "stop"]);
});

test("Doppelklick startet nur einmal; eine verspätete Statusantwort setzt den Lauf nicht zurück", async () => {
  let reads = 0, starts = 0, releaseOldRead;
  const { el, view } = setup(async (url, opts) => {
    if (url.endsWith("/events")) return Response.json([]);
    if (opts.method === "POST") {
      starts++;
      return Response.json(status("recording"));
    }
    const snapshot = starts === 0 ? status("idle", null) : status("recording");
    if (++reads === 2) await new Promise(resolve => { releaseOldRead = resolve; });
    return Response.json(snapshot);
  });
  await view.refresh();
  const racingRead = view.refresh();
  const start = el("start").emit("click");
  await el("start").emit("click");
  await start;
  releaseOldRead();
  await racingRead;
  assert.equal(starts, 1);
  assert.equal(el("start").disabled, true);
  assert.equal(el("stop").disabled, false);
});

test("Neuer Tab liest abgeschlossene Aufnahme samt nachträglich dekodierten Paketen in Zeitreihenfolge", async () => {
  const { el, view } = setup(async (url, opts) => {
    assert.notEqual(opts.method, "POST");
    if (url.endsWith("/events")) return Response.json([...events].reverse());
    if (url.endsWith("/report")) return new Response("# Fertig");
    return Response.json(status("complete"));
  });
  await view.refresh();
  assert.equal(el("count").textContent, "(2 von 2)");
  assert.match(el("events").children[0].children[2].textContent, /Reply/);
  assert.equal(el("report").textContent, "# Fertig");
  assert.equal(el("stop").disabled, true);
});
