using System;
using HarmonyLib;
using Project.Ingame;
using Project.Ingame.AI.Fsm.AdventurerState;

namespace StoryViewer;

// 在原生状态切换点取证，避免逐帧扫描场景或人为触发技能和死亡。
[HarmonyPatch]
internal static class BattleEventProbe
{
    public static bool Enabled => BattleProbe.Diagnostics;

    [HarmonyPatch(typeof(KnockoutState.UnitDeadEnd), nameof(KnockoutState.UnitDeadEnd.OnStateBegin))]
    [HarmonyPostfix]
    private static void DeadEnd(KnockoutState.UnitDeadEnd __instance)
    {
        try
        {
            Plugin.Logger.LogInfo("[退场诊断] UnitDeadEnd " +
                BattleDamageProbe_Hp.DescribeUnit(__instance._state?._register));
        }
        catch (Exception e) { Plugin.Logger.LogWarning("[退场诊断] " + e.Message); }
    }

    [HarmonyPatch(typeof(CharacterKnockback), nameof(CharacterKnockback.PlayDead))]
    [HarmonyPostfix]
    private static void PlayDead() => Plugin.Logger.LogInfo("[退场诊断] CharacterKnockback.PlayDead");

    [HarmonyPatch(typeof(ManaGemView), nameof(ManaGemView.SetGemUIStateObject))]
    [HarmonyPostfix]
    private static void GemState(ManaGemView __instance, ManaGemView.ViewState.Flag __0)
    {
        try
        {
            var model = __instance._viewModel;
            if (model == null || __instance._manaGemData == null) return;
            bool enabled = (__0 & ManaGemView.ViewState.Flag.IsEnable) != 0;
            Plugin.Logger.LogInfo($"[宝石诊断] id={__instance._manaGemData.ManaGemId} enabled={enabled}" +
                $" energy={model._manaGemEnergy?.ManaEnergy?.Value ?? float.NaN:F2} cost={model.RuntimeCost?.Value ?? float.NaN:F2}");
        }
        catch (Exception e) { Plugin.Logger.LogWarning("[宝石诊断] " + e.Message); }
    }

    [HarmonyPatch(typeof(ManaGemEnergy), nameof(ManaGemEnergy.SpendEnergy))]
    [HarmonyPostfix]
    private static void Spend(ManaGemEnergy __instance, float __0)
    {
        try { Plugin.Logger.LogInfo($"[宝石诊断] spend={__0:F2} remaining={__instance.ManaEnergy.Value:F2}"); }
        catch (Exception e) { Plugin.Logger.LogWarning("[宝石诊断] " + e.Message); }
    }
}
