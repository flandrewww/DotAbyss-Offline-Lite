using System;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppSystem.Threading;
using Project.Api;
using Project.Ingame;
using Project.Ingame.BattleSceneTransitionStrategy;
using Project.Master;
using Project.Master.NoaMessagePack;
using Absf.Master.Default;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("BattlePractice")]

namespace StoryViewer;

/// <summary>
/// 首轮原生战斗直入探针（DOTABYSS_BATTLE_PROBE=1 才启用）。
/// 不经过 GAME START、主城或开始战斗 API：
/// 1. 用固定编队模板替代缺失的 UserData 编队；
/// 2. 用静态主数据生成的最小地牢 stage_detail 伪造 BattleSessionStatusResponseEntity；
/// 3. 直接调用原生 BattleSceneTransitionStrategyFactory → TransitionTask。
/// </summary>
internal static partial class BattleProbe
{
    internal static readonly bool Practice =
        Environment.GetEnvironmentVariable("DOTABYSS_BATTLE_PRACTICE") == "1";
    internal static readonly bool Enabled = Practice ||
        Environment.GetEnvironmentVariable("DOTABYSS_BATTLE_PROBE") == "1";
    internal static readonly bool PracticeDiagnostics = Practice &&
        Environment.GetEnvironmentVariable("DOTABYSS_PRACTICE_DIAG") == "1";
    internal static int PracticeMode { get; private set; }
    internal static bool IsBattle(string scene) => scene == "ExplorationBattle" || scene == "DisasterBattle";
    // "Explorarion" is the spelling in the 1.21.0 Unity scene.
    internal static bool IsResult(string scene) => scene is "ExploreResult" or "DisasterResult" or "ExplorarionNetherResult";
    internal static bool Diagnostics => Enabled && (!Practice || PracticeDiagnostics);
    internal static Action PracticeUpdate;
    internal static Action<Font> PracticeGui;
    internal static string PracticeMasterHash;
    internal static bool WaitingForTitleDialog;
    internal static bool Ready => _phase == 8;
    internal static bool Failed => _phase == 9;
    internal static PlayerData PracticeParty { get; private set; }

    internal static readonly int FixedPartyId = ReadInt("DOTABYSS_BATTLE_FIXED_PARTY", 2);

    private static int _phase;
    private static int _nextShot;
    private static float _triggeredAt;
    private static float _enteredAt;
    private static string _lastScene = "";
    private static string _triggerScene = "";
    private static MasterDataStore _mds;
    private static int _masterRowsApplied;
    private static Project.AbilityAssetDataStore _abilityStore;
    private static float _masterReadyAt;
    private static bool _battleAutoChecked;
    private static float _sceneTime;
    private static bool _sampled;
    private static Project.TextDataStore _textStore;
    private static string _lastLoadSummary = "";
    private static float _nextLoadCheck;
    private static void InspectInput(Vector2 position)
    {
        try
        {
            var es = EventSystem.current;
            var module = es?.currentInputModule;
            string line = $"[BattleUI] {_lastScene} pos={position} guard={InputGuard.BlocksGame} es={es?.name} module={module?.GetIl2CppType().Name}";
            if (es != null)
            {
                var data = new PointerEventData(es) { position = position };
                var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
                es.RaycastAll(data, hits);
                line += " hits=" + hits.Count;
                for (int i = 0; i < hits.Count && i < 5; i++)
                {
                    string path = "";
                    for (var t = hits[i].gameObject.transform; t != null; t = t.parent)
                        path = "/" + t.name + path;
                    line += " " + path;
                }
            }
            Plugin.Logger?.LogInfo(line);
        }
        catch (Exception e) { Plugin.Logger?.LogWarning("[BattleUI] " + e.Message); }
    }


    private static int ReadInt(string name, int fallback)
    {
        string raw = Environment.GetEnvironmentVariable(name);
        return int.TryParse(raw, out int value) && value > 0 ? value : fallback;
    }

    internal static void Tick()
    {
        try
        {
            float now = Time.realtimeSinceStartup;
            if (_phase == 0)
            {
                if (Practice && WaitingForTitleDialog)
                {
                    if (Diagnostics && Input.GetMouseButtonDown(0)) InspectInput(Input.mousePosition);
                    return;
                }
                if (now < 3.8f)
                    return;
                string scene = SceneManager.GetActiveScene().name;
                if (scene != "Title")
                    return;
                _phase = 1;
                _triggeredAt = now;
                _triggerScene = scene;
                AssetBootstrap.Want("战斗直入探针");
                _mds = Absf.Engine.Get<MasterDataStore>();
                Plugin.Logger?.LogInfo("[战斗探针] MasterDataStore=" + (_mds == null ? "null" : "ok"));
                if (_mds == null)
                {
                    _phase = 9;
                    return;
                }
                try
                {
                    var cached = _mds.GetCache<MChapterQuestSequences>();
                    Plugin.Logger?.LogInfo("[战斗探针] 启动时 MChapterQuestSequences 已缓存, rows=" +
                        (cached == null ? "null" : cached.Length.ToString()));
                    if (Practice) OnMasterLoaded();
                    else BuildAndTransition();
                    return;
                }
                catch (Exception cacheEx)
                {
                    Plugin.Logger?.LogInfo("[战斗探针] 启动时 MChapterQuestSequences 未缓存: " + cacheEx.Message);
                }
                try
                {
                    var loader = _mds._masterLoader;
                    if (loader == null)
                    {
                        Plugin.Logger?.LogInfo("[战斗探针] MasterDataStore._masterLoader=null，创建本地 DefaultMasterLoader<MFirstDownload>");
                        loader = new DefaultMasterLoader<MFirstDownload>();
                        _mds._masterLoader = loader;
                    }
                    var loaderType = loader.GetType();
                    var desField = AccessTools.Property(loaderType, "_isDeserialized");
                    var pendingField = AccessTools.Property(loaderType, "_pendingDeserializeBuffer");
                    var verProp = AccessTools.Property(loaderType, "Version");
                    Plugin.Logger?.LogInfo("[战斗探针] masterLoader=" + loaderType.FullName +
                        " deserialized=" + desField?.GetValue(loader) +
                        " version=" + verProp?.GetValue(loader) +
                        " pendingBytes=" + (pendingField?.GetValue(loader) == null ? "null" : "present"));
                    StartLocalMasterLoader(loader);
                }
                catch (Exception le)
                {
                    Plugin.Logger?.LogError("[战斗探针] 初始化 masterLoader 失败: " + le.GetType().Name + ": " + le.Message + "\n" + le.StackTrace);
                    _phase = 9;
                }
                return;
            }

            if (_phase != 2)
            {
                if (_phase == 5)
                {
                    if (!AssetBootstrap.Done)
                    {
                        if (!AssetBootstrap.Failed && now < _masterReadyAt + 65f) return;
                        Plugin.Logger?.LogError("[战斗探针] 资源清单未就绪，停止加载技能。请检查本机服务和 catalog。");
                        _phase = 9;
                        return;
                    }
                    _phase = 6;
                    InitializeAbilityAssetStore();
                    return;
                }
                if (_phase == 6)
                    return;
                return;
            }

            string current = SceneManager.GetActiveScene().name;
            if (current != _lastScene)
            {
                _lastScene = current;
                BattleLoadingGuard.OnScene(current);
                _sceneTime = now;
                _sampled = false;
                _lastLoadSummary = "";
                _nextLoadCheck = 0f;
                Plugin.Logger?.LogInfo("[战斗探针] 当前场景=" + current);
                if (current != _triggerScene && _enteredAt <= 0f)
                {
                    _enteredAt = now;
                    Plugin.Logger?.LogInfo("[战斗探针] 已进入非标题场景: " + current + "，触发后 " +
                        (now - _triggeredAt).ToString("F2") + "s");
                }
            }
            if (IsBattle(current) || IsResult(current))
            {
                BattleLoadingGuard.SweepCompleted();
                if (Practice)
                {
                    if (IsBattle(current)) PracticeParty = null;
                    return;
                }
                if (now >= _nextLoadCheck)
                {
                    _nextLoadCheck = now + 1f;
                    string summary = BattleLoadingGuard.Summary();
                    if (summary != _lastLoadSummary)
                    {
                        _lastLoadSummary = summary;
                        Plugin.Logger?.LogInfo("[BattleUI] 加载任务变化 " + summary);
                    }
                }
                if (Input.GetMouseButtonDown(0)) InspectInput(Input.mousePosition);
                if (!_sampled && now - _sceneTime >= 7f)
                {
                    _sampled = true;
                    InspectInput(new Vector2(Screen.width * .755f, Screen.height * .06f));
                    InspectInput(new Vector2(Screen.width * .86f, Screen.height * .06f));
                    InspectInput(new Vector2(Screen.width * .94f, Screen.height * .22f));
                    InspectInput(new Vector2(Screen.width * .94f, Screen.height * .11f));
                }
            }
            if (Practice) return;
            if (!_battleAutoChecked && now - _sceneTime >= 6f && current == "ExplorationBattle")
            {
                _battleAutoChecked = true;
                EnsureBattleAuto();
            }


            float after = _enteredAt > 0f ? now - _enteredAt : now - _triggeredAt;
            float[] marks = { 6f, 12f, 20f, 30f, 45f, 60f };
            if (_nextShot < marks.Length && after >= marks[_nextShot])
            {
                _nextShot++;
                Capture(_nextShot, current, after);
            }
        }
        catch (Exception e)
        {
            _phase = 9;
            Plugin.Logger?.LogError("[战斗探针] 异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
        }
    }


    private static void StartLocalMasterLoader(DefaultMasterLoader<MFirstDownload> loader)
    {
        try
        {
            string root = System.IO.Path.GetDirectoryName(BepInEx.Paths.GameRootPath);
            string dat = Environment.GetEnvironmentVariable("DOTABYSS_MASTER_DAT");
            if (string.IsNullOrEmpty(dat))
            {
                var local = System.IO.Path.Combine(root, "LocalData");
                using var version = System.Text.Json.JsonDocument.Parse(
                    System.IO.File.ReadAllBytes(System.IO.Path.Combine(local, "practice-version.json")));
                dat = System.IO.Path.Combine(local, "DownloadCache", version.RootElement.GetProperty("master").GetString());
            }
            if (!System.IO.File.Exists(dat))
            {
                Plugin.Logger?.LogError("[战斗探针] 本地主数据文件不存在: " + dat);
                _phase = 9;
                return;
            }
            byte[] bytes = System.IO.File.ReadAllBytes(dat);
            if (Practice && !string.Equals(PracticeMasterHash,
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("主表与 BattlePractice.dll 不匹配，请使用同一版数据重新构建演练插件。");
            Plugin.Logger?.LogInfo("[战斗探针] 读取本地主数据首包: " + dat + " bytes=" + bytes.Length);
            loader.PrepareFirstDownloadFromDiskCache(bytes, "offline-local");
            _phase = 3;
            var task = loader.DeserializeMasterDataAsync(CancellationToken.None);
            var awaiter = task.GetAwaiter();
            if (awaiter.IsCompleted)
            {
                awaiter.GetResult();
                OnMasterDeserialized(loader);
            }
            else
            {
                awaiter.OnCompleted(() =>
                {
                    try { awaiter.GetResult(); OnMasterDeserialized(loader); }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogError("[战斗探针] DeserializeMasterDataAsync 失败: " +
                            ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                        _phase = 9;
                    }
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] 本地主数据反序列化启动失败: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            _phase = 9;
        }
    }

    private static void OnMasterDeserialized(DefaultMasterLoader<MFirstDownload> loader)
    {
        try
        {
            var loaderType = loader.GetType();
            object isDes = AccessTools.Property(loaderType, "_isDeserialized")?.GetValue(loader);
            object rows = AccessTools.Property(loaderType, "_firstDownloadRowsByType")?.GetValue(loader);
            Plugin.Logger?.LogInfo("[战斗探针] 主数据首包反序列化完成: isDeserialized=" + isDes +
                " rowsType=" + (rows == null ? "null" : rows.GetType().FullName));
            _masterRowsApplied = 0;
            var action = Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<
                Il2CppSystem.Action<Il2CppSystem.Type, Il2CppSystem.Object, bool>>(
                new Action<Il2CppSystem.Type, Il2CppSystem.Object, bool>(ApplyMasterRow));
            loader.EnumerateRow(action);
            Plugin.Logger?.LogInfo("[战斗探针] EnumerateRow 完成，已应用 " + _masterRowsApplied + " 张主表缓存");
            OnMasterLoaded();
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] OnMasterDeserialized 异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            _phase = 9;
        }
    }

    private static System.Reflection.MethodInfo _applyRowMethod;

    private static void ApplyMasterRow(Il2CppSystem.Type type, Il2CppSystem.Object value, bool flag)
    {
        try
        {
            if (_applyRowMethod == null)
                _applyRowMethod = AccessTools.Method(typeof(MasterDataStore), "_DownloadFirstAsync_b__8_0");
            if (_applyRowMethod == null)
                throw new MissingMethodException("MasterDataStore._DownloadFirstAsync_b__8_0");
            _applyRowMethod.Invoke(_mds, new object[] { type, value, flag });
            _masterRowsApplied++;
        }
        catch (Exception e)
        {
            if (_masterRowsApplied < 5)
                Plugin.Logger?.LogWarning("[战斗探针] 应用主表缓存失败 type=" + type?.Name + ": " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static void OnMasterLoaded()
    {
        try
        {
            string rows = "unreadable";
            try
            {
                var seq = _mds.GetCache<MChapterQuestSequences>();
                rows = seq == null ? "null" : seq.Length.ToString();
            }
            catch (Exception e) { rows = "错误:" + e.Message; }
            Plugin.Logger?.LogInfo("[战斗探针] DownloadFirstAsync 完成，MChapterQuestSequences rows=" + rows);
            if (rows == "unreadable" || rows.StartsWith("错误") || rows == "null")
            {
                _phase = 9;
                return;
            }
            try
            {
                var seqs = _mds.GetCache<MChapterQuestSequences>();
                int matchQuest = 0;
                int matchBattle = 0;
                int matchBattleIdCol = 0;
                int matchId = 0;
                for (int i = 0; i < seqs.Length; i++)
                {
                    var s = seqs[i];
                    if (s == null) continue;
                    if (i < 5)
                        Plugin.Logger?.LogInfo("[战斗探针] seq[" + i + "] id=" + s.id + " quest=" + s.m_chapter_quest_id +
                            " seq=" + s.sequence + " battle=" + s.m_chapter_quest_battle_id + " novel=" + s.m_novel_main_id);
                    if (s.m_chapter_quest_id == BattleProbeData.QuestId) matchQuest++;
                    if (s.m_chapter_quest_battle_id == BattleProbeData.BattleId) matchBattle++;
                    if (s.m_chapter_quest_battle_id == BattleProbeData.QuestId) matchBattleIdCol++;
                    if (s.id == BattleProbeData.QuestId) matchId++;
                }
                Plugin.Logger?.LogInfo("[战斗探针] seq matches: quest_col=" + matchQuest + " battle_col=" + matchBattle +
                    " battle_col_equals_questId=" + matchBattleIdCol + " id_equals_questId=" + matchId);
            }
            catch (Exception se)
            {
                Plugin.Logger?.LogWarning("[战斗探针] 校验序列缓存失败: " + se.Message);
            }
            _phase = 5;
            _masterReadyAt = Time.realtimeSinceStartup;
            Plugin.Logger?.LogInfo("[战斗探针] 主数据缓存已就绪，等待资源自举后初始化 AbilityAssetDataStore");
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] OnMasterLoaded 异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            _phase = 9;
        }
    }

    private static void BuildAndTransition()
    {
        if (Practice)
        {
            _phase = 8; // 等待演练插件提交本次队伍和地牢
            return;
        }
        Transition(BattleProbeData.QuestId, BattleProbeData.BattleId, BattleProbeData.DungeonId,
            BattleProbeData.StageDetailJson);
    }

    internal static MCharacters[] PracticeCharacters()
    {
        var cache = _mds.GetCache<MCharacters>();
        var rows = new MCharacters[cache.Length];
        for (int i = 0; i < rows.Length; i++) rows[i] = cache[i];
        return rows;
    }

    internal static void BeginPractice(long quest, long battle, long dungeon, string stage, PlayerData party, int mode = 2, int stageType = 1)
    {
        string scene = SceneManager.GetActiveScene().name;
        if (!Practice || !(Ready && scene == "Title" || _phase == 2 && IsResult(scene)))
            throw new InvalidOperationException("当前无法开始演练");
        if (party?.PartyMembers?.Count is not (>= 1 and <= 10) || string.IsNullOrEmpty(stage))
            throw new InvalidOperationException("编队或关卡不完整");
        if (stageType is not (1 or 2)) throw new InvalidOperationException("不支持的关卡类型");
        PracticeMode = mode;
        PracticeParty = party;
        _triggeredAt = Time.realtimeSinceStartup;
        _triggerScene = scene;
        _enteredAt = 0;
        Transition(quest, battle, dungeon, stage, mode, stageType);
    }

    private static void Transition(long quest, long battle, long dungeon, string stage, int mode = 2, int stageType = 1)
    {
        try
        {
            Plugin.Logger?.LogInfo(Practice ? "[演练] 正在创建本次战斗会话" :
                $"[战斗探针] 开始构造最小会话: quest={quest} battle={battle} dungeon={dungeon} fixedParty={FixedPartyId}");
            var session = new BattleSessionStatusResponseEntity
            {
                status = 1,
                quest_type = mode, // BattleQuestType, default ChapterQuest
                // 原生战斗会话的 quest_id 对应 m_chapter_quest_battle_id（如 3012），由序列表再反查所属关卡。
                quest_id = battle,
                stage_type = stageType, // Dungeon or Disaster
                stage_detail = stage,
                party_detail = BattleProbeData.PartyDetailJson,
                session_detail = "",
                start_at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            var strategy = Practice && stageType == 2
                ? DefenceStrategy(session,dungeon)
                : Practice && mode == (int)Project.Api.BattleQuestType.Nether2
                ? DamageTrialStrategy(session,quest,dungeon)
                : BattleSceneTransitionStrategyFactory.Create(session);
            if (strategy == null)
            {
                Plugin.Logger?.LogError("[战斗探针] BattleSceneTransitionStrategyFactory.Create 返回 null");
                _phase = 9;
                return;
            }
            Plugin.Logger?.LogInfo("[战斗探针] 策略已创建: " + strategy.GetType().FullName);
            var task = strategy.TransitionTask(CancellationToken.None);
            UniTaskExtensions.Forget(task);
            Plugin.Logger?.LogInfo("[战斗探针] TransitionTask 已发起");
            _phase = 2;
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] BuildAndTransition 异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            _phase = 9;
        }
    }

    private static void InitializeAbilityAssetStore()
    {
        try
        {
            _abilityStore = Absf.Engine.Get<Project.AbilityAssetDataStore>();
            Plugin.Logger?.LogInfo("[战斗探针] AbilityAssetDataStore=" + (_abilityStore == null ? "null" : "ok") +
                " AssetBootstrapDone=" + AssetBootstrap.Done);
            if (_abilityStore == null)
            {
                InitializeTextDataStore();
                return;
            }
            var bootTask = _abilityStore.Absf_IEngineBoot_OnBootAsync(CancellationToken.None);
            var bootAwaiter = bootTask.GetAwaiter();
            if (bootAwaiter.IsCompleted)
            {
                bootAwaiter.GetResult();
                ContinueAbilityDataInit();
            }
            else
            {
                bootAwaiter.OnCompleted(() =>
                {
                    try { bootAwaiter.GetResult(); ContinueAbilityDataInit(); }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogError("[战斗探针] AbilityAssetDataStore.OnBootAsync 失败: " +
                            ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                        InitializeTextDataStore();
                    }
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] 初始化 AbilityAssetDataStore 异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            InitializeTextDataStore();
        }
    }

    private static void ContinueAbilityDataInit()
    {
        try
        {
            string state = "?";
            try
            {
                var dt = typeof(Project.AbilityAssetDataStore);
                var absField = AccessTools.Property(dt, "_abilities");
                var effectsField = AccessTools.Property(dt, "_mAbilityEffects");
                var catalogField = AccessTools.Property(dt, "_catalog");
                state = "abilities=" + (absField?.GetValue(_abilityStore) == null ? "null" : "present") +
                    " effects=" + (effectsField?.GetValue(_abilityStore) == null ? "null" : "present") +
                    " catalog=" + (catalogField?.GetValue(_abilityStore) == null ? "null" : "present");
            }
            catch { }
            Plugin.Logger?.LogInfo("[战斗探针] AbilityAssetDataStore.OnBootAsync 完成 " + state + "，开始 OnDataInitializedAsync");
            var initTask = _abilityStore.Absf_IEngineDataInitialized_OnDataInitializedAsync(CancellationToken.None);
            var initAwaiter = initTask.GetAwaiter();
            if (initAwaiter.IsCompleted)
            {
                initAwaiter.GetResult();
                Plugin.Logger?.LogInfo("[战斗探针] AbilityAssetDataStore.OnDataInitializedAsync 完成");
                InitializeTextDataStore();
            }
            else
            {
                initAwaiter.OnCompleted(() =>
                {
                    try
                    {
                        initAwaiter.GetResult();
                        Plugin.Logger?.LogInfo("[战斗探针] AbilityAssetDataStore.OnDataInitializedAsync 完成");
                        InitializeTextDataStore();
                    }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogError("[战斗探针] AbilityAssetDataStore.OnDataInitializedAsync 失败: " +
                            ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                        InitializeTextDataStore();
                    }
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] OnDataInitializedAsync 启动异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            InitializeTextDataStore();
        }
    }

    private static string TextStoreState()
    {
        try
        {
            return "builtin=" + (_textStore?.IsReadyBuiltin ?? false) +
                " external=" + (_textStore?.IsReadyExternal ?? false) +
                " rows=" + (_textStore?._textData == null ? "null" : _textStore._textData.Count.ToString());
        }
        catch (Exception e) { return "stateErr:" + e.GetType().Name + ":" + e.Message; }
    }

    private static void InitializeTextDataStore()
    {
        try
        {
            _textStore = Absf.Engine.Get<Project.TextDataStore>();
            Plugin.Logger?.LogInfo("[战斗探针] TextDataStore=" + (_textStore == null ? "null" : "ok") +
                " before " + TextStoreState() + " AssetBootstrapDone=" + AssetBootstrap.Done);
            if (_textStore == null)
            {
                _phase = 7;
                BuildAndTransition();
                return;
            }
            var bootTask = _textStore.Absf_IEngineBoot_OnBootAsync(CancellationToken.None);
            var bootAwaiter = bootTask.GetAwaiter();
            if (bootAwaiter.IsCompleted)
            {
                bootAwaiter.GetResult();
                ContinueTextDataInit();
            }
            else
            {
                bootAwaiter.OnCompleted(() =>
                {
                    try { bootAwaiter.GetResult(); }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogError("[战斗探针] TextDataStore.OnBootAsync 失败: " +
                            ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                    }
                    ContinueTextDataInit();
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] 初始化 TextDataStore 异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            _phase = 7;
            BuildAndTransition();
        }
    }

    private static void ContinueTextDataInit()
    {
        try
        {
            Plugin.Logger?.LogInfo("[战斗探针] TextDataStore.OnBootAsync 完成 " + TextStoreState() + "，开始 OnDataInitializedAsync");
            var initTask = _textStore.Absf_IEngineDataInitialized_OnDataInitializedAsync(CancellationToken.None);
            var initAwaiter = initTask.GetAwaiter();
            if (initAwaiter.IsCompleted)
            {
                initAwaiter.GetResult();
                FinishTextDataInit();
            }
            else
            {
                initAwaiter.OnCompleted(() =>
                {
                    try { initAwaiter.GetResult(); }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogError("[战斗探针] TextDataStore.OnDataInitializedAsync 失败: " +
                            ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                    }
                    FinishTextDataInit();
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] TextDataStore.OnDataInitializedAsync 启动异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            FinishTextDataInit();
        }
    }

    private static void FinishTextDataInit()
    {
        string sample = "?";
        try { sample = _textStore.Get("IngameCommon", "PausePopup.RetreatText"); }
        catch (Exception e) { sample = "ERR:" + e.Message; }
        Plugin.Logger?.LogInfo("[战斗探针] TextDataStore 初始化完成 " + TextStoreState() + " sample(RetreatText)=" + sample);
        _phase = 7;
        BuildAndTransition();
    }

    internal static void DescribePlayerData(PlayerData data)
    {
        try
        {
            var members = data?.PartyMembers;
            Plugin.Logger?.LogInfo("[战斗探针] PlayerData.PartyMembers=" + (members == null ? "null" : members.Count.ToString()));
            if (members != null)
            {
                for (int i = 0; i < members.Count; i++)
                {
                    var m = members[i];
                    if (m == null) continue;
                    Plugin.Logger?.LogInfo("[战斗编队] i=" + i + " char=" + m.mCharacterId + " asset=" + m.assetId +
                        " level=" + m.level + " index=" + m.partyIndex + " pos=" + m.partyPosition +
                        " weapon=" + m.weaponId + " hp=" + m.maxHp + " atk=" + m.attack + " def=" + m.defence);
                }
            }
            var gems = data?.ManaGemDataList;
            if (gems != null)
            {
                for (int i = 0; i < gems.Length; i++)
                {
                    var g = gems[i];
                    Plugin.Logger?.LogInfo("[战斗编队] manaGem[" + i + "] id=" + (g == null ? "null" : g.ManaGemId.ToString()));
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogWarning("[战斗探针] 编队描述失败: " + e.GetType().Name + ": " + e.Message);
        }
    }

    internal static void EnsureBattleAuto()
    {
        try
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Project.Ingame.BottomRightView>());
            Project.Ingame.BottomRightView view = null;
            if (all != null)
            {
                foreach (var obj in all)
                {
                    var v = obj.TryCast<Project.Ingame.BottomRightView>();
                    if (v != null && v.gameObject != null && v.gameObject.scene.IsValid() && v.gameObject.activeInHierarchy)
                    {
                        view = v;
                        break;
                    }
                }
            }
            if (view == null)
            {
                Plugin.Logger?.LogWarning("[战斗探针] 未找到 BottomRightView，无法确认 AUTO 状态");
                return;
            }
            bool before = false;
            try { before = view._isAuto != null && view._isAuto.Value; } catch { }
            Plugin.Logger?.LogInfo("[战斗探针] BottomRightView AUTO 初始状态=" + before);
            if (!before && Environment.GetEnvironmentVariable("DOTABYSS_BATTLE_NO_AUTO") != "1")
            {
                view.OnClickAuto(true);
                bool after = false;
                try { after = view._isAuto != null && view._isAuto.Value; } catch { }
                Plugin.Logger?.LogInfo("[战斗探针] 已调用 OnClickAuto(true)，AUTO 状态=" + after);
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogWarning("[战斗探针] 检查/开启 AUTO 失败: " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static void Capture(int index, string scene, float after)
    {
        try
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null)
            {
                Plugin.Logger?.LogWarning("[战斗探针] 截图" + index + "返回空纹理");
                return;
            }
            byte[] png = ImageConversion.EncodeToPNG(tex);
            UnityEngine.Object.Destroy(tex);
            string dir = System.IO.Path.Combine(BepInEx.Paths.PluginPath, "StoryViewer", "shots");
            System.IO.Directory.CreateDirectory(dir);
            string file = System.IO.Path.Combine(dir, "battle-probe-3012-" + index + ".png");
            if (png != null && png.Length > 0)
                System.IO.File.WriteAllBytes(file, png);
            Plugin.Logger?.LogInfo("[战斗探针] 截图" + index + " scene=" + scene + " after=" + after.ToString("F1") +
                "s bytes=" + (png?.Length ?? 0) + " file=" + file);
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogWarning("[战斗探针] 截图" + index + "失败: " + e.GetType().Name + ": " + e.Message);
        }
    }
}

/// <summary>
/// 第一轮先用现成的 55 条 m_fixed_parties 模板代替本地 UserData 编队。
/// 正式编队接入后，将在这里按“角色 + 等级 + 武器/防具/饰品”构造 PlayerData。
/// </summary>
[HarmonyPatch]
internal static class BattleProbePlayerDataPatch
{
    public static bool Enabled => BattleProbe.Enabled;

    [HarmonyTargetMethod]
    private static System.Reflection.MethodBase Target() =>
        AccessTools.Method(typeof(PlayerData), nameof(PlayerData.CreateFromUserData),
            new[] { typeof(int), typeof(long), typeof(long) });

    [HarmonyPrefix]
    private static bool Prefix(int partyNo, long mAllyId1, long mAllyId2, ref PlayerData __result)
    {
        if (!BattleProbe.Enabled)
            return true;
        if (BattleProbe.Practice)
        {
            var party = BattleProbe.PracticeParty;
            if (party == null) return true;
            __result = party;
            Plugin.Logger.LogInfo("[演练] 原生战斗已获取自定义队伍");
            return false;
        }
        try
        {
            Plugin.Logger?.LogInfo("[战斗探针] 拦截 PlayerData.CreateFromUserData partyNo=" + partyNo +
                " -> CreateFromMasterData fixedParty=" + BattleProbe.FixedPartyId);
            var data = PlayerData.CreateFromMasterData(BattleProbe.FixedPartyId, mAllyId1, mAllyId2);
            if (data == null)
            {
                Plugin.Logger?.LogWarning("[战斗探针] CreateFromMasterData 返回 null，回退原生");
                return true;
            }
            BattleProbe.DescribePlayerData(data);
            __result = data;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogError("[战斗探针] 固定编队构造异常: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            return true;
        }
    }
}
