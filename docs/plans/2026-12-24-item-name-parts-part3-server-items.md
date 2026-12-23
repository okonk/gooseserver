# Item Name Parts, Part 3: Server Items Implementation Plan

**Goal:** Store an item's base name separately from its title, surname and enchant level, convert old items safely, and send the parts to the client.

**Architecture:** `Item.BaseName` is the stored name. `Item.Name` is computed from it, the resolved modifiers and the enchant counts. One loader helper resolves modifiers and converts old saves; one mutator changes modifiers.

**Tech Stack:** C#, System.Text.Json, SQLite, xUnit, csx scripts. Design: [2026-12-24-item-name-parts-design.md](2026-12-24-item-name-parts-design.md).

**Worktree:** `.worktrees/feat/item-name-parts`. Requires Part 2 Task 2 (`ItemModifier.Color`). Prefix `dotnet` with `DOTNET_ROLL_FORWARD=Major`.

---

## Baseline

`Goose.Tests`: 3375 pass, about two minutes. `Goose.IntegrationTests`: 585 pass, 2 fail on untouched code; Task 0 fixes both.

## APIs verified

| API | Where |
|---|---|
| `Name` is serialized under its own name; nulls are omitted; enum keys are strings | `Goose/Item.cs:43`, `Goose/JsonHelper.cs:19-32` |
| `IItem.Name` has a setter; its only consumer reads it | `Goose/IItem.cs`, `Data/Aspereta/Scripts/Global/Aspereta.csx:8-23` |
| Name writers in C# | `ItemHandler.cs:335,352-373,416,427`, `Enchanting.cs:83,93-102`, `CustomItem.cs:91-97`, `Inventory.cs:106`, `HairdyeCommand.cs:158`, `PlaceSpawnCommand.cs:40`, `Item.cs:170,208` |
| Name writer in scripts | `Dimensions/DimensionRolls.csx:63-71` |
| Loaders | `Inventory.cs:1340-1360` inventory, `:1375-1387` equipped, `:1477-1496` `TryResolveLoadedSlot` (backpack, combine bag), `PlayerBank.cs:64-86`, `ChestHandler.cs:38-60` |
| Stack matching compares `Name` | `Goose/ItemSlot.cs` `SameStackIdentity` |
| Modifiers, including dimension ones, load before chests and players | `Goose/GameWorld.cs:416-418,481,495,499` |
| Packets | `Goose/Packets.cs:336` `MakeObject`, `:547` `ItemSlot`, `:612` `VendorItemSlot` |

---

### Task 0: Repair the baseline

1. `DimensionTooltipStatsTests`: the bound flag added a trailing field, so its `ItemSlot` indexes counted from the end are off by one. Address `ItemSlot` fields by position from the start. The vendor assertion is correct; leave it.
2. Do the same in `PacketMinExperienceTests`, `PacketCurrencyTests` and `PacketExtraStatsTests` for `ItemSlot`, so appending three fields in Task 4 does not break them again.
3. `DimensionSpellScriptTests.Npc_AddBuff_replacement_is_balanced_on_removal`: `NPC.Script` reads `NPCTemplate` (`Goose/NPC.cs:393`), which the test never sets. Give the NPC a minimal template. Do not add a null check to game code for a test.

Both suites pass. Commit `test: repair packet field and npc template fixtures`.

---

### Task 1: Item model and conversion

**Files:** `Goose/Item.cs`, `Goose/IItem.cs`, `Goose/ItemHandler.cs`, the five loaders; test `Goose.Tests/ItemNameTests.cs`.

```csharp
public string? BaseName { get; set; }
public bool HideModifierNames { get; set; }
[JsonIgnore] public ItemModifier? Title { get; }
[JsonIgnore] public ItemModifier? Surname { get; }
[JsonIgnore] public int EnchantLevel => Enchanting.Level(this);
[JsonIgnore] public string Name { get; }
[JsonPropertyName("Name")] public string SavedName { get; set; }

public void SetModifierRef(ItemProperty kind, ItemModifier? modifier);
```

Rules:
- `Name` is `Title BaseName Surname +N`, skipping empty parts, or `BaseName +N` when hidden. With no `BaseName` it returns the loaded `SavedName`, so logging of discarded slots (`Inventory.cs:1470`) still shows a name.
- The `SavedName` getter returns `Name`. Its setter only records the loaded text.
- `SetModifierRef` sets or removes the id **and** the reference. It does not touch stats.
- `IItem.Name` becomes get-only. `ItemTemplate.Name` keeps its setter.
- `CloneWithoutId` copies `BaseName`, `HideModifierNames` and both references.
- `LoadFromTemplate` sets `BaseName`.

`ItemHandler.AttachLoadedItem(Item item, ItemTemplate template, GameWorld world)`:
- Precondition: item and template are not null; the caller has already handled discards.
- Order: set `Template`, resolve modifier references, convert if `BaseName` is null, `RefreshStats`, then `AddItem`. Publishing last means no other code sees a half-resolved item.
- It sends no packets and saves nothing.
- An unknown id keeps the id, leaves the reference null and logs a warning once per id. Keeping the id means a restored modifier works again.

`ItemHandler.ConvertLegacyName(Item item)` is separate, needs no template, and is what the audit in Task 5 calls:
1. Take the saved name and strip `+N` for the current level if present.
2. If the title resolves and the text starts with `title + " "`, strip it. If the surname resolves and the text ends with `" " + surname`, strip it.
3. If a resolved modifier's text was missing, or an id did not resolve, discard step 2, use the text from step 1, and set `HideModifierNames`.

**Correction to the design wording:** an item whose modifier was deleted before conversion keeps its old text inside `BaseName`. It would otherwise lose text the player can see today.

**Mutation impact:**
- Source of truth moves from `Name` to `BaseName` plus ids plus counts.
- Readers of `Name` (logs, notices, trade, stacks, windows, scripts) are unchanged, because it still returns the full name.
- Derived state: the two references. Only `SetModifierRef`, `CloneWithoutId`, `BuildCustomItem` and `AttachLoadedItem` may write them.
- Persistence: automatic, on load; written on the next ordinary save.

Tests, each checking the full `Name` before and after:
- plain; title; surname; both; each with `+7`
- custom name with hidden ids, with and without `+7`
- renamed modifier; deleted modifier
- template named `Legendary Sword` with title `Legendary`: load, save, load again and the name is unchanged (fails if conversion runs twice)
- two stacked suffixes, `X of Speed of the Bear` with only the Bear id: `docs/dimensions.md:313` says these exist
- a real JSON string captured from the current build, not one produced by the new code
- rollback: the new JSON deserializes into a minimal copy of the old shape with the full `Name`; saving from that shape and loading again gives the same name
- each of the five loaders converts an old item, using the real load method

Commit `feat(items): store the base name and convert old items on load`.

---

### Task 2: Move every writer

**Files:** `ItemHandler.cs`, `Enchanting.cs`, `CustomItem.cs`, `Inventory.cs:106`, `HairdyeCommand.cs:158`, `PlaceSpawnCommand.cs:40`, `DimensionRolls.csx`; tests listed below.

- `RollTitleAndSurname` and `DimensionRolls.Apply`: `SetModifierRef`, then `ApplyStats`.
- `SetModifier`: capture both current modifiers, reset stats, set both references, then apply surname stats before title stats, as now. Leave `HideModifierNames` alone.
- `ResetModifiers`: clear both references, `BaseName = Template.Name`, `HideModifierNames = false`. Enchant counts stay.
- `Enchanting.Resolve`: only change the count. Delete `StripSuffix` and `ApplySuffix`.
- `BuildCustomItem`: `BaseName = name`, `HideModifierNames = true`, copy both references along with the properties. A custom made from an unmodified item also gets the flag, so a later GM title stays hidden.
- The other three set `BaseName`.

`Name` has no setter, so the compiler finds missed C# writers. Scripts compile at run time, so also run `grep -rnE '\.Name\s*(=|\+=)[^=]' Goose/Data --include='*.csx'` and check every hit on an item.

Tests to update: `ResetModifiersTests`, `EnchantingNameTests`, `EnchantingAttemptTests`, `EnchantWindowTests`, `EnchantWindowConfirmTests`, `CustomItemTests`, `Part2GeneralBTests:241`, `CommunityChestSyncTests:375`. Set `BaseName`, enchant counts and modifiers rather than composed text.

New tests:
- custom from a titled `+3` item reads `My Sword +3`, keeps both references, and enchants to `My Sword +4`
- GM title on a custom: name unchanged, stats changed, `Title` changed
- `/resetitem` on a custom gives the template name and clears the flag
- splitting a stack keeps the full name, and the halves still stack
- a dimension roll and a paid reroll through the shipped script set the reference as well as the id (fails if the script writes `ItemProperties` directly)

Commit `refactor(items): build item names from parts`.

---

### Task 3: Reload behaviour

Test only: load an item with a title, change that title's name and colour in the database, run `LoadTitles`, and assert `item.Name` and `item.Title.Color` changed without touching the item. Also assert that deleting the row leaves the item working until restart. Group with Task 4's commit.

---

### Task 4: Packets

**Files:** `Goose/Packets.cs`; test `Goose.Tests/ItemNamePacketTests.cs`.

- `MakeObject` and `ItemSlot`: title text, `BaseName`, surname text; then append title colour, surname colour, `EnchantLevel`.
- Texts are empty when hidden; colours are not.
- `VendorItemSlot` is unchanged.
- Aspereta overrides its own delegates and reads `Name`; leave it.

Tests, with exact full strings for `DOB`:
- both modifiers with colours, `+7`, with tint `*` and with an RGBA tint
- no modifiers: tail is `,,0`
- custom: empty texts, colours present
- `ItemSlot`: the first 47 fields keep their positions and the three new ones follow `IsBound`
- `SIS`, `SBS`, `SCS` and `GWS` all carry the tail
- the vendor payload is identical to before

Commit `feat(items): send title, surname, colours and enchant level`.

---

### Task 5: Check against production data

**File:** `Goose.IntegrationTests/ItemNameConversionAuditTests.cs`, skipped unless `GOOSE_AUDIT_DB` is set.

It opens the database with `Read Only=True`, loads titles and surnames from it, registers dimension modifiers through `GlobalScriptFixture.CompileShipped().Object.OnLoaded(...)`, and runs `ConvertLegacyName` over every item in: `inventory`, `equipped`, `combinebag`, `bank_items`, `players.backpack`, and `world_state` rows whose key starts with `chest:`.

It fails and lists every item where `Name` differs from the saved text, and prints totals: items, converted, hidden, unknown ids, unreadable blobs. Read rows in a stream, and print item text only, never player names.

Run it on the newest `~/Downloads/goose-backup-*.tgz`, extracted into its own new directory in the scratchpad, including the `-wal` and `-shm` files. The data stays on this machine and is not committed. If the newest backup is old, ask the user for a fresh one.

Expected: zero differences. Review the hidden count with the user: it should be roughly the number of customs made from titled items. A large number means a modifier was renamed.

Commit the test only.

---

### Task 6: Finish

1. Run both suites and the data editor tests.
2. Run the server locally against a **copy** of the database with the Part 1 client: drop, pick up, enchant, `/custom`, reroll, bank, chest, relog.
3. Update `docs/dimensions.md` where it describes modifiers changing the name.
4. Hand over to the usual deploy. Do not deploy as part of this plan.

## Invariants

| Invariant | Proved by |
|---|---|
| Conversion never changes a visible name | Task 1 cases, Task 5 audit |
| Conversion runs once | `Legendary Sword` test, Task 1 |
| The old server can read new saves | rollback test, Task 1 |
| Id and reference never disagree | script tests, Task 2 |
| Existing field positions are stable | packet tests, Task 4 |
