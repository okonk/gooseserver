# Item title, surname, enchant level and glow: design

Status: approved in brainstorming 2026-12-24.
Repos: `illutiagooseserver` (server, sheet schema, data editor), `Goose2ClientGodot` (client).

## Problem

`Item.Name` is one string such as `Legendary Sword of the Bear +7`. Every change to a modifier or
enchant strips and rebuilds that text. The packets already have title and surname fields, but the
server sends them empty, so the client cannot colour the parts or show that a drop is special.

## Decisions

| Question | Decision |
|---|---|
| Old items | Convert on load, once. Text that does not match is left alone |
| Custom items | Keep the player's name, hide the modifier text, still glow |
| Glow colour | Colour of the rarer part (lower `chance`); title on a tie; uncoloured parts skipped |
| Enchant level on the wire | Its own field |
| Storage | New `BaseName`; `Name` becomes the computed full name |
| Clients | Godot client only |

## Server item model

- `BaseName` (saved): template name, or the player's chosen name.
- `HideModifierNames` (saved, default false): set by `/custom`.
- `Title`, `Surname` (not saved): `ItemModifier` references resolved from the saved ids.
- `EnchantLevel` (not saved): sum of the five enchant counts.
- `Name` (read-only): `Title BaseName Surname +N`; `BaseName +N` when hidden. Still written to the
  save so the previous server version can read it.

All modifier changes go through one method that sets the id and the reference together.
`Enchanting.StripSuffix` and `ApplySuffix` are removed.

### Conversion

Runs when a loaded item has no `BaseName`. Strip `+N`, then the title from the front, then the
surname from the end. If an expected modifier's text is missing, keep the name minus `+N` and set
`HideModifierNames`. All loaders share one helper: inventory, equipped, backpack and combine bag,
bank, community chests. There is no SQL migration; an item is saved in the new form the next time
its owner or chest saves.

### Agreed edge cases

- A GM title or surname on a custom item stays hidden; stats and glow change.
- `/resetitem` still replaces a custom name with the template name, and clears the hide flag.
- An id whose modifier no longer exists: rolled stats stay, text and glow go, a warning is logged.
- A custom whose chosen name contains its exact modifier text converts as an ordinary titled item.
  It reads the same.
- Renaming a template does not rename existing items (unchanged).

## Colour data

`item_titles` and `item_surnames` gain `color`, `#RRGGBB` text, blank by default, as the **last**
column because the importer reads cells by position. Invalid values are logged and treated as blank.
`/reloadsql` also reloads both tables and precompiles their scripts. Rows deleted from the sheet
stay in memory until restart, because live items may reference them.

| Colour | Titles | Surnames |
|---|---|---|
| Green `#6FD36F` | 5 Good | 1 Vitality, 2 Intelligence, 3 Bear, 4 Turtle, 7 Bunny, 8 Jabberwocky, 9 Mad Hatter |
| Blue `#4AA3FF` | 4 and 6 Sharp | 5 Spell Damage, 10 Pirate, 11 Compliant Servant, 12 Naughty Jester, 13 Ornery Spirit |
| Purple `#B57BFF` | 2 Strong | 6 Dark Alley, 14 Punch Drunk, 15 Lucid Dream, 16 Trickster, 19 Right Angle, 20 Rising Sun |
| Orange `#FFA21A` | 1 Powerful | 17 Fractured Limbs, 18 Disgraced Angel |
| Blank | 3 Broken | |

Dimension modifiers are defined in `Dimensions/Items.csx`: Legendary `#FFA21A`, Stunted blank, all
six surnames teal `#3FD6C6`.

The data editor gets a single-column `Color` control: the existing picker without alpha, a Clear
button, and a preview of the modifier's name.

## Wire format

`DOB` (comma separated) and the shared item slot body (pipe separated; `SIS`, `SBS`, `SCS`, `GWS`)
carry title, base name and surname in their existing fields. Title and surname are empty when
hidden. Three fields are appended:

`titleColor`, `surnameColor`, `enchantLevel`, `glowColor`

Colours are `RRGGBB` without `#`, or empty. They are sent even when the text is hidden. `glowColor`
was added later: the server picks it, so the client draws it and falls back to title then surname
colour when the field is missing (older servers). Vendor payloads are unchanged. Aspereta overrides its own packets
and keeps using the full `Name`.

## Client

- Name parts are drawn as separate labels: title and surname in their colours, base name and `+N`
  in white.
- Ground glow: a separate sprite behind the item, 1px crisp outline plus a 2-3px halo, pulsing
  slowly, not darkened by map ambience.
- Slots: about 20% fill behind the icon and a 1px border over it, below counts, hotbar numbers and
  the cooldown overlay. No pulse. Applies to `ItemSlot`, `HotbarSlot` and `CustomWindowSlot`.
- Equipment sets, the hotbar tooltip and the saved mount name use the full name.

## Release order

1. Client. It works against the current server.
2. Sheet column and colours, plus the data editor.
3. Server.

Players on an old client after step 3 see titles and surnames but not `+N`.

## Deferred

Coloured names in chat and notices; removing deleted modifiers without a restart; a settings toggle.
