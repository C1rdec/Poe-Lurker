import argparse
import json
from datetime import datetime, timezone
from pathlib import Path
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen


API_URL = "https://poe.ninja/poe2/api/economy"
USER_AGENT = "Poe Lurker (https://github.com/C1rdec/Poe-Lurker)"
MINIMUM_DIVINES = 10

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


def collect_category(league, category, exchange, previous):
    path = "exchange/current/overview" if exchange else "stash/current/item/overview"
    previous_etag = previous.get("etags", {}).get(category)
    if category == "Currency" and "divineRates" not in previous:
        previous_etag = None

    data, etag = fetch(path, {"league": league, "type": category}, previous_etag)
    if data is None:
        items = [item for item in previous["items"] if item["category"] == category]
        rates = previous["divineRates"] if category == "Currency" else None
        return items, etag, rates

    if data["core"]["primary"] != "divine":
        raise ValueError(f"Unexpected primary currency for {category}")

    metadata = {item["id"]: item for item in data.get("items", [])}
    items = []
    for line in data["lines"]:
        price = line["primaryValue"]
        if price <= MINIMUM_DIVINES:
            continue

        details = metadata[line["id"]] if exchange else line
        item = {
            "category": category,
            "name": details["name"],
            "detailsId": details["detailsId"],
            "divineValue": price,
        }
        if not exchange:
            item.update({
                "baseType": line["baseType"],
                "variant": line.get("variant"),
                "corrupted": line.get("corrupted", False),
                "listingCount": line.get("listingCount"),
            })
        items.append(item)

    rates = data["core"]["rates"] if category == "Currency" else None
    return items, etag, rates


def select_league(configured_league):
    leagues, _ = fetch("leagues")
    league = configured_league or leagues[0]["id"]
    if league not in {entry["id"] for entry in leagues}:
        available = ", ".join(entry["id"] for entry in leagues)
        raise ValueError(f"Unknown league {league!r}. Available leagues: {available}")
    return league


def refresh(previous, configured_league=None):
    league = select_league(configured_league)
    if (previous.get("league") != league
            or previous.get("minimumDivinesExclusive") != MINIMUM_DIVINES):
        previous = {}

    items = []
    etags = {}
    divine_rates = None
    for exchange, categories in ((False, STASH_CATEGORIES), (True, EXCHANGE_CATEGORIES)):
        for category in categories:
            category_items, etag, rates = collect_category(league, category, exchange, previous)
            items.extend(category_items)
            if category == "Currency":
                divine_rates = rates
            if etag:
                etags[category] = etag
            print(f"{category}: {len(category_items)} valuable items")

    items.sort(key=lambda item: (-item["divineValue"], item["category"], item["detailsId"]))
    return {
        "league": league,
        "updatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "minimumDivinesExclusive": MINIMUM_DIVINES,
        "divineRates": divine_rates,
        "items": items,
        "etags": etags,
    }


def refresh_rates(previous, configured_league=None):
    league = select_league(configured_league)
    if previous.get("league") != league:
        previous = {}

    data, etag = fetch("exchange/current/overview", {"league": league, "type": "Currency"},
                       previous.get("etag") if "divineRates" in previous else None)
    if data is None:
        rates = previous["divineRates"]
    else:
        if data["core"]["primary"] != "divine":
            raise ValueError("Unexpected primary currency for Currency")
        rates = data["core"]["rates"]

    return {
        "league": league,
        "updatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "divineRates": rates,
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
    args = parser.parse_args()

    previous = {}
    if args.previous and args.previous.exists():
        previous = json.loads(args.previous.read_text(encoding="utf-8"))
    if args.rates_only:
        snapshot = refresh_rates(previous, args.league)
    else:
        snapshot = refresh(previous, args.league)
        print(f"Published snapshot contains {len(snapshot['items'])} items for {snapshot['league']}")
        if args.rates_output:
            write_snapshot(args.rates_output, {
                "league": snapshot["league"],
                "updatedAtUtc": snapshot["updatedAtUtc"],
                "divineRates": snapshot["divineRates"],
                "etag": snapshot["etags"].get("Currency"),
            })
    write_snapshot(args.output, snapshot)


if __name__ == "__main__":
    main()
