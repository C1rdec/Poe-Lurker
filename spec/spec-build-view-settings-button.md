---
title: Build overlay settings button for planner sync toggles
date_created: 2026-12-01
last_updated: 2026-12-01
status: Approved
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
- Persisting the toggles across restarts (decided: keep in-memory lifetime, see [Decisions](#decisions)).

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
- **REQ-002**: A settings button is added to the `BuildView` header, in the existing right-aligned `StackPanel`, immediately to the left of the pin button (`TogglePin`). It is visible only while build details are shown (hidden when `IsBuildSelectorVisible` is `true`).
- **REQ-003**: The settings button follows the pin button's visual pattern. It is transparent and borderless, uses `Cursor="Hand"`, `Focusable="False"`, and `FocusVisualStyle="{x:Null}"`, shows a gear glyph (Segoe MDL2 Assets `&#xE713;`), and has the tooltip "Build Planner sync".
- **REQ-004**: Clicking the settings button toggles a `Popup` anchored to the button. The popup uses the existing in-overlay popup style: `AllowsTransparency="True"`, `StaysOpen="False"`, a `#1a1a1a` background, a `#af8404` 2px border, and `CornerRadius="4"`. `Placement` is `Bottom`, aligned to the button's right edge, so the popup opens downward from the header and stays inside the overlay.
- **REQ-013**: The gear indicates disabled sync. Like the pin, it shows at `Opacity="0.35"` when all three toggles are on and at `Opacity="1"` when at least one is off. The value comes from a read-only `BuildDetailsViewModel.HasPlannerSyncExclusions` property, which every `Include*` setter notifies.
- **REQ-005**: The popup contains the three toggles in the order **Passives**, **Items**, **Skills**, stacked vertically, with the same headers and the same `TwoWay` bindings to `IncludePassives`, `IncludeInventorySlots`, and `IncludeSkills`. It also contains a short heading, "Build Planner sync".
- **REQ-006**: Toggling a switch in the popup has the same effect as today. The `BuildDetailsViewModel` setter fires `_updatePlannerBuild` exactly once per change, and the skill-tree `ComboBox` remains disabled while **Passives** is off.
- **REQ-007**: The popup's open state is a ViewModel property on `BuildViewModel` (`IsPlannerSettingsOpen`), because the button lives in `BuildView`. It is bound `TwoWay` to the `Popup`/`ToggleButton`, following the `PlayerViewModel.SelectionVisible` pattern. The toggles inside the popup bind through the composed details (`BuildDetails.IncludePassives`, `BuildDetails.IncludeInventorySlots`, `BuildDetails.IncludeSkills`). No new code-behind is added.
- **REQ-008**: The popup closes when:
  - the user clicks the settings button again;
  - the user clicks elsewhere in the overlay (`StaysOpen="False"`);
  - the overlay window is deactivated (extend `BuildViewModel.View_Deactivated` to also set `IsPlannerSettingsOpen = false`, matching `SelectionVisible`);
  - the overlay closes (`IsOpen` set to `false` also sets `IsPlannerSettingsOpen = false`);
  - the build selector is shown (`ShowBuildSelector`), because the button is hidden in that state.
  Toggling a switch does **not** close the popup. Replacing `BuildDetails` with the same details visible (file-watcher refresh or character change) keeps the popup open, and the bindings follow the new instance.
- **REQ-009**: Clicks inside the build overlay window or the open settings popup never close the unpinned overlay. `BuildViewModel.MouseLurker_MouseLeftButtonUp` ignores a release whose screen coordinates (`MouseMessageEventArgs.X`/`Y`) are inside the overlay window bounds or, while it is open, the popup bounds. Clicks outside both still close the unpinned overlay as today. Pinned behavior is unchanged.
- **REQ-010**: The settings button and popup do not take keyboard focus from the game, do not add taskbar or Alt-Tab entries, and do not trigger layout work on window events (see the `poe-lurker-wpf` skill).
- **REQ-011**: The toggle values keep today's lifetime: in memory on `BuildViewModel`, shared across `BuildDetailsViewModel` instances, and reset to `true` at app start.
- **REQ-012**: The `BuildDetailsViewModel` constructor signature and the `UpdatePlannerBuild` callback contract stay unchanged. No new ViewModels or container registrations are required.

## Constraints

- **CON-001**: Use the Caliburn.Micro conventions. Use explicit bindings only where conventions do not apply (`IsOn`, `IsOpen`), as the current toggles already do.
- **CON-002**: Size the popup for the 350×500 overlay (`BuildViewModel.SetWindowPosition` scaling). It must fit within the overlay width at common DPI settings (100%, 125%, and 150%).
- **CON-003**: Do not change `PathOfBuildingService`.

## Interfaces and data contracts

```csharp
// BuildViewModel (new member)
public bool IsPlannerSettingsOpen { get; set; } // raises NotifyOfPropertyChange

// BuildDetailsViewModel (new read-only member)
public bool HasPlannerSyncExclusions => !(IncludePassives && IncludeInventorySlots && IncludeSkills);

// BuildDetailsViewModel (unchanged, setters additionally notify HasPlannerSyncExclusions)
public bool IncludePassives { get; set; }
public bool IncludeInventorySlots { get; set; }
public bool IncludeSkills { get; set; }
```

`BuildViewModel.View_Deactivated`, `ShowBuildSelector`, and `IsOpen = false` set `IsPlannerSettingsOpen = false`. `MouseLurker_MouseLeftButtonUp` receives `MouseMessageEventArgs` and returns early for clicks inside the overlay or popup bounds.

### Edge cases

- **No build selected**: `BuildDetails` is created with `build == null`. The button stays available, and toggles update the stored values without calling `AddToPlanner`. This matches today's behavior.
- **All three toggles off**: This is allowed today and stays allowed. `AddToPlanner` receives all `false` values.
- **Single skill tree**: The `ComboBox` is hidden (`HasMultipleSkillTrees`). **Passives** still controls the export.

## Acceptance criteria

- **AC-001** (REQ-001): Given a build is selected, when the overlay opens, then no Passives, Items, or Skills switches are visible at the bottom, and the item-filter section extends into the freed space.
- **AC-002** (REQ-002, REQ-003): Given build details are shown, then a gear button with the tooltip "Build Planner sync" is visible in the header, immediately left of the pin button. Given the build selector is shown, then the button is not visible.
- **AC-010** (REQ-013): Given all three switches are on, then the gear is dimmed. When any switch is turned off, then the gear is shown at full opacity, and it dims again when all are back on.
- **AC-003** (REQ-004, REQ-005): When the gear is clicked, then a popup opens below the button. It shows the heading and the Passives, Items, and Skills switches with their current values, and it is fully inside the overlay bounds.
- **AC-004** (REQ-006): Given the popup is open, when **Passives** is turned off, then the skill-tree selector is disabled, and the official Build Planner build is re-exported without passives. The same applies to **Items** (inventory slots) and **Skills**.
- **AC-005** (REQ-008): Given the popup is open, when the user clicks the gear again, clicks elsewhere in the overlay, switches to the game, or closes the overlay, then the popup is closed. Reopening the overlay shows it closed.
- **AC-006** (REQ-008): Given the popup is open, when a switch is toggled, then the popup stays open.
- **AC-007** (REQ-009): Given the overlay is unpinned, when the user clicks the gear, toggles a switch in the popup, or clicks elsewhere inside the overlay, then the overlay stays open. When the user clicks outside both the overlay and the popup, then the unpinned overlay closes. Given the overlay is pinned, then it stays open in all cases.
- **AC-008** (REQ-010): When the gear and switches are clicked, Path of Exile keeps keyboard input after focus returns, and no new taskbar or Alt-Tab entry appears.
- **AC-009** (REQ-011): Given **Items** was turned off, when another build or character is selected, then **Items** is still off. When the app restarts, all three switches are on.

## Validation

- Build: `dotnet build Lurker.sln -c Release`. Tests: `dotnet test Lurker.sln -c Release --no-build`. `tests/PoeLurker.Core.Tests` covers Core only, and there is no UI test project.
- A Core test is not required. The `AddToPlanner` flag mapping and persistence are unchanged, and the new logic lives in `PoeLurker.UI`, which has no test project.
- Manual checks on Windows with Path of Exile running:
  - AC-001 to AC-010 at 100% and 150% display scaling;
  - pinned and unpinned states, including clicks inside the overlay, inside the popup, and outside both;
  - with and without multiple skill trees;
  - after switching characters;
  - Build Planner export results checked in the official Build Planner.

## Decisions

These were open questions, now resolved by the user on 2026-12-01.

- **D-001 (was OQ-001): Placement.** The button goes in the `BuildView` header, next to the pin button (REQ-002). It is hidden while the build selector is shown.
- **D-002 (was OQ-002): Glyph and label.** A gear icon (`E713`) with the tooltip "Build Planner sync" (REQ-003).
- **D-003 (was OQ-003): Persistence.** Keep today's in-memory lifetime. The toggles reset to on at app start (REQ-011).
- **D-004 (was OQ-004): State indicator.** The gear is dimmed when everything syncs and shown at full opacity when any toggle is off (REQ-013).
- **D-005 (was OQ-005): Clicks while unpinned.** Clicks inside the overlay or the popup no longer close the unpinned overlay. Clicks outside still do (REQ-009). This also changes clicks on other overlay controls, which close the unpinned overlay today.

## Open questions

None.

## Related code

- [BuildDetailsView.xaml](../src/PoeLurker.UI/Views/BuildDetailsView.xaml): toggle row (L515-L542), skill-tree `ComboBox` and popup template (L436-L513)
- [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs): `Include*` properties (L97-L155)
- [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs): fields (L47-L49), `CreateBuildDetails` / `UpdatePlannerBuild` (L665-L710), `MouseLurker_MouseLeftButtonUp`, `View_Deactivated`, `SetWindowPosition`
- [BuildView.xaml](../src/PoeLurker.UI/Views/BuildView.xaml): header `StackPanel` with the pin button, where the gear is added
- [MouseLurker.cs](../src/PoeLurker.Core/MouseLurker.cs): global `MouseLeftButtonUp` with `MouseMessageEventArgs` coordinates
- [PlayerView.xaml](../src/PoeLurker.UI/Views/PlayerView.xaml): `ToggleButton` + `Popup` pattern
- [PathOfBuildingService.cs](../src/PoeLurker.Core/Services/PathOfBuildingService.cs): `AddToPlanner` (L250)
