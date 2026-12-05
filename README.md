<!-- Lower the Download artwork to center its blue face, excluding the pointer below it. -->
<h1>
  Poe Lurker <img src="LurkerIcon.png" alt="" width="100" height="100" align="absmiddle" />
  &emsp;<sub><sub><sub><a href="https://github.com/C1rdec/Poe-Lurker/releases/latest/download/PoeLurkerSetup.exe"><img src="assets/download-button.png" alt="Download Poe Lurker" width="180" align="absmiddle" /></a></sub></sub></sub>&nbsp;&nbsp;<a href="https://www.patreon.com/poelurker"><img src="assets/become_a_patron_button@2x.png" alt="Become a Patron" width="177" align="absmiddle" /></a>
</h1>

Poe Lurker is a Path of Exile companion app. Its Build Overlay puts your character's build, loot filter, and Item Alerts within reach while you play.

If you like and use Poe Lurker, please consider supporting the project with a small monthly [Patreon](https://www.patreon.com/poelurker) donation. Even $2 can help tremendously. Furthermore, you will become a [***Lurker Pro***](https://docs.google.com/presentation/d/1XhaSSNAFGxzouc5amzAW8c_6ifToNjnsQq5UmNgLXoo/present?slide=id.g71a37414b7_1_0) and unlock exclusive features in the application.

![GitHub All Releases](https://img.shields.io/github/downloads/C1rdec/Poe-Lurker/total?color=Blue&label=Official%20Lurker&style=for-the-badge) [![Discord](https://img.shields.io/discord/663088791539679244?style=for-the-badge)](https://discord.gg/hQERv7K) [![Donate](https://img.shields.io/badge/Donate-PayPal-green.svg?style=for-the-badge)](https://www.paypal.com/cgi-bin/webscr?cmd=_donations&business=WEYTVSDNTB8GY&currency_code=CAD&source=url)

## 🛠️ Build Overlay

Switch builds, tune your loot filter, and control Item Alerts from one in-game panel.

<p align="center">
  <img src="assets/build-overlay.png" alt="Poe Lurker Build Overlay showing the selected character build, item filter, and Item Alert controls" width="340" />
</p>

### 🗺️ Builds and the Path of Exile 2 Build Planner

Poe Lurker discovers your local Path of Building builds and lets you assign one to each character. In Path of Exile 2, it can sync your build to the official in-game planner as your Path of Building file changes, so you can follow the planned passive tree, gear, and gems in game.

### 💎 Build-specific loot filters (PoE 2)

Highlight gear for your build by adding rules from the overlay to a base filter like NeverSink's.

### 🔔 Item Alerts

Item Alerts can play a sound when you identify an item that meets your life and resistance criteria. Toggle the alert and adjust its volume in the overlay, or open the gear icon beside **Item Alert** to tune the two thresholds.

<p align="center">
  <img src="assets/item-alert-thresholds.png" alt="Item Alerts settings showing the resistance and life threshold sliders, both set to 60%" width="580" />
</p>

- **Resistance threshold (60% by default)** sets how strong the item's resistances need to be.
- **Life threshold (60% by default)** sets how strong the item's life roll needs to be.

Lower either threshold to see more qualifying items. An item that meets the resistance threshold can also qualify if it still has room to add life.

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
