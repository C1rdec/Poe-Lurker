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
    data, etag = fetch(path, {"league": league, "type": category},
                       previous.get("etags", {}).get(category))
    if data is None:
        return [item for item in previous["items"] if item["category"] == category], etag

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

    return items, etag


def refresh(previous, configured_league=None):
    leagues, _ = fetch("leagues")
    league = configured_league or leagues[0]["id"]
    if league not in {entry["id"] for entry in leagues}:
        available = ", ".join(entry["id"] for entry in leagues)
        raise ValueError(f"Unknown league {league!r}. Available leagues: {available}")
    if (previous.get("league") != league
            or previous.get("minimumDivinesExclusive") != MINIMUM_DIVINES):
        previous = {}

    items = []
    etags = {}
    for exchange, categories in ((False, STASH_CATEGORIES), (True, EXCHANGE_CATEGORIES)):
        for category in categories:
            category_items, etag = collect_category(league, category, exchange, previous)
            items.extend(category_items)
            if etag:
                etags[category] = etag
            print(f"{category}: {len(category_items)} valuable items")

    items.sort(key=lambda item: (-item["divineValue"], item["category"], item["detailsId"]))
    return {
        "league": league,
        "updatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "minimumDivinesExclusive": MINIMUM_DIVINES,
        "items": items,
        "etags": etags,
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("--previous", type=Path)
    parser.add_argument("--league", help="League ID (defaults to the current challenge league)")
    args = parser.parse_args()

    previous = {}
    if args.previous and args.previous.exists():
        previous = json.loads(args.previous.read_text(encoding="utf-8"))
    snapshot = refresh(previous, args.league)
    args.output.write_text(json.dumps(snapshot, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Published snapshot contains {len(snapshot['items'])} items for {snapshot['league']}")


if __name__ == "__main__":
    main()
