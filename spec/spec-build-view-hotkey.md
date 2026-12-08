---
title: Configurable Build View hotkey
date_created: 2026-12-06
---

# Configurable Build View hotkey

## Overview

Players can assign a keyboard shortcut in Settings and open the Build View overlay while Path of Exile is in the foreground. The shortcut uses the same overlay as the in-game Build View button and applies across characters and builds.

The current keyboard hook already toggles Build View through `ShellViewModel`. It reads the single-key `ToggleBuild` setting and registers only when `BuildHelper` is enabled. The Settings control for that key is inside a commented-out tab. The active Hotkey tab uses a shared editor that captures a key with an optional Ctrl, Alt, or Shift modifier.

## Requirements

| ID | Requirement | Acceptance |
| --- | --- | --- |
| REQ-001 | Add a **Build View** shortcut editor to **Settings → Hotkey**, outside the recent-offer controls. Reuse the existing hotkey editor and capture flow. Show the assigned key and modifier, or the existing add affordance when unassigned. Users can assign, change, or clear the shortcut even when the game is closed. | AC-001, AC-002 |
| REQ-002 | Accept one regular key with zero or one supported modifier. Escape cancels capture and preserves the proposed assignment. Reject a modifier on its own, multiple modifiers, bare Delete, or a key and modifier already used by another Poe Lurker game action. Show the reason for rejection and preserve the proposed assignment. Apply the same duplicate check when editing another action that would conflict with Build View. | AC-002, AC-003 |
| REQ-003 | Commit changes through the existing Settings **Save** action. A successful save updates the registration for a running session and persists the assignment across restarts. Until save succeeds, the active shortcut stays at its last saved value. Closing Settings without saving discards the pending Build View shortcut edit. | AC-004, AC-005 |
| REQ-004 | Start unassigned on a fresh install. On upgrade, carry over a valid legacy single-key `ToggleBuild` assignment when the legacy `BuildHelper` option was enabled. A saved Build View assignment controls registration, and a saved clear disables it. | AC-001, AC-006 |
| REQ-005 | Release the assigned shortcut while the attached Path of Exile client is in the foreground to open its existing Build View flyout. A second release closes it, using the same toggle action as the in-game button. One key press and release produces one toggle. Build View opens through its normal docking and pinning behavior, and keyboard focus stays with the game. | AC-007, AC-008 |
| REQ-006 | Scope registration to the current game session. Rebinding or clearing removes the previous registration. Game and app shutdown release the handler. A callback arriving during setup or teardown is ignored if the current session has no active Build View. | AC-004, AC-005, AC-008 |

## Settings and input contract

- Persist the application-wide assignment in `HotKeys.json` using the existing `Hotkey` key and modifier fields. An explicit `KeyCode.None` represents a saved clear. Distinguish it from a missing Build View entry, which is the only case where legacy migration applies.
- A legacy assignment is valid if it meets the same input and conflict rules as a new assignment. Carry it over with `Modifiers.None`. If the legacy opt-in is off or the key is missing, unassigned, or invalid, start unassigned. Make the new entry authoritative after migration so clearing the shortcut cannot restore the legacy key on restart.
- Conflict checks compare the complete key and modifier pair. Bare Delete is reserved for the existing item deletion shortcut. Confirming **Reset** on the Hotkey tab clears Build View as part of the pending Settings edits, and **Reset** is available when Build View is the only assigned shortcut in the tab.
- Use the existing process-scoped keyboard hook and hand off the toggle to the WPF UI thread. Use `BuildViewModel.IsOpen` for the existing flyout, including its normal behavior when no build is selected.

## Acceptance criteria

- **AC-001** (REQ-001, REQ-004). On a fresh install with the game closed, open **Settings → Hotkey**. **Build View** shows the add control. Assign `Ctrl+F8`, save, and reopen Settings. The editor shows `Ctrl+F8`.
- **AC-002** (REQ-001, REQ-002). With `Ctrl+F8` assigned, use the editor to change it to `F9`. Confirm the display updates. Start another capture and press Escape. The display still shows `F9`.
- **AC-003** (REQ-002). Try a modifier by itself, a key with two modifiers, bare Delete, and a combination assigned to another game action. Each rejected input leaves the previous assignment intact and explains the rejection. Try to assign the Build View combination through another action’s editor and confirm the duplicate is rejected there too. The same key with a different supported modifier is accepted if that pair is free.
- **AC-004** (REQ-003, REQ-006). With `Ctrl+F8` saved and a game session open, change it to `F9`. Close Settings without saving, return to the game, and verify `Ctrl+F8` still works. Make the change again and save. `F9` works on return to the game, and `Ctrl+F8` stops working. Restart Poe Lurker and verify both the displayed assignment and in-game behavior. If saving fails, verify the previous binding remains active and the edit can be retried.
- **AC-005** (REQ-003, REQ-006). Clear the assignment and save. The old shortcut has no effect in the game or after restarting Poe Lurker. Repeat by confirming **Reset** when Build View is the only assigned shortcut in the tab, then saving.
- **AC-006** (REQ-004). Load settings from before the change with `BuildHelper` enabled and a valid legacy `ToggleBuild` key. The Settings editor shows that key without a modifier, and it works in game. Clear it, save, and restart. It stays unassigned. Repeat the upgrade with `BuildHelper` disabled and with an enabled but conflicting legacy key. Both start unassigned.
- **AC-007** (REQ-005). With the game focused and Build View closed, hold the assigned key long enough for key repeat and release it. One flyout opens at the existing docked position, and the game retains keyboard focus. Press and release again to close it. Repeat with and without a selected build, and with the overlay pinned and unpinned. The in-game Build View button still toggles the same flyout.
- **AC-008** (REQ-005, REQ-006). Press the shortcut while another app is in the foreground and verify it does not open Build View when returning to the game. Close and relaunch Path of Exile while Poe Lurker is running. The shortcut works once per release in the new session. Opening the flyout adds no taskbar or Alt-Tab entry.

## Validation

- In the implementation checkout, run the Release build and Core test suite for [Lurker.sln](../Lurker.sln). Use the Core test project for the legacy configuration cases in AC-006 where feasible.
- Verify AC-001 through AC-008 manually on Windows. Check that the Settings editor, capture dialog, and Reset control are visible and usable at 100% and 150% display scaling. Use a running Path of Exile client for foreground, focus, pinning, registration, and session checks. The solution has no automated WPF test project.

## Proposed decisions

- Put the editor on the **Hotkey** tab and use **Save** to commit changes. Start unassigned unless there is a valid legacy opt-in to preserve.
- Use the current toggle behavior. This gives keyboard users a way to dismiss the overlay while pinned.

## Related code

- Settings, capture, and editing [SettingsView.xaml](../src/PoeLurker.UI/Views/SettingsView.xaml), [SettingsViewModel.cs](../src/PoeLurker.UI/ViewModels/SettingsViewModel.cs), [HotkeyViewModel.cs](../src/PoeLurker.UI/ViewModels/HotkeyViewModel.cs), [WinookService.cs](../src/PoeLurker.Core/Services/WinookService.cs)
- Persistence and registration [HotkeySettings.cs](../src/PoeLurker.Core/Models/HotkeySettings.cs), [HotkeyService.cs](../src/PoeLurker.Core/Services/HotkeyService.cs), [KeyboardLurker.cs](../src/PoeLurker.Core/KeyboardLurker.cs)
- Game session and overlay [GameSession.cs](../src/PoeLurker.UI/Services/GameSession.cs), [ShellViewModel.cs](../src/PoeLurker.UI/ViewModels/ShellViewModel.cs), [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs), [BuildView.xaml](../src/PoeLurker.UI/Views/BuildView.xaml)
