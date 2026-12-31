using System.Reflection;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Il2CppSystem.Threading;

namespace StoryViewer.Patches;

/// <summary>
/// 离线登录：DMM Game Player 账号参数在直接启动时不存在，原生 FetchRawUuidAsync 依赖这些参数派生 UUID，
/// 缺失时返回 null，随后 LoginDmmGamePlayerAsync 对其调用 string.Equals 触发空引用。
/// 这里仅在 OfflineAuth + OfflineApi 同时开启时，用固定本地 UUID 的已完成 UniTask 替代该私有步骤；
/// 不连接官方接口、不读取 DMM 凭证，后续登录与主城流程仍走游戏原生代码和本机假 API。
/// </summary>
[HarmonyPatch]
internal static class OfflineFetchRawUuidPatch
{
    public static bool Enabled =>
        Plugin.OfflineAuth.Value && Plugin.OfflineApi.Value;

    [HarmonyTargetMethod]
    private static MethodBase Target() =>
        AccessTools.Method(typeof(Project.Login), "FetchRawUuidAsync",
            new[] { typeof(CancellationToken), typeof(Project.DmmGamePlayerCommandLineUtil) });

    [HarmonyPrefix]
    private static bool Prefix(ref UniTask<string> __result)
    {
        if (!Plugin.OfflineAuth.Value || !Plugin.OfflineApi.Value) return true;
        __result = UniTask.FromResult("offline-uuid-0001");
        Plugin.Logger?.LogInfo("[离线登录] 已旁路 FetchRawUuidAsync，使用本地 UUID");
        return false;
    }
}
