---
title: Publish PoE 2 item data through a dedicated branch
date_created: 2026-12-24
last_updated: 2026-12-24
status: Approved
---

# Publish PoE 2 item data through a dedicated branch

## Overview

Poe Lurker currently reads `ItemData.json` from an embedded assembly resource. When a Path of Exile 2 patch adds or renames item bases, users need a new Poe Lurker release to get the corrected catalog. A one-time app release will add runtime loading from a dedicated GitHub branch. After that, the maintainer can publish compatible catalog updates by pushing a reviewed JSON file directly to the branch.

The publishing workflow is manual. A GitHub Action and automated ingestion of upstream data are outside this spec.

## Requirements

| ID | Requirement | Acceptance |
| --- | --- | --- |
| REQ-001 | Publish `ItemData.json` at the root of `poe2-item-data` in `C1rdec/Poe-Lurker`. Seed it with the reviewed catalog before shipping the loader. For each patch, review the data against the target game version, then commit and push the file directly to the branch. A compatible update requires only the branch push. | AC-001 |
| REQ-002 | At app launch, load a valid catalog from the local cache or bundled resource and check the branch asynchronously. Once the refresh succeeds, make the validated snapshot available in the running app. An app that was already running when the branch was updated can pick up the update on its next launch. | AC-001, AC-002 |
| REQ-003 | Validate downloaded and cached catalogs before use. A failed fetch or invalid candidate must leave the current snapshot and last good cache usable. Persist accepted downloads atomically in the app's local data directory. If persistence fails, keep using the valid download for the current session and retain any previous cache for the next launch. Log refresh or cache failures. | AC-002, AC-003, AC-004 |
| REQ-004 | Use the active catalog for subsequent completion lookups, build inference and guide patch checks, generated armour and weapon rules, and economy-rule base-type validation. Keep version and lookup data together in a single snapshot. Use one snapshot throughout each filter generation and ensure the next normal filter apply can regenerate output from the refreshed catalog. The refresh itself does not apply a filter in the game. | AC-005 |

## Catalog and loading contract

- Fetch `ItemData.json` from the [raw branch URL](https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-item-data/ItemData.json). Preserve the current JSON structure and field meanings, including `gameVersion`, `itemClasses`, `weaponClasses`, and `baseTypes`. Incompatible format changes need a coordinated app change.
- Require a parseable game data version, populated catalog collections, unique nonblank base names, and valid equipment metadata and class references for fields that are present. A name-only entry is valid and remains available for completion. Structural validation runs in the app. The publishing review verifies that names and equipment metadata match the target game export.
- Select the newer of the valid cached and bundled catalogs at launch, preferring the cache on a tie. Compare the full numeric `gameVersion`, including the fourth component when present. Accept a valid branch catalog at the same version so a maintainer can publish a correction or revert a correction made at that version. Ignore a branch catalog with an older version than the active snapshot.
- Keep the embedded catalog as the fallback for a fresh or offline install with no usable cache. A fallback catalog can lag the live game patch.

## Acceptance criteria

- **AC-001** (REQ-001, REQ-002). Publish a reviewed patch catalog to the branch by manual push. Launch the same installed Poe Lurker build after the new file is served. Verify the catalog changes without publishing a new app release or running a workflow.
- **AC-002** (REQ-002, REQ-003). Delay the HTTP response and confirm the app remains usable with its initial catalog. Complete a valid download, then restart offline and confirm the downloaded catalog is available. Repeat on a fresh offline install and verify the bundled catalog loads.
- **AC-003** (REQ-003). Try an unavailable endpoint, invalid JSON, a missing required collection, and a corrupt local cache. Confirm the app uses a valid fallback and a rejected download never overwrites a usable cache. With a valid download and an unwritable cache directory, confirm the running app uses the download and can launch again with its existing cache or bundle.
- **AC-004** (REQ-003). Publish a correction at the active `gameVersion` and verify it is accepted. Serve an older valid catalog and confirm it cannot replace the active snapshot or its cache. Include versions that differ only in their fourth component.
- **AC-005** (REQ-004). Use a catalog fixture with an added base, a renamed base, and changed equipment metadata. After refresh, reopen the relevant Build View surfaces and verify completion, build inference, and guide patch behavior. Apply a filter through the normal flow and verify generated armour and weapon rules and economy base-type filtering use the refreshed catalog. Change the catalog while generation is in progress and verify each generated output uses a consistent snapshot. Confirm a refresh alone does not change the in-game filter.

## Validation

After implementation, build `src/PoeLurker.UI/PoeLurker.UI.csproj` in Release mode and run the acceptance scenarios on Windows. Use controlled HTTP responses for network and cache cases. For publishing, validate the reviewed catalog against the target game export using the item-data update guide before pushing. For the filter check, inspect the generated `Poe-Lurker.filter` and verify that the target PoE 2 client loads it. [Item-data update guide](../.agents/skills/poe-lurker-update-item-data/SKILL.md)

## Related code

- Embedded seed, deserialization, and catalog consumers. [ItemData.json](../src/PoeLurker.UI/Assets/Filter/ItemData.json), [ItemBaseTypes.cs](../src/PoeLurker.UI/Services/ItemBaseTypes.cs), [ItemFilterCompletionProvider.cs](../src/PoeLurker.UI/Controls/ItemFilterCompletionProvider.cs)
- Build and filter application. [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs), [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs), [ItemFilterService.cs](../src/PoeLurker.UI/Services/ItemFilterService.cs)
