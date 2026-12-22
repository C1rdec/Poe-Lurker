import importlib.util
import unittest
from pathlib import Path
from unittest.mock import patch

SPEC = importlib.util.spec_from_file_location(
    "economy", Path(__file__).with_name("update-poe2-economy.py"))
economy = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(economy)


class EconomyTests(unittest.TestCase):
    def test_cached_prices_keep_only_exceptional_tier(self):
        prices = (10, 9.99, 1, .1, .05, .01, .001)
        items = [{"divineValue": price, "tier": "Useful"} for price in prices]
        economy.assign_item_tiers(items)
        self.assertEqual([item.get("tier") for item in items], ["Exceptional", *([None] * 6)])
        self.assertEqual([item["divineValue"] for item in items], list(prices))

    def test_category_304_reuses_previous_prices(self):
        item = {"category": "Currency", "baseType": "Exalted Orb", "divineValue": .01}
        previous = {
            "items": [item], "coveredCategories": ["Currency"], "etags": {"Currency": "etag"},
            "divineRates": {"exalted": 100}, "currencyTypeName": "Divine Orb",
            "chaosEquivalent": 20, "receiveSparkLine": None,
        }
        with patch.object(economy, "fetch", return_value=(None, "etag")):
            items, etag, quote = economy.collect_category("Test", "Currency", True, previous)
        self.assertEqual(items, [item])
        self.assertIsNot(items[0], item)
        self.assertEqual(etag, "etag")
        self.assertEqual(quote["divineRates"]["exalted"], 100)

    def test_unique_data_includes_unpriced_items_and_reuses_cached_metadata(self):
        category = "UniqueWeapons"
        priced = {"name": "Weapon", "baseType": "Sword", "detailsId": "weapon",
                  "primaryValue": 10, "explicitModifiers": [{"text": "Damage"}],
                  "icon": "https://example.com/weapon.png"}
        unpriced = {"name": "Unpriced Weapon", "baseType": "Sword", "detailsId": "unpriced",
                    "primaryValue": None, "flavourText": "Lore"}
        response = {"core": {"primary": "divine"}, "lines": [priced, unpriced]}
        previous = {"coveredCategories": [category], "etags": {category: "old"}}
        unique_categories = {}
        with patch.object(economy, "fetch", return_value=(response, "new")) as fetch:
            items, etag, _ = economy.collect_category("Test", category, False, previous, unique_categories)
        self.assertIsNone(fetch.call_args.args[-1])
        self.assertEqual(unique_categories, {category: response})
        self.assertEqual(len(items), 1)
        economy.assign_item_tiers(items)
        self.assertEqual(items[0]["tier"], "Exceptional")

        previous = {"coveredCategories": [category], "etags": {category: etag}, "items": items}
        with patch.object(economy, "fetch", return_value=(None, etag)) as fetch:
            cached, _, _ = economy.collect_category("Test", category, False, previous, unique_categories)
        self.assertEqual(fetch.call_args.args[-1], etag)
        self.assertEqual(cached, items)
        self.assertEqual(unique_categories, {category: response})

    def test_complete_refresh_changes_league_and_preserves_rate_contract(self):
        previous = {"league": "Old", "schemaVersion": 2, "etags": {"Currency": "old"}}
        quote = {"divineRates": {"exalted": 100}, "currencyTypeName": "Divine Orb",
                 "chaosEquivalent": 20, "receiveSparkLine": None}
        def collect(league, category, exchange, cached, unique_categories):
            self.assertEqual(league, "New")
            self.assertEqual(cached, {})
            item = {"category": category, "name": category, "baseType": category,
                    "detailsId": category, "divineValue": .05}
            return [item], "new-etag", quote if category == "Currency" else None
        with patch.object(economy, "select_league", return_value="New"), patch.object(economy, "collect_category", side_effect=collect):
            snapshot = economy.refresh(previous)
        self.assertEqual(snapshot["league"], "New")
        self.assertEqual(set(snapshot["coveredCategories"]), set(economy.STASH_CATEGORIES + economy.EXCHANGE_CATEGORIES))
        self.assertEqual([tier["name"] for tier in snapshot["tiers"]], ["Exceptional"])
        self.assertTrue(all("tier" not in item for item in snapshot["items"]))
        self.assertEqual(economy.cached_divine_quote(snapshot), quote)

    def test_malformed_category_does_not_publish(self):
        with patch.object(economy, "fetch", return_value=({"core": {"primary": "divine"}}, None)):
            with self.assertRaises(ValueError):
                economy.collect_category("Test", "Currency", True, {})

    def test_successful_empty_category_keeps_its_coverage(self):
        response = {"core": {"primary": "divine"}, "lines": [], "items": []}
        with patch.object(economy, "fetch", return_value=(response, "empty-etag")):
            items, etag, quote = economy.collect_category("Test", "Essences", True, {})
        self.assertEqual(items, [])
        self.assertEqual(etag, "empty-etag")
        self.assertIsNone(quote)

    def test_missing_cached_category_requires_fresh_request(self):
        with patch.object(economy, "fetch", return_value=({"core": {"primary": "divine"}}, None)) as fetch:
            with self.assertRaises(ValueError):
                economy.collect_category("Test", "Essences", True, {"etags": {"Essences": "old"}})
            self.assertIsNone(fetch.call_args.args[-1])


if __name__ == "__main__":
    unittest.main()
