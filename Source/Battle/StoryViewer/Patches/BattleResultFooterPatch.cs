using HarmonyLib;
using Project.Outgame;
using UnityEngine.SceneManagement;

namespace StoryViewer.Patches;

// 直入没有经过主城底栏的 InitializeView。仅跳过未初始化的底栏选中状态刷新。
[HarmonyPatch(typeof(GlobalFooterViewController), nameof(GlobalFooterViewController.UpdateCurrentScene))]
internal static class BattleResultFooterPatch
{
    public static bool Enabled => BattleProbe.Enabled;

    [HarmonyPrefix]
    private static bool Prefix(GlobalFooterViewController __instance)
    {
        if (!BattleProbe.IsResult(SceneManager.GetActiveScene().name) ||
            (__instance._sceneManager != null && __instance._footerButtons != null))
            return true;

        Plugin.Logger.LogInfo("[战斗探针] 结算页跳过未初始化的底栏刷新");
        return false;
    }
}
