using System;
using Il2CppInterop.Runtime;
using Il2CppSystem.Collections.Generic;
using Project.Api;
using Project.Ingame.BattleSceneTransitionStrategy;
using Project.Ingame.Exploration;
using Project.Ingame.Exploration.ExplorationStrategies;
using Project.Master;
using Project.Master.NoaMessagePack;
using Project.Nether;
using static Project.Ingame.Exploration.ExplorationService;

namespace StoryViewer;

internal static partial class BattleProbe
{
    // A stand-alone damage trial has no ongoing Nether map, party or code save.
    private static IBattleSceneTransitionStrategy DamageTrialStrategy(
        BattleSessionStatusResponseEntity session,long battleId,long dungeon)
    {
        var stage=FindRow<MNetherBattleStages>(x=>x.id==session.quest_id && x.m_dungeon_id==dungeon);
        var battle=FindRow<MNetherFloorBattles>(x=>x.id==battleId && x.m_nether_battle_stage_id==stage.id);
        var floor=FindRow<MNetherMapFloors>(x=>x.id==battle.m_nether_map_floor_id);
        var map=FindRow<MNetherMaps>(x=>x.id==floor.m_nether_map_id);
        var objectives=new List<MBattleObjectives>();
        foreach(var row in _mds.GetCache<MBattleObjectives>())
            if(row.group_id==battle.battle_objective_group_id) objectives.Add(row);
        if(objectives.Count==0) throw new InvalidOperationException("缺少深渊试炼目标");
        var param=new NetherParam(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<NetherParam>.NativeClassPtr))
        {
            _PlayerData_k__BackingField=PracticeParty,
            _QuestType_k__BackingField=BattleQuestType.Nether2,
            _QuestId_k__BackingField=stage.id,
            _DungeonId_k__BackingField=dungeon,
            _Title_k__BackingField=stage.name,
            _SubTitle_k__BackingField="",
            _MNetherId_k__BackingField=map.m_nether_id,
            _MNetherMapId_k__BackingField=map.id,
            _MNetherMapFloorId_k__BackingField=floor.id,
            _FloorLevel_k__BackingField=1,
            _FloorIndex_k__BackingField=1,
            _NetherFloorEventType_k__BackingField=NetherFloorEventType.ToDamageCheckBattle,
            _DifficultyLevel_k__BackingField=1,
            _NetherCodes_k__BackingField=new List<NetherCodeModel>(),
            _NetherCodeCategories_k__BackingField=new List<NetherCodeCategoryModel>(),
            _Strategy_k__BackingField=new NetherStrategy().Cast<IExplorationStrategy>(),
            _TimeLimitSec_k__BackingField=stage.time_limit,
            _StageEffectModels_k__BackingField=new List<Project.StageEffectModel>(),
            _BattleObjectiveList_k__BackingField=objectives
        };
        var api=new NetherAPIService(param).Cast<IExplorationQuestAPIService>();
        param._QuestAPIService_k__BackingField=new ResumedQuestAPIService(api,session).Cast<IExplorationQuestAPIService>();
        return new ExplorationBattleSceneTransitionStrategy(param.Cast<IExplorationSceneTransitionParam>())
            .Cast<IBattleSceneTransitionStrategy>();
    }
}
