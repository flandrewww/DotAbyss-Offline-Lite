using System;
using HarmonyLib;
using Project.BattleResult;
using Project.Ingame;

namespace StoryViewer;

/// <summary>只读诊断：记录暂停/伤害统计弹窗初始化结果与异常，定位半初始化导致 Loading 不退的位置。</summary>
[HarmonyPatch(typeof(PausePopup), nameof(PausePopup.Open))]
internal static class BattlePopupProbe_PauseOpen
{
    public static bool Enabled => BattleProbe.Diagnostics;

    [HarmonyPrefix]
    private static void Prefix() => Plugin.Logger?.LogInfo("[弹窗诊断] PausePopup.Open 进入");

    [HarmonyPostfix]
    private static void Postfix() => Plugin.Logger?.LogInfo("[弹窗诊断] PausePopup.Open 完成");

    [HarmonyFinalizer]
    private static Exception Finalizer(Exception __exception)
    {
        if (__exception != null)
            Plugin.Logger?.LogError("[弹窗诊断] PausePopup.Open 异常: " + __exception.GetType().FullName + ": " + __exception.Message + "\n" + __exception.StackTrace);
        return __exception;
    }
}

[HarmonyPatch(typeof(QuestResultDetailPopupController), nameof(QuestResultDetailPopupController.InitializeView))]
internal static class BattlePopupProbe_DetailController
{
    public static bool Enabled => BattleProbe.Diagnostics;

    [HarmonyPrefix]
    private static void Prefix(QuestResultDetailPopupController __instance, object[] __args)
    {
        string count = "?";
        try
        {
            var stats = __args != null && __args.Length > 0 ? __args[0] as Il2CppSystem.Collections.Generic.List<CharacterBattleStatsRecord> : null;
            count = stats == null ? "null" : stats.Count.ToString();
        }
        catch { }
        Plugin.Logger?.LogInfo("[弹窗诊断] QuestResultDetailPopupController.InitializeView 进入 records=" + count +
            " instance=" + (__instance != null));
    }

    [HarmonyPostfix]
    private static void Postfix() => Plugin.Logger?.LogInfo("[弹窗诊断] QuestResultDetailPopupController.InitializeView 完成");

    [HarmonyFinalizer]
    private static Exception Finalizer(Exception __exception)
    {
        if (__exception != null)
            Plugin.Logger?.LogError("[弹窗诊断] QuestResultDetailPopupController.InitializeView 异常: " + __exception.GetType().FullName + ": " + __exception.Message + "\n" + __exception.StackTrace);
        return __exception;
    }
}

[HarmonyPatch(typeof(QuestResultDetailPopup), nameof(QuestResultDetailPopup.InitializeView))]
internal static class BattlePopupProbe_DetailPopup
{
    public static bool Enabled => BattleProbe.Diagnostics;

    [HarmonyPrefix]
    private static void Prefix(QuestResultDetailPopup __instance, object[] __args)
    {
        string count = "?";
        try
        {
            var models = __args != null && __args.Length > 0 ? __args[0] as Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Project.ExplorationResult.CharacterBattleResultDetailsModel> : null;
            count = models == null ? "null" : models.Length.ToString();
        }
        catch { }
        Plugin.Logger?.LogInfo("[弹窗诊断] QuestResultDetailPopup.InitializeView 进入 models=" + count +
            " instance=" + (__instance != null));
    }

    [HarmonyPostfix]
    private static void Postfix() => Plugin.Logger?.LogInfo("[弹窗诊断] QuestResultDetailPopup.InitializeView 完成");

    [HarmonyFinalizer]
    private static Exception Finalizer(Exception __exception)
    {
        if (__exception != null)
            Plugin.Logger?.LogError("[弹窗诊断] QuestResultDetailPopup.InitializeView 异常: " + __exception.GetType().FullName + ": " + __exception.Message + "\n" + __exception.StackTrace);
        return __exception;
    }
}
