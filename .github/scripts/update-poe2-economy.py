import argparse
import json
import math
from datetime import datetime, timezone
from pathlib import Path
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen


API_URL = "https://poe.ninja/poe2/api/economy"
USER_AGENT = "Poe Lurker (https://github.com/C1rdec/Poe-Lurker)"
SNAPSHOT_SCHEMA_VERSION = 2
ITEM_TIERS = (
    {"name": "Exceptional", "minimumPrice": 10, "currency": "divine"},
)
DIVINE_QUOTE_FIELDS = ("divineRates", "currencyTypeName", "chaosEquivalent", "receiveSparkLine")

STASH_CATEGORIES = (
    "UniqueWeapons", "UniqueArmours", "UniqueAccessories", "UniqueFlasks",
    "UniqueCharms", "UniqueJewels", "UniqueSanctumRelics", "UniqueTablets",
    "PrecursorTablets",
)
EXCHANGE_CATEGORIES = (
    "Currency", "Fragments", "Abyss", "UncutGems", "LineageSupportGems",
    "Essences", "SoulCores", "Idols", "Runes", "Ritual", "Expedition",
    "Delirium", "Breach", "Verisium", "Forgemarks",
)


def fetch(path, parameters=None, etag=None):
    url = f"{API_URL}/{path}"
    if parameters:
        url += f"?{urlencode(parameters)}"

    headers = {"User-Agent": USER_AGENT, "Accept": "application/json"}
    if etag:
        headers["If-None-Match"] = etag

    try:
        with urlopen(Request(url, headers=headers), timeout=30) as response:
            return json.load(response), response.headers.get("ETag")
    except HTTPError as error:
        if error.code == 304 and etag:
            return None, etag
        raise


def divine_quote(data):
    rates = dict(data["core"]["rates"])
    exalted_rate = rates.get("exalted", 0)
    if exalted_rate is None or not math.isfinite(exalted_rate) or exalted_rate <= 0:
        exalted_value = next((line["primaryValue"] for line in data["lines"] if line["id"] == "exalted"), 0)
        if exalted_value is not None and math.isfinite(exalted_value) and exalted_value > 0:
            rates["exalted"] = 1 / exalted_value
    chaos_rate = rates.get("chaos", 0)
    if chaos_rate <= 0:
        chaos_value = next((line["primaryValue"] for line in data["lines"] if line["id"] == "chaos"), 0)
        chaos_rate = 1 / chaos_value if chaos_value > 0 else None

    # Match Poe2NinjaService.GetDivineRationAsync: the trend must be quoted in Chaos Orbs.
    divine_line = next((line for line in data["lines"]
                        if line["id"] == "divine" and line.get("maxVolumeCurrency") == "chaos"), None)
    return {
        "divineRates": rates,
        "currencyTypeName": "Divine Orb",
        "chaosEquivalent": chaos_rate,
        "receiveSparkLine": divine_line.get("sparkline") if divine_line else None,
    }


def cached_divine_quote(previous):
    return {field: previous[field] for field in DIVINE_QUOTE_FIELDS}


def assign_item_tiers(items):
    exceptional = ITEM_TIERS[0]
    for item in items:
        if item["divineValue"] >= exceptional["minimumPrice"]:
            item["tier"] = exceptional["name"]
        else:
            item.pop("tier", None)


def collect_category(league, category, exchange, previous, unique_categories=None):
    path = "exchange/current/overview" if exchange else "stash/current/item/overview"
    previous_etag = previous.get("etags", {}).get(category)
    if category not in previous.get("coveredCategories", []):
        previous_etag = None
    if category == "Currency" and not all(field in previous for field in DIVINE_QUOTE_FIELDS):
        previous_etag = None
    if not exchange and unique_categories is not None and category not in unique_categories:
        previous_etag = None

    data, etag = fetch(path, {"league": league, "type": category}, previous_etag)
    if data is None:
        items = [item.copy() for item in previous["items"] if item["category"] == category]
        quote = cached_divine_quote(previous) if category == "Currency" else None
        return items, etag, quote

    if data["core"]["primary"] != "divine":
        raise ValueError(f"Unexpected primary currency for {category}")

    if not isinstance(data.get("lines"), list):
        raise ValueError(f"Missing or malformed category {category}")
    if not exchange and unique_categories is not None:
        unique_categories[category] = data
    metadata = {item["id"]: item for item in data.get("items", [])}
    items = []
    for line in data["lines"]:
        price = line.get("primaryValue")
        if price is None or not math.isfinite(price) or price <= 0:
            continue

        details = metadata[line["id"]] if exchange else line
        item = {
            "category": category,
            "name": details["name"],
            "baseType": details["name"] if exchange else line["baseType"],
            "detailsId": details["detailsId"],
            "divineValue": price,
        }
        if exchange and line.get("listingCount") is not None:
            item["listingCount"] = line["listingCount"]
        if not exchange:
            item.update({
                "variant": line.get("variant"),
                "corrupted": line.get("corrupted", False),
                "listingCount": line.get("listingCount"),
            })
        items.append(item)

    quote = divine_quote(data) if category == "Currency" else None
    return items, etag, quote


def select_league(configured_league):
    leagues, _ = fetch("leagues")
    league = configured_league or leagues[0]["id"]
    if league not in {entry["id"] for entry in leagues}:
        available = ", ".join(entry["id"] for entry in leagues)
        raise ValueError(f"Unknown league {league!r}. Available leagues: {available}")
    return league


def refresh(previous, configured_league=None, unique_categories=None):
    league = select_league(configured_league)
    if (previous.get("league") != league
            or previous.get("schemaVersion") != SNAPSHOT_SCHEMA_VERSION):
        previous = {}
        if unique_categories is not None:
            unique_categories.clear()

    items = []
    etags = {}
    quote = None
    for exchange, categories in ((False, STASH_CATEGORIES), (True, EXCHANGE_CATEGORIES)):
        for category in categories:
            category_items, etag, category_quote = collect_category(
                league, category, exchange, previous, unique_categories)
            items.extend(category_items)
            if category == "Currency":
                quote = category_quote
            if etag:
                etags[category] = etag
            print(f"{category}: {len(category_items)} priced items")

    exalted_rate = quote["divineRates"].get("exalted")
    if exalted_rate is None or not math.isfinite(exalted_rate) or exalted_rate <= 0:
        raise ValueError("Missing or invalid Divine to Exalted Orb exchange rate")

    assign_item_tiers(items)
    items.sort(key=lambda item: (-item["divineValue"], item["category"], item["detailsId"]))
    return {
        "schemaVersion": SNAPSHOT_SCHEMA_VERSION,
        "league": league,
        "updatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "tiers": ITEM_TIERS,
        "coveredCategories": [*STASH_CATEGORIES, *EXCHANGE_CATEGORIES],
        **quote,
        "items": items,
        "etags": etags,
    }


def refresh_rates(previous, configured_league=None):
    league = select_league(configured_league)
    if previous.get("league") != league:
        previous = {}

    data, etag = fetch("exchange/current/overview", {"league": league, "type": "Currency"},
                       previous.get("etag") if all(field in previous for field in DIVINE_QUOTE_FIELDS) else None)
    if data is None:
        quote = cached_divine_quote(previous)
    else:
        if data["core"]["primary"] != "divine":
            raise ValueError("Unexpected primary currency for Currency")
        quote = divine_quote(data)

    return {
        "league": league,
        "updatedAtUtc": datetime.now(timezone.utc).isoformat(),
        **quote,
        "etag": etag,
    }


def write_snapshot(path, snapshot):
    path.write_text(json.dumps(snapshot, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("--previous", type=Path)
    parser.add_argument("--league", help="League ID (defaults to the current challenge league)")
    parser.add_argument("--rates-only", action="store_true")
    parser.add_argument("--rates-output", type=Path)
    parser.add_argument("--uniques-output", type=Path)
    parser.add_argument("--previous-uniques", type=Path)
    args = parser.parse_args()

    previous = {}
    if args.previous and args.previous.exists():
        previous = json.loads(args.previous.read_text(encoding="utf-8"))
    if args.rates_only:
        snapshot = refresh_rates(previous, args.league)
    else:
        unique_categories = None
        if args.uniques_output:
            unique_categories = {}
            if args.previous_uniques and args.previous_uniques.exists():
                previous_uniques = json.loads(args.previous_uniques.read_text(encoding="utf-8"))
                if (previous_uniques.get("league") == previous.get("league")
                        and previous_uniques.get("updatedAtUtc") == previous.get("updatedAtUtc")):
                    unique_categories = previous_uniques["categories"]
        snapshot = refresh(previous, args.league, unique_categories)
        print(f"Published snapshot contains {len(snapshot['items'])} items for {snapshot['league']}")
        if args.uniques_output:
            write_snapshot(args.uniques_output, {
                "league": snapshot["league"],
                "updatedAtUtc": snapshot["updatedAtUtc"],
                "categories": unique_categories,
            })
        if args.rates_output:
            write_snapshot(args.rates_output, {
                "league": snapshot["league"],
                "updatedAtUtc": snapshot["updatedAtUtc"],
                **cached_divine_quote(snapshot),
                "etag": snapshot["etags"].get("Currency"),
            })
    write_snapshot(args.output, snapshot)


if __name__ == "__main__":
    main()
