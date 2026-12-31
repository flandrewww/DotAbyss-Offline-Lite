using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Project.Master;
using Project.Master.NoaMessagePack;
using Project.Common;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Project.Ingame;
using Project.Ingame.Abilities;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using StoryViewer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BattlePractice;

[BepInPlugin("local.dotabyss.practice", "BattlePractice", "0.6.5")]
[BepInDependency("dotabyss.storyviewer")]
public sealed class Practice : BasePlugin
{
    private PracticePanel panel;

    public override void Load()
    {
        if (!BattleProbe.Practice) return;
        BattleProbe.PracticeMasterHash = Catalog.MasterHash;
        panel = new PracticePanel();
        bool restored = panel.LoadConfiguration();
        BattleProbe.PracticeUpdate = panel.Update;
        BattleProbe.PracticeGui = panel.DrawWhenReady;
        Log.LogInfo($"战斗演练已启用，角色 {panel.Characters.Length}，战斗 {Catalog.Stages.Length}，上次配置 {(restored ? "已恢复" : "未找到或无效")}");
    }

    public override bool Unload()
    {
        panel?.SaveConfigurationNow();
        return true;
    }
}

internal sealed partial class PracticePanel
{
    private static string ConfigurationPath => Path.Combine(Paths.ConfigPath, "BattlePractice", "configuration.json");
    private bool configurationSavePending;
    private float configurationDirtySince, lastConfigurationSave, nextConfigurationSaveAttempt;

    internal bool LoadConfiguration()
    {
        try
        {
            string path = ConfigurationPath;
            if (!File.Exists(path)) return false;
            if (ImportConfiguration(File.ReadAllText(path, Encoding.UTF8)))
            {
                if(!string.IsNullOrEmpty(error)) StoryViewer.Plugin.Logger.LogWarning("[演练配置] "+error);
                return true;
            }
            StoryViewer.Plugin.Logger.LogWarning("[演练配置] 配置文件格式或版本无效，使用默认队伍");
            return false;
        }
        catch (Exception e)
        {
            StoryViewer.Plugin.Logger.LogWarning("[演练配置] 读取失败，使用默认队伍: " + e.GetType().Name + ": " + e.Message);
            return false;
        }
    }

    private void FlushConfigurationIfDue()
    {
        if (smokeSession || !configurationDirty)
        {
            configurationSavePending = false;
            return;
        }
        float now = Time.realtimeSinceStartup;
        if (!configurationSavePending)
        {
            configurationSavePending = true;
            configurationDirtySince = now;
        }
        if (now < nextConfigurationSaveAttempt) return;
        // Debounce rapid edits, while also ensuring dirty state is written at
        // least every two seconds during continuous adjustment.
        if (now - configurationDirtySince < 0.35f && now - lastConfigurationSave < 2f) return;
        SaveConfigurationNow();
    }

    internal void SaveConfigurationNow()
    {
        if (smokeSession || !configurationDirty) return;
        float now = Time.realtimeSinceStartup;
        nextConfigurationSaveAttempt = now + 2f;
        try
        {
            string path = ConfigurationPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, ExportConfiguration(), new UTF8Encoding(false));
            File.Move(temporary, path, true);
            configurationDirty = false;
            configurationSavePending = false;
            lastConfigurationSave = now;
        }
        catch (Exception e)
        {
            StoryViewer.Plugin.Logger.LogWarning("[演练配置] 保存失败，将稍后重试: " + e.GetType().Name + ": " + e.Message);
        }
    }

    private float sentAt, resultAt;
    private bool loading, opened, showHint;
    private string lastScene;
    private int shotIndex;
    private int sceneShots;
    private float nextShot;
    private float nextStateLog;
    private bool titleDialog;
    private float nextDialogCheck;

    internal void DrawWhenReady(Font font)
    {
        if (!titleDialog) Draw(font);
    }

    private static bool TitleDialogActive()
    {
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Project.PopupBase>()))
        {
            var popup = obj?.TryCast<Project.PopupBase>();
            if (popup == null || popup.gameObject == null || !popup.gameObject.activeInHierarchy) continue;
            if (popup.TryCast<Project.Notice.SoundCautionPopup>() != null ||
                popup.TryCast<Project.ErrorPopup>() != null) return true;
        }
        return false;
    }

    // 标题提示可能晚于编队窗口出现。暂时交还输入，保留编队、选关页和用户的开关选择。
    private bool WaitForTitleDialog(bool force)
    {
        float now = Time.realtimeSinceStartup;
        if (!force && now < nextDialogCheck) return titleDialog;
        nextDialogCheck = now + 0.25f;
        bool active = TitleDialogActive();
        if (titleDialog == active) return active;
        BattleProbe.WaitingForTitleDialog = titleDialog = active;
        if (active)
        {
            if (visible) InputGuard.End();
            StoryViewer.Plugin.Logger.LogInfo("[演练] 等待处理标题页声音或错误提示");
        }
        else
        {
            if (visible) InputGuard.Begin();
            StoryViewer.Plugin.Logger.LogInfo("[演练] 标题提示已关闭，恢复演练");
        }
        return active;
    }

    private void Open(bool chooseStage)
    {
        selectingStage = chooseStage;
        options = false;
        visible = true;
        InputGuard.Begin();
    }

    private void Close()
    {
        SaveConfigurationNow();
        ClosePanel();
        InputGuard.End();
    }

    internal void Update()
    {
        FlushConfigurationIfDue();
        string scene = SceneManager.GetActiveScene().name;
        if (scene != lastScene)
        {
            lastScene = scene;
            sceneShots=0;
            nextShot=Time.realtimeSinceStartup+(scene=="Title"?0f:2f);
            BattleProbe.WaitingForTitleDialog = titleDialog = false;
            nextDialogCheck = 0f;
            resultAt = Time.realtimeSinceStartup;
            if (visible && scene != "Title") Close();
            if (BattleProbe.IsBattle(scene)) loading = false;
        }
        bool toggle = Input.GetKeyDown(KeyCode.F6);
        bool back = Input.GetKeyDown(KeyCode.Escape);
        if(back && equipmentSearchFocused)
        {
            equipmentSearchFocused=false;
            back=false;
        }
        UpdateEquipmentSearchInput();
        if (toggle || back) smoke = null;
        bool firstOpen = !opened && scene == "Title" &&
            (toggle || AssetBootstrap.Done || AssetBootstrap.Failed || BattleProbe.Failed);
        if (scene == "Title" && WaitForTitleDialog(toggle || firstOpen && !titleDialog))
        {
            if (smoke == null) requested = false;
            if (toggle && !loading)
            {
                opened = true;
                TogglePanel(true);
            }
            return;
        }
        showHint = !loading && (scene == "Title" || BattleProbe.IsResult(scene) && Time.realtimeSinceStartup - resultAt > 2f);
        if (Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_SHOTS") == "1" &&
            (BattleProbe.IsBattle(scene) || BattleProbe.IsResult(scene) || (visible && CanStart)) &&
            Time.realtimeSinceStartup >= nextShot && shotIndex < (updateCheck?60:40) &&
            (!updateCheck || scene=="Title" || sceneShots<(BattleProbe.IsResult(scene)?1:5)))
        {
            sceneShots++;
            nextShot = Time.realtimeSinceStartup + (updateCheck && BattleProbe.IsBattle(scene)?4f:2f);
            shotIndex++;
            try
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    byte[] png = ImageConversion.EncodeToPNG(tex);
                    UnityEngine.Object.Destroy(tex);
                    string dir = Path.Combine(Paths.PluginPath, "StoryViewer", "shots",
                        "run-" + System.Diagnostics.Process.GetCurrentProcess().Id);
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, "practice-" + scene + "-" + shotIndex.ToString("00") + ".png");
                    if (png != null && png.Length > 0) File.WriteAllBytes(file, png);
                    StoryViewer.Plugin.Logger.LogInfo("[演练截图] " + scene + " #" + shotIndex + " bytes=" + (png?.Length ?? 0) + " file=" + file);
                }
            }
            catch (Exception e) { StoryViewer.Plugin.Logger.LogWarning("[演练截图] " + e.GetType().Name + ": " + e.Message); }
        }
        if (BattleProbe.PracticeDiagnostics && scene == "DisasterBattle" &&
            Time.realtimeSinceStartup >= nextStateLog)
        {
            nextStateLog = Time.realtimeSinceStartup + 2f;
            try
            {
                foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Project.Ingame.Disaster.DisasterCharacterGroup>()))
                {
                    var g = obj.TryCast<Project.Ingame.Disaster.DisasterCharacterGroup>();
                    if (g == null || g.gameObject == null || !g.gameObject.activeInHierarchy) continue;
                    StoryViewer.Plugin.Logger.LogInfo("[迎击状态] group=" + g.name +
                        " player=" + (g.PlayerCharacters == null ? -1 : g.PlayerCharacters.Count) +
                        " adventurers=" + (g.PlayerAdventurers == null ? -1 : g.PlayerAdventurers.Count) +
                        " supporters=" + (g.PlayerSupporters == null ? -1 : g.PlayerSupporters.Count) +
                        " all=" + (g.AllCharacters == null ? -1 : g.AllCharacters.Count) +
                        " enemies=" + (g.EnemyCharacters == null ? -1 : g.EnemyCharacters.Count) +
                        " bosses=" + (g.BossCharacters == null ? -1 : g.BossCharacters.Count) +
                        " defensive=" + (g.AllDefensiveUnitList == null ? -1 : g.AllDefensiveUnitList.Count));
                    if (g.PlayerCharacters != null)
                    {
                        for (int i = 0; i < Math.Min(3, g.PlayerCharacters.Count); i++)
                        {
                            try
                            {
                                var pos = Project.Ingame.CharacterRegisterExtensions.GetNumberPosition(g.PlayerCharacters[i]);
                                StoryViewer.Plugin.Logger.LogInfo("[迎击状态] unit[" + i + "] pos=" + pos);
                            }
                            catch (Exception ex) { StoryViewer.Plugin.Logger.LogInfo("[迎击状态] unit[" + i + "] posErr=" + ex.GetType().Name + ":" + ex.Message); }
                        }
                    }
                }
                foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Project.Ingame.Disaster.DisasterSequenceManager>()))
                {
                    var q = obj.TryCast<Project.Ingame.Disaster.DisasterSequenceManager>();
                    if (q == null || q.gameObject == null || !q.gameObject.activeInHierarchy) continue;
                    string seq = "null";
                    try { seq = q.CurrentSequence == null ? "null" : q.CurrentSequence.GetType().Name; } catch { }
                    try
                    {
                        var cur = q.CurrentSequence;
                        if (cur != null)
                        {
                            if (cur.TryCast<Project.Ingame.Disaster.Sequences.InitializeSequence>() != null) seq = "InitializeSequence";
                            else if (cur.TryCast<Project.Ingame.Disaster.Sequences.IntroSequence>() != null) seq = "IntroSequence";
                            else if (cur.TryCast<Project.Ingame.Disaster.Sequences.BattleSequence>() != null) seq = "BattleSequence";
                            else if (cur.TryCast<Project.Ingame.Disaster.Sequences.ResultSequence>() != null) seq = "ResultSequence";
                            else if (cur.TryCast<Project.Ingame.Disaster.Sequences.EditSequence>() != null) seq = "EditSequence";
                        }
                    }
                    catch { }
                    string running = "?";
                    try { running = q.IsBattleRunning().ToString(); } catch { }
                    StoryViewer.Plugin.Logger.LogInfo("[迎击状态] sequence=" + seq + " battleRunning=" + running);
                }
                foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Project.Ingame.Disaster.DisasterScene>()))
                {
                    var ds = obj.TryCast<Project.Ingame.Disaster.DisasterScene>();
                    if (ds == null || ds.gameObject == null || !ds.gameObject.activeInHierarchy) continue;
                    var svc = ds._service;
                    string paramInfo = "svc=null";
                    if (svc != null)
                    {
                        var p = svc.DisasterParam;
                        string qinfo = p == null || p.QuestAPIService == null ? "null" : p.QuestAPIService.GetType().Name;
                        bool used = false;
                        string inner = "";
                        try
                        {
                            var resumed = p?.QuestAPIService?.TryCast<Project.Ingame.Disaster.ResumedDisasterQuestAPIService>();
                            if (resumed != null)
                            {
                                used = resumed._isUsedResumeSession;
                                inner = resumed._apiService == null ? "inner=null" : "inner=" + resumed._apiService.GetType().Name;
                            }
                        }
                        catch (Exception ex) { inner = "resumeErr:" + ex.GetType().Name + ":" + ex.Message; }
                        string sdInfo = "null";
                        var sd = svc.StageDetailData;
                        if (sd != null)
                        {
                            sdInfo = "stageId=" + sd.StageId + " questType=" + sd.QuestType +
                                " boss=" + (sd.BossEnemy == null ? "null" : "present") +
                                " enemies=" + (sd.Enemies == null ? -1 : sd.Enemies.Count) +
                                " defUnits=" + (sd.DefensiveUnits == null ? -1 : sd.DefensiveUnits.Count) +
                                " defSkills=" + (sd.DefensiveSkills == null ? -1 : sd.DefensiveSkills.Count) +
                                " defObj=" + (sd.DefensiveObject == null ? "null" : "present") +
                                " defLine=" + (sd.DefensiveLine == null ? "null" : "present");
                        }
                        paramInfo = "stageDetail=" + sdInfo +
                            " param=" + (p == null ? "null" : "present") + " api=" + qinfo +
                            " usedResume=" + used + " " + inner;
                    }
                    StoryViewer.Plugin.Logger.LogInfo("[迎击状态] scene=" + ds.name + " " + paramInfo +
                        " seqMgr=" + (ds._sequenceManager == null ? "null" : "present") +
                        " timeScale=" + Time.timeScale.ToString("F3") + " dt=" + Time.deltaTime.ToString("F4") + " udt=" + Time.unscaledDeltaTime.ToString("F4"));
                }
                foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Project.GameTimeManager>()))
                {
                    var gm = obj.TryCast<Project.GameTimeManager>();
                    if (gm == null || gm.gameObject == null || !gm.gameObject.activeInHierarchy) continue;
                    StoryViewer.Plugin.Logger.LogInfo("[迎击状态] GameTimeManager mode=" + gm._gameMode +
                        " delta=" + gm._currentDeltaTime.ToString("F5") + " unscaled=" + gm._currentUnscaledDeltaTime.ToString("F5") +
                        " scale=" + gm._timeScale.ToString("F3") + " battleStartScale=" + gm._cachedBattleStartTimeScale.ToString("F3") +
                        " enabled=" + gm.enabled + " active=" + gm.isActiveAndEnabled);
                }
            }
            catch (Exception e) { StoryViewer.Plugin.Logger.LogWarning("[迎击状态] 采集失败: " + e.GetType().Name + ": " + e.Message); }
        }
        if (firstOpen)
        {
            opened = true;
            if (!toggle) Open(false);
        }
        if (loading && (BattleProbe.Failed || Time.realtimeSinceStartup - sentAt > 25f))
        {
            loading = false;
            error = "进入战斗失败，请重新启动演练";
            if (scene == "Title" || BattleProbe.IsResult(scene)) Open(true);
        }
        if (smoke!=null) RunSmoke(scene);
        if (toggle)
        {
            bool wasVisible = visible;
            TogglePanel(showHint);
            if (wasVisible) InputGuard.End();
            else if (visible) InputGuard.Begin();
            return;
        }
        else if (visible && back)
        {
            Back();
            if (!visible) InputGuard.End();
            return;
        }
        if (!requested) return;
        // 手动和自动测试都必须在切场前复查，避免带着刚出现的弹窗离开标题。
        if (scene == "Title" && WaitForTitleDialog(true))
        {
            if (smoke == null) requested = false;
            return;
        }
        requested = false;
        if (!visible || loading || !selectingStage || !HasFighter || !CanStart) return;
        try
        {
            var party = BuildParty();
            StoryViewer.Plugin.Logger.LogInfo($"[演练] {stage.Group} mode={stage.Mode} battle={stage.Battle} stageType={stage.StageType} stage={stage.Dungeon} 人数={Count}");
            BattleProbe.BeginPractice(stage.Quest, stage.Battle, stage.Dungeon, stage.Detail, party, stage.Mode, stage.StageType);
            sentAt = Time.realtimeSinceStartup;
            loading = true;
            error = "";
            Close();
        }
        catch (Exception e)
        {
            error = "无法出战，请检查角色和宝石，或还原初始配置";
            StoryViewer.Plugin.Logger.LogError("[演练] " + e);
        }
    }

    private bool CanStart => !BattleProbe.Failed && !loading &&
        (lastScene == "Title" && BattleProbe.Ready || BattleProbe.IsResult(lastScene) && showHint);

    private void UpdateEquipmentSearchInput()
    {
        bool active=visible && detail==Detail.Equipment && !titleDialog;
        equipmentSearchTextThisFrame=false;
        if(!active) equipmentSearchFocused=false;
        equipmentSearchComposition="";
        if(active && equipmentSearchFocused)
        {
            try { equipmentSearchComposition=Input.compositionString??""; }
            catch { equipmentSearchComposition=""; }
            if(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if(equipmentSearchComposition.Length==0 && !equipmentSearchTextThisFrame)
                    equipmentSearchFocused=false;
            }
            if(equipmentSearchComposition.Length==0)
            {
                string input=Input.inputString;
                bool changed=false;
                if(!string.IsNullOrEmpty(input))
                {
                    foreach(char c in input)
                    {
                        if(c=='\b')
                        {
                            if(equipmentSearch.Length>0)
                            {
                                equipmentSearch=equipmentSearch.Substring(0,equipmentSearch.Length-1);
                                changed=true;
                            }
                        }
                        else if(c=='\n' || c=='\r') { }
                        else if(!char.IsControl(c))
                        {
                            equipmentSearch+=c;
                            changed=true;
                            equipmentSearchTextThisFrame=true;
                        }
                    }
                }
                if(Input.GetKeyDown(KeyCode.Backspace) && (string.IsNullOrEmpty(input) || input.IndexOf('\b')<0) && equipmentSearch.Length>0)
                {
                    equipmentSearch=equipmentSearch.Substring(0,equipmentSearch.Length-1);
                    changed=true;
                }
                if(changed) equipmentPage=0;
            }
        }
        string previous=equipmentSearchLastComposition;
        equipmentSearchLastComposition=equipmentSearchComposition;
        if(active && equipmentSearchFocused && previous.Length>0 && equipmentSearchComposition.Length==0 &&
            !equipmentSearchTextThisFrame && !equipmentSearch.EndsWith(previous,StringComparison.Ordinal))
        {
            equipmentSearch+=previous;
            equipmentPage=0;
        }
        SetEquipmentSearchIme(active && equipmentSearchFocused);
    }

    private void SetEquipmentSearchIme(bool on)
    {
        if(equipmentSearchImeOn==on) return;
        equipmentSearchImeOn=on;
        try { Input.imeCompositionMode=on?IMECompositionMode.On:IMECompositionMode.Auto; }
        catch { equipmentSearchImeOn=false; }
    }

    private Dictionary<long,MCharacters> masters;
    private readonly Dictionary<(int,int),(int Hp,int Attack,int Defence)> stats = new();

    private MCharacters Master(int id)
    {
        masters ??= BattleProbe.PracticeCharacters().ToDictionary(x=>x.id);
        return masters[id];
    }

    private int BeforeAssist(Ally a,int row)
    {
        var b=BaseStats(a);
        int main=row==0?b.Hp:row==1?b.Attack:b.Defence;
        main+=EquipmentStatCalculator.Value(a.Gear,row+1);
        return bonuses.Buildings.Apply(row,main,a.Bond(row));
    }

    private int AssistSource(Ally a,int row) => row<3?BeforeAssist(a,row):
        a.Growth.Resist(row-3)+EquipmentStatCalculator.Value(a.Gear,8+(row-3));
    private int Total(Ally a,int row) => BeforeAssist(a,row)+Assist(a,row,AssistSource);
    private (int Hp,int Attack,int Defence) Stats(Ally a) => (Total(a,0),Total(a,1),Total(a,2));

    private readonly Dictionary<(int,int),int> elementBonus=new();
    private int ElementBonus(Ally a)
    {
        BaseStats(a);
        return elementBonus[(a.Character,a.Level)]+EquipmentStatCalculator.Value(a.Gear,20);
    }

    private (int Hp,int Attack,int Defence) BaseStats(Ally a)
    {
        var key=(a.Character,a.Level);
        if(stats.TryGetValue(key,out var value)) return value;
        var table=CharacterParameterModel.CreateBasicParameters(Master(a.Character),a.Level).Table;
        value=(table[ParameterType.Hp],table[ParameterType.Attack],table[ParameterType.Defence]);
        if(value.Hp<=0 || value.Attack<=0 || value.Defence<=0)
            throw new InvalidOperationException($"无效基础属性 {key}");
        elementBonus[key]=table.ContainsKey(ParameterType.ElementAdvantageCorrection)
            ? table[ParameterType.ElementAdvantageCorrection] : 0;
        return stats[key]=value;
    }

    private PartyMemberModel BaseMember(Ally a,int index,int seed)
    {
        var c=Master(a.Character);
        var values=Stats(a);
        // This level-one ally supplies initialized zero resists and empty ability arrays.
        // Keep its native per-slot identifier. Replace all character-specific fields.
        var m=PlayerData.CreatePartyMemberModelFromAlliesMasterId(seed,index,PartyExtensionCharaType.None);
        m.mCharacterId=c.id;
        m.name=c.name;
        m.partyPosition=(Project.PartyPositionType)c.party_position;
        m.UnionType=(UnionType)c.union_type;
        m.ElementType=(Project.ElementType)c.element_type;
        m.weaponType=(EquipmentType)c.weapon_type;
        // CreatePartyMemberModelFromAlliesMasterId initializes the model from
        // an MAllies seed.  That seed has no relation to the loadout selected
        // in the practice panel, so the native battle renderer otherwise sees
        // an empty/default weapon even when the stat calculator has applied
        // the equipped weapon's parameters.  PartyMemberModel.weaponId is the
        // MWeapons master row id, which is the id kept by GearPiece.
        var weaponPiece=a.Gear.Piece(0);
        var weapon=weaponPiece.EquipmentId==0
            ? null
            : Catalog.Equipment.SingleOrDefault(x=>x.Id==weaponPiece.EquipmentId && x.Kind==0);
        if(weaponPiece.EquipmentId!=0 && weapon==null)
            throw new InvalidOperationException($"武器装备无效 {weaponPiece.EquipmentId}");
        if(weapon!=null && !EquipmentCompatibility.CanEquip(a,weapon))
            throw new InvalidOperationException($"武器类型不匹配 {weapon.Id} / {a.Weapon}");
        m.weaponId=weapon?.Id??0L;
        // CharacterGroup.AttachWeaponSkin exits early when weaponSkinId is
        // zero.  GearLoadout currently has no cosmetic skin selector, so use
        // the stock skin for this weapon category whenever a weapon is worn.
        // The ID is the MWeaponSkins master ID, which is separate from the
        // equipped MWeapons ID above.
        m.weaponSkinId=weapon==null?0L:DefaultWeaponSkinId((int)c.weapon_type);
        m.level=a.Level;
        m.skillLevel=a.SkillLevel;
        m.limitBreakCount=a.SkillLevel-1;
        var effects=new List<AbilityData>();
        foreach(var passive in Skills[a.Character])
        {
            int rank=a.Rank(passive.Order);
            if(rank==0) continue;
            foreach(int effect in passive.Effects)
            {
                var ability=new AbilityData(effect,rank,0);
                var model=ability.AbilityEffectModel;
                if(model==null || model.AbilityEffectId!=effect || model.Level!=rank)
                    throw new InvalidOperationException($"技能效果无效 {effect} Lv.{rank}");
                effects.Add(ability);
            }
        }
        if(effects.Count>0) m.charaAbilities=new Il2CppReferenceArray<AbilityData>(effects.ToArray());
        var equipmentEffects=new List<AbilityData>();
        foreach(var effect in EquippedEffects(a.Gear))
        {
            if(effect.EffectId<=0 || effect.Level<=0)
                throw new InvalidOperationException($"装备词条无效 {effect.AbilityNo}");
            var ability=new AbilityData(effect.EffectId,effect.Level);
            var model=ability.AbilityEffectModel;
            if(model==null || model.AbilityEffectId!=effect.EffectId || model.Level!=effect.Level)
                throw new InvalidOperationException($"装备词条效果无效 {effect.EffectId} Lv.{effect.Level}");
            equipmentEffects.Add(ability);
        }
        if(equipmentEffects.Count>0) m.equipmentAbilities=new Il2CppReferenceArray<AbilityData>(equipmentEffects.ToArray());
        m.maxHp=values.Hp;
        m.attack=values.Attack;
        m.defence=values.Defence;
        m.knockbackPower=c.knockback_power;
        m.knockbackResist=c.knockback_resist;
        m.criticalProbability=a.CriticalChance+EquipmentStatCalculator.Value(a.Gear,4);
        m.criticalDamageRatio=a.CritDamage+EquipmentStatCalculator.Value(a.Gear,5);
        m.attackContinuousProbability=a.Combo+EquipmentStatCalculator.Value(a.Gear,6);
        m.avoidProbability=c.avoid_probability+EquipmentStatCalculator.Value(a.Gear,7);
        // The character master defines the gauge cap. PartyMemberModel supplies
        // the independent efficiency multiplier in permille (unmodified = 100%).
        m.skillCharge=a.ChargeEfficiency+EquipmentStatCalculator.Value(a.Gear,21);
        var resist=m.resists.Table;
        for(int r=0;r<6;r++)
            resist[(ParameterType)((int)ParameterType.ResistBurnt+r)]=Resistance(a,r);
        return m;
    }

    private static long DefaultWeaponSkinId(int weaponType)
    {
        switch(weaponType)
        {
            case 1010: return 100011001L;
            case 1020: return 100012001L;
            case 1030: return 100013001L;
            case 1040: return 100014001L;
            case 1050: return 100015001L;
            case 1060: return 100016001L;
            case 1070: return 100017001L;
            case 1080: return 100018001L;
            default: throw new InvalidOperationException($"武器类型没有默认皮肤 {weaponType}");
        }
    }

    private PlayerData BuildParty()
    {
        for(int memberSlot=0;memberSlot<team.Length;memberSlot++)
        {
            var ally=team[memberSlot];
            if(ally==null) continue;
            for(int kind=0;kind<3;kind++)
            {
                var piece=ally.Gear.Piece(kind);
                if(piece.EquipmentId==0 || !EquipmentGroups.TryGetValue((kind,piece.EquipmentId),out var groups)) continue;
                foreach(var group in groups)
                {
                    int selected=piece.Affix(group.Order);
                    var affix=ResolveAffix(group.GroupNo,selected);
                    if(affix?.IsUnique==true && FindUniqueAffixConflict(memberSlot,kind,group.Order,affix,out int conflictSlot))
                        throw new InvalidOperationException($"唯一词条重复，第 {memberSlot+1} 位与第 {conflictSlot+1} 位角色不能同时使用");
                }
            }
        }
        StoryViewer.Plugin.Logger.LogInfo($"[队伍加成] buildings={bonuses.Buildings} assist={bonuses.Mode} values={string.Join("/",Enumerable.Range(0,9).Select(r=>Assist(null,r,AssistSource)))}");
        // The constructor chooses the result character. Supply the final roster up front.
        var members = new Il2CppSystem.Collections.Generic.List<PartyMemberModel>();
        for (int i = 0; i < team.Length; i++)
        {
            var a = team[i];
            if(a==null) continue;
            if ((i >= 7) != (a.Weapon == 1080)) throw new InvalidOperationException("站位错误");
            var member = BaseMember(a,i,Catalog.BaseSeeds[i]);
            member.assetId=Wardrobe[a.Character][a.Outfit].Asset;
            if (member == null || member.mCharacterId != a.Character || member.partyIndex != i ||
                member.maxHp <= 0 || member.level != a.Level || member.skillLevel != a.SkillLevel || string.IsNullOrEmpty(member.assetId))
                throw new InvalidOperationException($"第 {i + 1} 位角色 {a.Character} 无效");
            string gearSummary=string.Join(" / ",Enumerable.Range(0,3).Select(kind=>
            {
                var piece=a.Gear.Piece(kind);
                var item=piece.EquipmentId==0?null:Catalog.Equipment.SingleOrDefault(x=>x.Id==piece.EquipmentId && x.Kind==kind);
                return item==null?EquipmentKinds[kind]+"=无":$"{EquipmentKinds[kind]}={item.Name}[阶{item.Rank}/稀有{item.Rarity}]";
            }));
            string gearParams=string.Join(" / ",Enumerable.Range(0,3).Select(kind=>
            {
                var piece=a.Gear.Piece(kind);
                var item=piece.EquipmentId==0?null:Catalog.Equipment.SingleOrDefault(x=>x.Id==piece.EquipmentId && x.Kind==kind);
                return item==null?EquipmentKinds[kind]+"参数=0":$"{EquipmentStatCalculator.Name(item.UpParameterType)}={item.BasicParameter}+{piece.AddedParameter}";
            }));
            StoryViewer.Plugin.Logger.LogInfo($"[演练装备] slot={i+1} {gearSummary} 主参数={gearParams} weaponId={member.weaponId} weaponSkinId={member.weaponSkinId} equipmentEffects={member.equipmentAbilities?.Length??0}");
            StoryViewer.Plugin.Logger.LogInfo($"[演练] slot={i+1} char={a.Character} asset={member.assetId} Lv.{a.Level} skill={member.skillLevel} passives={a.Passive1}/{a.Passive2}/{a.Passive3} effects={member.charaAbilities?.Length??0} HP={member.maxHp} ATK={member.attack} DEF={member.defence} crit={member.criticalProbability} charge={member.skillCharge} resist={string.Join("/",Enumerable.Range(0,6).Select(r=>Resistance(a,r)))} mana={a.Mana} critDmg={member.criticalDamageRatio} combo={member.attackContinuousProbability} element={ElementBonus(a)}");
            members.Add(member);
        }
        // Preserve the verified stock mana list unless the user changed a slot.
        var mana = gems[0].Id == 101 && gems[1].Id == 102 && gems[2].Id == 103
            ? PlayerData.CreateFromMasterData(2, 0, 0).ManaGemDataList
            : PlayerData.CreateManaGemDataListFromMFixedParties(new Project.Master.NoaMessagePack.MFixedParties {
                id = 2, formation = 1, m_mana_gem_id_1 = gems[0].Id,
                m_mana_gem_id_2 = gems[1].Id, m_mana_gem_id_3 = gems[2].Id
            });
        if (mana == null || mana.Length != gems.Length) throw new InvalidOperationException("宝石数量异常");
        for (int i = 0; i < gems.Length; i++)
            if (mana[i] == null || mana[i].ManaGemId != gems[i].Id)
                throw new InvalidOperationException($"宝石槽 {i+1} 与选择不一致");
        var data = new PlayerData(members, mana);
        long resultId = data.ResultFeatureMCharacterId;
        if (!team.Any(a=>a?.Character==resultId))
        {
            data._ResultFeatureMCharacterId_k__BackingField = team.First(a=>a!=null).Character;
            StoryViewer.Plugin.Logger.LogWarning("[演练] 结算展示角色不在场，已改用首名出战角色");
        }
        return data;
    }
}
