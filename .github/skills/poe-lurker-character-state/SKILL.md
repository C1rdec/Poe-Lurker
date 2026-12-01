---
name: poe-lurker-character-state
description: Use when changing character detection, selection, persistence, New Character behavior, or transfer of pending build and item-filter settings between Poe Lurker characters.
---

# Poe Lurker Character State

Trace state through these files before changing it:

- `src/PoeLurker.Core/Services/PlayerService.cs`: persisted player ordering, `ActivePlayer`, `ChangePlayer`, `ClearPlayer`, automatic detection, `IsCleared`, `IsManualSelection`, and change events.
- `src/PoeLurker.Core/Models/Player.cs` and `PlayerBank*.cs`: character data and persistence.
- `src/PoeLurker.UI/ViewModels/CharacterManagerViewModel.cs` and `PlayerViewModel.cs`: explicit user selection and presentation.
- `src/PoeLurker.UI/ViewModels/BuildViewModel.cs`: `PlayerService_PlayerChanged`, build selection, and pending-filter transfer.
- `src/PoeLurker.UI/Services/ItemFilterService.cs`: `ClearPending`, `ApplyPendingTo`, and the pending filter properties.

Keep these transitions distinct:

- Initial launch with no known character.
- Explicit New Character (`IsCleared`).
- Automatic character discovery from client leveling events.
- Manual selection of an existing character (`IsManualSelection`).
- Transfer of intentionally pending build/filter state to a newly detected character.

Do not collapse `null`, cleared, and unknown into one state. Manual switching must not accidentally transfer pending values; automatic detection may do so through the existing `BuildViewModel` path. Preserve player ordering and persistence, raise the existing events once per logical transition, and re-evaluate build selection, additional filter text, and Apply-button state together.
