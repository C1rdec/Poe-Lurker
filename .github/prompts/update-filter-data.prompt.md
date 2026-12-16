---
agent: agent
description: Refresh the item filter completion data (Class names and BaseType names) from repoe-fork/poe2.
---

# Update item filter completion data

Refresh the embedded lists used by the item filter editor completion:

- `src/PoeLurker.UI/Assets/Filter/ItemClasses.txt` (values for `Class`)
- `src/PoeLurker.UI/Assets/Filter/BaseTypes.txt` (values for `BaseType`)

Both files are embedded resources. `ItemFilterCompletionProvider` uses them for completion, and `ItemBaseTypes` uses the base-type attributes for the build gear filter.

## Source

Raw files from https://github.com/repoe-fork/poe2 (branch `master`):

- `data/item_classes.json`: object keyed by class id. Use each entry's `name` (for example "Life Flasks").
- `data/base_items.json`: object keyed by metadata path. Use each entry's `name`, only when `release_state` is `released`.
- `data/skill_gems.json`: object keyed by the same metadata path. Use each gem's `requirement_weights` to classify its attributes.

## Steps

1. Download the three JSON files with `Invoke-WebRequest` from `https://raw.githubusercontent.com/repoe-fork/poe2/master/data/` into the temp folder.
2. Build `ItemClasses.txt`: all non-empty `name` values, sorted and unique, one per line.
3. Build `BaseTypes.txt` from released items with non-empty names. Skip names starting with `[` or `Playtest `. Sort by name and emit one line per distinct name. Append a tab and the attribute category when the item has one. A line with only a name represents a base type with no attribute category.
4. Keep weapon, ring, and amulet rows as names only. Identify weapons using their metadata path, weapon tag, or item class, including caster weapons, talismans, and traps. For other bases, build each category from the positive `strength`, `dexterity`, and `intelligence` values in the base item's `requirements` or the matching gem's `requirement_weights`. Join their short labels in `Str + Dex + Int` order. For equipment with no positive requirement, use its attribute armour tag when present, such as `dex_armour` or `str_dex_armour`. Keep distinct categories for items sharing a name by joining them with ` or `, using `None` for a variant without an attribute category.
5. After the category, append a second tab and `Gear` for current equipment that can be highlighted. This includes armour, shields, foci, and quivers with an attribute category. Keep previously supported equipment names that disappeared from RePoE with their previous category for autocomplete. The generated filter only uses `Gear` names.
6. Write both files as UTF-8 without BOM, overwriting the existing ones. Do not change `PoeLurker.UI.csproj`; the files are already embedded.
7. Report the new line counts and a short diff summary. Compare the names before the tab when reporting base types added or removed.
8. Build `src/PoeLurker.UI/PoeLurker.UI.csproj` and confirm it succeeds.

## Also check (only if asked)

The condition, action and block names in `ItemFilterCompletionProvider.cs` (`Blocks`, `Conditions`, `Actions`) come from https://www.pathofexile.com/item-filter/about. Compare them with that page and report any differences without editing unless asked. Ignore the "New" and "Updated" badges shown on the page.
