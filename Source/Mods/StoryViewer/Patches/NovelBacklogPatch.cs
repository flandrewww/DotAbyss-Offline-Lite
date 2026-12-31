using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Project;
using Project.Novel;
using UnityEngine.SceneManagement;

namespace StoryViewer.Patches;

/// <summary>
/// 离线剧情里菜单和会话记录的点击流在首次点击后停止派发。
/// 只更换这三个按钮的事件来源，保留游戏对播放状态、弹窗和关闭回调的处理。
/// </summary>
[HarmonyPatch]
internal static class NovelBacklogPatch
{
    public static bool Enabled => Plugin.OfflineApi.Value;

    [HarmonyPrefix, HarmonyPatch(typeof(AppButton), nameof(AppButton.OnTapAsObservable))]
    private static bool RepeatMenuClick(AppButton __instance, BuiltinSeType __1,
        ref Il2CppSystem.IObservable<UniRx.Unit> __result)
    {
        if (SceneManager.GetActiveScene().name != "Novel")
            return true;

        var view = __instance.GetComponentInParent(Il2CppType.Of<TopView>(), true)?.TryCast<TopView>();
        if (view == null || (__instance != view._buttonMenuOpen &&
            __instance != view._buttonMenuClose && __instance != view._buttonLog))
            return true;

        var sound = __1;
        if (sound != BuiltinSeType.None)
            __instance.onClick.AddListener((UnityEngine.Events.UnityAction)(System.Action)
                (() => AppButton.PlayButtonSound(sound)));

        __result = UniRx.UnityUIComponentExtensions.OnClickAsObservable(__instance);
        return false;
    }

    // 正式版和本副本共用偏好。只禁用剧情里的齿轮入口，不读写偏好。
    [HarmonyPostfix, HarmonyPatch(typeof(TopView), nameof(TopView.Initialize))]
    private static void DisableOfflineOptions(TopView __instance)
    {
        if (SceneManager.GetActiveScene().name == "Novel" && __instance._buttonOption != null)
            __instance._buttonOption.interactable = false;
    }
}
