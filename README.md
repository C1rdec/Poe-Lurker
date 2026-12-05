# Poe Lurker <img src="LurkerIcon.png" width="100" height="100" />

Poe Lurker is a simple yet powerful companion application designed to enhance your Path of Exile experience. From streamlined trading to build planning and personalized loot filters, Poe Lurker helps you spend less time managing your game and more time playing it.

If you like and use Poe Lurker, please consider supporting the project with a small monthly [Patreon](https://www.patreon.com/poelurker) donation. Even $2 can help tremendously. Furthermore, you will become a [***Lurker Pro***](https://docs.google.com/presentation/d/1XhaSSNAFGxzouc5amzAW8c_6ifToNjnsQq5UmNgLXoo/present?slide=id.g71a37414b7_1_0) and unlock exclusive features in the application.

[![Patreon](https://user-images.githubusercontent.com/5436436/88303508-1a537980-ccd5-11ea-9e27-9139f994101a.png)](https://www.patreon.com/poelurker)

<a href="https://github.com/C1rdec/Poe-Lurker/releases/latest/download/PoeLurkerSetup.exe" target="_blank"><img src="assets/download-button.png" height="140" /></a>

![GitHub All Releases](https://img.shields.io/github/downloads/C1rdec/Poe-Lurker/total?color=Blue&label=Official%20Lurker&style=for-the-badge) [![Discord](https://img.shields.io/discord/663088791539679244?style=for-the-badge)](https://discord.gg/hQERv7K) [![Donate](https://img.shields.io/badge/Donate-PayPal-green.svg?style=for-the-badge)](https://www.paypal.com/cgi-bin/webscr?cmd=_donations&business=WEYTVSDNTB8GY&currency_code=CAD&source=url)

# Features

## 🗺️ Build Planner — Path of Exile 2

Bring your Path of Building builds directly into Path of Exile 2.

Poe Lurker bridges the gap between Path of Building and the official in-game Build Planner, making it easier than ever to follow your favorite builds without constantly switching between applications.

- **Path of Building integration** — Automatically discover your locally saved builds.
- **Native Build Planner integration** — Convert your Path of Building builds into the official Path of Exile 2 Build Planner format.
- **Character-specific builds** — Assign a different build to each of your characters.
- **Automatic synchronization** — Keep your in-game build up to date when your Path of Building build changes.
- **Passive skill tree** — Follow your planned passive skill tree directly in-game.
- **Item recommendations** — Access your build's recommended items.
- **Skill and support gems** — Easily visualize the gems associated with your build.
- **In-game overlay** — Manage your builds without leaving the game.

## 💎 Build-Specific Loot Filters — Path of Exile 2

Your loot filter should adapt to your build, not the other way around.

Poe Lurker allows you to extend your favorite loot filter with additional rules tailored specifically to your build.

- Choose a base loot filter, such as NeverSink's Loot Filter.
- Add custom filter conditions on top of your base filter.
- Prioritize specific weapons, equipment, and crafting bases relevant to your build.
- Manage your additional filter rules directly from the overlay.
- Maintain a dedicated filter configuration for each build.
- Enable or disable build-specific filtering whenever you want.
- Preserve your original base filter without modifying it.

For example, if you're playing a two-handed mace build, you can highlight relevant two-handed maces and crafting bases without sacrificing the benefits of your existing loot filter.

**Your build. Your loot. Your rules.**

## 🛠️ Build Overlay

Keep your selected build, loot filter, and item alerts close at hand while you play. The in-game overlay lets you switch between discovered Path of Building builds and manage build-specific tools without leaving Path of Exile 2.

<p align="center">
  <img src="assets/build-overlay.png" alt="Poe Lurker Build overlay showing the selected character build and build-specific tools" width="340" />
  <img src="assets/build-item-filter.png" alt="Build-specific loot filter controls in the Poe Lurker overlay" width="340" />
</p>

# Installation

- Download and run [`PoeLurkerSetup.exe`](https://github.com/C1rdec/Poe-Lurker/releases/latest/download/PoeLurkerSetup.exe).

> **Upgrading from Poe Lurker 1.x?**
>
> Poe Lurker 2.0 has been migrated from .NET Framework 4.8 to .NET 10 and uses a new installer framework. If you encounter any issues while updating, uninstall your previous version of Poe Lurker and install the latest release.

# Documentation

## Development

On Windows, install the .NET SDK specified in `global.json` and run:

```powershell
dotnet restore Lurker.sln
dotnet build Lurker.sln --no-restore
dotnet test Lurker.sln --no-build
```

The tests use local fixtures and a fake HTTP handler. Manual checks for overlay
changes should include opening and closing both game clients, switching
characters, and checking hotkeys, trade overlays, build sync, and filter apply.
Release checks should also cover a clean install and updating an installed copy.

[Cheat Sheet](assets/CheatSheet.md) | [User Guide](https://docs.google.com/presentation/d/1XhaSSNAFGxzouc5amzAW8c_6ifToNjnsQq5UmNgLXoo/present) | [Discord Community](https://discord.gg/hQERv7K)

# Shoutouts

| [SignPath.io](https://signpath.io?utm_source=foundation&utm_medium=github&utm_campaign=poe-lurker) for the free code signing | [Winook](https://github.com/macote/Winook) for the thread-level hook | [MahApps](https://github.com/MahApps/MahApps.Metro) for the modern UI |
| ------------- | ------------- | ------------- |
| <a href="https://signpath.io?utm_source=foundation&utm_medium=github&utm_campaign=poe-lurker" target="_blank"><img src="./assets/signpath_logo.png"></a> | <a href="https://github.com/macote/Winook" target="_blank"><img height="50" src="https://raw.githubusercontent.com/macote/Winook/master/doc/Winook.svg"></a> | <a href="https://github.com/MahApps/MahApps.Metro" target="_blank"><img height="45" src="./assets/MahAppsIcon.png"></a> |
