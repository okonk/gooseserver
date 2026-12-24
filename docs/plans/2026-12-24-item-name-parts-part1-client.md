# Item Name Parts, Part 1: Client Implementation Plan

**Goal:** Show item titles and surnames in colour, and give coloured items a glow on the ground and in slots.

**Architecture:** Packets gain three optional trailing fields that flow into `ItemStats`. Pure helpers own the name segments and the glow rule; tooltips, `MapItem` and slot controls only render their output.

**Tech Stack:** Godot 4 C#, xUnit. Design: [2026-12-24-item-name-parts-design.md](2026-12-24-item-name-parts-design.md).

**Repo:** `/home/hayden/code/Goose2ClientGodot`. All paths below are relative to it. Create a worktree there first; the main checkout has an uncommitted `Goose2ClientGodot.csproj` SDK change that belongs to the user, so leave it alone.

---

## Baseline and commands

This machine has only the .NET 8 and 11 runtimes, so prefix test runs:

```bash
DOTNET_ROLL_FORWARD=Major dotnet test tests/Goose2Client.Tests/Goose2Client.Tests.csproj --nologo -v q
```

Baseline: 1973 pass, 1 fails (`LogResponseAssemblerTests.NoncanonicalBase64OfValidJsonAbortsAtBase64Stage`). It predates this work.

## APIs verified

| API | Where |
|---|---|
| Ground packet, comma separated, tint is `*` or four ints | `Scripts/Network/Packets/MapObjectPacket.cs` `Parse` |
| Shared slot parsing; optional tail guarded by `LengthRemaining() > 0` | `Scripts/Network/Packets/InventorySlotPacket.cs` `ReadFieldsInto` |
| Combine bag and vendor have their own copies of that parsing | `CombineBagSlotPacket.cs`, `VendorSlotPacket.cs` |
| Empty middle fields parse as `""`; reading past the end throws | `Scripts/Network/PacketParser.cs` `GetNextToken` |
| `ItemStats.FromPacket` for slots and ground items | `Scripts/ItemStats.cs` |
| Ground item sprite, uncentred, tint on `Material` | `Scripts/Map/MapItem.cs` `Setup` |
| `SpriteCache.Get` returns an `AtlasTexture` | `Scripts/MapManager.cs` `OnMapObject` |
| `ScaleSize(float)`, `FactorChanged` | `Scripts/UiScaleApplier.cs:62-64` |
| Set keys strip a trailing `+N` from every part | `Scripts/EquipmentSets.cs` `NormalizeKey` |

---

### Task 1: Read the new fields

**Files:**
- Create: `Scripts/ItemNameParts.cs`
- Modify: `MapObjectPacket.cs`, `InventorySlotPacket.cs`, `CombineBagSlotPacket.cs` (all in `Scripts/Network/Packets/`), `Scripts/ItemStats.cs`
- Test: `tests/Goose2Client.Tests/ItemNamePartsTests.cs`, `ItemStatsTests.cs`, `MapObjectPacketTests.cs` (new)

```csharp
public readonly record struct NameSegment(string Text, Color? Color);

public static class ItemNameParts
{
    public static Color? ParseColor(string? rrggbb);
    public static Color? Glow(Color? title, Color? surname);
    public static string FullName(string? title, string? name, string? surname, int enchantLevel);
    public static IReadOnlyList<NameSegment> Segments(ItemStats stats);
}
```

Contracts:
- `ParseColor` accepts exactly six hex digits. Anything else is null. It never throws: a bad colour must not drop an item packet.
- `Glow` is `title ?? surname`.
- `Segments` skips empty parts. Order: title, name, surname, `+N` when the level is above 0. Name and `+N` have a null colour.
- `FullName` is the segments joined by one space.

`InventorySlotPacket` and `MapObjectPacket` gain `string? TitleColor`, `string? SurnameColor`, `int EnchantLevel`. `ItemStats` gains `Color? TitleColor`, `Color? SurnameColor`, `int EnchantLevel`, `Color? GlowColor`, `string FullName`.

**Step 1: failing tests**
- Ground packet with tint `*` and with four tint ints, each followed by `FFA21A,,7`.
- Ground packet with no tail (current server): colours null, level 0.
- `SIS`, `GWS` and `SCS` bodies ending `|0||3FD6C6|3`: title colour null, surname colour set, level 3.
- Adversarial: `SIS` ending at the bound flag still parses.
- Adversarial: empty title and surname text with a title colour gives a `GlowColor` and one uncoloured name segment (the custom item case).
- `ParseColor`: null, `""`, `FFF`, `GGGGGG`, `#FFA21A` are null.

**Step 2:** run the filter `ItemNameParts|ItemStats|MapObjectPacket|GenericWindowSlot`; expect compile failure.

**Step 3:** implement. Read the ground tail after the tint branch. Guard every new read with `LengthRemaining() > 0`. Do not touch `VendorSlotPacket`.

**Step 4:** rerun; expect PASS. **Step 5:** commit `feat(items): read title, surname colours and enchant level`.

---

### Task 2: Use the full name where one string is needed

**Files:** `Scripts/EquipmentSets.cs`, `Scripts/UI/CharacterWindow.cs:200-234`, `Scripts/UI/HotbarSlot.cs:140`, `Scripts/UI/HotbarWindow.cs:235,243`; tests in `EquipmentSetsTests.cs`.

**Mutation impact:**
- Source of truth: the server's name fields. Before Part 3, `Name` holds everything; afterwards it is only the base name.
- Persisted readers: equipment set `Key` and `DisplayName`, and `CharacterSettings.MountName` (`Scripts/CharacterSettings.cs:56`), which `HotbarWindow.cs:300` compares with `_mountSlots`.
- Invariant: values saved against the old server must match values computed against the new one.

Steps:
1. Failing test: `NormalizeKey("", "Legendary Sword of the Bear +7", "")` equals `NormalizeKey("Legendary", "Sword", "of the Bear")`.
2. Failing test: the set display name for the split form with level 7 is `Legendary Sword of the Bear +7`.
3. Add an `enchantLevel` parameter to `NormalizeDisplay`. The key ignores the level, as it does today.
4. Hotbar tooltip, `_mountSlots` and `SetMount` all use `stats.FullName`. Change the last two together or mount recall breaks.
5. Run the tests. Commit `fix(items): match sets and mounts on the full item name`.

---

### Task 3: Coloured tooltip names

**Files:** Create `Scripts/UI/ItemNameLabel.cs`; modify `Scenes/UI/Tooltips.tscn` (nodes `ItemTooltip/Name` and `MapItemTooltip/Name`), `Scripts/UI/ItemTooltipControl.cs`, `Scripts/UI/MapItemTooltipControl.cs`.

`ItemNameLabel : HBoxContainer`, `mouse_filter = Ignore`, with `SetSegments(IReadOnlyList<NameSegment> segments, string suffix = "")`. It rebuilds one `Label` per segment. Coloured segments override `font_color`; others keep the theme colour. The word gap is the `separation` constant, `ScaleSize(4)`, reapplied on `FactorChanged`; unsubscribe in `_ExitTree`.

When rebuilding, `RemoveChild` before `QueueFree`. A queued label still counts towards `GetCombinedMinimumSize()`, which both tooltips read every frame, so the box would be too wide for a frame.

The ground tooltip passes ` (stack)` as the suffix. Keep the node name `Name`. Check `UiScaleSelfTest.cs` for lookups that expect a `Label` at those paths and update them.

Verify headless: `godot-mono --headless --path . -- +selftest=ui_scale`; expect exit 0.

Commit `feat(items): colour titles and surnames in tooltips`.

---

### Task 4: Ground glow

**Files:** Create `Scripts/Map/ItemGlow.cs`; modify `Scripts/Map/MapItem.cs`, `Scripts/MapManager.cs` (`OnMapObject`).

`ItemGlow : Sprite2D`:
- `Texture` is the item's `AtlasTexture.Atlas`; `RegionEnabled = true`; `RegionRect` is the item's region grown by 4px on each side.
- `Centered = false`, `Position = (-4, -4)`, `ShowBehindParent = true`, `TextureFilter` matches the parent.
- Shader uniforms: `region` (the original region in atlas UV) and `glow_color`.

Shader requirements:
- `render_mode unshaded`, so the map's `CanvasModulate` (`Scripts/Map/AmbienceManager.cs:39`) does not darken it.
- Every sample goes through one helper that returns alpha 0 outside `region`. This is what stops neighbouring atlas icons bleeding in.
- Alpha is 1 within 1px of an opaque texel, falling to 0 by 3px.
- Multiply alpha by `mix(0.65, 1.0, 0.5 + 0.5 * sin(TIME * 2.5))`.
- Output 0 where the item itself is opaque, so translucent dyes are not tinted.

`MapItem.Setup` takes a `Color? glow` and adds the child only when it has a value. `OnMapObject` builds `ItemStats` before `Setup` and passes `stats.GlowColor`. The hover area and dye material are unchanged. Freeing the item frees its child, so `OnEraseObject` needs no change.

Verify by adding a `+selftest=item_glow` mode beside the existing ones in `Scripts/GameManager.cs:269-282`:
- an item with no colour has no `ItemGlow` child
- an item with a colour has one, with the expected region and colour, drawn behind its parent
- freeing the item frees the glow

Pixels cannot be asserted headless. Render a windowed scene with an edge-touching icon, one with atlas neighbours, and a dyed item, on white and on a dark `CanvasModulate`, and look at the capture.

Commit `feat(items): glow around titled items on the ground`.

---

### Task 5: Slot glow

**Files:** Create `Scripts/UI/SlotGlow.cs`; modify `Scripts/UI/ItemSlot.cs`, `HotbarSlot.cs`, `CustomWindowSlot.cs`; extend `Scripts/DragTintSelfTest.cs`.

`SlotGlow.Attach(Control slot, Control icon)` creates two full-rect `Control`s with `mouse_filter = Ignore`: a fill inserted immediately before the icon and a border immediately after it. That puts the border below the count, hotbar number and cooldown overlay, and the fill above the hotbar background. `SetColor(Color?)` shows or hides both. Fill alpha is 0.2. The border is `ScaleSize(1)` wide, drawn inside the rect, redrawn on `FactorChanged`.

Building in code covers all scenes, including the slots declared inline in `CustomWindow.tscn` and `EnchantWindow.tscn`.

**Mutation impact:** each slot's `Stats`/`ItemStats` is the source. Set the colour in `SetItem`; clear it in `ClearItem` and `HotbarSlot.Clear`. `HotbarSlot.SetSpell` calls `Clear`, so a spell replacing an item loses the glow. Vendor slots share `ItemSlot`, but their packets carry no colours.

Self-test assertions, for each slot scene:
- coloured item: both nodes visible, in the order fill, icon, border, count
- then an uncoloured item: both hidden (fails if `SetItem` only ever sets)
- then clear: both hidden
- hotbar only: coloured item then spell: both hidden
- a click at the slot centre still reaches the slot

Verify: `godot-mono --headless --path . -- +selftest=drag_tint`; expect PASS.

Commit `feat(items): colour item slots by title or surname`.

---

### Task 6: Full check

1. Run the whole test project; only the baseline failure remains.
2. Run `ui_scale`, `drag_tint` and `item_glow` self-tests.
3. View tooltips and slots at 1x and 2x.
4. Connect to the current production-version server: items look exactly as before. This proves the client can ship first.

## Invariants

| Invariant | Proved by |
|---|---|
| Current server packets still parse | no-tail tests, Task 1 |
| Hidden modifiers still glow | custom item test, Task 1 |
| Saved sets and mounts still match | old and new form test, Task 2 |
| No glow left on an emptied or reused slot | self-test, Task 5 |
| No bleed from neighbouring icons | region helper, visual check in Task 4 |
