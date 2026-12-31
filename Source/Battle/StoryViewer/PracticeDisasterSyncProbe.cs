using System;
using System.Reflection;
using HarmonyLib;
using Project.Ingame.Disaster;
using Project.Ingame;
using Project.Ingame.Disaster.Sequences;
using Project.Sequences.Arbor;

namespace StoryViewer;

internal static class PracticeSyncLog
{
    internal static void Enter(string name)
    {
        if (BattleProbe.PracticeDiagnostics) Plugin.Logger?.LogInfo("[迎击同步] " + name);
    }
    internal static Exception Error(string name, Exception ex)
    {
        if (ex != null && BattleProbe.PracticeDiagnostics)
            Plugin.Logger?.LogError("[迎击同步] " + name + " 异常: " + ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace);
        return ex;
    }
}

[HarmonyPatch]
internal static class PracticeSync_SetParam
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyTargetMethod] private static MethodBase Target() => AccessTools.Method(typeof(DisasterService), "SetParam");
    [HarmonyPrefix] private static void Prefix() => PracticeSyncLog.Enter("DisasterService.SetParam");
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("DisasterService.SetParam", __exception);
}

[HarmonyPatch]
internal static class PracticeSync_StageDetailInit
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyTargetMethod] private static MethodBase Target() =>
        AccessTools.Method(typeof(StageDetailData), "Initialize", new[] { typeof(Project.Api.BattleSessionStatusResponseEntity) });
    [HarmonyPrefix] private static void Prefix(Project.Api.BattleSessionStatusResponseEntity __0)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        string info = "null";
        try { if (__0 != null) info = "quest_type=" + __0.quest_type + " quest_id=" + __0.quest_id + " stage_type=" + __0.stage_type + " status=" + __0.status; } catch { }
        Plugin.Logger?.LogInfo("[迎击同步] StageDetailData.Initialize session=" + info);
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("StageDetailData.Initialize", __exception);
}

[HarmonyPatch]
internal static class PracticeSync_StartTimer
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyTargetMethod] private static MethodBase Target() => AccessTools.Method(typeof(DisasterGameTime), "StartTimer");
    [HarmonyPrefix] private static void Prefix() => PracticeSyncLog.Enter("DisasterGameTime.StartTimer");
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("DisasterGameTime.StartTimer", __exception);
}

[HarmonyPatch(typeof(DisasterGameTime), nameof(DisasterGameTime.Setup))]
internal static class PracticeSync_GameTimeSetup
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(DisasterGameTime __instance)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        Plugin.Logger?.LogInfo("[迎击同步] DisasterGameTime.Setup 进入 before battleGameTime=" +
            (__instance._battleGameTime == null ? "null" : "present"));
    }
    [HarmonyPostfix] private static void Postfix(DisasterGameTime __instance)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        string dt = "?"; try { dt = __instance.DeltaTime.ToString("F5"); } catch (Exception e) { dt = "err:" + e.GetType().Name; }
        Plugin.Logger?.LogInfo("[迎击同步] DisasterGameTime.Setup 返回 battleGameTime=" +
            (__instance._battleGameTime == null ? "null" : "present") + " DeltaTime=" + dt);
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("DisasterGameTime.Setup", __exception);
}

[HarmonyPatch(typeof(BattleGameTimeBase), nameof(BattleGameTimeBase.Initialize))]
internal static class PracticeSync_GameTimeInitialize
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(BattleGameTimeBase __instance)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        string gt = "null"; try { gt = __instance._gameTime == null ? "null" : __instance._gameTime.GetType().Name; } catch { }
        string lc = "null"; try { lc = __instance._loopContext == null ? "null" : "present"; } catch { }
        Plugin.Logger?.LogInfo("[迎击同步] " + __instance.GetType().Name + ".Initialize gameTime=" + gt + " loopContext=" + lc +
            " delta=" + __instance._deltaTime.ToString("F5") + " unscaled=" + __instance._unscaledDeltaTime.ToString("F5") +
            " pause=" + (__instance._pause == null ? "null" : __instance._pause.IsPause.ToString()));
    }
    [HarmonyPostfix]
    private static void Postfix(BattleGameTimeBase __instance)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        Plugin.Logger?.LogInfo("[迎击同步] " + __instance.GetType().Name + ".Initialize 返回 delta=" + __instance._deltaTime.ToString("F5") +
            " unscaled=" + __instance._unscaledDeltaTime.ToString("F5"));
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("BattleGameTimeBase.Initialize", __exception);
}

[HarmonyPatch(typeof(DisasterScene), "InitializeServiceLocator")]
internal static class PracticeSync_InitServiceLocator
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(DisasterScene __instance) => Plugin.Logger?.LogInfo("[迎击同步] DisasterScene.InitializeServiceLocator 进入");
    [HarmonyPostfix] private static void Postfix(DisasterScene __instance) => Plugin.Logger?.LogInfo("[迎击同步] DisasterScene.InitializeServiceLocator 返回");
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("DisasterScene.InitializeServiceLocator", __exception);
}

[HarmonyPatch(typeof(DisasterGameTime), "InitTimeScaleParameter")]
internal static class PracticeSync_DisasterInitScale
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPostfix]
    private static void Postfix(DisasterGameTime __instance)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        string s = "";
        for (int ti = 0; ti < 12; ti++)
        {
            try { s += ti + ":" + __instance.GetTimeScale((BattleGameTimeBase.TimeScaleType)ti).ToString("F3") + " "; } catch { }
        }
        Plugin.Logger?.LogInfo("[迎击同步] DisasterGameTime.InitTimeScaleParameter 返回 scales[" + s + "]");
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("DisasterGameTime.InitTimeScaleParameter", __exception);
}

[HarmonyPatch]
internal static class PracticeSync_ChangeSequence
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyTargetMethod] private static MethodBase Target() => AccessTools.Method(typeof(DisasterSequenceManager), "ChangeSequenceTo");
    [HarmonyPrefix] private static void Prefix(int __0)
    {
        if (BattleProbe.PracticeDiagnostics) Plugin.Logger?.LogInfo("[迎击同步] DisasterSequenceManager.ChangeSequenceTo id=" + __0);
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeSyncLog.Error("DisasterSequenceManager.ChangeSequenceTo", __exception);
}

[HarmonyPatch]
internal static class PracticeSync_NotifyFinish
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyTargetMethod] private static MethodBase Target() => AccessTools.Method(typeof(DisasterService), "NotifyBattleFinish");
    [HarmonyPrefix] private static void Prefix() => PracticeSyncLog.Enter("DisasterService.NotifyBattleFinish");
}

internal static class PracticeMovingLog
{
    internal static string Counter(MovingSetPosition m)
    {
        try { return m == null || m._movedEventCounter == null || m._movedEventCounter.Count == null ? "null" : m._movedEventCounter.Count.Value.ToString(); }
        catch (Exception e) { return "err:" + e.GetType().Name; }
    }
    internal static void Log(string s)
    {
        if (BattleProbe.PracticeDiagnostics) Plugin.Logger?.LogInfo("[迎击入场] " + s);
    }
    internal static Exception Err(string name, Exception ex)
    {
        if (ex != null && BattleProbe.PracticeDiagnostics)
            Plugin.Logger?.LogError("[迎击入场] " + name + " 异常: " + ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace);
        return ex;
    }
}

[HarmonyPatch(typeof(MovingSetPosition), nameof(MovingSetPosition.OnStart))]
internal static class PracticeMoving_OnStart
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix]
    private static void Prefix(MovingSetPosition __instance, MovingSetPosition.Param __0)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        string p = "null";
        try { if (__0 != null) p = "dest=" + __0.DestinationPos + " follow=" + __0.IsFollowTopChara + " speed=" + __0.SpeedRate + " clamp=" + (__0.ClampAreaLogic == null ? "null" : "present"); } catch { }
        PracticeMovingLog.Log("OnStart " + p + " counterBefore=" + PracticeMovingLog.Counter(__instance));
    }
    [HarmonyPostfix]
    private static void Postfix(MovingSetPosition __instance) => PracticeMovingLog.Log("OnStart 返回 counterAfter=" + PracticeMovingLog.Counter(__instance));
    [HarmonyFinalizer]
    private static Exception Finalizer(Exception __exception) => PracticeMovingLog.Err("MovingSetPosition.OnStart", __exception);
}

[HarmonyPatch(typeof(MovingSetPosition), "SetAdventuresMoveAI")]
internal static class PracticeMoving_Adventurers
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(MovingSetPosition __instance, UnityEngine.Vector3 __0) => PracticeMovingLog.Log("SetAdventuresMoveAI pos=" + __0 + " counterBefore=" + PracticeMovingLog.Counter(__instance));
    [HarmonyPostfix] private static void Postfix(MovingSetPosition __instance) => PracticeMovingLog.Log("SetAdventuresMoveAI 返回 counterAfter=" + PracticeMovingLog.Counter(__instance));
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeMovingLog.Err("SetAdventuresMoveAI", __exception);
}

[HarmonyPatch(typeof(MovingSetPosition), "SetSupportersMoveAI")]
internal static class PracticeMoving_Supporters
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(MovingSetPosition __instance, UnityEngine.Vector3 __0) => PracticeMovingLog.Log("SetSupportersMoveAI pos=" + __0 + " counterBefore=" + PracticeMovingLog.Counter(__instance));
    [HarmonyPostfix] private static void Postfix(MovingSetPosition __instance) => PracticeMovingLog.Log("SetSupportersMoveAI 返回 counterAfter=" + PracticeMovingLog.Counter(__instance));
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeMovingLog.Err("SetSupportersMoveAI", __exception);
}

[HarmonyPatch(typeof(MovingSetPosition), nameof(MovingSetPosition.OnEvent))]
internal static class PracticeMoving_OnEvent
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    private static int _n;
    [HarmonyPrefix]
    private static void Prefix(MovingSetPosition __instance, SequenceEventBase __0)
    {
        if (!BattleProbe.PracticeDiagnostics || _n++ > 100) return;
        string t = "null";
        try { if (__0 != null) t = __0.GetType().Name; } catch { }
        PracticeMovingLog.Log("OnEvent #" + _n + " type=" + t + " counterBefore=" + PracticeMovingLog.Counter(__instance));
    }
    [HarmonyPostfix] private static void Postfix(MovingSetPosition __instance) { if (_n <= 100) PracticeMovingLog.Log("OnEvent 返回 counterAfter=" + PracticeMovingLog.Counter(__instance)); }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeMovingLog.Err("MovingSetPosition.OnEvent", __exception);
}

[HarmonyPatch(typeof(MovingSetPosition), nameof(MovingSetPosition.OnTerminate))]
internal static class PracticeMoving_OnTerminate
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(MovingSetPosition __instance) => PracticeMovingLog.Log("OnTerminate counter=" + PracticeMovingLog.Counter(__instance));
}

[HarmonyPatch(typeof(MovingSetupAI), nameof(MovingSetupAI.SetParameter))]
internal static class PracticeMovingAI_SetParam
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(Project.Ingame.IAIParameterBase __0)
    {
        if (!BattleProbe.PracticeDiagnostics) return;
        string t = "null"; try { if (__0 != null) t = __0.GetType().Name; } catch { }
        PracticeMovingLog.Log("MovingSetupAI.SetParameter " + t);
    }
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeMovingLog.Err("MovingSetupAI.SetParameter", __exception);
}

[HarmonyPatch(typeof(MovingSetupAI), nameof(MovingSetupAI.OnAIStart))]
internal static class PracticeMovingAI_Start
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeMovingLog.Log("MovingSetupAI.OnAIStart");
    [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) => PracticeMovingLog.Err("MovingSetupAI.OnAIStart", __exception);
}

[HarmonyPatch(typeof(MovingSetupAI), nameof(MovingSetupAI.OnAIUpdate))]
internal static class PracticeMovingAI_Update
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    private static int _n;
    private static int _detail;
    [HarmonyPrefix]
    private static void Prefix(MovingSetupAI __instance)
    {
        _n++;
        if (_detail < 16)
        {
            _detail++;
            string dt = "?"; try { dt = __instance.DeltaTime.ToString("F5"); } catch (Exception e) { dt = "err:" + e.GetType().Name; }
            string tm = "?"; string dur = "?"; string st = "?";
            try { tm = __instance._animTimer.ToString("F4"); dur = __instance._animDuration.ToString("F4"); st = __instance._state.ToString(); } catch { }
            string bt = "null"; try { bt = __instance._battleGameTime == null ? "null" : __instance._battleGameTime.GetType().Name; } catch { }
            string ctlInfo = "";
            try
            {
                var ctl = __instance._battleGameTime == null ? null : __instance._battleGameTime.TryCast<Project.Ingame.Units.Components.BattleGameTimeController>();
                if (ctl != null)
                {
                    string cur = ctl._currentGameTime == null ? "null" : "present";
                    string self = ctl._selfGameTime == null ? "null" : "present";
                    string parent = ctl._parentGameTime == null ? "null" : "present";
                    string sys = ctl._systemGameTime == null ? "null" : "present";
                    string uniq = ctl._uniqueGameTimeContainer == null ? "null" : "present";
                    string curDelta = "?"; string curDt = "?"; string curGame = "?";
                    if (ctl._currentGameTime != null)
                    {
                        var cb = ctl._currentGameTime.TryCast<BattleGameTimeBase>();
                        if (cb != null)
                        {
                            curDelta = cb._deltaTime.ToString("F5"); curDt = cb._unscaledDeltaTime.ToString("F5");
                            string loopScale = "null"; try { loopScale = cb._loopContext == null ? "null" : cb._loopContext.DeltaTimeScale.ToString("F4"); } catch { }
                            string pause = "null"; try { pause = cb._pause == null ? "null" : cb._pause.IsPause.ToString(); } catch { }
                            string game = "null"; try { game = cb._gameTime == null ? "null" : "present"; } catch { }
                            string actual = "?"; try { actual = cb.GetDeltaTime().ToString("F5"); } catch (Exception e) { actual = "err:" + e.GetType().Name; }
                            string sysScale = "?"; try { sysScale = cb.GetSystemTimeScale().ToString("F4"); } catch (Exception e) { sysScale = "err:" + e.GetType().Name; }
                            string sysNoSolo = "?"; try { sysNoSolo = cb.GetSystemTimeScaleWithoutSolo().ToString("F4"); } catch (Exception e) { sysNoSolo = "err:" + e.GetType().Name; }
                            string timeScale = "?"; try { timeScale = cb.GetTimeScale().ToString("F4"); } catch (Exception e) { timeScale = "err:" + e.GetType().Name; }
                            string scales = "";
                            try
                            {
                                for (int ti = 0; ti < 12; ti++)
                                {
                                    try { scales += ti + ":" + cb.GetTimeScale((BattleGameTimeBase.TimeScaleType)ti).ToString("F3") + " "; } catch { }
                                }
                            }
                            catch { }
                            string gmInfo = "null";
                            try
                            {
                                var gm = cb._gameTime == null ? null : cb._gameTime.TryCast<Project.GameTimeManager>();
                                if (gm != null) gmInfo = "mode=" + gm._gameMode + ",delta=" + gm._currentDeltaTime.ToString("F5") + ",unscaled=" + gm._currentUnscaledDeltaTime.ToString("F5") + ",scale=" + gm._timeScale.ToString("F4");
                                else if (cb._gameTime != null) gmInfo = "other:" + cb._gameTime.GetType().Name;
                            }
                            catch (Exception e) { gmInfo = "err:" + e.GetType().Name; }
                            curGame = "loop=" + loopScale + " pause=" + pause + " game=" + game + " sysScale=" + sysScale + " sysNoSolo=" + sysNoSolo +
                                " timeScale=" + timeScale + " scales[" + scales + "] actualDelta=" + actual + " gm=" + gmInfo;
                        }
                        else curDelta = "notBase:" + ctl._currentGameTime.GetType().Name;
                    }
                    bool curIsSelf = false; try { curIsSelf = ctl._currentGameTime != null && ctl._selfGameTime != null && ctl._currentGameTime.Pointer == ctl._selfGameTime.Pointer; } catch { }
                    string queue = ""; try { if (ctl._searchTargetQueue != null) { queue = "n=" + ctl._searchTargetQueue.Count + ":"; for (int qi = 0; qi < ctl._searchTargetQueue.Count && qi < 8; qi++) queue += ctl._searchTargetQueue[qi] + ","; } } catch (Exception e) { queue = "err:" + e.GetType().Name; }
                    string inst = "null"; try { inst = ctl._instanceInfo == null ? "null" : ctl._instanceInfo.GetType().Name; } catch { }
                    string uniqTimes = "";
                    try
                    {
                        var uc = ctl._uniqueGameTimeContainer;
                        if (uc != null)
                        {
                            for (int ui = 0; ui < 10; ui++)
                            {
                                try
                                {
                                    var ug = uc.Get((Project.Ingame.UniqueGameTimeContainer.UniqueType)ui);
                                    if (ug == null) continue;
                                    var ub = ug.TryCast<BattleGameTimeBase>();
                                    if (ub != null) uniqTimes += ui + ":scale=" + ub.GetSystemTimeScale().ToString("F3") + ",delta=" + ub.GetDeltaTime().ToString("F4") + " ";
                                    else uniqTimes += ui + ":" + ug.GetType().Name + " ";
                                }
                                catch { }
                            }
                        }
                    }
                    catch (Exception e) { uniqTimes = "err:" + e.GetType().Name; }
                    ctlInfo = " ctl[current=" + cur + " self=" + self + " parent=" + parent + " system=" + sys + " uniq=" + uniq + " curIsSelf=" + curIsSelf + " queue[" + queue + "] instanceInfo=" + inst +
                        " uniqTimes[" + uniqTimes + "]" +
                        " curDelta=" + curDelta + " curUnscaled=" + curDt + " curInfo=" + curGame + "]";
                }
            }
            catch (Exception e) { ctlInfo = " ctlErr=" + e.GetType().Name + ":" + e.Message; }
            PracticeMovingLog.Log("Update#" + _n + " state=" + st + " timer=" + tm + "/" + dur + " DeltaTime=" + dt + " time=" + bt + ctlInfo);
        }
    }
}

[HarmonyPatch(typeof(MovingSetupAI), "OnReached")]
internal static class PracticeMovingAI_Reached
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeMovingLog.Log("MovingSetupAI.OnReached");
}

[HarmonyPatch(typeof(CharacterAIController), "UpdateCurrentAI")]
internal static class PracticeMovingAI_ControllerUpdate
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    private static int _n;
    [HarmonyPrefix] private static void Prefix(CharacterAIController __instance)
    {
        if (_n++ % 120 != 0) return;
        string cur = "null"; try { cur = __instance._currentAI == null ? "null" : __instance._currentAI.GetType().Name; } catch { }
        string next = "null"; try { next = __instance._nextAI == null ? "null" : __instance._nextAI.GetType().Name; } catch { }
        PracticeMovingLog.Log("AIController.UpdateCurrentAI #" + _n + " cur=" + cur + " next=" + next);
    }
}

[HarmonyPatch(typeof(CharacterAIController), "ChangeToNextAI")]
internal static class PracticeMovingAI_ControllerChange
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(CharacterAIController __instance)
    {
        string next = "null"; try { next = __instance._nextAI == null ? "null" : __instance._nextAI.GetType().Name; } catch { }
        PracticeMovingLog.Log("AIController.ChangeToNextAI next=" + next);
    }
}
