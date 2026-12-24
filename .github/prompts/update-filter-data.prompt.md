---
agent: agent
description: Refresh the embedded PoE 2 item filter catalog from a versioned ExileData export.
---

# Update item filter data

Follow the [Poe Lurker item-data update skill](../../.agents/skills/poe-lurker-update-item-data/SKILL.md) to refresh `src/PoeLurker.UI/Assets/Filter/ItemData.json` from ExileData.

Save the full export's `version.gameVersion` as the catalog's top-level `gameVersion` alongside the refreshed item data. Verify that the saved version matches the export.
