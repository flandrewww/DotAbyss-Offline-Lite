using System;
using BepInEx.Logging;
using HarmonyLib;
using StoryViewer.Patches;

namespace StoryViewer;

// 试验构建只链接 StoryViewer 的资源服务和 Addressables 初始化，不注册剧情插件。
internal static class Plugin
{
    internal static ManualLogSource Logger;
    internal static OfflineApiServer ApiServer;
    internal static readonly bool? BootstrapAssets = true, ServeCachedBundles = true,
        RedirectAssetServer = true, OfflineApi = true, DiagAssets = false, CaptureForward = false;
    internal sealed record Setting(string Value);
    internal static readonly Setting CatalogFile = new(
        Environment.GetEnvironmentVariable("DOTABYSS_LITE_CATALOG") ?? "catalog_gacha_1210.bin"), CaptureUpstream = new("");
    internal static string OriginalApiBase => "";
    private static Harmony _harmony;

    internal static void Start(ManualLogSource log)
    {
        Logger = log;
        ApiServer = new OfflineApiServer(0);
        ApiServer.Start();
        if (ApiServer.Port == 0) throw new InvalidOperationException("本地资源服务未能启动");
        _harmony = new Harmony("dotabyss.gacha.trial.assets");
        foreach (var patch in new[]{ typeof(OfflineTitle), typeof(OfflineTitleEntered), typeof(LocalApi), typeof(AssetServerUrlPatch), typeof(AssetRemoteLoadPathPatch), typeof(AssetBundleUrlPatch) })
            _harmony.CreateClassProcessor(patch).Patch();
        if (Absf.RuntimeConfig.GetApiUrl()!=ApiServer.BaseUrl)
            throw new InvalidOperationException("离线服务未绑定");
    }

    internal static void Stop()
    {
        try { _harmony?.UnpatchSelf(); }
        finally { ApiServer?.Dispose(); ApiServer = null; }
    }
}

// 抽卡独立进程只需要 Title 的加载背景，不启动标题主流程或版本弹窗。
// 抽卡主表、资源和文本由试验分支管理，正常启动及剧情模式不编译此文件。
[HarmonyPatch(typeof(Project.Title.TopScene._OnInitializeImplAsync_d__19),"MoveNext")]
internal static class OfflineTitle
{
    [HarmonyPrefix]
    private static bool Prefix()
    {
        Plugin.Logger.LogInfo("[原生抽卡] 独立待机，保留 Title 加载背景");
        return false;
    }
}

[HarmonyPatch(typeof(Project.Title.TopScene._OnEnteredImplAsync_d__21),"MoveNext")]
internal static class OfflineTitleEntered
{
    [HarmonyPrefix]
    private static bool Prefix() => false;
}

[HarmonyPatch(typeof(Absf.RuntimeConfig),"GetApiUrl")]
internal static class LocalApi
{
    [HarmonyPrefix]
    private static bool Prefix(ref string __result)
    {
        __result=Plugin.ApiServer.BaseUrl;
        return false;
    }
}
