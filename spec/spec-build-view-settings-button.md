---
title: Build overlay settings button for planner sync toggles
date_created: 2026-12-01
---

# Build overlay settings button for planner sync toggles

## Overview

The build overlay (`BuildView`) shows the selected build through the composed `BuildDetailsView`. Its bottom row contains three MahApps `ToggleSwitch` controls (**Passives**, **Items**, **Skills**) that choose which parts of the build are pushed to the Path of Exile 2 official Build Planner. They take permanent vertical space for a rarely changed setting.

This specification moves the three toggles behind a single settings button inside the build overlay. The button opens a small popup containing the same three toggles. The sync behavior itself does not change.

### In scope

- Removing the bottom toggle row from `BuildDetailsView`.
- Adding a settings button and a popup that hosts the three toggles.
- Open, close, focus, and pinning behavior of that popup.
- Keeping the existing planner-sync contract (`UpdatePlannerBuild` → `PathOfBuildingService.AddToPlanner`).

### Out of scope

- Changing what `AddToPlanner` / `ConvertToOfficialBuild` exports.
- Adding further settings to the popup (the popup should be able to host them later, but none are added here).
- Changing the item-filter section, skill-tree selector, pin button, or build selector.
- Persisting the toggles across restarts, unless decided otherwise (see [OQ-003](#open-questions)).

## Current behavior

| Toggle | Header | Binding (`BuildDetailsView.xaml` L527-L540) | `AddToPlanner` argument |
| --- | --- | --- | --- |
| 1 | Passives | `IsOn="{Binding IncludePassives, Mode=TwoWay}"` | `includePassives` |
| 2 | Items | `IsOn="{Binding IncludeInventorySlots, Mode=TwoWay}"` | `includeInventorySlots` |
| 3 | Skills | `IsOn="{Binding IncludeSkills, Mode=TwoWay}"` | `includeSkills` |

- The toggles sit in `Grid.Row="3"` of `BuildDetailsView` as three equal columns.
- `IncludePassives` also drives `IsEnabled` of the skill-tree `ComboBox` (`BuildDetailsView.xaml` L444). Turning **Passives** off disables tree selection.
- Each setter in `BuildDetailsViewModel` (L97-L155) ignores unchanged values, raises `NotifyOfPropertyChange`, and invokes the `Action<bool, bool, bool>` callback `_updatePlannerBuild`.
- `BuildViewModel.UpdatePlannerBuild` (L677) stores the values in `_includeInventorySlots`, `_includePassives`, `_includeSkills`. When a build is current, it queues `AddToPlanner` on the background queue and saves the player's skill-tree index when needed.
- The values are kept **in memory only** in `BuildViewModel` (defaults `true`, L47-L49). They survive `BuildDetailsViewModel` re-creation (`CreateBuildDetails`, L665), build selection, file-watcher refreshes, and character changes. They reset to `true` when the app restarts.
- The toggles exist only while build details are shown. They are not visible in the build-selector state (`IsBuildSelectorVisible`).
- Overlay closing: `BuildViewModel.MouseLurker_MouseLeftButtonUp` sets `IsOpen = false` on any global left mouse button release unless `IsPinned` is set. `View.Deactivated` only hides the character selector (`ActivePlayer.SelectionVisible = false`).
- Existing in-overlay popup patterns: the character selector in `PlayerView.xaml` and the skill-tree selector in `BuildDetailsView.xaml` both use a templated `ToggleButton` (`Focusable="False"`) bound to a `Popup` (`AllowsTransparency="True"`, `StaysOpen="False"`) inside a `#1a1a1a` border with a `#af8404` 2px border and `CornerRadius="4"`.
- The pin button in the `BuildView` header is a borderless, transparent, `Focusable="False"` glyph button with a tooltip and an opacity trigger for its state.

## Requirements

- **REQ-001**: The bottom toggle row (`Grid.Row="3"` in `BuildDetailsView.xaml`) is removed, and the freed height is given to the item-filter section (`Grid.Row="2"`, `Height="*"`).
- **REQ-002**: A settings button is shown in the build overlay while build details are visible. Its proposed placement is the bottom-right of `BuildDetailsView`, on the row formerly used by the toggles (see [OQ-001](#open-questions)).
- **REQ-003**: The settings button follows the pin button's visual pattern. It is transparent and borderless, uses `Cursor="Hand"`, `Focusable="False"`, and `FocusVisualStyle="{x:Null}"`, shows a gear glyph (proposed: Segoe MDL2 Assets `&#xE713;`), and has the tooltip "Build Planner sync".
- **REQ-004**: Clicking the settings button toggles a `Popup` anchored to the button. The popup uses the existing in-overlay popup style: `AllowsTransparency="True"`, `StaysOpen="False"`, a `#1a1a1a` background, a `#af8404` 2px border, and `CornerRadius="4"`. The proposed `Placement` is `Top`, so the popup opens upward from the bottom row and stays inside the overlay.
- **REQ-005**: The popup contains the three toggles in the order **Passives**, **Items**, **Skills**, stacked vertically, with the same headers and the same `TwoWay` bindings to `IncludePassives`, `IncludeInventorySlots`, and `IncludeSkills`. It also contains a short heading, "Build Planner sync".
- **REQ-006**: Toggling a switch in the popup has the same effect as today. The `BuildDetailsViewModel` setter fires `_updatePlannerBuild` exactly once per change, and the skill-tree `ComboBox` remains disabled while **Passives** is off.
- **REQ-007**: The popup's open state is a ViewModel property on `BuildDetailsViewModel` (proposed name: `IsPlannerSettingsOpen`). It is bound `TwoWay` to the `Popup`/`ToggleButton`, following the `PlayerViewModel.SelectionVisible` pattern. No new code-behind is added.
- **REQ-008**: The popup closes when:
  - the user clicks the settings button again;
  - the user clicks elsewhere in the overlay (`StaysOpen="False"`);
  - the overlay window is deactivated (extend `BuildViewModel.View_Deactivated` to also close the popup, matching `SelectionVisible`);
  - the overlay closes (`IsOpen = false`);
  - the build details content is replaced (`CreateBuildDetails`, the build selector, or a character change), because a new `BuildDetailsViewModel` starts closed.
  Toggling a switch does **not** close the popup.
- **REQ-009**: Interacting with the popup does not close the build overlay any more than interacting with the current inline toggles does. This is the existing behavior of the unpinned `MouseLurker_MouseLeftButtonUp` path. It must be verified with both pinned and unpinned states.
- **REQ-010**: The settings button and popup do not take keyboard focus from the game, do not add taskbar or Alt-Tab entries, and do not trigger layout work on window events (see the `poe-lurker-wpf` skill).
- **REQ-011**: The toggle values keep today's lifetime: in memory on `BuildViewModel`, shared across `BuildDetailsViewModel` instances, and reset to `true` at app start (pending [OQ-003](#open-questions)).
- **REQ-012**: The `BuildDetailsViewModel` constructor signature and the `UpdatePlannerBuild` callback contract stay unchanged. No new ViewModels or container registrations are required.

## Constraints

- **CON-001**: Use the Caliburn.Micro conventions. Use explicit bindings only where conventions do not apply (`IsOn`, `IsOpen`), as the current toggles already do.
- **CON-002**: Size the popup for the 350×500 overlay (`BuildViewModel.SetWindowPosition` scaling). It must fit within the overlay width at common DPI settings (100%, 125%, and 150%).
- **CON-003**: Do not change `PathOfBuildingService`.

## Interfaces and data contracts

```csharp
// BuildDetailsViewModel (new member; name proposed)
public bool IsPlannerSettingsOpen { get; set; } // raises NotifyOfPropertyChange

// unchanged
public bool IncludePassives { get; set; }
public bool IncludeInventorySlots { get; set; }
public bool IncludeSkills { get; set; }
```

`BuildViewModel.View_Deactivated` additionally sets `BuildDetails?.IsPlannerSettingsOpen = false`.

### Edge cases

- **No build selected**: `BuildDetails` is created with `build == null`. The button stays available, and toggles update the stored values without calling `AddToPlanner`. This matches today's behavior.
- **All three toggles off**: This is allowed today and stays allowed. `AddToPlanner` receives all `false` values.
- **Single skill tree**: The `ComboBox` is hidden (`HasMultipleSkillTrees`). **Passives** still controls the export.

## Acceptance criteria

- **AC-001** (REQ-001): Given a build is selected, when the overlay opens, then no Passives, Items, or Skills switches are visible at the bottom, and the item-filter section extends into the freed space.
- **AC-002** (REQ-002, REQ-003): Given build details are shown, then a gear button with the tooltip "Build Planner sync" is visible at the agreed placement. Given the build selector is shown, then the button is not visible.
- **AC-003** (REQ-004, REQ-005): When the gear is clicked, then a popup opens next to the button. It shows the heading and the Passives, Items, and Skills switches with their current values, and it is fully inside the overlay bounds.
- **AC-004** (REQ-006): Given the popup is open, when **Passives** is turned off, then the skill-tree selector is disabled, and the official Build Planner build is re-exported without passives. The same applies to **Items** (inventory slots) and **Skills**.
- **AC-005** (REQ-008): Given the popup is open, when the user clicks the gear again, clicks elsewhere in the overlay, switches to the game, or closes the overlay, then the popup is closed. Reopening the overlay shows it closed.
- **AC-006** (REQ-008): Given the popup is open, when a switch is toggled, then the popup stays open.
- **AC-007** (REQ-009): Given the overlay is unpinned or pinned, when the user toggles a switch in the popup, then the overlay stays in the same open state that it keeps today after clicking an inline toggle.
- **AC-008** (REQ-010): When the gear and switches are clicked, Path of Exile keeps keyboard input after focus returns, and no new taskbar or Alt-Tab entry appears.
- **AC-009** (REQ-011): Given **Items** was turned off, when another build or character is selected, then **Items** is still off. When the app restarts, all three switches are on (unless OQ-003 changes this).

## Validation

- Build: `dotnet build Lurker.sln -c Release`. Tests: `dotnet test Lurker.sln -c Release --no-build`. `tests/PoeLurker.Core.Tests` covers Core only, and there is no UI test project.
- A Core test is optional. The `AddToPlanner` flag mapping is unchanged, so new Core tests are needed only if [OQ-003](#open-questions) adds persistence to `SettingsService` or `Player`.
- Manual checks on Windows with Path of Exile running:
  - AC-001 to AC-009 at 100% and 150% display scaling;
  - pinned and unpinned states;
  - with and without multiple skill trees;
  - after switching characters;
  - Build Planner export results checked in the official Build Planner.

## Open questions

- **OQ-001: Button placement.** Options:
  - (a) Bottom-right of `BuildDetailsView`, where the toggles were. This is the default here: it is close to the original location and is only shown with build details.
  - (b) The `BuildView` header next to the pin button. This keeps all overlay controls together, but it requires a new `BuildViewModel` → `BuildDetails` binding path and hiding the button in the selector state.
  - (c) Next to the skill-tree `ComboBox` on the build header row.
- **OQ-002: Glyph and label.** Choose a gear (`E713`), an equalizer or sliders icon, or a text label. Also decide whether the tooltip should say "Build Planner sync" or "Settings".
- **OQ-003: Persistence.** Should the toggles keep today's in-memory lifetime (default), or be persisted globally in `SettingsService`, or per character on `Player` (see the `poe-lurker-character-state` skill)? Persistence would be a behavior change beyond moving the controls.
- **OQ-004: State indicator.** Should the gear show that one or more toggles are off, for example with full opacity versus `0.35`, like the pin? Without an indicator, a disabled sync is hidden behind the button.
- **OQ-005: Click inside the popup and the unpinned overlay.** `MouseLurker_MouseLeftButtonUp` closes the unpinned overlay on any global left-click. Popups are separate HWNDs. If AC-007 shows the overlay closing when switches in the popup are clicked, choose whether to ignore clicks inside the overlay or popup bounds, or to accept the behavior.

## Related code

- [BuildDetailsView.xaml](../src/PoeLurker.UI/Views/BuildDetailsView.xaml): toggle row (L515-L542), skill-tree `ComboBox` and popup template (L436-L513)
- [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs): `Include*` properties (L97-L155)
- [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs): fields (L47-L49), `CreateBuildDetails` / `UpdatePlannerBuild` (L665-L710), `MouseLurker_MouseLeftButtonUp`, `View_Deactivated`, `SetWindowPosition`
- [BuildView.xaml](../src/PoeLurker.UI/Views/BuildView.xaml): header pin button pattern
- [PlayerView.xaml](../src/PoeLurker.UI/Views/PlayerView.xaml): `ToggleButton` + `Popup` pattern
- [PathOfBuildingService.cs](../src/PoeLurker.Core/Services/PathOfBuildingService.cs): `AddToPlanner` (L250)
