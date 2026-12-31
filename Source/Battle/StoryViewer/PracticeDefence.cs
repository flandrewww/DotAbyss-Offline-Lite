using System;
using Project.Api;
using Project.Disaster;
using Project.Ingame.Disaster;
using Project.Ingame.BattleSceneTransitionStrategy;
using Project.Master.NoaMessagePack;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppSystem.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using static Project.Disaster.IDisasterQuestResumption;

namespace StoryViewer;

internal static partial class BattleProbe
{
    private static T FindRow<T>(Func<T,bool> match) where T:Il2CppObjectBase
    {
        var rows=_mds.GetCache<T>();
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            if(row!=null && match(row)) return row;
        }
        throw new InvalidOperationException("Missing "+typeof(T).Name);
    }

    private static (long Boss,int Level,bool Special) BossInfo(long id)
    {
        var regular=_mds.GetCache<MDisasterBossAppears>();
        for(int i=0;i<regular.Length;i++)
        {
            var row=regular[i];
            if(row.m_disaster_quest_id==id) return (row.m_disaster_boss_id,row.disaster_level,false);
        }
        var sp=FindRow<MDisasterSpBossAppears>(x=>x.m_disaster_quest_id==id);
        return (sp.m_disaster_boss_id,sp.disaster_level,true);
    }

    private static Il2CppStructArray<Project.ElementType> Elements(string text)
    {
        return Array.ConvertAll(text.Split(';',StringSplitOptions.RemoveEmptyEntries),x=>(Project.ElementType)int.Parse(x));
    }

    private static EnemyData EventBoss(long enemy)
    {
        var phases=new List<PhaseData>();
        var rows=_mds.GetCache<MDisasterBossPhases>();
        var parameters=_mds.GetCache<MEnemyParameters>();
        var ids=new System.Collections.Generic.SortedDictionary<int,long>();
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            if(row.m_enemy_id==enemy) ids.Add(row.phase,row.m_enemy_parameter_id);
        }
        var wanted=new System.Collections.Generic.HashSet<long>(ids.Values);
        var map=new System.Collections.Generic.Dictionary<long,MEnemyParameters>();
        for(int i=0;i<parameters.Length && map.Count<wanted.Count;i++)
        {
            var row=parameters[i];
            if(wanted.Contains(row.id)) map[row.id]=row;
        }
        foreach(long key in ids.Values)
            phases.Add(new PhaseData{_Parameter_k__BackingField=map[key]});
        int hp=phases[0].Parameter.hp;
        return new EnemyData{_Phase_k__BackingField=1,_PhaseMax_k__BackingField=phases.Count,
            _Phases_k__BackingField=phases,_Hp_k__BackingField=hp,_HpMax_k__BackingField=hp};
    }

    // Online models read the selected party from the town save in their constructors.
    // Supply the same battle fields from the read-only master and in-memory party.
    private static IBattleSceneTransitionStrategy DefenceStrategy(BattleSessionStatusResponseEntity session,long stage)
    {
        long id=session.quest_id;
        var floor=FindRow<MDefendStages>(x=>x.id==stage);
        var effects=new List<Project.StageEffectModel>();
        IDisasterQuestModel model;
        IDisasterQuestAPIService api;
        switch((BattleQuestType)session.quest_type)
        {
            case BattleQuestType.ChapterQuest:
                var seq=FindRow<MChapterQuestSequences>(x=>x.m_chapter_quest_battle_id==id);
                var battle=FindRow<MChapterQuestBattles>(x=>x.id==id && x.stage_id==stage);
                model=new MainStoryDisasterQuestModel(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<MainStoryDisasterQuestModel>.NativeClassPtr))
                {
                    _StageId_k__BackingField=stage,
                    _DisasterName_k__BackingField=floor.name,
                    _QuestName_k__BackingField=FindRow<MChapterQuests>(x=>x.id==seq.m_chapter_quest_id).name,
                    _PartyNo_k__BackingField=1,
                    _TExplorationPartyId_k__BackingField=1,
                    _MChapterQuestSequence_k__BackingField=seq,
                    _MChapterQuestBattle_k__BackingField=battle,
                    _StageEffectModels_k__BackingField=effects,
                    _TimeLimitSec_k__BackingField=battle.time_limit
                }.Cast<IDisasterQuestModel>();
                api=new MainStoryQuestAPIService(model).Cast<IDisasterQuestAPIService>();
                break;
            case BattleQuestType.DisasterQuest:
                var q=FindRow<MDisasterQuests>(x=>x.id==id && x.stage_id==stage);
                var info=BossInfo(id);
                model=new DisasterQuestModel(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<DisasterQuestModel>.NativeClassPtr))
                {
                    _SourceSceneId_k__BackingField=Project.TransitionSceneId.DisasterTop,
                    _DisasterType_k__BackingField=DisasterType.Disaster,
                    _StageId_k__BackingField=stage,
                    _MDisasterQuestId_k__BackingField=id,
                    _DisasterSlot_k__BackingField=1,
                    _RecommendedPower_k__BackingField=q.recommended_power,
                    _IsSpecialBoss_k__BackingField=info.Special,
                    _DisasterLevel_k__BackingField=info.Level,
                    _MDisasterBossId_k__BackingField=info.Boss,
                    _DisasterName_k__BackingField=floor.name,
                    _QuestName_k__BackingField=q.name,
                    _WeakElementTypes_k__BackingField=Elements(q.suggest_elements),
                    _PartyNo_k__BackingField=1,
                    _TExplorationPartyId_k__BackingField=1,
                    _StageEffectModels_k__BackingField=effects,
                    _TimeLimitSec_k__BackingField=q.time_limit
                }.Cast<IDisasterQuestModel>();
                api=new DisasterQuestAPIService(model).Cast<IDisasterQuestAPIService>();
                break;
            case BattleQuestType.RecollectionQuest:
                var r=FindRow<MRecollectionQuests>(x=>x.id==id && x.stage_id==stage);
                model=new RecollectionQuestModel(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<RecollectionQuestModel>.NativeClassPtr))
                {
                    _MRecollectionQuestId_k__BackingField=id,
                    _StageId_k__BackingField=stage,
                    _DisasterName_k__BackingField=floor.name,
                    _QuestName_k__BackingField=r.name,
                    _PartyNo_k__BackingField=1,
                    _TExplorationPartyId_k__BackingField=1,
                    _StageEffectModels_k__BackingField=effects,
                    _TimeLimitSec_k__BackingField=r.time_limit,
                    _MEnemyId_k__BackingField=floor.m_enemy_id,
                    _RecommendedPower_k__BackingField=r.recommended_power,
                    _MDisasterQuestId_k__BackingField=r.ref_m_disaster_quest_id,
                    _MDisasterBossId_k__BackingField=BossInfo(r.ref_m_disaster_quest_id).Boss
                }.Cast<IDisasterQuestModel>();
                api=new RecollectionQuestAPIService(model).Cast<IDisasterQuestAPIService>();
                break;
            case BattleQuestType.EventDisasterQuest:
                var e=FindRow<MEventDisasterQuests>(x=>x.id==id && x.stage_id==stage);
                var boss=EventBoss(floor.m_enemy_id);
                var refInfo=BossInfo(e.ref_m_disaster_quest_id);
                model=new DisasterEventQuestModel(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<DisasterEventQuestModel>.NativeClassPtr))
                {
                    _DisasterEventId_k__BackingField=e.m_event_id,
                    _DisasterEventQuestId_k__BackingField=id,
                    _StageId_k__BackingField=stage,
                    _MDisasterBossId_k__BackingField=refInfo.Boss,
                    _MDisasterBossAssetId_k__BackingField=refInfo.Boss.ToString(),
                    _EnemyId_k__BackingField=floor.m_enemy_id,
                    _DisasterName_k__BackingField=floor.name,
                    _DisasterLevel_k__BackingField=refInfo.Level,
                    _QuestName_k__BackingField=e.name,
                    _SuggestElements_k__BackingField=e.suggest_elements,
                    _PartyNo_k__BackingField=1,
                    _TExplorationPartyId_k__BackingField=1,
                    _StageEffectModels_k__BackingField=effects,
                    _TimeLimitSec_k__BackingField=e.time_limit,
                    _Difficulty_k__BackingField=(Project.DisasterEventDifficulty)e.difficulty,
                    _IsOpen_k__BackingField=true,
                    _WeakElementTypes_k__BackingField=Elements(e.suggest_elements),
                    _RecommendedPower_k__BackingField=e.recommended_power,
                    _ChallengeMaxCount_k__BackingField=e.challenge_limit,
                    _FirstRewardItemModels_k__BackingField=new Il2CppReferenceArray<Project.Common.IItemModel>(0),
                    _RewardItemModels_k__BackingField=new Il2CppReferenceArray<Project.Common.IItemModel>(0),
                    _DisasterStageType_k__BackingField=(Project.DisasterStageType)e.division,
                    _Boss_k__BackingField=boss,
                    _Hp_k__BackingField=boss.Hp,_HpMax_k__BackingField=boss.HpMax,
                    _Phase_k__BackingField=boss.Phase,_PhaseMax_k__BackingField=boss.PhaseMax,
                    _TotalPhase_k__BackingField=boss.PhaseMax,
                    _LimitCharacters_k__BackingField=new Il2CppStructArray<long>(0)
                }.Cast<IDisasterQuestModel>();
                api=new EventDisasterQuestAPIService(model).Cast<IDisasterQuestAPIService>();
                break;
            default: throw new NotSupportedException("迎击任务类型 " + session.quest_type);
        }
        var resumed=new ResumedDisasterQuestAPIService(api,session);
        var param=new DisasterService.TopParam
        {
            _PlayerData_k__BackingField=PracticeParty,
            _Model_k__BackingField=model,
            _QuestType_k__BackingField=(BattleQuestType)session.quest_type,
            _StageType_k__BackingField=BattleStageType.Disaster,
            _QuestAPIService_k__BackingField=resumed.Cast<IDisasterQuestAPIService>()
        };
        return new DisasterBattleSceneTransitionStrategy(param).Cast<IBattleSceneTransitionStrategy>();
    }
}
