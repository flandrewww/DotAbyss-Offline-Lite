"""Build the first native battle-entry probe payload from the read-only master SQLite.

Target: chapter quest 1030501 -> chapter battle 3012 -> dungeon 1103501.
This dungeon has three floor parts (two street + one simple battle), no lottery and no seamless/treasure role options,
so it is the smallest useful input for validating the native battle scene entry.
"""
from __future__ import annotations

import json
import sqlite3
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DB = ROOT / "Research" / "MasterData" / "master.sqlite3"
OUT_DIR = Path(__file__).resolve().parent
CS_OUT = ROOT / "Source" / "StoryViewer" / "BattleProbeData.g.cs"

QUEST_ID = 1030501
BATTLE_ID = 3012
PARTY_NO = 1


def connect() -> sqlite3.Connection:
    return sqlite3.connect(f"file:{DB}?mode=ro", uri=True)


def columns(db: sqlite3.Connection, table: str) -> list[str]:
    info = json.loads(db.execute("SELECT info FROM catalog WHERE name=?", (table,)).fetchone()[0])
    return [c["property_hint"] for c in info["columns"]]


def records(db: sqlite3.Connection, table: str) -> list[dict]:
    cols = columns(db, table)
    return [dict(zip(cols, json.loads(payload))) for (payload,) in db.execute(
        "SELECT payload FROM records WHERE name=? ORDER BY seq", (table,))]


def csharp_string(value: str) -> str:
    # JSON's quoted/escaped form is also a valid regular C# string literal.
    return json.dumps(value, ensure_ascii=True)


def build_stage(db, quest_id, battle_id):
    quests = {r["id"]: r for r in records(db, "m_chapter_quests")}
    battles = {r["id"]: r for r in records(db, "m_chapter_quest_battles")}
    sequences = records(db, "m_chapter_quest_sequences")
    dungeons = {r["id"]: r for r in records(db, "m_dungeons")}
    parts = [r for r in records(db, "m_dungeon_floor_parts") if r["m_dungeon_id"] == battles[battle_id]["stage_id"]]
    enemy_rows = records(db, "m_dungeon_floor_part_enemies")
    enemies_master = {r["id"]: r for r in records(db, "m_enemies")}

    assert quest_id in quests and battle_id in battles
    assert any(s["m_chapter_quest_id"] == quest_id and s["m_chapter_quest_battle_id"] == battle_id for s in sequences)
    battle = battles[battle_id]
    assert battle["stage_type"] == 1
    dungeon_id = battle["stage_id"]
    assert dungeon_id in dungeons and parts
    return dungeon_detail(parts, enemy_rows, enemies_master)


def dungeon_detail(parts, enemy_rows, enemies_master):
    """Fixed enemy groups only. Boss rooms use the same entity layout as simple battles."""
    assert all(p["m_dungeon_floor_part_enemy_lottery_id"] == 0 for p in parts)
    assert all(p["role"] in (100, 300, 301) for p in parts)

    entities = []
    floor_parts = []
    for p in sorted(parts, key=lambda r: r["id"]):
        group_rows = []
        groups = []
        if p["m_dungeon_floor_part_enemy_group_id"]:
            group_id = p["m_dungeon_floor_part_enemy_group_id"]
            group_rows = sorted((r for r in enemy_rows if r["group_id"] == group_id), key=lambda r: r["order"])
            assert group_rows
            groups = [{"enemies": [r["id"] for r in group_rows]}]
            for r in group_rows:
                master = enemies_master.get(r["m_enemy_id"])
                assert master, f"missing enemy master {r['m_enemy_id']}"
                entities.append({
                    "sid": r["id"],
                    "m_enemy_id": r["m_enemy_id"],
                    "set_position": r["set_position"],
                    "drop_exp": r["drop_exp"],
                    "drop_energy": r["drop_energy"],
                    "is_target": r["is_target"],
                    "is_respawn": r["is_respawn"],
                    "drops": [],
                })
        floor_parts.append({
            "sid": p["id"],
            "role": p["role"],
            "role_option": None,
            "fork_group_no": p["fork_group_no"],
            "asset_id": p["asset_id"],
            "bgm_id": p["bgm_id"],
            "m_novel_id": p["m_novel_id"],
            "m_effect_id": p["m_effect_id"],
            "max_enemy_entry": p["max_enemy_entry"],
            "destroy_enemy_max": p["destroy_enemy_max"],
            "clear_type": p["clear_type"],
            "enemy_groups": groups,
            "resources": [],
        })

    stage_detail = {
        "floor_parts": floor_parts,
        "enemies": entities,
        "resources": [],
        "drops": [],
        "mining": None,
    }
    return stage_detail


def main() -> None:
    db = connect()
    stage_detail = build_stage(db, QUEST_ID, BATTLE_ID)
    floor_parts, entities = stage_detail["floor_parts"], stage_detail["enemies"]
    dungeon_id = next(b["stage_id"] for b in records(db, "m_chapter_quest_battles") if b["id"] == BATTLE_ID)
    party_detail = {"party_no": PARTY_NO}
    session = {
        "status": 1,
        "quest_type": 2,
        "quest_id": BATTLE_ID,
        "stage_type": 1,
        "stage_detail": json.dumps(stage_detail, ensure_ascii=False, separators=(",", ":")),
        "party_detail": json.dumps(party_detail, ensure_ascii=False, separators=(",", ":")),
        "session_detail": "",
        "start_at": "2026-12-19 20:00:00",
    }
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    (OUT_DIR / "probe-session-3012.json").write_text(json.dumps(session, ensure_ascii=False, indent=2) + "\n", encoding="utf8")
    (OUT_DIR / "probe-stage-3012.json").write_text(json.dumps(stage_detail, ensure_ascii=False, indent=2) + "\n", encoding="utf8")

    CS_OUT.write_text(f"""// <auto-generated> by Research/Battle/build_probe_data.py; do not edit by hand. </auto-generated>
namespace StoryViewer
{{
    internal static class BattleProbeData
    {{
        internal const long QuestId = {QUEST_ID};
        internal const long BattleId = {BATTLE_ID};
        internal const int PartyNo = {PARTY_NO};
        internal const long DungeonId = {dungeon_id};
        internal const string StageDetailJson = {csharp_string(session["stage_detail"])};
        internal const string PartyDetailJson = {csharp_string(session["party_detail"])};
    }}
}}
""", encoding="utf8")
    print(f"quest={QUEST_ID} battle={BATTLE_ID} dungeon={dungeon_id} floor_parts={len(floor_parts)} enemies={len(entities)}")
    print(f"wrote {CS_OUT}")


if __name__ == "__main__":
    main()
