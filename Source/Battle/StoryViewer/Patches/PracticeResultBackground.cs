using HarmonyLib;
using Project.BattleResult;

namespace StoryViewer.Patches;

// Offline event bundles may be absent. Avoid entering the download-confirm-retry
// loop at all. Leave the result model, stats and animations to the game.
[HarmonyPatch(typeof(SpeedRunEventQuestBattleResultViewController._LoadBgAsync_d__33), "MoveNext")]
internal static class SpeedRunPracticeBackground
{
    public static bool Enabled => BattleProbe.Practice;

    [HarmonyPrefix]
    private static bool Prefix(SpeedRunEventQuestBattleResultViewController._LoadBgAsync_d__33 __instance)
    {
        if (__instance.__1__state != -1) return true;
        __instance.__4__this._defaultBg?.SetActive(true);
        __instance.__1__state = -2;
        __instance.__t__builder.SetResult();
        Plugin.Logger.LogInfo("[演练] 竞速结算使用内置背景");
        return false;
    }
}

[HarmonyPatch(typeof(OthersBattleResultViewController._LoadBgAsync_d__41), "MoveNext")]
internal static class EventPracticeBackground
{
    public static bool Enabled => BattleProbe.Practice;

    [HarmonyPrefix]
    private static bool Prefix(OthersBattleResultViewController._LoadBgAsync_d__41 __instance)
    {
        if (BattleProbe.PracticeMode < 100 && BattleProbe.PracticeMode != 8) return true;
        if (__instance.__1__state != -1) return true;
        __instance.__4__this._defaultBg?.SetActive(true);
        __instance.__1__state = -2;
        __instance.__t__builder.SetResult();
        Plugin.Logger.LogInfo("[演练] 活动结算使用内置背景");
        return false;
    }
}
