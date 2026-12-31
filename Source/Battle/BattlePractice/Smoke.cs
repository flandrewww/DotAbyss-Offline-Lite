using System;
using System.Collections.Generic;
using System.Linq;
using StoryViewer;
using Project.Ingame;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace BattlePractice;

internal sealed partial class PracticePanel
{
    // Explicit, process-only regression run. Normal battle.cmd never sets this.
    private string smoke=Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_SMOKE");
    private readonly bool smokeSession=!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_SMOKE"));
    private bool smokeStarted, autoChecked;
    private static readonly string[] DefenceRun = {"disaster","defence","memory","event","explore"};
    private int runIndex=-1;
    private static readonly string[] MainRun={"6001","6105","6203","6003","1002","1013"};

    private bool skillCheck, growthCheck, checkedModels,bonusCheck,updateCheck;
    private static readonly string[] UpdateRun={"defence","story128","commission701","treasure221","boss211","rare231","nether206","explore"};
    private static readonly string[] BonusRun={"6008","1013","3012"};
    private float previewAt;
    private int portraitIndex;
    private bool tripleSpeedChecked;
    private float nextSpeedCheck;
    private readonly HashSet<int> sampledModels=new();
    private float nextModelCheck;

    // Opt-in test runs only. Use the native battle speed channel without
    // writing the user's speed preference or overriding pauses and cut-ins.
    private void CheckTestSpeed()
    {
        if(Time.realtimeSinceStartup<nextSpeedCheck) return;
        nextSpeedCheck=Time.realtimeSinceStartup+(tripleSpeedChecked?1f:0.5f);
        foreach(var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<BottomRightView>()))
        {
            var view=obj.TryCast<BottomRightView>();
            var clock=view?._gameTime?.TryCast<BattleGameTimeBase>();
            if(clock==null || view._timeScaleRequestPublisher==null || !view.gameObject.scene.IsValid()) continue;
            const BattleGameTimeBase.TimeScaleType speed=BattleGameTimeBase.TimeScaleType.BattleSpeed;
            if(clock.GetTimeScaleWithoutPause(speed)!=3f)
                view._timeScaleRequestPublisher.Publish(new BattleGameTimeBase.MessageBattleTimeScaleRequest(speed,3f,true));
            else if(tripleSpeedChecked) return;
            view.SetTimeScaleButton(Project.GameSpeedType.Triple);
            float value=clock.GetTimeScaleWithoutPause(speed);
            tripleSpeedChecked=value==3f;
            StoryViewer.Plugin.Logger.LogInfo($"[演练复测] BattleSpeed={value:F2}");
            return;
        }
    }

    // Opt-in QA only. Exercise the same setters as the F6 buttons and allow
    // captures of both pages before entering an interception and an exploration.
    private void CheckSkillModels()
    {
        if(checkedModels || Time.realtimeSinceStartup<nextModelCheck) return;
        nextModelCheck=Time.realtimeSinceStartup+0.2f;
        // New bundles can finish asynchronously after the first battle frame.
        // Keep each native model once and retry only the missing members.
        foreach(var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<CharacterSkillComponent>()))
        {
            var component=obj.TryCast<CharacterSkillComponent>();
            if(component==null || !component.gameObject.activeInHierarchy) continue;
            var m=component.SelfStatus?.Model;
            if(m==null || !team.Any(a=>a?.Character==m.CharacterMasterId)) continue;
            int id=(int)m.CharacterMasterId;
            if(sampledModels.Contains(id)) continue;
            var abilities=m.AbilityModel?.CharacterAbilities;
            var effects=abilities==null?"":string.Join(",",abilities.Select(e=>
                $"{e.AbilityEffectModel.AbilityEffectId}@{e.AbilityEffectModel.Level}"));
            StoryViewer.Plugin.Logger.LogInfo($"[技能复测] char={m.CharacterMasterId} skill={m.SkillLevel} effects={effects}");
            var gear=m.AbilityModel?.EquipmentAbilities;
            if(gear!=null)
            {
                var keys=string.Join(",",gear.Select(e=>$"{e.AbilityEffectModel.AbilityEffectId}@{e.AbilityEffectModel.Level}"));
                StoryViewer.Plugin.Logger.LogInfo($"[装备实战复测] char={m.CharacterMasterId} effects={keys}");
            }
            if(growthCheck)
            {
                var stats=m.TryCast<ICharacterBaseParameter>();
                var charge=component.SelfStatus.TryCast<CharacterStatus>()?.UnitSkill?.ActionSkill?.Charge;
                var resists=string.Join("/",Enumerable.Range(0,6).Select(i=>m.ResistParameters.Table[(Project.Master.ParameterType)(8+i)]));
                StoryViewer.Plugin.Logger.LogInfo($"[强化复测] char={m.CharacterMasterId} HP={stats?.MaxHp} ATK={stats?.Attack} DEF={stats?.Defence} crit={stats?.CriticalProbability} charge={charge?._skillChargeEfficiencyPermille} resist={resists} mana={(int)m.ManaType} critDmg={stats?.CriticalDamageRate} combo={stats?.AttackContinuousProbability} weakness={m.WeaknessElementAdvantageRate}");
            }
            sampledModels.Add(id);
        }
        checkedModels=sampledModels.Count>0 && team.All(a=>a==null || sampledModels.Contains(a.Character));
    }

    private void CheckAffixLayout()
    {
        checkedModels=true;
        var samples=Catalog.EquipmentAffixes.DistinctBy(a=>a.EnchantmentNo)
            .Select(a=>AffixDescription(a)).ToArray();
        foreach(float factor in new[]{0.625f,0.75f,0.8f,1f,1.25f,1.5f,1.55f,2f})
        {
            int clipped=samples.Count(text=>FitAffix(GUIContent.Temp(text),factor)>AffixHeight*factor);
            StoryViewer.Plugin.Logger.LogInfo($"[词条排版] scale={factor} total={samples.Length} clipped={clipped}");
        }
    }

    private void RunSmoke(string scene)
    {
        if(BattleProbe.IsBattle(scene)) CheckTestSpeed();
        else tripleSpeedChecked=false;
        if(smoke=="affixes")
        {
            if(!visible || !CanStart) return;
            if(!smokeStarted)
            {
                smokeStarted=true;
                int total=0,failed=0;
                foreach(var a in Catalog.EquipmentAffixes)
                {
                    string text=AffixDescription(a);
                    total++;
                    if(HasAffixToken(text) || text.Contains("不可用")) failed++;
                    if(a.EnchantmentNo is 1060 or 1061 or 1056 or 1057 or 1018 or 1005 or 1065 || a.GroupNo==410046 && a.EnchantmentNo==511)
                        StoryViewer.Plugin.Logger.LogInfo($"[词条复测] {a.EnchantmentNo} {text}");
                }
                StoryViewer.Plugin.Logger.LogInfo($"[词条复测] total={total} failed={failed}");
                SelectSlot(Math.Max(0,Array.FindIndex(team,a=>a?.Gear.Weapon.EquipmentId==14100640)));
                SelectEquipmentKind(0);
                detail=Detail.Equipment;
                previewAt=Time.realtimeSinceStartup;
            }
            if(Time.realtimeSinceStartup-previewAt>6f)
            {
                smoke=null;
                StoryViewer.Plugin.Logger.LogInfo("[词条复测] 完成");
                if(Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_QUIT")=="1") Application.Quit();
            }
            return;
        }
        // Keep the restored loadout intact for a live equipment model check.
        if(smoke=="equipped")
        {
            if(!visible || !CanStart) return;
            stage=ByGroup["主线"].Single(s=>s.Battle==1013);
            smoke="equipped-battle";
            selectingStage=requested=smokeStarted=skillCheck=true;
            return;
        }
        if(smoke=="equipped-battle")
        {
            if(BattleProbe.IsBattle(scene) && Time.realtimeSinceStartup-resultAt>2f)
            {
                if(!autoChecked && Time.realtimeSinceStartup-resultAt>5f)
                {
                    BattleProbe.EnsureBattleAuto();
                    autoChecked=true;
                }
                CheckSkillModels();
            }
            if(BattleProbe.IsResult(scene) && Time.realtimeSinceStartup-resultAt>3f)
            {
                smoke=null;
                StoryViewer.Plugin.Logger.LogInfo($"[装备实战复测] 结算 checked={checkedModels}");
                if(Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_QUIT")=="1") Application.Quit();
            }
            return;
        }
        if(smoke=="update")
        {
            updateCheck=growthCheck=skillCheck=true;
            int.TryParse(Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_FROM"),out int first);
            smoke=UpdateRun[runIndex=Math.Clamp(first,0,UpdateRun.Length-1)];
        }
        if(smoke=="bonuses")
        {
            runIndex=0;
            bonusCheck=growthCheck=skillCheck=true;
            smoke=BonusRun[0];
        }
        if(smoke=="story")
        {
            runIndex=0;
            smoke="6001";
        }
        bool story=int.TryParse(smoke,out int storyId) && ByGroup["主线"].Any(s=>s.Battle==storyId);
        if(smoke=="growth")
        {
            growthCheck=true;
            smoke="skills";
        }
        if(smoke=="skills")
        {
            skillCheck=true;
            smoke="defence";
        }
        if(smoke=="suite") smoke=DefenceRun[runIndex=0];
        if(!updateCheck && !story && smoke!="both" && smoke!="speed" && smoke!="defence" && smoke!="disaster" && smoke!="event" && smoke!="event2101" && smoke!="memory" && smoke!="explore") return;
        float elapsed=Time.realtimeSinceStartup-resultAt;
        if(BattleProbe.IsBattle(scene) && !autoChecked && elapsed>(updateCheck?2f:7f))
        {
            autoChecked=true;
            BattleProbe.EnsureBattleAuto();
        }
        if(skillCheck && autoChecked && !checkedModels && BattleProbe.IsBattle(scene)) CheckSkillModels();
        if(smokeStarted && BattleProbe.IsResult(scene) && elapsed>(updateCheck?4f:8f) && autoChecked)
        {
            var run=updateCheck?UpdateRun:bonusCheck?BonusRun:story?MainRun:DefenceRun;
            if(runIndex>=0 && runIndex+1<run.Length) {smoke=run[++runIndex]; if(story) storyId=int.Parse(smoke);}
            else if(skillCheck && smoke=="defence") smoke="explore";
            else if(smoke=="both") smoke="speed";
            else
            {
                smoke=null;
                StoryViewer.Plugin.Logger.LogInfo("[演练复测] 已到达最后一场结算");
                if(Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_QUIT")=="1") Application.Quit();
                return;
            }
            smokeStarted=false;
            Open(true);
        }
        if(smokeStarted || !visible || !CanStart || elapsed<2f) return;
        if(bonusCheck && previewAt>0)
        {
            float t=Time.realtimeSinceStartup-previewAt;
            detail=t<4 || t>=23?Detail.None:Detail.Bonus;
            bonusTab=t<8?BonusTab.Facilities:t<12?BonusTab.Assist:t<16?BonusTab.Details:t<20?BonusTab.Assist:BonusTab.Resist;
            if(t>=16 && t<23) bonuses=bonuses with {Mode=AssistMode.Manual};
            if(t<23) return;
            bonuses=BonusSettings.Initial;
            selectingStage=true;
            if(t<27) return;
            previewAt=0;
            requested=smokeStarted=true;
            return;
        }
        if(skillCheck && previewAt>0)
        {
            portraitLoads=0;
            while(portraitIndex<Catalog.Costumes.Length)
            {
                string asset=Catalog.Costumes[portraitIndex].Asset;
                if(PortraitTexture(asset)==null && !portraitErrors.Contains(asset)) break;
                portraitIndex++;
            }
            float seconds=Time.realtimeSinceStartup-previewAt;
            if(updateCheck && seconds>=3 && seconds<6)
            {
                SelectSlot(0);
                SelectEquipmentKind(2);
                detail=Detail.Equipment;
                return;
            }
            if(seconds<5) return;
            if(growthCheck && !updateCheck && seconds<16)
            {
                detail=seconds<9?Detail.Resist:Detail.Bond;
                SelectSlot(seconds<12?0:7);
                return;
            }
            SelectSlot(0);
            detail=Detail.Skills;
            if(seconds<10 || (portraitIndex<Catalog.Costumes.Length && seconds<22)) return;
            if(updateCheck && seconds<13)
            {
                detail=Detail.None;
                stage=ByGroup["活动"][0];
                stagePage=0;
                selectingStage=true;
                return;
            }
            if(updateCheck) stage=UpdateStage(smoke);
            StoryViewer.Plugin.Logger.LogInfo($"[头像复测] checked={portraitIndex} errors={portraitErrors.Count}");
            detail=Detail.None;
            previewAt=0;
            selectingStage=requested=smokeStarted=true;
            return;
        }
        smokeStarted=true;
        autoChecked=false;
        int[] ids={1300066,1300001,1300005,1300018,1300004,1300067,1300065,1300011};
        if(updateCheck) ids=new[]{1300071,1300072,1300073,1300005,1300037,1300070,1300065,1300011};
        ClearTeam();
        for(int i=0;i<ids.Length;i++)
        {
            SelectSlot(i<5?i:i+2);
            SelectCharacter(ById[ids[i]]);
            if(Wardrobe[ids[i]].Length>1) CycleCostume();
            if(updateCheck && (i==0 || i==3))
            {
                SelectEquipmentKind(0);
                Equip(EquipmentById[i==0?14060640:12100640]);
                SetEquipmentParameter(ActiveEquipment.MaxParameter);
                CycleAffix(1,1);
                CycleAffix(2,1);
                if(i==0)
                {
                    SelectEquipmentKind(2);
                    Equip(EquipmentById[30070440]);
                    SetEquipmentParameter(ActiveEquipment.MaxParameter);
                    CycleAffix(1,1);
                }
            }
        }
        if(smoke=="nether206")
        {
            SelectSlot(5); SelectCharacter(ById[1300066]);
            SelectSlot(6); SelectCharacter(ById[1300069]);
        }
        SetLevel(Catalog.MaxLevel,true);
        SelectSlot(0);
        stage=story?ByGroup["主线"].Single(s=>s.Battle==storyId):UpdateStage(smoke);
        stagePage=Array.IndexOf(CurrentList,stage)/StageSize;
        if(story){ SetSkills(true,true); SetGrowthPage(true,true,true); }
        if(skillCheck)
        {
            checkedModels=false;
            sampledModels.Clear();
            nextModelCheck=0f;
            SetSkills(true,true);
            if(!updateCheck)
            {
                SetSkill(0,7);
                SetSkill(1,4);
                SetSkill(2,0);
            }
            if(growthCheck)
            {
                SetGrowthPage(false,true,true);
                SetGrowthPage(true,true,true);
                for(int i=0;i<6;i++) SetGrowth(i,i*19);
                SetGrowth(6,6);
                SetGrowth(7,7);
                SetGrowth(8,8);
                SetGrowth(9,9);
                SelectSlot(1);
                SetGrowthPage(false,false);
                SetGrowthPage(true,false);
                SelectSlot(8);
                SetGrowth(9,3);
                SelectSlot(0);
            }
            if(bonusCheck && runIndex==1)
            {
                bonuses=bonuses with {Buildings=new Facilities(2,6,17,39),Mode=AssistMode.Manual};
                bonuses=bonuses.SetManual(0,1234).SetManual(1,567).SetManual(2,333).SetManual(3,15);
            }
            if(bonusCheck && runIndex==2) bonuses=bonuses with {Buildings=default,Mode=AssistMode.Off};
            if(smoke=="defence" || (bonusCheck && runIndex==0) || (updateCheck && portraitIndex==0))
            {
                previewAt=Time.realtimeSinceStartup;
                smokeStarted=selectingStage=false;
                return;
            }
        }
        selectingStage=requested=true;
    }

    private static Stage UpdateStage(string test) => test switch
    {
        "explore" => Catalog.Stages.Single(s=>s.Mode==2 && s.Battle==3012),
        "speed" => Catalog.Stages.Single(s=>s.Mode==107 && s.Battle==1100001103),
        "disaster" => DefenceLists["厄灾"][0],
        "event" => DefenceLists["活动"][0],
        "event2101" => DefenceLists["活动"].Single(s=>s.Battle==2101),
        "story128" => ByGroup["活动"].Single(s=>s.Battle==128),
        "commission701" => ByGroup["委托"].Single(s=>s.Battle==80000701),
        "rare231" => ByGroup["遭遇"].Single(s=>s.Battle==10000231),
        "treasure221" => ByGroup["遭遇"].Single(s=>s.Battle==10000221),
        "boss211" => ByGroup["遭遇"].Single(s=>s.Battle==10000211),
        "nether206" => ByGroup["深渊"].Single(s=>s.Battle==206),
        "memory" => DefenceLists["回忆"][0],
        _ => ByGroup["主线"].Single(s=>s.Battle==1013)
    };
}
