---
name: poe-lurker-patreon
description: Use when a change touches types from the PoeLurker.Patreon NuGet package (Client.txt events, item parsing and IsGood scoring, affixes, poe.ninja, trade, PushBullet/Pushover, LiteDB, Patreon pledge checks) or its PackageReference version, to decide whether the change belongs in the C1rdec/Poe-Lurker-Patreon repo or in Poe-Lurker.
---

# PoeLurker.Patreon Package

`PoeLurker.Patreon` is built from the separate repo `C1rdec/Poe-Lurker-Patreon` (`src/PoeLurker.Patreon`, plus a `src/PoeLurker.Patreon.Console` test harness). Poe-Lurker consumes only the compiled package:

- `src/PoeLurker.Core/PoeLurker.Core.csproj` and `src/PoeLurker.UI/PoeLurker.UI.csproj`: `<PackageReference Include="PoeLurker.Patreon" Version="..." />`. Keep both versions identical.

## What the package owns

| Namespace | Contents | Main Poe-Lurker consumers |
|---|---|---|
| `PoeLurker.Patreon.Events` | `PoeEvent` and `TryParse` for Client.txt lines: `TradeEvent`, `OutgoingTradeEvent`, `WhisperEvent`, `TradeAcceptedEvent`, `LocationChangedEvent`, `PlayerJoinedEvent`, `PlayerLeftEvent`, `PlayerLevelUpEvent`, `GeneratingLevelEvent`, `MonstersRemainEvent`, `AfkEvent` | `src/PoeLurker.Core/ClientLurker.cs` and event handlers in UI ViewModels |
| `PoeLurker.Patreon.Parsers` | `ItemParser` (`Parse`, `GetSearchValue`, pledge check), rarity, item class, influence, socket and currency parsers | `Core/Helpers/ClipboardHelper.cs`, `Core/KeyboardLurker.cs` |
| `PoeLurker.Patreon.Models` | `PoeItem` hierarchy (armour, weapons, jewellery, `Map`, `Jewel`, `UnknowItem`), `PoeItem.IsGood()` scoring, `Affix`, `Rarity`, `Location`, `League`, `Price`, `TradeModel`; `Models.Ninja`, `Models.TradeAPI`, `Models.PushBullet`, `Models.Settings` | Item, map, offer and trade ViewModels; `ShellViewModel` item alerts |
| `PoeLurker.Patreon` (root) | `LukerProBase` (Patreon login and pledge check), `ResistanceAffixes`, `AttributeAffixes` | `UI/Services/PoeLurkerPatreonService.cs` |
| `PoeLurker.Patreon.Services` | `AffixService` (affix text and IDs), `PoeNinjaService`, `PoeTradeService`, `DatabaseService` (LiteDB), `PushBulletService`, `PushHoverService` and their settings services | `ShellViewModel`, `MapAffixViewModel`, `OfferDetailsViewModel`, `LeagueViewModel`, `OutgoingbarViewModel`, `TradebarViewModel`, push settings ViewModels |

The package itself depends on `Lurker.Patreon` and `Lurker.AppData`.

## Where a change belongs

Change the package repo when the fix or feature changes behavior that is implemented in a type above, for example:

- A Client.txt line is not recognized or is parsed wrongly (new trade whisper format, language, location or level message).
- Clipboard item text parses to the wrong item class, rarity, sockets, influence or affixes, or the trade search value is wrong.
- `IsGood()` scoring, affix definitions or `AffixService` text lookups need adjusting.
- poe.ninja, trade API, LiteDB, PushBullet/Pushover or Patreon pledge behavior changes.
- A new public member, event or model is needed in one of these namespaces.

Keep the change in Poe-Lurker when it only affects how existing package output is used: overlays, ViewModels, settings UI, hotkeys, DI registration, when an event or alert fires, or which package API is called.

If a Poe-Lurker change cannot be made without a package API that does not exist yet, do the package change first.

## Cross-repo workflow

1. In `C1rdec/Poe-Lurker-Patreon`, make the change in `src/PoeLurker.Patreon` and verify it, using `src/PoeLurker.Patreon.Console` where useful.
2. Bump `<Version>` in `src/PoeLurker.Patreon/PoeLurker.Patreon.csproj` in the same change (history uses commits such as "... and bump version to 8.4.2"). `GeneratePackageOnBuild` is enabled, so building produces the `.nupkg`.
3. Publish the package to NuGet. The package repo has no CI workflow or publish script; publishing is a manual step done by the maintainer. Do not push packages on your own.
4. Once the version is available on NuGet, update `Version` in both Poe-Lurker csproj files, then restore, build and test Poe-Lurker (see the repo instructions).

## Avoid

- Copying, decompiling or re-implementing package types inside Poe-Lurker to work around a package bug.
- Updating only one of the two `PackageReference` versions, or referencing a version that is not yet published.
- Reusing an already published version number for new package code.
- Adding Poe-Lurker UI, WPF or Caliburn.Micro concerns to the package.
- Editing the package repo when the user only asked for a Poe-Lurker change; report that a package change is needed instead.
