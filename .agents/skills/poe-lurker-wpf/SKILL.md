---
name: poe-lurker-wpf
description: Use when changing Poe Lurker overlays, XAML layout, focus, pinning, visibility, game-window docking, scaling, or WPF rendering and UI performance. Pair with the caliburn-micro-wpf skill for binding and View/ViewModel conventions.
---

# Poe Lurker WPF and Overlays

For general Caliburn.Micro binding, action, and naming rules, also follow [the Caliburn.Micro skill](../caliburn-micro-wpf/SKILL.md). This skill covers Poe Lurker-specific overlay behavior.

Start with:

- `src/PoeLurker.UI/ViewModels/PoeOverlayBase.cs`: lifecycle, foreground visibility, manual hide/show, scaling, docking notifications, and cleanup.
- The concrete overlay's `SetWindowPosition(PoeWindowInformation)` implementation.
- `src/PoeLurker.Core/Helpers/DockingHelper.cs` and `Models/PoeWindowInformation.cs`: game-window geometry and foreground state.
- The paired file under `src/PoeLurker.UI/Views` only after identifying the owning ViewModel property or action.
- `BuildViewModel` and `BuildView.xaml.cs` for pinning, focus, tool-window behavior, and build overlay sizing.

Preserve the difference between user-requested hiding, loss of game foreground, closing, and deactivation. Apply the established X/Y scaling helpers to game-relative coordinates, and keep positioning based on the current `PoeWindowInformation` rather than fixed desktop coordinates.

Avoid introducing focus stealing, taskbar/Alt-Tab entries, or repeated layout work on high-frequency window events. Unsubscribe overlay events in `OnDeactivateAsync` when subscribing in activation. Keep code-behind limited to behavior that genuinely requires a `Window` or native WPF event.

To check a View's appearance after a XAML or style change, render it offscreen with [the UiRender skill](../poe-lurker-ui-render/SKILL.md).
