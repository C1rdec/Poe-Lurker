---
name: poe-lurker-game-integration
description: Use when working on Path of Exile process detection, Client.txt parsing, character or league events, global input hooks, clipboard parsing, chat commands, trade offers, or in-game actions.
---

# Poe Lurker Game Integration

Choose the boundary that owns the behavior:

- `src/PoeLurker.Core/PathOfExileProcessLurker.cs`: game process lifecycle.
- `src/PoeLurker.Core/ClientLurker.cs`: `Client.txt`/`KakaoClient.txt` tailing and events for trades, players, levels, areas, and leagues.
- `src/PoeLurker.Core/KeyboardLurker.cs`, `MouseLurker.cs`, and `WinookService.cs`: global input hooks and hotkeys.
- `src/PoeLurker.Core/ClipboardLurker.cs`: copied-item and trade-message handling.
- `src/PoeLurker.Core/Helpers/PoeKeyboardHelper.cs` and `TradeEventHelper.cs`: in-game command/input helpers and trade parsing.
- `ShellViewModel`: constructs and disposes process-scoped lurkers and registers them with the container.
- `TradebarViewModel`, `OutgoingbarViewModel`, and related offer ViewModels: consume trade events and send actions.

Keep log parsing tolerant of unrelated or localized lines and preserve event ordering where later parsing depends on earlier trade detection. Never perform UI work directly on log, hook, or process callbacks; follow existing event aggregation or UI-thread dispatch patterns.

Pair every subscription or native hook with the existing deactivation/disposal path. Avoid sending duplicate chat commands or synthesizing extra input for a single action. Do not broaden process matching, log paths, or parsing formats without evidence from the supported clients.
