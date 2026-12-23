# Item Name Parts, Part 2: Colour Data and Editor Implementation Plan

**Goal:** Store a colour on each title and surname, edit it in the data editor, and load it into the server.

**Architecture:** One new text column per table, annotated with a new single-column `Color` composite. The generated schema carries it to the editor, which reuses its existing colour picker. `ItemModifier` parses the value once at load.

**Tech Stack:** C#, CsvToSql.Core, Apps Script editor (plain JS, node tests), Google Sheets. Design: [2026-12-24-item-name-parts-design.md](2026-12-24-item-name-parts-design.md).

**Worktree:** `.worktrees/feat/item-name-parts`. Prefix `dotnet` with `DOTNET_ROLL_FORWARD=Major`: this machine lacks the .NET 10 runtime.

---

## APIs verified

| API | Where |
|---|---|
| Descriptors are positional; an empty cell is omitted so the SQL default applies | `CsvToSql/CsvToSql.Core/CsvToSqlBase.cs` `BuildInserts` |
| Titles and surnames keep separate literal lists on purpose | `TitleCsvToSql.cs`, `SurnameCsvToSql.cs` |
| `CompositeKind`, `Composite` factories | `CsvToSql/CsvToSql.Core/Schema/Composite.cs` |
| `ColorPicker.control({r,g,b,withAlpha,onChange})`, no call without a movement, no `set()` | `tools/DataEditor/src/colorpicker.js:192-207,745` |
| `ColorPicker.parseHex`, `formatHex` | `tools/DataEditor/src/colorpicker.js:107-121` |
| Composite dispatch and pinned `KINDS` | `tools/DataEditor/src/composites.js:34,660-690` |
| `RESTART_ONLY` lists Titles and Surnames | `tools/DataEditor/src/layout.js:355-364` |
| `ColorUtils.TryParseHex` also accepts 3 and 8 digits | `Goose/ColorUtils.cs` |
| `/reloadsql` compiles scripts off-thread, then loads on the game thread | `Goose/Commands/ReloadSqlCommand.cs:15-82` |
| Loaders update existing modifier objects in place | `Goose/ItemModifier.cs` `FromReader` |

---

### Task 1: Schema

**Files:** `TitleCsvToSql.cs`, `SurnameCsvToSql.cs`, `Schema/Composite.cs`; regenerate `tools/DataEditor/schema.js`, `schema.json`, `Goose.IntegrationTests/Fixtures/generated.snapshot`; tests in `Goose.Tests/Schema/`.

1. Failing tests: `Composite.Color("color")` has kind `Color` and one column; in both tables `color` is the **last** column and defaults to blank.
2. Append `Col.Text("color", def: "''")` to both lists. Return `Composite.Color("color")` from `GetComposites`.
3. Regenerate: `dotnet run --project tools/SchemaGen -- tools/DataEditor/schema.js tools/DataEditor/schema.json`. Find how `generated.snapshot` is refreshed in the test that reads it, and review its diff: only the two tables may change.
4. Update the column counts (11 to 12) in `.agents/skills/goose-game-data/SKILL.md:138-139`.
5. Run the schema tests, `tools/Tools.Tests` (`Checked_in_schema_js_is_up_to_date`) and the snapshot test. Commit `feat(data): colour column on item titles and surnames`.

**Persistence:** the import drops and recreates both tables (`Schema/TableDdl.cs:18`), so there is no migration. A database that has not been re-imported lacks the column; Task 2 handles that.

---

### Task 2: Load colours

**Files:** `Goose/ItemModifier.cs`, `Goose/ItemHandler.cs` (`LoadTitles`, `LoadSurnames`), `Goose/Commands/ReloadSqlCommand.cs`, `Goose/Data/Illutia/Scripts/Global/Dimensions/Items.csx`; tests in `Goose.Tests/ItemModifierColorTests.cs` and the existing reload test file.

`ItemModifier` gains `string Color { get; set; } = ""`: six uppercase hex digits without `#`, or empty. That is the wire form, so packets do no formatting. A static `NormalizeColor(string?)` accepts only `#RRGGBB`. Do not reuse `ColorUtils.TryParseHex` alone; it would accept `#FFF` and alpha forms that the client rejects.

**Mutation impact:**
- Source of truth: `ItemHandler.titles` and `surnames`.
- `FromReader` reuses the existing object, so references held by live items (Part 3) see new names and colours without further work.
- Clearing a colour must clear it in memory: always assign, never skip blanks.
- Clients see a change at the next slot or ground packet. That is accepted in the design.

Steps:
1. Failing tests: valid, lowercase, blank, null, `#FFF`, `red`; a missing `color` column loads as blank; reload changes a colour on the **same object**; reload to blank clears it.
2. Implement. Log a warning naming the modifier and value when a non-blank value is rejected.
3. In `ReloadSqlCommand`, add `item_titles` and `item_surnames` to `CompileReferencedScripts` using `IItemModifierScript`, and call `LoadTitles` and `LoadSurnames` straight after `LoadTemplates`.
4. Test that `/reloadsql` picks up a changed title.
5. Set the dimension colours in `RegisterModifiers`: Legendary `FFA21A`, Stunted empty, all surnames `3FD6C6`. Extend `DimensionModifierTests`.
6. Commit `feat(items): load title and surname colours, and reload them with /reloadsql`.

---

### Task 3: Editor control

**Files:** `tools/DataEditor/src/composites.js`, `src/layout.js`, `Editor.html` (styles); tests `composites.test.js`, `layout.test.js`, `app.test.js`.

`colorControl(comp, values)`:
- A hidden cell seeded with the stored text exactly. Opening a record must not change it.
- `ColorPicker.control` without alpha, seeded from `parseHex`, or white when the cell is blank or invalid.
- On change, write `formatHex(...)` and update the preview.
- A Clear button writes `""` and calls `notify(wrap)`, because the browser fires no event for it. The picker has no `set()`, so replace its node with a freshly built one.
- A readout: `no colour`, the hex, or `invalid: <text>`.
- A preview of the name in the colour, on a dark background like the game tooltip.

Tests:
- opening a row with `#6fd36f`, blank, or `banana` leaves the cell exactly as stored
- moving the picker writes `#RRGGBB` and fires one bubbling event
- Clear writes blank and fires one bubbling event
- Clear, then pick again, writes the new colour (fails if the replaced picker is not wired up)
- `KINDS` includes `Color`

Remove Titles and Surnames from `RESTART_ONLY`, with its comment, because Task 2 makes `/reloadsql` load them. Update `layout.test.js:88-112` and `app.test.js:2755`.

Run every file in `tools/DataEditor/test`, then `node tools/DataEditor/build.mjs`. Commit `feat(data-editor): colour control for titles and surnames`.

---

### Task 4: Live sheet and editor release

**Changes the live spreadsheet. Get the user's explicit approval for the exact changes first.**

1. Read both sheets with `.agents/skills/goose-game-data/scripts/gsheets.py read Titles` and `read Surnames`. Confirm ids and names match the design table; the local database may be behind.
2. Confirm column L is empty in both sheets. A display-only helper column there would be read as a colour, so stop and ask if it is not.
3. Add the header `color` in L1 of both sheets. The helper edits rows, not headers, so the user can type it, or approve a raw `gws` write.
4. Write the colours as a `batch` file inside the repo, run `--dry-run`, show the output, and wait for approval before the real run.
5. The user deploys the editor with `gclasp push` (`tools/README.md:305-343`), or approves it being run.

The current server ignores cells past its schema width, so this can go live before Part 3.

## Invariants

| Invariant | Proved by |
|---|---|
| `color` is last | schema test, Task 1 |
| Opening a record never changes it | verbatim tests, Task 3 |
| Removing a colour reaches the running server | reload to blank, Task 2 |
| Bad colours cannot reach the client | `NormalizeColor` tests, Task 2 |
