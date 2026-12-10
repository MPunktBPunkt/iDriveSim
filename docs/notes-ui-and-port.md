# UI and port notes

- **HTTP port (planned):** `38304` (BMW naming). Configured in `SimulatorOptions.HttpPort`, `launchSettings.json`, and API scaffold.
- **HU lab preview:** `EnableWebUi = true` serves static preview at `/` (`wwwroot/`) for `media.sources` against the Runtime API. Not a full SPA/framework yet.
- **Runtime API (Phase 3):**
  - `GET /api/state`
  - `GET /api/screens/current`
  - `POST /api/commands` body `{ "action": "RotateClockwise" }` (`ControllerAction` names)
  - `GET /api/diagnostics`
  - Also `/health`, `/doctor`

```bash
dotnet run --project src/iDriveSim.Web -c Release
# Browser: http://127.0.0.1:38304/
curl -s http://127.0.0.1:38304/api/screens/current | head
curl -s -X POST http://127.0.0.1:38304/api/commands -H 'content-type: application/json' -d '{"action":"RotateClockwise"}'
```

## UI architecture docs

- `docs/pictures-menu-catalog.md` — alle `Pictures/`-Dateien, ScreenId-Mapping, F20/AAIdrive-Fakten, Erweiterungsvorschläge
- `docs/ui-concept.md`
- `docs/ui-evidence.md`
- `docs/ui-navigation.md`
- `docs/ui-state-model.md`
- `docs/ui-debug-concept.md`
- `docs/diagnostics-model.md`
- `docs/protocol-boundaries.md`
- `docs/implementation-plan.md`
