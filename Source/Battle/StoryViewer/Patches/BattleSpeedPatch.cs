using HarmonyLib;
using Project;

namespace StoryViewer.Patches;

// 离线偏好缺失时，通用空字节兜底可能把已保存的探索倍速读成 Zero。
// 只校验读出的初始偏好，保留游戏内的暂停和演出时停。
[HarmonyPatch(typeof(AppPrefsDataStore), nameof(AppPrefsDataStore.GetIngameSpeedNormal))]
internal static class BattleSpeedPatch
{
    public static bool Enabled => BattleProbe.Enabled;

    internal static GameSpeedType ValidSpeed(GameSpeedType saved) =>
        saved is GameSpeedType.Normal or GameSpeedType.Double or GameSpeedType.Triple
            ? saved : GameSpeedType.Normal;

    [HarmonyPostfix]
    private static void Postfix(ref GameSpeedType __result)
    {
        var saved = __result;
        __result = ValidSpeed(saved);
        Plugin.Logger.LogInfo($"[战斗探针] 探索倍速 saved={saved} effective={__result}");
    }
}

// 迎击和探索分别读取偏好。只修复读出的非法初始倍速，不写存档或改动运行中的时钟。
[HarmonyPatch(typeof(AppPrefsDataStore), nameof(AppPrefsDataStore.GetIngameSpeedDisaster))]
internal static class PracticeDefenceSpeedPatch
{
    public static bool Enabled => BattleProbe.Practice;

    [HarmonyPostfix]
    private static void Postfix(ref GameSpeedType __result)
    {
        var saved = __result;
        __result = BattleSpeedPatch.ValidSpeed(saved);
        Plugin.Logger.LogInfo($"[演练] 迎击倍速 saved={saved} effective={__result}");
    }
}
