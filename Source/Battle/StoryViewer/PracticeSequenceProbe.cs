using System;
using HarmonyLib;
using Project.Ingame.Disaster.Sequences;
using Project.Ingame.Disaster.Sequences.Intro;
using Project.Ingame.Disaster.Sequences.Battle;

namespace StoryViewer;

internal static class PracticeSeqLog
{
    internal static void Log(string s)
    {
        if (BattleProbe.PracticeDiagnostics) Plugin.Logger?.LogInfo("[迎击序列] " + s);
    }
    internal static Exception Err(string name, Exception ex)
    {
        if (ex != null && BattleProbe.PracticeDiagnostics)
            Plugin.Logger?.LogError("[迎击序列] " + name + " 异常: " + ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace);
        return ex;
    }
}

[HarmonyPatch(typeof(InitializeSequence), nameof(InitializeSequence.OnStart))]
internal static class PracticeSeq_InitStart
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("InitializeSequence.OnStart");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("InitializeSequence.OnStart", __exception);
}

[HarmonyPatch(typeof(InitializeSequence), nameof(InitializeSequence.OnUpdate))]
internal static class PracticeSeq_InitUpdate
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    private static int _n;
    [HarmonyPrefix] private static void Prefix() { if (_n++ % 30 == 0) PracticeSeqLog.Log("InitializeSequence.OnUpdate #" + _n); }
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("InitializeSequence.OnUpdate", __exception);
}

[HarmonyPatch(typeof(InitializeSequence), "Initialized")]
internal static class PracticeSeq_Initialized
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("InitializeSequence.Initialized");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("InitializeSequence.Initialized", __exception);
}

[HarmonyPatch(typeof(IntroSequence), nameof(IntroSequence.OnStart))]
internal static class PracticeSeq_IntroStart
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("IntroSequence.OnStart");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("IntroSequence.OnStart", __exception);
}

[HarmonyPatch(typeof(IntroSequence), "NextPlan")]
internal static class PracticeSeq_IntroNext
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix(IntroSequence __instance) => PracticeSeqLog.Log("IntroSequence.NextPlan current=" + (__instance.CurrentSequence == null ? "null" : __instance.CurrentSequence.GetType().Name));
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("IntroSequence.NextPlan", __exception);
}

[HarmonyPatch(typeof(IntroSequence), nameof(IntroSequence.OnUpdate))]
internal static class PracticeSeq_IntroUpdate
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    private static int _n;
    [HarmonyPrefix] private static void Prefix() { if (_n++ % 30 == 0) PracticeSeqLog.Log("IntroSequence.OnUpdate #" + _n); }
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("IntroSequence.OnUpdate", __exception);
}

[HarmonyPatch(typeof(Project.Ingame.Disaster.Sequences.Intro.InitState), nameof(Project.Ingame.Disaster.Sequences.Intro.InitState.OnStart))]
internal static class PracticeSeq_IntroInitStart
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("Intro.InitState.OnStart");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("Intro.InitState.OnStart", __exception);
}

[HarmonyPatch(typeof(Project.Ingame.Disaster.Sequences.Intro.InitState), "InitBoss")]
internal static class PracticeSeq_IntroInitBoss
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("Intro.InitState.InitBoss");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("Intro.InitState.InitBoss", __exception);
}

[HarmonyPatch(typeof(Project.Ingame.Disaster.Sequences.Intro.InitState), "InitEnemies")]
internal static class PracticeSeq_IntroInitEnemies
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("Intro.InitState.InitEnemies");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("Intro.InitState.InitEnemies", __exception);
}

[HarmonyPatch(typeof(Project.Ingame.Disaster.Sequences.Intro.MoveEnterState), nameof(Project.Ingame.Disaster.Sequences.Intro.MoveEnterState.OnStart))]
internal static class PracticeSeq_MoveEnter
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("Intro.MoveEnterState.OnStart");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("Intro.MoveEnterState.OnStart", __exception);
}

[HarmonyPatch(typeof(BattleSequence), nameof(BattleSequence.OnStart))]
internal static class PracticeSeq_BattleStart
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("BattleSequence.OnStart");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("BattleSequence.OnStart", __exception);
}

[HarmonyPatch(typeof(BattleSequence), "ToRunningState")]
internal static class PracticeSeq_BattleRunning
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("BattleSequence.ToRunningState");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("BattleSequence.ToRunningState", __exception);
}

[HarmonyPatch(typeof(Project.Ingame.Disaster.Sequences.Battle.RunningState), nameof(Project.Ingame.Disaster.Sequences.Battle.RunningState.OnStart))]
internal static class PracticeSeq_RunningStart
{
    public static bool Enabled => BattleProbe.PracticeDiagnostics;
    [HarmonyPrefix] private static void Prefix() => PracticeSeqLog.Log("Battle.RunningState.OnStart");
    [HarmonyFinalizer] private static Exception Fin(Exception __exception) => PracticeSeqLog.Err("Battle.RunningState.OnStart", __exception);
}
