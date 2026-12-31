"""Compile the same pinned local MessagePack data that the native practice loader uses."""
import hashlib
import json
import msgpack
import random
from collections import defaultdict
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / "Research/Battle"))
from build_probe_data import dungeon_detail


def load_tables():
    local = root / "LocalData"
    spec = json.loads((local / "practice-version.json").read_bytes())
    master = local / "DownloadCache" / spec["master"]
    for name, expected in spec["sha256"].items():
        path = master if name == "master" else root / name
        with path.open("rb") as f:
            if hashlib.file_digest(f, "sha256").hexdigest() != expected:
                raise ValueError(f'Practice {spec["version"]} file mismatch: {path}')
    print(f'Practice {spec["version"]}: {master.name}')
    return msgpack.unpackb(master.read_bytes(), raw=False, strict_map_key=False), spec


def lottery_dungeon(floors, groups, lotteries, objects, enemies, seconds):
    """Build repeatable waves and retain each room's native battle type."""
    stage = dict(floor_parts=[], enemies=[], resources=[], drops=[], mining=None)
    for part in sorted(floors, key=lambda x:x["id"]):
        floor = {k:part[k] for k in ("role","fork_group_no","asset_id","bgm_id","m_novel_id",
                                     "m_effect_id","max_enemy_entry","destroy_enemy_max","clear_type")}
        floor.update(sid=part["id"], role_option=None, enemy_groups=[], resources=[])
        stage["floor_parts"].append(floor)
        for o in objects[part["m_dungeon_floor_part_object_group_id"]]:
            res = {k:o[k] for k in ("asset_id","affiliation","hp","drop_energy","m_effect_id","pos_x","pos_y","pos_z")}
            res.update(sid=o["id"],drops=[])
            stage["resources"].append(res)
            floor["resources"].append(res["sid"])
        def wave(gid, limit=None):
            refs = []
            for x in sorted(groups[gid],key=lambda x:x["order"])[:limit]:
                assert x["m_enemy_id"] in enemies
                unit = {k:x[k] for k in ("m_enemy_id","set_position","drop_exp","drop_energy","is_target","is_respawn")}
                # Repeated draws of one group must still have independent session IDs.
                unit.update(sid=len(stage["enemies"])+1,drops=[])
                stage["enemies"].append(unit)
                refs.append(unit["sid"])
            assert refs
            floor["enemy_groups"].append(dict(enemies=refs))
            return len(refs)
        if part["role"] in (302,303,304):
            pool = lotteries[part["m_dungeon_floor_part_enemy_lottery_id"]]
            rng = random.Random(part["id"])
            first = [x for x in pool if x["appearance_type"]]
            regular = [x for x in pool if not x["appearance_type"]] or pool
            remaining = part["destroy_enemy_max"]
            while remaining>0:
                choice = first.pop(0) if first else rng.choices(regular,[x["weight"] for x in regular])[0]
                remaining -= wave(choice["m_dungeon_floor_part_enemy_group_id"],remaining)
            if part["role"]==302:
                # Native rare rooms need a queued wave when the defeat counter
                # reaches its target. Keep the guaranteed group in the draw.
                wave(regular[0]["m_dungeon_floor_part_enemy_group_id"])
            if part["role"]==304:
                fork = max(f["fork_group_no"] for f in floors)
                floor["role_option"] = dict(seamless_battle=dict(fork_group_no=fork,success_to=fork,
                    failure_to=0,time_limit=0,time_limit_ratio=1000,mana_energy_max_ratio=1000))
            elif part["role"]==303:
                # The server normally supplies reward tiers. Practice awards no
                # loot, so keep a single tier using the room's own chest.
                chest = next(o for f in floors if f["role"]==201
                             for o in objects[f["m_dungeon_floor_part_object_group_id"]])
                tier = dict(rank=1,time_limit=seconds,asset_id=chest["asset_id"],drops=[])
                floor["role_option"] = dict(treasure_battle=dict(ranks=[tier]))
        elif part["m_dungeon_floor_part_enemy_group_id"]:
            wave(part["m_dungeon_floor_part_enemy_group_id"])
    return stage


def generate(tables, spec):
    schema = json.loads((root / "Research/MasterData/master-schema.json").read_bytes())

    def rows(name):
        key = "m_" + name
        fields = [c["property_hint"] for c in schema[key]["columns"]]
        # 1.21.0 MDungeons adds a trailing clear_type. Keep the original
        # research snapshot intact and still reject any other layout.
        if key=="m_dungeons" and spec["version"]=="1.21.0":
            fields = ["id","name","m_novel_id_start","m_novel_id_end","clear_type"]
        if key=="m_nether_floor_battles" and spec["version"]=="1.21.0":
            fields = ["id","m_nether_map_floor_id","type","m_nether_battle_stage_id",
                      "code_drop_ratio","battle_objective_group_id"]
        if not all(fields) or len(set(fields)) != len(fields):
            raise ValueError(f"Ambiguous column names in {key}")
        if any(len(row) != len(fields) for row in tables[key]):
            raise ValueError(f"Update the schema for {key} before building")
        return [dict(zip(fields, row)) for row in tables[key]]

    def literal(text):
        return json.dumps(text, ensure_ascii=True)

    characters = {r["id"]: r for r in rows("characters")}
    allies = {r["id"]: r for r in rows("allies")}
    seeds = [a["id"] for a in allies.values() if a["level"] == 1 and not any(
        v for k, v in a.items() if k.startswith("resist_") or k.endswith("_abilities")
        or k in ("limit_break_count", "m_weapon_skin_id"))]
    assert len(seeds) >= 10
    skills = {r["m_character_id"]: r["name"] for r in rows("character_action_skills") if r["trigger_type"] == 20}
    default = next(p for p in rows("fixed_parties") if p["id"] == 2)
    ids = [allies[default[f"m_ally_id_{i}"]]["m_character_id"] for i in range(1, 11)]
    for i, aid in enumerate(ids):
        assert (characters[aid]["weapon_type"] == 1080) == (i >= 7)
    yield "// Generated by Source/BattlePractice/catalog.py"
    yield "namespace BattlePractice; internal static class Catalog {"
    yield f'internal const string MasterHash = "{spec["sha256"]["master"]}";'
    yield "internal static readonly int[] Default = {" + ",".join(map(str, ids)) + "};"
    yield "internal static readonly int[] BaseSeeds = {" + ",".join(map(str, seeds)) + "};"
    # Skill levels come from the limit-break table. Keep the base passive effects
    # separate from their awakening variants, including multi-effect abilities.
    active = defaultdict(list)
    for r in rows("character_limit_breaks"):
        if r["effect_type"] == 2:
            active[r["m_character_id"]].append((r["limit_break_count"], r["effect_param"]))
    max_skill = max(level for values in active.values() for _, level in values)
    assert all(sorted(active[cid]) == [(i, i+1) for i in range(1,max_skill)] for cid in characters)
    yield f"internal const int MaxSkill = {max_skill};"
    levels, effects = defaultdict(list), defaultdict(list)
    valid_effects = {r["id"] for r in rows("ability_effects")}
    for r in rows("ability_details"):
        if not r["ability_awake_level"]:
            levels[r["ability_no"]].append(r["level"])
    for r in rows("abilities"):
        if not r["ability_awake_level"]:
            effects[r["ability_no"]].append(r["m_ability_effects_id"])
    yield "internal static readonly Passive[] Passives = {"
    for r in sorted(rows("character_abilities"), key=lambda v:(v["m_character_id"],v["order"])):
        no = r["ability_no"]
        cap = max(levels[no])
        assert sorted(levels[no]) == list(range(1,cap+1))
        assert effects[no] and set(effects[no]) <= valid_effects
        args = [r["m_character_id"], r["order"], literal(r["name"]), cap, *effects[no]]
        yield "new Passive(" + ",".join(map(str,args)) + "),"
    yield "};"
    # Displayed resistance levels advance once per ten raw levels (native ToDisplayLevel).
    res = rows("character_condition_resistance_levels")
    assert {(r["rarity"],r["up_parameter_type"]) for r in res} == {
        (c["rarity"],t) for c in characters.values() for t in range(8,14)}
    (raw_max, effect_max), = {(r["level_max"],r["effect_value_max"]) for r in res}
    assert raw_max == 1000 and effect_max == 500
    yield f"internal const int MaxResist={raw_max//10}, ResistPermille={effect_max};"
    groups = defaultdict(set)
    for r in rows("character_bond_parameter_groups"):
        groups[r["party_position"]].add(r["up_parameter_type"])
    levels = rows("character_bond_parameter_levels")
    yield "internal const int MaxBond=10;"
    yield "internal static readonly int[][] BondValues = {"
    for kind in (1,2,3,4,21):
        curve = {r["level"]:r["effect_value"] for r in levels if r["up_parameter_type"]==kind}
        assert sorted(curve)==list(range(1,11))
        yield "new int[]{0," + ",".join(str(curve[i]) for i in range(1,11)) + "},"
    yield "}; internal static readonly CharacterEquipmentTypes[] EquipmentTypes = {"
    for c in characters.values():
        assert c["weapon_type"] in range(1010, 1081, 10)
        assert c["armor_type"] in (2010, 2020, 2030)
        yield f'new CharacterEquipmentTypes({c["id"]},{c["weapon_type"]},{c["armor_type"]}),'
    yield "}; internal static readonly Ally[] Allies = {"
    skins = [x for x in rows("character_skins") if x["type"] == 1]
    defaults = {x["m_character_id"]: x["asset_id"] for x in skins if x["is_default"]}
    assert len(defaults) == len(characters) and all(defaults.values())
    for c in characters.values():
        assert c["weapon_type"] in range(1010, 1081, 10)
        assert c["mana_type"] in (2,3)
        assert groups[c["party_position"]] == {1,2,3,21 if c["weapon_type"]==1080 else 4}
        values = [c["id"], literal(c["name"]), c["weapon_type"], 1,
                  c["element_type"], literal(skills[c["id"]]), c["mana_type"],
                  c["critical_probability"], c["critical_damage_ratio"], c["attack_continuous_probability"]]
        yield "new Ally(" + ",".join(map(str, values)) + "),"
    yield "}; internal const int MaxLevel = " + str(max(x["level_max"] for x in rows("level_synchros"))) + ";"
    yield "internal static readonly Costume[] Costumes = {"
    for skin in sorted(skins, key=lambda x: (not x["is_default"], x["display_order"], x["id"])):
        cid = skin["m_character_id"]
        assert skin["asset_id"] and cid in characters
        name = "基本服装" if skin["is_default"] else skin["name"]
        yield f'new Costume({cid},{literal(name)},{literal(skin["asset_id"])}),'
    yield "}; internal static readonly Gem[] Gems = {"
    for g in rows("mana_gems"):
        if g["id"] >= 9000:
            continue
        short = g["name"].split("【")[-1].rstrip("】")
        yield f'new Gem({g["id"]},{literal(short)},{g["cost"]}),'
    # Keep equipment and selectable enchantment options tied to the same pinned master.
    # Native TotalParam is BaseParam + AdditionParam. The catalog only contains the
    # master base value and allowed addition range, so the practice UI stores an
    # explicit, editable instance addition and starts at the documented minimum.
    yield "}; internal static readonly EquipmentItem[] Equipment = {"
    equipment_tables = [(0,"weapons","weapon_type"),(1,"armors","armor_type"),(2,"accessories",None)]
    equipment_ids = set()
    for kind, table, type_field in equipment_tables:
        for e in rows(table):
            equipment_ids.add(e["id"])
            equipment_type = e[type_field] if type_field else 0
            yield "new EquipmentItem(" + ",".join(map(str,[e["id"],literal(e["asset_id"]),literal(e["name"]),kind,
                equipment_type,e["group_no"],e["rank"],e["rarity"],e["up_parameter_type"],e["basic_parameter"],
                e["min_parameter"],e["max_parameter"],e["base_power"],e["mana_type"]])) + "),"
    yield "}; internal static readonly EquipmentAffixGroup[] EquipmentGroups = {"
    for kind, table, id_field in [(0,"weapon_enchantment_groups","m_weapon_id"),
                                   (1,"armor_enchantment_groups","m_armor_id"),
                                   (2,"accessory_enchantment_groups","m_accessory_id")]:
        for g in rows(table):
            # Master occasionally retains enchantment links for removed items.
            # Keep selectable links limited to rows present in the pinned equipment tables.
            if g[id_field] not in equipment_ids: continue
            yield f'new EquipmentAffixGroup({g[id_field]},{kind},{g["enchantment_group_no"]},{g["order"]},{str(bool(g["is_appraisal"])).lower()}),'
    enchantments_by_no = defaultdict(list)
    for e in rows("enchantments"):
        enchantments_by_no[e["enchantment_no"]].append(e)
    details = {d["enchantment_no"]:d for d in rows("enchantment_details")}
    ability_by_no = {a["enchantment_ability_no"]:a for a in rows("enchantment_abilities")}
    yield "}; internal static readonly EquipmentAffix[] EquipmentAffixes = {"
    # One group option is an enchantment. Its ordered abilities are cumulative,
    # including abilities whose unique flag differs from the first one.
    emitted = set()
    saved_ids = set()
    for group in rows("enchantment_groups"):
        group_no, no = group["enchantment_group_no"], group["enchantment_no"]
        detail = details[no]
        parts = sorted(enchantments_by_no[no], key=lambda e:e["display_order"])
        if not parts or [p["display_order"] for p in parts] != list(range(1,len(parts)+1)):
            raise ValueError(f"Invalid enchantment effect order: {no}")
        if (group_no,no) in emitted:
            raise ValueError(f"Duplicate enchantment: {group_no}/{no}")
        emitted.add((group_no,no))
        args = [group_no,no,literal(detail["name"]),literal(detail["description"]),group["weight"]]
        for part in parts:
            ability_no = part["enchantment_ability_no"]
            if (group_no,ability_no) in saved_ids:
                raise ValueError(f"Ambiguous legacy affix ID: {group_no}/{ability_no}")
            saved_ids.add((group_no,ability_no))
            ability = ability_by_no[ability_no]
            fields = [ability_no,ability["m_ability_effect_id"],ability["level"],ability["quality"],
                      ability["base_power"],str(bool(part["is_unique"])).lower(),part["display_order"]]
            args.append("new AffixEffect(" + ",".join(map(str,fields)) + ")")
        yield "new EquipmentAffix(" + ",".join(map(str,args)) + "),"
    chapters = {c["id"]:c for c in rows("chapters")}
    area_names = {
        "誘いの森林":"引诱之森","木漏れ日の小径":"林间小径","帰らずの森":"不归之森","鉱脈への道":"矿脉之路","水晶の洞穴":"水晶洞穴",
        "氷霧の平原":"冰雾平原","氷晶の原野":"冰晶原野","路なき雪原":"无路雪原","雪啼きの岩床":"雪鸣岩床","零度の封域":"零度封域",
        "噴煙の山峯":"喷烟山峰","火口洞穴":"火口洞穴","灼熱の岩窟":"灼热岩窟","溶岩河川":"熔岩河流","地殻の裂け目":"地壳裂缝",
        "昏迷の砂丘":"昏迷沙丘","枯渇平原":"枯竭平原","異形の叢":"异形草丛","魔の森":"魔之森","飢餓の丘陵":"饥饿丘陵",
        "未知の建築群":"未知建筑群","廃墟都市":"废墟都市","崩れた摩天楼":"倒塌的摩天楼","栄華の残滓":"繁华余烬","喪われし日常":"失去的日常",
        "光差す庭園":"光线庭园","空中都市":"空中都市","天上の箱庭":"天上的箱庭","遥けき理想郷":"遥远的理想乡","黄昏の回廊":"黄昏回廊",
        "燃える城壁":"燃烧的城墙","焼けた回廊":"焦灼回廊","抱火の荒城":"烈火荒城","玉座の間":"王座之间","地下処刑場":"地下刑场",
        "白亜の未踏域":"白垩秘境","崩落の神殿街":"崩塌的神殿街","密林の古代遺跡":"密林古迹","王棺迷宮":"王棺迷宫","血塗られた祭祀場":"染血祭祀场",
        "追憶の王都":"追忆王都","記憶の残響":"记忆回响","祈り届かぬ皇国":"祈祷不达的皇国","歪められた救済":"扭曲的救赎","偽りの福音":"虚假的福音"
    }
    areas = {a["id"]:a for a in rows("chapter_areas")}
    surveys = {r["m_chapter_quest_battle_id"] for r in rows("chapter_repeat_quests")}
    def region(q,b):
        area=areas[q["m_chapter_area_id"]]
        chapter=chapters[area["m_chapter_id"]]
        return [area["difficulty"],chapter["layer_no"],area["display_order"],literal(area_names[area["name"]]),
                str(b["id"] in surveys or q["name"]==area["name"]+"の調査").lower()]
    # Facilities are driven by the cumulative skill rows, not the town's building level.
    building = {v["id"]:v for v in rows("building_skill_levels")}
    increments=defaultdict(list)
    for v in rows("building_skill_params"):
        if v["param_type"]==400 and v["param_1"]==0:
            skill=building[v["m_building_skill_level_id"]]
            increments[skill["m_building_id"],v["param_2"]].append((skill["skill_level"],v["param_3"]))
    for k in (1,2,3):
        assert increments[100,k]==[(k,50)]
        assert sorted(increments[300,k])==[(i,2) for i in range(1,41)]
    yield "}; internal const int HqRate=50, ForgeStep=2, ForgeMax=40;"
    yield "internal static readonly Stage[] Stages = {"
    quests = {q["id"]: q for q in rows("chapter_quests")}
    links = {s["m_chapter_quest_battle_id"]: s["m_chapter_quest_id"] for s in rows("chapter_quest_sequences")}
    parts = {}
    for part in rows("dungeon_floor_parts"):
        parts.setdefault(part["m_dungeon_id"], []).append(part)
    dungeons = {x["id"]: x["name"] for x in rows("dungeons")}
    enemy_rows = rows("dungeon_floor_part_enemies")
    groups,lotteries,objects=defaultdict(list),defaultdict(list),defaultdict(list)
    for x in enemy_rows: groups[x["group_id"]].append(x)
    for x in rows("dungeon_floor_part_enemy_lotteries"): lotteries[x["lottery_id"]].append(x)
    for x in rows("dungeon_floor_part_objects"): objects[x["group_id"]].append(x)
    enemies = {x["id"]: x for x in rows("enemies")}
    training = {x["id"]: x["name"] for x in rows("event_training_stages")}
    story_stages = {x["id"]: x for x in rows("event_story_stages")}
    campaigns = {x["m_encounter_quest_id"]:x["group_id"]
                 for table in ("encounter_campaign_quests","encounter_campaign_bonus_quests")
                 for x in rows(table)}
    # Project.Api.BattleQuestType. Never substitute a chapter ID for another mode.
    for mode, table, category in [
            (2, "chapter_quest_battles", "主线"), (11, "tryout_quests", "试练"),
            (5, "encounter_quests", "遭遇"), (103, "event_hunt_quests", "狩猎"),
            (107, "event_speedrun_quests", "竞速"), (104, "event_commission_quests", "委托"),
            (105, "event_training_quests", "特训"), (8, "side_story_quests", "外传"),
            (101, "event_story_quests", "活动")]:
        battles = rows(table)
        if mode==101:
            battles.sort(key=lambda q:-story_stages[q["m_event_story_stage_id"]]["m_event_id"])
        elif mode==104:
            battles.sort(key=lambda q:-q["m_event_id"])
        elif mode==5:
            # Keep each campaign's regular and bonus floors together, in depth order.
            battles.sort(key=lambda q:(-campaigns.get(q["id"],0),q["id"]))
        for b in battles:
            if b["stage_type"] != 1 or any(b.get(k) for k in (
                    "m_fixed_party_id", "m_ally_id_1", "m_ally_id_2", "m_party_restriction_group_no")):
                continue
            dungeon = b["stage_id"]
            floors = parts.get(dungeon, [])
            # Older treasure quests without a chest group require a server
            # room layout. Do not invent an object or a reward for them.
            if any(p["role"]==303 for p in floors) and not any(
                    p["role"]==201 and objects[p["m_dungeon_floor_part_object_group_id"]] for p in floors):
                continue
            waves = mode in (2,5,101,104) and any(p["role"] in (302,303,304) for p in floors)
            if not floors or (not waves and mode!=2 and any(p["role"] not in (100, 300, 301) or
                                 p["m_dungeon_floor_part_enemy_lottery_id"] for p in floors)):
                continue
            if mode == 2 and b["id"] not in links:
                continue
            q = quests[links[b["id"]]] if mode == 2 else b
            name = q.get("name") or training.get(q.get("m_event_training_stage_id")) or dungeons[dungeon]
            if mode==101:
                event = story_stages[b["m_event_story_stage_id"]]
                name = ("困难" if event["difficulty"]==2 else "普通") + " · " + event["name"]
            is_boss = any(p["role"]==301 for p in floors)
            stage = lottery_dungeon(floors,groups,lotteries,objects,enemies,b["time_limit"]) if waves else dungeon_detail(floors,enemy_rows,enemies)
            assert name and stage["enemies"] and dungeon in dungeons
            payload = json.dumps(stage, ensure_ascii=False, separators=(",", ":"))
            values = [q["id"], b["id"], dungeon, literal(name), b.get("recommended_power", 0),
                      b["time_limit"], len(stage["enemies"]), literal(payload), mode, literal(category)]
            if mode==2:
                values += [1,literal("首领" if is_boss else "探索"),*region(q,b)]
            yield "new Stage(" + ",".join(map(str, values)) + "),"
    # Only independent damage trials, never regular floors requiring a map run.
    nether = {r["id"]:r for r in rows("nether_battle_stages")}
    for battle in rows("nether_floor_battles"):
        if not battle["battle_objective_group_id"]:
            continue
        trial = nether[battle["m_nether_battle_stage_id"]]
        dungeon = trial["m_dungeon_id"]
        assert all(p["role"] in (100,301) for p in parts[dungeon])
        stage = dungeon_detail(parts[dungeon],enemy_rows,enemies)
        values = [battle["id"],trial["id"],dungeon,literal(trial["name"]),trial["recommended_power"],
                  trial["time_limit"],len(stage["enemies"]),literal(json.dumps(stage,separators=(",",":"))),
                  111,literal("深渊")]
        yield "new Stage(" + ",".join(map(str,values)) + "),"
    yield from defence_stages(rows, quests, links, enemies, literal, region)
    yield "}; }"


def defence_stages(rows, quests, links, enemies, literal, region):
    floors = {x["id"]: x for x in rows("defend_stages")}
    # The stage's nominal group often has no rows. Summon commands reference
    # the actual wave groups, in the order the native boss AI uses them.
    waves = {}
    for x in rows("enemy_behaviortrees"):
        if x["quest_type"] == 2001 and x["command_type"] == 1001:
            waves.setdefault(x["quest_id"], []).append(x)
    groups = {}
    for x in rows("enemy_disaster_groups"):
        groups.setdefault(x["group_id"], []).append(x)
    fort = next(x for x in rows("fixed_forts") if x["id"] == 1)
    units = [dict(sid=x["id"], **{k: x[k] for k in ("m_defensive_unit_id","level","placement_line","placement_index")})
             for x in rows("fixed_defensive_units") if x["group_no"] == fort["m_fixed_defensive_unit_group_no"]]
    valid = {x["id"] for x in rows("defensive_units")}
    assert units and all(x["m_defensive_unit_id"] in valid for x in [fort]+units)

    def enemy(sid, mid, pos, exp, energy, boss):
        assert mid in enemies
        return dict(sid=sid, m_enemy_id=mid, set_position=pos, drop_exp=exp, drop_energy=energy,
                    is_target=int(boss), is_respawn=0, drops=[])

    for mode, table, label in [(2,"chapter_quest_battles","章节"), (4,"disaster_quests","厄灾"),
                               (10,"recollection_quests","回忆"), (102,"event_disaster_quests","活动")]:
        for b in rows(table):
            if b["stage_type"] != 2 or any(b.get(k) for k in (
                    "m_fixed_party_id","m_ally_id_1","m_ally_id_2","m_party_restriction_group_no")):
                continue
            sid = b["stage_id"]
            f = floors[sid]
            q = quests[links[b["id"]]] if mode == 2 else b
            mobs = {}
            for cmd in sorted(waves[sid], key=lambda x:x["bt_command_id"]):
                for x in sorted(groups[cmd["master_id"]], key=lambda x:x["order"]):
                    mobs[x["id"]] = enemy(x["id"], x["m_enemy_id"], x["set_position"], 0, x["drop_energy"], False)
            boss = enemy(f["m_enemy_id"], f["m_enemy_id"], 0, f["drop_exp"], 0, True)
            assert mobs and boss["sid"] not in mobs
            detail = dict(available_defence_line=f["available_defence_line"],
                          defensive_object=dict(m_defensive_unit_id=fort["m_defensive_unit_id"], level=fort["level"]),
                          defensive_units=units, enemies=list(mobs.values()), boss_enemy=boss, drops=[])
            name = f["name"] if mode == 2 else q["name"]
            if b.get("enemy_level"):
                name += f' Lv.{b["enemy_level"]}'
            payload = json.dumps(detail, separators=(",", ":"))
            values = [q["id"],b["id"],sid,literal(name),b["recommended_power"],b["time_limit"],
                      len(mobs)+1,literal(payload),mode,literal("主线" if mode==2 else "迎击"),2,literal("迎击" if mode==2 else label)]
            if mode==2: values+=region(q,b)
            yield "new Stage(" + ",".join(map(str, values)) + "),"


if __name__ == "__main__":
    Path(sys.argv[1]).write_text("\n".join(generate(*load_tables())), encoding="utf-8")
