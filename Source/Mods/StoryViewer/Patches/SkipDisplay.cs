using HarmonyLib;
using Project.Novel;
using System;

namespace StoryViewer.Patches;

[HarmonyPatch(typeof(NovelSkipPopup), nameof(NovelSkipPopup.Initialize))]
internal static class SkipDisplay
{
    internal static StoryEntry Current;
    internal static bool Pending;
    public static bool Enabled => Plugin.OfflineApi.Value;
    [HarmonyPrefix]
    private static void Fill(NovelSkipPopup.Model __0)
    {
        try
        {
            if (Current == null || __0 == null) return;
            __0.title = Current.DisplayTitle;
            if (!string.IsNullOrWhiteSpace(Current.dz)) __0.text = Current.dz;
            Plugin.Logger.LogInfo($"[跳过弹窗] {Current.k} 正文长度={__0.text?.Length}");
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"[跳过弹窗] {ex.Message}"); }
    }
}

[HarmonyPatch(typeof(TopScene), nameof(TopScene.OnSkipExec))]
internal static class TrackSegmentSkip
{
    public static bool Enabled => Plugin.OfflineApi.Value;
    [HarmonyPostfix]
    private static void Mark() => SkipDisplay.Pending = SkipDisplay.Current != null;
}

[HarmonyPatch(typeof(NovelViewMessageWindow), nameof(NovelViewMessageWindow.OnNotice))]
internal static class RestoreSegmentSkip
{
    public static bool Enabled => Plugin.OfflineApi.Value;
    [HarmonyPostfix]
    private static void Restore()
    {
        if (!SkipDisplay.Pending) return;
        try
        {
            var scene = ViewerBehaviour.FindLiveTopScene();
            if (scene == null || scene._isEnd || !scene.gameObject.activeInHierarchy) return;
            var view = scene._topView;
            var button = view?._buttonSkip;
            if (button == null || !button.gameObject.activeInHierarchy) return;
            SkipDisplay.Pending = false;
            Plugin.Logger.LogInfo($"[跳过恢复] menu={view._isButtonEnable} interactable={button.interactable}");
            if (!view._isButtonEnable) view._isButtonEnable = true;
            if (!button.interactable) button.interactable = true;
        }
        catch (Exception ex) { SkipDisplay.Pending = false; Plugin.Logger.LogWarning($"[跳过恢复] {ex.Message}"); }
    }
}
