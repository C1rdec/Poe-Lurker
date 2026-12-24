---
name: poe-lurker-loot-filter
description: Use when changing NeverSink base filters, custom item-filter rules, styles, the AvalonEdit filter editor, per-character filter state, filter updates, or applying a filter in Path of Exile.
---

# Poe Lurker Loot Filters

Use these entry points:

- `src/PoeLurker.UI/Services/ItemFilterService.cs`: filter selection and persistence, pending state, `UpdateFilterIfNewerAsync`, and `SaveFilter`, which resolves the base URL (`GetBaseFilterUrl`), downloads the base via `GetBaseFilterContentAsync`, then writes the composed filter.
- `src/PoeLurker.Core/Services/ItemFilterFiles.cs`: base filter download and cache (`GetBaseAsync`) and atomic write of `Poe-Lurker.filter` (`WriteAsync`).
- `src/PoeLurker.Core/Services/FilterText.cs`: `Compose` places additional rules before the base filter; `GetVersion` reads the base filter version.
- `src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs`: editor-facing values, `CanSaveFilter`, `RefreshApplyButton`, `SaveFilter`, and `ApplyToClient`.
- `src/PoeLurker.UI/ViewModels/BuildViewModel.cs`: character/build transitions and `ApplyFilterIfChanged`.
- `src/PoeLurker.UI/Controls/BindableTextEditor.cs` and `ItemFilterCompletionProvider.cs`: AvalonEdit binding and completion.
- `src/PoeLurker.UI/Assets/Filter/ItemData.json`: embedded base-type data for completion, generated equipment rules and economy-rule validation. For patch updates, use [the ItemData update skill](../poe-lurker-update-item-data/SKILL.md).

Preserve the downloaded base filter when composing additional rules. Keep selected base filter, style, additional text, last-applied values, and pending values consistent. Reuse the existing save/apply path and avoid applying twice for one user action.

Filter settings belong to a character except while intentionally pending for a future detected character. Check first launch, New Character, automatic detection, and manual switching when a change crosses that boundary. For editor work, preserve binding updates, undo behavior, indentation, and completion behavior. Do not invent NeverSink style values or Path of Exile filter syntax.
