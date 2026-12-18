# Lighting (Character, NPC and Map Lights) — Design

Date: 2026-12-16
Branch: `lighting` (server and client)
Source: 3dMMO-Server `docs/plans/2026-03-30-player-lighting-design.md` (LightResolver),
Christmas event plan (`2026-12-07-christmas-event-plan.html`), Christmas maps
(`2026-12-12-christmas-maps.html`).

## Goal

The Christmas event needs things that glow at night:

- **Torchbearer** goblins carry a visible light, so players can pick them out of a raid.
- **Lanterns** are an item that lights up whoever carries it.
- **Lamp posts, campfires, torches and lit windows** light up the town, pass and goblin camp.
- **A looted house goes dark** until morning.

## What already exists

| Piece | Where | State |
|---|---|---|
| Day/night clock, `AMB` packet, `/settime` | server `MapAmbience`, `LightingConfig` | Done |
| Night darkening (`CanvasModulate`) | client `AmbienceManager.TintNode` | Done |
| Light on the local player only, fading in with darkness | client `LocalPlayerLight` | Done |
| Light gradient texture (base radius 128 px) | client `Assets/Textures/light_gradient.png` | Done |
| Item properties (`PropertiesDictionary`) | server `ItemTemplate.Properties` | Done |
| NPC spawn properties (JSON) | server `NPC.Properties`, `npc_spawns.properties` | Done |
| Map readers accept trailing bytes after the tiles | client `MapCodec.Decode`, server `Map` loader | Done |
| Lights on other characters, NPCs or the map | — | **Missing** |

The map ambience design (2026-10-18) deferred item and NPC lights. This plan covers them, and adds
lights placed by hand in the map editor.

## Two kinds of light

1. **Entity lights** belong to a player, NPC or pet, and the **server** decides them.
   - Sources: an equipped lantern, a Torchbearer's template, or a script.
   - The light moves with its owner and every nearby player sees it.
2. **Map lights** are placed by hand in the map editor and saved in the `.map` file.
   - The client draws them.
   - The server only reads their group names, so scripts can switch groups on and off.
   - No graphic gives off light by itself: every lamp, fire and window gets a light placed with it.

## 1. Map file: sections and the `LGHT` section

**Sections after the tiles**
- The header and tile data stay exactly as they are.
- After the last tile come the 4 bytes `GSEC`, then sections running to the end of the file. Each section is `char[4] tag`, `Int32 length`, then the payload.
- Bytes after the tiles that don't start with `GSEC` are ignored and dropped on save, as before. That covers the 404-byte used-sheet index on 116 converted Illutia maps, which nothing reads.
- Readers that don't know a tag skip it. The editor keeps unknown sections byte-for-byte (`MapDocument.ExtraSections`).
- An `LGHT` section with a newer version is also kept as an unknown section.
- Older client and server builds already stop reading after the tiles, so they ignore all of this.
- A map with no lights and no other sections is written with no trailer at all.

**`LGHT` section, version 1** (little-endian):

```
Int16   version = 1
UInt8   groupCount
  repeat groupCount: UInt8 nameLength, UTF-8 name      (index 0 = "no group", not stored)
Int32   lightCount
  repeat lightCount (20 bytes each):
    Int32   x            map pixels
    Int32   y            map pixels
    UInt16  radius       pixels
    UInt8   intensity    0–255 → 0–1
    UInt8   flicker      0–255 → 0–1
    UInt32  colour       0xRRGGBBAA
    UInt8   flags        bit0 nightOnly, bit1 startsOff
    UInt8   group        index into the group names (0 = none)
    UInt16  reserved
```

**Group names**
- Group names use the characters `[a-z0-9_-]`, up to 32 of them.
- The editor removes any group name that no light uses when it saves.

**Brightness at runtime**
- A night-only light shines at `intensity × darkness`, so it's invisible at noon.
- With night-only off, the light shines at full `intensity` all the time. That's for caves and the throne room, which stay at a fixed level of darkness.

**Tools that must keep the sections**
- `MapCodec` reads them into `MapDocument.Lights` and `MapDocument.ExtraSections`, and `Encode` writes them back. **Done** on the client `lighting` branch.
- goosemaps only copies whole files with `rsync`, so it needs no change.
- The Python `mapio` used for the Christmas maps now keeps the bytes after the tiles. **Done.**

## 2. Map editor

### Layer and tool

- A new **Lights** entry in the layer panel, with a show/hide eye.
- A **Light tool** (bulb icon) on the toolbar. Picking it selects the Lights layer.

### Placing and editing

- **Click** an empty spot to place a light with the current preset.
  - Lights snap to an 8 px grid; **Shift** places freely.
- **Click** a light to select it.
  - Drag the centre to move it.
  - Drag the ring to change the radius.
- **Delete** removes it and **Ctrl+D** duplicates it.
- Undo and redo go through `MapEditHistory`, with a new light edit command next to the tile strokes.

### Properties panel (selected light)

| Field | Control |
|---|---|
| Preset | Lamp, Torch, Campfire, Window, Cold blue, Custom. Built into the editor. |
| Radius | Slider and number, 16–512 px |
| Intensity | Slider, 0–100% |
| Colour | Colour picker plus hex |
| Flicker | Slider; 0 = steady |
| Group | Text box with a list of names already on this map, e.g. `house3` |
| Night only | Checkbox, on by default |

Changing any field switches the preset to Custom.

Starting values for the presets, to tune in the night preview:

| Preset | Radius | Intensity | Colour | Flicker |
|---|---|---|---|---|
| Lamp | 112 | 0.9 | `#ffcf80` | 0 |
| Torch | 80 | 0.8 | `#ff9a40` | 0.15 |
| Campfire | 144 | 1.0 | `#ff8a30` | 0.2 |
| Window | 56 | 0.7 | `#ffd890` | 0 |
| Cold blue | 128 | 0.6 | `#8fc8ff` | 0 |

### Drawing

- **Normal view:**
  - Each light shows as a small bulb icon in its own colour.
  - A selected light also shows its radius ring.
  - Lights are hidden when the Lights layer is hidden.
- **Night preview:**
  - A toggle in the View menu, with a darkness slider (0–0.8).
  - It darkens the map and draws each light with the same additive gradient as the client, flicker included.

### Map operations

- **Resizing or shifting the map** moves lights with their tiles. Lights left outside the new bounds are deleted.
- **Copying and pasting a region of tiles** also copies the lights inside it.

## 3. Client: map lights

**`MapLightLayer`**
- A `Node2D` built from `MapDocument.Lights` when a map loads.
- It makes one `PointLight2D` per light, with the shared texture and additive blending.
- `TextureScale = radius / 128f`.
- Each frame, the energy is:
  - **Night-only lights:** `intensity × ambience.Darkness`.
  - **Other lights:** `intensity`.
  - **Flicker:** a small noise wobble scaled by `flicker`, on top of either.
- A light with `startsOff` set starts disabled.

**Group switching**
- Add `LightGroupPacket` (`MLG<group>,<0|1>`).
- `MapManager` hands it to `MapLightLayer.SetGroup(name, on)`, which switches every light in that group.

## 4. Server: light groups

- **Group names:** when the server loads a map, it reads only the group names from `LGHT` into `Map.LightGroups`, and skips the lights themselves.
- **State:** `Map` keeps a set of groups whose state differs from the map file's default.
- **Script API:** `map.SetLightGroup(name, on)` updates that set and sends `MLG` to everyone on the map. An unknown group name logs a warning.
- **Joining:** when a player joins the map, the server sends one `MLG` for each changed group, after `DSM`.
- **Dimension copies:** a dimension copy of a map gets the group names but starts with nothing changed.

## 5. Server: entity lights

### Light value

```csharp
public readonly record struct LightState(int Radius, double Intensity, uint Color, byte Priority);
```

- `Radius` is in pixels.
- `Intensity` runs 0–1.
- `Color` is packed `0xRRGGBBAA`.
- `Priority` stays on the server.
  - Items use 1.
  - The NPC template uses 1.
  - Spawn and script overrides use 2.

### LightResolver (port of 3dMMO)

New file `Goose/Lighting/LightResolver.cs`. It holds a `Dictionary<LightSourceKey, LightState>`.

- **Choosing the winner:** the highest priority wins. On a tie, the larger radius wins.
- **When the winner changes:** it sets `ICharacter.Light` and broadcasts `LGT` to the map.
- **Source keys:** `LightSourceType` is `Equipment` (id = equip slot), `Template`, `Script` or `Buff` (reserved for later).

### Sources

- **Equipment:**
  - **When to update:** use the hook that already runs once after a public `Equip`/`Unequip` call (`pendingEquipEvents` in `Inventory.cs`). This avoids a flash when swapping items.
  - **What to read:** an item light comes from `ItemTemplate.Properties`:
    ```json
    "light": { "radius": 96, "intensity": 0.8, "color": "#ffc070" }
    ```
  - **Load:** seed the equipment light when the player loads.
- **NPC template:** add a new `light` text column to `npc_templates`, in the same JSON format.
  - Add it to CsvToSql, SchemaGen and the DataEditor.
  - The default is an empty string.
- **NPC spawn override:** a `"light"` key in the spawn properties overrides the template at priority 2. `"light": null` switches the light off.
- **Scripts:** `npc.SetLight(LightState?)` and `player.SetLight(...)` use the `Script` key.

### Wire format

```
LGT<loginId>,<radius>,<intensity‰>,<rgba>
```

- `radius` = 0 means no light.
- The appear-packet builders (`P.MakeCharacter`, `P.MakeNPCCharacter`, `P.MakePetCharacter`) add `"\x1" + P.Light(c)` when the character has a light.
  - The 18 places that send these packets need no change.
  - The `MKC` field layout stays the same.

## 6. Client: entity lights

**`Character.SetLight(radius, intensity, color)`**
- Creates or removes a `PointLight2D` named `EntityLight`.
- It uses the same texture, blending and `Position (0,-24)` as `LocalPlayerLight`.
- `Energy = intensity × ambience.Darkness`.

**Local player**
- A server light replaces the default `LocalPlayerLight`.
- When the server light goes away, the default comes back.

**Packet**
- Add `LightPacket` (`LGT`).
- `MapManager.OnLight` finds the character and calls `SetLight`.

## 7. Tests

- **Codec:**
  - An `LGHT` round trip.
  - An unknown section is kept byte-for-byte.
  - A map with no sections still decodes and re-encodes identically.
  - A truncated section is rejected.
- **Editor:**
  - Placing, moving and deleting lights works with undo and redo.
  - Resizing the map moves lights or drops them.
  - Copying and pasting a region carries its lights.
- **Server:**
  - Map loading reads the group names.
  - `SetLightGroup` sends `MLG` and remembers the change.
  - A player who joins mid-night receives the changed groups.
  - The resolver's priority and tie-break rules (ported from the 3dMMO tests).
  - Equip, unequip and swap produce one change each.
  - `MKC` gets `LGT` added only when the character has a light.
- **Client:**
  - The energy rules: night-only, always on, and flicker within its bounds.
  - Group switching.
  - The hand-off between the server light and the default local light.

## 8. Christmas wiring

- **Torchbearer template:**
  ```json
  "light": { "radius": 96, "intensity": 0.9, "color": "#ff9a40" }
  ```
- **Town:** each house's window lights use the group `houseN`.
- **Raid controller:**
  - **House looted:** `SetLightGroup("houseN", false)`.
  - **At dawn:** switch all the groups back on.
- **Maps:**
  - **Lamp posts and campfires:** placed in the editor on the town, pass and camp maps.
  - **Ice caves and throne room:** cold blue lights with night-only switched off.
- **Lantern:** an item with a `light` property.

## Status (2026-12-18)

Steps 1–5 below are built, uncommitted, on branch `lighting` in both repos.

**Changes from this design:**
- **NPC lights:** there is no `light` column. A general `npc_templates.properties` JSON column was added instead. An NPC's properties are the template's properties with the spawn's properties layered on top, and either can hold `"light"` (template priority).
- **Light presets:** `"light"` accepts a preset name (`lamp`, `torch`, `campfire`, `window`, `cold`, `lantern`), `{ "preset": ..., overrides }`, or a full object. Character lights carry flicker; `LGT` gained a trailing `flicker‰` field, which older clients ignore.
- **Falloff:** the light texture now uses a soft core with a long tail, reaching 1.7× the radius, with an uneven edge and a per-light rotation. It is generated by `tools/gen-light-gradient.py` from `MapLightMath.Falloff`.
- **Who receives `LGT`:** players in range plus the character itself, not the whole map. A character that comes into range later gets its light from the `LGT` appended to `MKC`.
- **Resolver:** it re-resolves on every change. The 3dMMO version keeps the old light when the current winner's key is set again with a weaker light.
- **Script API:** `character.SetLight(LightState?, world)` is an extension method on `ICharacter`. `map.SetLightGroup(name, on, world)` takes the world.

**Still to do:** step 6 (data), and checking the client visually on real maps with `/settime 0`.

## Order of work

1. **Map file:**
   - Add sections and `LGHT` to `MapCodec` and `MapDocument`.
   - Make the goosemaps scripts and `mapio` keep the sections.
2. **Editor:**
   - Lights layer, Light tool, properties panel and presets.
   - Undo and redo; resize and copy-paste support.
   - Night preview.
3. **Client:** `MapLightLayer` plus `MLG`. Check it on the real maps with `/settime 0`.
4. **Server:**
   - Light groups, `SetLightGroup` and `MLG`.
   - Then `LightResolver`, the light sources and `LGT`.
5. **Client:** entity lights (`LGT`).
6. **Data:**
   - Add the `npc_templates.light` column. The user edits the sheet.
   - Set the Torchbearer and lantern lights.
   - Place the lights on the Christmas maps.

## Deferred

- Shadows and occluders.
- Lights from buffs (the key type is reserved).
- Lights on dropped items on the ground.
- Limits on how many lights can overlap, and mobile performance tuning.
