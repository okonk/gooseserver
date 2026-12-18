# Lighting — Map Editor Plan

Date: 2026-12-17
Repo: Goose2ClientGodot, branch `lighting`
Design: `2026-12-16-lighting-design.md` (section 2). Builds on the finished file-format step
(`MapLight`, `MapDocument.Lights`, `LGHT` section in `MapCodec`).

## Status (2026-12-18)

E1–E7 are built on the client `lighting` branch (not committed). Differences from the plan:

- **Arrow-key nudges:** each nudge is its own undo step; repeated nudges are not merged.
- **Colour:** a hex field with a swatch and a row of quick colours, not Avalonia's `ColorPicker`, which would add a new package.
- **Settings:** preview darkness and the last preset are kept per open map, not saved in settings.
- **Map lighting settings:** the preview starts at darkness 0.7 with tint `#090909`. Game data doesn't read the maps' `lighting` column yet.
- **Multiply blending:** confirmed working in the Skia backend by a real-render test (`LightMapBlendTests`), so the fallback was not needed.

## How the editor is built today (what this plan hooks into)

- **`MapEditor.Core`**
  - `MapEditSession` makes every change to the map document and pushes an `MapEditCommand` onto `MapEditHistory`.
  - Each command carries a before and after state id, which is how dirty tracking works.
  - Resize is `MapResizeCommand`. It keeps snapshots of the tiles it cropped, for undo.
  - Paste and delete use `ApplyLayerPatch`.
- **`MapEditor.App`**
  - `MapDocumentViewModel` owns the session, the clipboard and the game-data state.
  - `DocumentEditTimeline` interleaves map undo with sheet undo (spawns and warps), so map commands need nothing extra there.
- **Spawn and Warp tools**
  - These are the nearest thing to lights: point markers that can be clicked to place, selected, dragged, copied and pasted, with a properties panel.
  - The panel takes the place of `RightPanel` while the tool is active (`MainWindow.axaml.cs` ~1603).
  - Drags are previewed in `MapCanvas` (`MarkerDrag`) and committed once, on release.
- **Rendering**
  - `MapEditor.Rendering.MapRenderer` turns a `MapRenderRequest` into draw operations on an `IMapDrawSink`.
  - `AvaloniaMapDrawSink` draws them.
  - Rendering contains no Avalonia code, so it can be tested.
- **Tool shortcuts already taken:** V, M, I, P, E, B, T, X. **L** is free.

Lights follow the Spawn and Warp tools' interaction model, but they live in the map document and use
the map undo history, not the sheet.

## Decisions

| Topic | Choice |
|---|---|
| Undo record for a light edit | Whole before/after `MapLight[]` arrays. Lights are small immutable records and a map has hundreds at most, so this is cheap and avoids index bookkeeping. |
| One undo step | A whole drag, a slider drag, a text field commit, a paste (tiles and lights together), a delete or a resize |
| Selection | One light at a time (multi-select deferred) |
| Hit testing | Within 8 screen px of the bulb centre; nearest wins. On the selected light, within 5 px of the ring means resize. |
| Snapping | 8 map px; Shift places freely; arrow keys nudge by 8 px, Shift+arrow by 1 px |
| Lights row | Under the five layer rows. The eye shows or hides the light icons. Clicking the row selects it like a layer row, and a selected Lights row means copy, cut, delete and paste include lights. |
| Night preview | View → Night preview (Ctrl+Shift+N). The darkness slider is in the Lights panel and is stored in settings. |
| Colour of the preview | The real client formula (scene × (ambient + Σ lights)), drawn as a light map composited with Multiply. |

## Task E1 — Core: light edits and undo (`MapEditor.Core`)

**Files:** `Editing/MapEditSession.cs`, `Editing/MapEditCommand.cs`, `MapDocument.cs`, new tests
in `tests/MapEditor.Core.Tests/MapLightEditTests.cs`.

**`MapLightsCommand(MapLight[] before, MapLight[] after)`**
- `Replay` replaces `document.Lights` with one array or the other.
- `AccountedSizeBytes = Base + 48 × (before.Length + after.Length)`.

**Session API.** Every method returns `false` and pushes nothing when nothing changed, and throws while a gesture is active, the same as `ApplyLayerPatch`:

```csharp
public bool AddLight(MapLight light);                      // returns index via out param
public bool UpdateLight(int index, MapLight light);
public bool RemoveLight(int index);
public bool ReplaceLights(IReadOnlyList<MapLight> lights); // used by paste/delete compounds
```

**Compound command.** `MapCompoundCommand(MapEditCommand[] parts)` replays its parts in order, or in reverse for undo. It's used for:
- `ApplyLayerPatch(..., IReadOnlyList<MapLight>? lights)`: a new optional parameter that sets the light list in the same undo step as the tiles.
- `ApplyResize`, below.

**Resize**
- `MapResizeCommand` also stores the lights from before and after.
- **After:** each light moves by `(-window.X × 32, -window.Y × 32)`. Lights whose position ends up outside `[0, width × 32) × [0, height × 32)` are dropped.
- **Undo:** restores the original array exactly, including the dropped lights.

**Tests**
- Add, update and remove can each be undone and redone.
- A change that alters nothing pushes no command.
- Dirty state goes on after an edit, and back off after undo to the saved state.
- A resize that shifts lights, a resize that drops lights then undo restores them, and a resize with no lights at all.
- A layer patch with lights is one undo step.
- Accounting stays within the cap.

## Task E2 — Rendering: markers, hit testing, light map (`MapEditor.Rendering`)

**Draw operations**

```csharp
public readonly record struct LightMarkerDrawOperation(
    Point Center, uint Color, bool Selected, double? RingRadius);   // screen space
public readonly record struct LightMapDrawOperation(
    Rect Destination, int Width, int Height, uint[] Pixels);        // premultiplied BGRA
```

Add `DrawLightMarker` and `DrawLightMap` to `IMapDrawSink`, and update the test sinks.

**`MapRenderOptions`** gains:
- `ShowLights`
- `SelectedLight`
- `LightDrag` (the preview position and radius while dragging)
- `NightPreview` (null, or the darkness, tint and time to use for flicker)

**`MapRenderer`**
- Light markers are drawn after the warp and spawn markers, culled to the viewport plus the radius.
- A ring is drawn only when the Light tool is active and the light is selected, or it's being dragged.

**`LightHitTest`** (pure functions):
- `FindLightAt(lights, worldPoint, toleranceWorld)`
- `IsOnRing(light, worldPoint, toleranceWorld)`
- `Snap(worldPoint, step)`

**`NightLightMap.Build(lights, viewportWorldRect, scale, darkness, tint, timeSeconds)`**
- Builds a buffer at 1/4 of screen resolution, capped at 512 × 512.
- **Each pixel:** `(1 − d) + d·tint + Σ colour·falloff(dist/radius)·energy`, clamped to 1.
- **Energy:**
  - `intensity × d` for night-only lights.
  - `intensity` for other lights.
  - Times a flicker factor `1 + flicker × noise(t, lightIndex) × 0.5`.
- **Skipped:** lights flagged `StartsOff`.
- **Falloff:** sampled once from `Assets/Textures/light_gradient.png` (256 px, radius 128) into a 128-entry table, so the editor matches the client.

**Tests**
- Hit testing picks the nearest light, ignores ones beyond the tolerance, and tells ring from centre.
- Snapping, including negative coordinates.
- Light map pixels:
  - Darkness 0 gives white everywhere.
  - A light's centre is brighter than its edge.
  - Night-only lights scale with darkness; other lights don't.
  - `StartsOff` lights are skipped.
  - A colour shows up in the matching channel.
  - Buffer size is capped.
- Markers are culled outside the viewport.

## Task E3 — App: tool, Lights row, canvas interaction

**Files:**
- `Views/MainWindow.axaml(.cs)`
- `Controls/MapCanvas.cs`
- `ViewModels/MapDocumentViewModel.cs`
- `Styles/Icons.axaml` (bulb icon)
- `Rendering/AvaloniaMapDrawSink.cs`

**Tool and Lights row**
- Add `MapEditTool.Light`, with a toolbar button after Blocked, tooltip "Light (L)", and the L key.
- Add a `LightsRow` under `Layer4Row`, with a label, an eye checkbox bound to `ShowLights`, and a selected state tracked as `LightsSelected` on the view model.
  - The row isn't part of the layer bitmask, so tile painting is unaffected.
  - Picking the Light tool selects the row.

**`MapCanvas` with the Light tool**

| Input | Result |
|---|---|
| Press on a light's ring (selected light) | Start a resize drag |
| Press on a light | Select it; start a move drag |
| Press on empty space | `AddLight` with the current preset at the snapped point; select it |
| Drag | Preview only; `AddLight`/`UpdateLight` once on release |
| Esc during drag | Cancel |
| Esc | Deselect |
| Delete | `RemoveLight` |
| Ctrl+D | Duplicate 16 px right and down, and select the copy |
| Arrows, Shift+arrows | Nudge by 8 px or 1 px. Repeated nudges of the same light within 500 ms merge into one undo step. |
| Hover | Hand cursor over a light, resize cursor over the ring |

**Drawing in `AvaloniaMapDrawSink`**
- Light markers are a 10 px filled circle in the light's colour with a dark outline. A selected one gets a white outline.
- The ring is a 1 px dashed circle.

**Undo and redo** clear the selection if the selected index no longer exists.

**Tests** (App tests, in the style of `MapCanvasTests`):
- Clicking empty space adds a snapped light; Shift places it unsnapped.
- Dragging moves a light with one undo step.
- A ring drag changes the radius, clamped to 16–512.
- Delete, duplicate and nudge work.
- The L key selects the tool.
- The eye hides the markers.

## Task E4 — App: Light properties panel and presets

**`LightProperties`** panel, shown in place of `RightPanel` while the Light tool is active, the same as `SpawnProperties`:

| Field | Control | Notes |
|---|---|---|
| Mode text | "Placing new lights" / "Light 3 of 41" | |
| Preset | ComboBox | Lamp, Torch, Campfire, Window, Cold blue, Custom |
| Radius | Slider 16–512 and TextBox | |
| Intensity | Slider 0–100% and TextBox | Stored as a byte, 0–255 |
| Colour | Swatch button opening Avalonia's `ColorPicker` in a flyout, plus a hex TextBox | Alpha forced to FF |
| Flicker | Slider 0–100% | |
| Group | Editable ComboBox listing this map's group names | Invalid names show a red outline and aren't committed |
| Night only | CheckBox | |
| Starts off | CheckBox | |
| Preview darkness | Slider 0–0.8 | Applies to the night preview |

**How edits apply**
- **No light selected:** the fields set the defaults for new lights. Picking a preset loads its values.
- **A light selected:** the fields edit that light.
  - Sliders commit one `UpdateLight` when released.
  - Text boxes commit on Enter or when they lose focus.
  - Changing any field switches the preset to Custom. A preset is a starting point only; the file doesn't store it.

**Preset values** (in `LightPresets.cs`):

| Preset | Radius | Intensity | Colour | Flicker | Night only |
|---|---|---|---|---|---|
| Lamp | 112 | 0.9 | `#ffcf80` | 0 | yes |
| Torch | 80 | 0.8 | `#ff9a40` | 0.15 | yes |
| Campfire | 144 | 1.0 | `#ff8a30` | 0.2 | yes |
| Window | 56 | 0.7 | `#ffd890` | 0 | yes |
| Cold blue | 128 | 0.6 | `#8fc8ff` | 0 | no |

The last preset used and the preview darkness are saved in `AppSettingsStore`.

**Tests**
- A preset fills in the fields.
- Editing a field switches the preset to Custom.
- A slider commit is one undo step.
- An invalid group name is rejected.
- Editing with no light selected changes the defaults and doesn't touch the document.

## Task E5 — App: copy, cut, delete, paste with lights

**Tile selection with the Lights row selected:**
- **Copy:** `TileClipboard` gains `Lights` (light positions relative to the selection's top-left, in px), filled in only when `LightsSelected` is set.
- **Delete:** removes the lights inside the selection through `ApplyLayerPatch(..., lights)`, so it's one undo step.
- **Paste:** adds the clipboard's lights at the paste origin, in the same `ApplyLayerPatch` call. Lights that land outside the map are dropped. The paste ghost shows light markers too.

**Light tool:**
- Ctrl+C or Ctrl+X on the selected light puts that light on the clipboard (`EditorClipboardKind.Light`).
- Ctrl+V enters paste mode, and a click places the light at the snapped cursor position.

**Tests**
- Copying with the Lights row selected or not.
- Paste offsets, and dropping lights outside the map.
- Delete and undo.
- A single-light copy and paste.
- Tiles copied with the Lights row unselected leave the existing lights alone.

## Task E6 — App: night preview

- **Menu:** View → Night preview, a checkbox bound to `NightPreview` with the shortcut Ctrl+Shift+N.
- **Drawing the light map:**
  - When the preview is on, the canvas builds a `NightLightMap` for the visible area after the tiles and before the overlays (grid, markers and selection stay readable).
  - The sink draws it with `RenderOptions.BitmapBlendingMode = Multiply` and bilinear scaling.
- **Rebuilding:**
  - The light map is rebuilt when the viewport changes, a light changes, or the darkness changes.
  - If any visible light flickers, it's also rebuilt on a 15 fps timer, which only runs while the preview is on.
- **Map lighting settings:**
  - If game data is connected and the map row has `lighting` JSON, the preset's `endAlpha` and `tintColor` are used as the starting darkness and tint.
  - Otherwise the preview uses darkness 0.7 with the default tint `#090909`.
- **Fallback:**
  - **When:** if Multiply blending turns out not to work in Avalonia 11.3's Skia backend, the first thing E6 does is a 30-minute spike to find out.
  - **What:** a black overlay whose alpha is `1 − luminance(pixel)`, drawn with normal blending.
  - **Cost:** light colours don't show, but brightness does.

**Tests**
- Toggling the preview adds a `LightMapDrawOperation` to the render.
- Turning it off removes it.
- The timer runs only while a visible light flickers.
- Darkness comes from the map's lighting JSON when it's available.

## Task E7 — Build and check

- Run all four test projects (Core, Rendering, App and the client).
- Build the editor:
  ```
  GOOSE2_MAP_EDITOR_GOOGLE_OAUTH_CLIENT=/home/hayden/Downloads/google-oauth-client.json ./build-map-editor.sh --skip-tests
  ```
- Hand check on a copy of `Map10059`:
  - Place lamp, campfire and cold blue lights.
  - Move, resize, recolour and group them; undo everything; redo.
  - Resize the map with lights near the edge, then undo.
  - Copy a house with its window lights and paste it elsewhere.
  - Save, reopen and compare.
  - Check that the night preview looks plausible next to the in-game client at `/settime 0`. That comparison is only possible once client step 3 exists, so it's repeated then.

## Order and size

| Task | Depends on | Rough size |
|---|---|---|
| E1 Core edits and undo | — | small |
| E2 Rendering | E1 | medium |
| E3 Tool and canvas | E1, E2 | medium |
| E4 Properties panel | E3 | medium |
| E5 Copy and paste | E1, E3 | small |
| E6 Night preview | E2, E3 | medium (blend-mode spike first) |
| E7 Build and check | all | small |

E5 and E6 are independent of each other once E3 is done.

## Deferred

- Selecting several lights at once (box select, group move).
- Showing which lights share a group (e.g. tinting markers by group).
- Animating "starts off" or group toggles in the preview.
- Warnings when too many lights overlap.
