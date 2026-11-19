# UI and port notes

- **HTTP port (planned):** `38304` (BMW naming). Configured in `SimulatorOptions.HttpPort`, `launchSettings.json`, and API scaffold.
- **Web UI:** Previously deferred pending HU photos. Reference photos are now in `Pictures/` (7 FIELD images). **Architecture baseline documented** — see UI docs below. SPA / ScreenModel / WebSocket **not** implemented yet (`EnableWebUi = false`).
- **Until implementation is approved:** Prefer `idrivesim doctor` and `idrivesim scenario bcl-handshake` over the web surface; use `/health` and `/doctor` on port 38304 only as scaffold checks.

## UI architecture docs (2026-11-19)

- `docs/ui-concept.md`
- `docs/ui-evidence.md`
- `docs/ui-navigation.md`
- `docs/ui-state-model.md`
- `docs/ui-debug-concept.md`
- `docs/diagnostics-model.md`
- `docs/protocol-boundaries.md`
- `docs/implementation-plan.md`
