"""Generate the 1.21.0 pool snapshot using only the local X master and catalog.

Run with py -B generate_video_pools.py. Output contains cache references only.
"""

import json
import re
import sys
from datetime import datetime
from pathlib import Path

sys.dont_write_bytecode = True
try:
    import msgpack
except ModuleNotFoundError:
    from pip._vendor import msgpack

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(HERE.parent))
from tools.catalog import parse_catalog

LOCAL = ROOT / "Data/LocalData"
MASTER = LOCAL / "Gacha/master_1210.dat"
CATALOG = ROOT / "Client/BepInEx/plugins/StoryViewer/catalog_seed/catalog_gacha_1210.bin"
CACHE = Path("Client/ドットアビスX_Data/Caches")
NEW_POOLS = (198, 197, 202, 201, 208, 200, 199, 203)
POOLS = NEW_POOLS + (196, 195, 194, 193, 192, 191, 120, 107, 111, 152, 142, 127, 105)
OFFER_FIELDS = {
    "id": 0, "count": 4, "costType": 5, "amount": 7, "ticketId": 9, "tickets": 10,
    "limit": 11, "daily": 12, "pointType": 13, "points": 14, "badge": 16,
}


def asset_index():
    """Keep the complete bundle name and the path relative to the X copy."""
    assets = {}
    prefixes = ("general_icon_banners_banners_", "general_icon_gacha_logo_gachalogo_",
                "general_icon_gacha_charaname_charaname_", "general_icon_item_m_common_item_m_",
                "general_icon_item_ss_common_item_ss_", "general_icon_token_common_icon_token_",
                "r18-only_icon_charaicon_m_g_common_charaicon_m_",
                "r18-only_charastand_novel_prefabs_g_charastand",
                "r18-only_icon_charaicon_gacha_bg_gachabg_",
                "r18-only_icon_charaicon_gacha_g_common_charaicon_gacha_")
    for record in parse_catalog(CATALOG):
        key, sep, _ = record.asset_hint.partition(".png_")
        if record.asset_hint.startswith("r18-only_charastand_novel_prefabs_g_charastand"):
            key, sep, _ = record.asset_hint.partition(".prefab_")
        if not sep or not key.startswith(prefixes):
            continue
        if key in assets:
            raise ValueError(f"Ambiguous catalog entry: {key}")
        path = CACHE / record.cdn / record.md5_hex / "__data"
        assets[key] = {"name": record.name, "cachedDataPath": str(path)}
    return assets


def preview_index(master, manifest=None):
    """Keep X movie cues per pool: even the same character may have different timings."""
    if manifest is None:
        manifest = json.loads((HERE / "r18-assets.json").read_text(encoding="utf-8"))
    if manifest["schemaVersion"] != 1 or manifest["edition"] != "X/R18":
        raise ValueError("Expected an X preview catalog")
    movies = {}
    rows = master["m_gacha_group_movies"]
    # These two groups have a pickup but no separate movie row. Reuse only the
    # exact same character's original cues. Never change the lottery or prices.
    extra = []
    for gid, source, cid in ((203, 119, 1300037), (208, 201, 1300073)):
        if not any(r[1] == gid for r in rows):
            (original,) = (r for r in rows if r[1:3] == [source, cid])
            extra.append([original[0], gid, *original[2:]])
    for row in rows + extra:
        gid, cid = row[1:3]
        if gid not in POOLS:
            continue
        match = re.fullmatch(r"gacha_top_([0-9]{9})_r18", row[5])
        if not match or cid in movies.get(gid, {}):
            raise ValueError(f"Invalid or duplicate X preview in pool {gid}: {cid}")
        key = match[1]
        matched = [entry for entry in manifest["items"] if entry["gachaTopId"] == key]
        if (len(matched) != 1 or not matched[0]["r18"] or matched[0]["kind"] != "usm_r18"
                or not matched[0]["name"].startswith(row[5] + ".usm_")):
            raise ValueError(f"Missing or ambiguous X movie in pool {gid}: {key}")
        start, end, skill, description = row[6:10]
        # IMGUI cannot render the TextMeshPro gradient tags in Christie's original cue.
        description = re.sub(r'<gradient="GachaSkillColorGrad"> *|</gradient> *', "", description)
        if not (0 <= start < end and skill.strip() and description.strip()):
            raise ValueError(f"Invalid preview cues in pool {gid}: {cid}")
        movies.setdefault(gid, {})[cid] = {
            "characterId": cid, "gachaTopId": key, "startMs": start, "endMs": end,
            "skill": skill, "description": description,
        }
    return movies


def build(master, assets, manifest=None, *, game=None):
    groups = {r[0]: r for r in master["m_gacha_groups"]}
    characters = {r[0]: r for r in master["m_characters"]}
    contents = {r[0]: r for r in master["m_gacha_contents"]}
    lotteries = master["m_gacha_lotteries"]
    previews = preview_index(master, manifest)
    pools, used_ids, mileage_groups = [], set(), set()

    for gid in POOLS:
        group = groups[gid]
        start, end = (datetime.strptime(s, "%Y-%m-%d %H:%M:%S") for s in group[3:5])
        offers = sorted((r for r in master["m_gachas"] if r[1] == gid),
                        key=lambda r: r[3], reverse=True)
        mileage_groups.update(r[15] for r in offers if r[15])
        steps = [r for r in master["m_gacha_steps"] if r[1] == gid]
        if not offers or sorted(r[0] for r in steps) != sorted(r[0] for r in offers):
            raise ValueError(f"Expected one step per offer in pool {gid}")
        # Half-price offers share the full-price lottery. Step rates use /10,000.
        (lottery_id, weights, guaranteed), = {
            (r[4], tuple(r[6:9]), tuple(r[9:12])) for r in steps
        }
        rows = [r for r in lotteries if r[1] == lottery_id]
        members = []
        for row in rows:
            content = contents[row[2]]
            if content[1] != row[2] or content[2] != 40 or content[4] != 1:
                raise ValueError(f"Unexpected reward in pool {gid}: {content}")
            # Lottery classes 3 AND 4 contain SSR. Read rarity from m_characters.
            character = characters[content[3]]
            cid, name, rarity = character[:3]
            element, weapon = character[4], character[6]
            if element not in range(1, 7) or weapon not in range(1010, 1081, 10):
                raise ValueError(f"Unsupported element or weapon for {cid}")
            members.append({"id": cid, "name": name, "weight": row[3], "rarity": rarity,
                            "element": element, "weapon": weapon, "position": character[5], "lotteryClass": row[4]})
        ids = {c["id"] for c in members}
        pickup = [r[2] for r in master["m_gacha_pickup_characters"] if r[1] == gid]
        if len(ids) != len(members) or not set(pickup) <= ids:
            raise ValueError(f"Duplicate or missing character in pool {gid}")
        movies = previews.get(gid, {})
        if len(pickup) != len(movies) or set(pickup) != movies.keys():
            raise ValueError(f"Preview and pickup characters differ in pool {gid}")
        used_ids.update(ids)
        totals = tuple(sum(c["weight"] for c in members if c["rarity"] == rank)
                       for rank in (1, 2, 3))
        # The six ticket-only pools have no final slot. In 105 and 127, master
        # rounding gives 999,996 instead of 1,000,000. Never redistribute the four.
        has_ten_pull = any(o[4] == 10 for o in offers)
        expected_total = 999996 if gid in (105, 127) else 1000000
        if (sum(weights) != 10000 or sum(guaranteed) != (10000 if has_ten_pull else 0)
                or sum(r[3] for r in rows) != expected_total
                or totals != tuple(w * expected_total // 10000 for w in weights)):
            raise ValueError(f"Inconsistent lottery rates in pool {gid}: {totals}")
        pool = {
            "id": gid, "name": group[1],
            "startDate": start.strftime("%Y/%m/%d"), "endDate": end.strftime("%Y/%m/%d"),
            "expires": "" if end.year == 2038 else end.strftime("%m/%d %H:%M") + "まで",
            "banner": assets["general_icon_banners_banners_" + group[9]],
            "logo": assets["general_icon_gacha_logo_gachalogo_" + group[10]],
            "background": assets["r18-only_icon_charaicon_gacha_bg_gachabg_" + group[11]],
            "offers": [{k: r[i] for k, i in OFFER_FIELDS.items()} for r in offers],
            "rarityWeights": list(weights), "guaranteedRarityWeights": list(guaranteed),
            "characters": members, "pickup": pickup, "previews": [movies[i] for i in pickup],
        }
        if gid == 120:
            # Inferred eligibility: class 3 matches the entire select-SSR pool 107.
            # Class 4 keeps a separate weight of 600 in the pickup and premium pools.
            choices = [contents[r[2]][3] for r in rows if r[4] == 3]
            select_ssr = {contents[r[2]][3] for r in lotteries if r[1] == 107}
            if set(choices) != select_ssr or any(characters[i][2] != 3 for i in choices):
                raise ValueError("Recheck premium selection eligibility against pool 107")
            pool["pickupChoices"] = choices
            # Group 112 describes 10,000 as 1%. Keep the raw per-million value.
            pool["pickupRate"] = group[7]
        elif gid == 107:
            # Fifty shards pay for one draw restricted to five selected SSRs.
            # The value 1 in group[7] is not a per-million rate in this mode.
            if group[5:7] != [5, 1] or any(c["rarity"] != 3 for c in members):
                raise ValueError("Recheck the select-SSR pool rules")
            pool["pickupChoices"] = [c["id"] for c in members]
        pools.append(pool)

    icons, portraits = {}, {}
    item_icons = {r[0]: r[1] for r in master["m_items"]}
    point_icons = {r[0]: r[1] for r in master["m_gacha_tokens"]}
    offers = [offer for pool in pools for offer in pool["offers"]]
    for tid in sorted({o["ticketId"] for o in offers if o["tickets"]}):
        icons[f"ticket_{tid}"] = assets["general_icon_item_ss_common_item_ss_" + item_icons[tid]]
    for pid in sorted({o["pointType"] for o in offers if o["points"]}):
        icons[f"point_{pid}"] = assets["general_icon_token_common_icon_token_" + point_icons[pid]]
    # Some mileage tickets share a bundle with the payment icons. The universal
    # skill material (20200) only has an M-size icon in the local X catalog.
    rewards = {r[5] for r in master["m_gacha_mileage_rewards"] if r[1] in mileage_groups}
    for item in sorted(rewards):
        size = "m" if item == 20200 else "ss"
        key = f"general_icon_item_{size}_common_item_{size}_" + item_icons[item]
        icons[f"mileage_{item}"] = assets[key]
    icons["seal"] = assets["general_icon_item_ss_common_item_ss_" + item_icons[220001]]
    for item in (190017,160012,160005,160011,190055):
        icons[f"shop_{item}"] = assets["general_icon_item_m_common_item_m_" + item_icons[item]]
    (box_group,) = (r[5] for r in master["m_items"] if r[0] == 190055)
    choices = [r[3] for r in master["m_item_selectable_groups"] if r[1] == box_group and r[2] == 40 and r[4] == 1]
    if len(set(choices)) != 44 or len(choices) != 44 or any(characters[i][2] != 3 for i in choices):
        raise ValueError("Check New Year SSR box eligibility")
    for cid in sorted({1300041,1300067, *choices} - used_ids):
        (skin,) = (r for r in master["m_character_skins"] if r[1] == cid and r[2] == 1 and r[7] == 1)
        icons[f"face_{cid}"] = assets["r18-only_icon_charaicon_m_g_common_charaicon_m_" + skin[11].lower()]
    featured = {cid for p in pools for cid in p["pickup"]}
    # Every rarity can convert to a character crystal on a repeat draw.
    profiles = {}
    for row in master["m_character_profiles"]:
        cid = row[1]
        if cid not in used_ids:
            continue
        union = characters[cid][8]
        if cid in profiles or union not in range(1, 6):
            raise ValueError(f"Unexpected union or profile for {cid}")
        line = row[7] if characters[cid][2] == 3 and not row[7].startswith("キャッチフレーズ") else ""
        profiles[cid] = {"unionId": union, "title": row[3], "line": line}
    if used_ids != profiles.keys():
        raise ValueError("Missing character profiles")
    for skin in master["m_character_skins"]:
        cid = skin[1]
        if cid in used_ids and skin[2] == 1 and skin[7] == 1:
            if cid in portraits or skin[0] != cid * 100 + 1:
                raise ValueError(f"Ambiguous base skin for {cid}")
            key = "r18-only_icon_charaicon_gacha_g_common_charaicon_gacha_" + skin[11].lower()
            portraits[cid] = assets[key]
            icons[f"stand_{cid}"] = assets["r18-only_charastand_novel_prefabs_g_charastand" + skin[11].lower()]
            key = "r18-only_icon_charaicon_m_g_common_charaicon_m_" + skin[11].lower()
            icons[f"face_{cid}"] = assets[key]
            if cid in featured:
                # A base skin like 110201000G uses the title image 110201000.
                key = "general_icon_gacha_charaname_charaname_" + skin[11].removesuffix("G")
                icons[f"name_{cid}"] = assets[key]
    if used_ids != portraits.keys():
        raise ValueError(f"Missing portraits: {used_ids - portraits.keys()}")
    references = [p[k] for p in pools for k in ("banner", "logo", "background")]
    for asset in references + list(portraits.values()) + list(icons.values()):
        path = (game / Path(asset["cachedDataPath"]).relative_to("Client")
                if game is not None else ROOT / asset["cachedDataPath"])
        if not path.is_file() or not path.stat().st_size:
            raise FileNotFoundError(path)
    return {"schemaVersion": 1, "edition": "X/R18", "pools": pools, "portraits": portraits,
            "icons": icons, "profiles": profiles,
            "newYearBox": [{"id": i, "name": characters[i][1]} for i in choices]}


if __name__ == "__main__":
    data = msgpack.unpackb(MASTER.read_bytes(), raw=False, strict_map_key=False)
    result = build(data, asset_index())
    output = HERE / "video-pools.json"
    output.write_bytes((json.dumps(result, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
    print(f"{output.name}: {len(result['pools'])} pools, {len(result['portraits'])} portraits, "
          f"{len(result['icons'])} icons")
