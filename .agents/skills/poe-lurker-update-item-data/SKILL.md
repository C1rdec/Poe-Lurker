---
name: poe-lurker-update-item-data
description: Update or audit Poe Lurker's ItemData.json against ExileData after a Path of Exile 2 patch, including renamed or newly added base types, armour attributes, weapon requirements, and invalid base type errors in generated filters.
---

# Update Poe Lurker Item Data

The app checks the root `ItemData.json` on the `poe2-item-data` branch when it detects a PoE 2 session. You can also check from **Settings → Advanced → Refresh catalog**. The catalog drives item-filter completion, build-related armour and weapon rules, and economy-rule base-type validation. A renamed item can invalidate a generated filter. Preserve the catalog format and review changes against the target game export. The file at `src/PoeLurker.UI/Assets/Filter/ItemData.json` is the bundled fallback. Bring it up to date with the latest reviewed catalog when preparing a normal app release.

## Get the patch data

- Use [ExileData downloads](https://docs.exiledata.dev/downloads), [record format](https://docs.exiledata.dev/schema), and [patch changes](https://docs.exiledata.dev/changes).
- Resolve the requested public patch to ExileData's internal client data version. Check `https://data.exiledata.dev/index.json` for published datasets and `https://data.exiledata.dev/current.json` for the live patch. A public patch such as 1.0.1 may correspond to an internal version such as 1.0.1.1. A published export can lag the live game.
- Download the exact version's full catalog and change list using the documented URLs. Replace `{version}` with the resolved internal version.
  - `https://data.exiledata.dev/poe2/{version}/normalized/base_items.json`
  - `https://data.exiledata.dev/changes/poe2/{version}/files/base_items.json`
  - `https://data.exiledata.dev/changes/poe2/{version}/changes.json` identifies the previous version used for the diff.
- Use a temporary directory or an ignored workspace folder for the downloads. If sandboxed network access fails, request network escalation for the specific public URLs. Keep downloaded datasets outside the Git diff.
- Confirm that the full export's records agree on `version.gameVersion` and that it matches the requested internal version. Use this value for the catalog's top-level `gameVersion` when writing the refreshed catalog. If several patches were skipped, inspect the intervening change files as well as the full target export.

## Compare and update

1. Start with the branch catalog for a patch update or the bundled fallback for the initial seed. Read the catalog, full export, and patch changes as JSON. The full normalized export is a list of records with `id`, `name`, `itemClass`, `version`, and `ext`. The change file has `added`, `removed`, and `changed`. Use the stable record ID (`key`) to identify renames and distinguish variants that share a name.
2. Compare every existing base name with the current export. Investigate missing names and confirmed renames using the stable ID and changes. A catalog entry should only be removed or renamed when the target game data confirms the change. Check patch removals even when a second record shares the same display name.
3. Add distinct released item bases from the patch additions. Join the added IDs to the full normalized export for metadata. Preserve one catalog entry per display name, handling variants together. Skip internal placeholders such as `[DNT]` and hidden random item tokens. Investigate other public filterable gaps discovered in the full comparison; the raw game export also includes internal skills, placeholders and non-filterable records.
4. Review changed item names, item classes, attribute tags/requirements and required levels against existing entries. Keep the `itemClasses` and `weaponClasses` filter-facing names and handedness mapping unless the patch introduces a verified change to them.
5. Edit only the relevant entries. Preserve the JSON structure, existing one-entry-per-line formatting, ordering and unrelated catalog content. For a new display name that is not classified equipment, use the existing completion-only shape `{ "name": "Item Name" }`.

### Map equipment metadata

ExileData class names are internal/singular while Poe Lurker uses game filter class names. Reuse mappings from the current catalog and `src/PoeLurker.UI/Services/ItemBaseTypes.cs`. Common mappings are `Body Armour` to `Body Armours`, `Helmet` to `Helmets`, `Warstaff` to `Quarterstaves`, `Staff` to `Staves`, `TrapTool` to `Traps`, `FishingRod` to `Fishing Rods`, `TowerShield` to `Tower Shields`, `CrestShield` to `Crest Shields`, `Focus` to `Foci`, `Buckler` to `Bucklers`, and `Targe` to `Targes`. Other weapon classes map to the corresponding existing plural keys (e.g. `Dagger` to `Daggers`, `One Hand Sword` to `One Hand Swords`). `Boots` and `Gloves` already match.

- **Weapons:** use `ext.requirements.level` for `requiredLevel`, rather than `ext.drop_level`. If multiple records share a name but disagree about level or weapon class, inspect the variants and existing behavior before choosing metadata.
- **Armour and shields:** map the game's `ext.tags` to `attributeRequirements`. Use `str_armour`, `dex_armour`, `int_armour`, `str_dex_armour`, `str_int_armour`, `dex_int_armour`, `str_dex_int_armour` for `Str`, `Dex`, `Int`, `Str, Dex`, `Str, Int`, `Dex, Int`, `Str, Dex, Int` respectively. Inspect the actual nonzero attribute requirements for variants and changed tags. Starter gear can have zero numerical requirements while still having a meaningful armour attribute tag; retain that classification. Shared names such as Grasping Mail may have multiple distinct attribute combinations, so preserve the applicable combinations from the actual variants. The enum in `ItemBaseTypes` defines accepted names.
- For example, patch 1.0.1.1 renamed `Runemastered Torment Jacket` to `Runemastered Reckoner Jacket` and changed `Runeforged Exquisite Vest` to Dex-only. Numeric requirement reductions that preserve the attribute combination do not change the catalog's armour metadata.

## Verify the update

- Parse the edited JSON and verify its `gameVersion` matches the full target export. Check for duplicate names and compare all existing and newly added catalog names against the full target export. Account for differences in capitalization when auditing a game-valid filter, while retaining the exact game-data names in the catalog.
- Check all relevant added and changed patch records. Verify every generated armour selection (three single attributes and six ordered hybrid combinations) and every selectable weapon class emits only valid names from the current export. The generation entry points are `ItemBaseTypes.GetAttributeRule` and `GetWeaponRule`.
- Review `git diff --check` and the data diff in the publishing worktree. For the bundled fallback, also build the UI project with `dotnet build src/PoeLurker.UI/PoeLurker.UI.csproj -c Release -m:1`.
- If diagnosing a live filter, read `Poe-Lurker.filter` under the user's Documents `My Games/Path of Exile 2` directory and inspect the reported line. Compare the NeverSink version with [its latest release](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2/releases). Use the existing save/apply path for regeneration; if the user asks to repair the live file, preserve custom rules and the downloaded base filter.
- Record the resolved game-data version, additions, renames, changed equipment metadata, and validation counts. Verify filter loading separately in the target PoE 2 client.

## Publish the reviewed catalog manually

Use a separate Git worktree on `poe2-item-data`. For the first seed, run these commands from the source worktree and copy the reviewed bundled catalog into the new worktree as `ItemData.json`.

```powershell
git worktree add --detach --no-checkout ../Poe-Lurker-item-data HEAD
git -C ../Poe-Lurker-item-data switch --orphan poe2-item-data
```

For later updates, open the existing publishing worktree and run `git pull --ff-only origin poe2-item-data` before editing. To create a publishing worktree on another checkout, fetch `origin` and use `git worktree add --track -b poe2-item-data ../Poe-Lurker-item-data origin/poe2-item-data`.

Put the reviewed file at the root of that worktree as `ItemData.json`. From the publishing worktree, review the staged diff and push the branch directly to `C1rdec/Poe-Lurker`.

```powershell
git add -- ItemData.json
git diff --cached --check
git diff --cached -- ItemData.json
git commit -m "Update PoE 2 item data to <gameVersion>"
git push origin HEAD:refs/heads/poe2-item-data
```

Wait for GitHub to serve the reviewed bytes at the [raw branch URL](https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-item-data/ItemData.json). Compare the served file with the committed file. Start PoE 2 with Poe Lurker running, or use **Refresh catalog** in Settings, then verify a changed name or other reviewed catalog behavior. Use normal Apply to check generated rules in the game. On the next app launch, Poe Lurker can use the validated cache at `%LOCALAPPDATA%\PoeLurker\poe2-item-data.json` when offline.

Seed and check the branch before shipping the one-time loader release. After that release, a compatible catalog update only needs the reviewed branch push. The loader accepts corrections at the active version and ignores a catalog with an older numeric version.
