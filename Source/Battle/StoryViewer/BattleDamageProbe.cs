using HarmonyLib;
using Project.Ingame;
using UnityEngine;

namespace StoryViewer;

/// <summary>只读诊断：记录原生战斗是否发生 HP 伤害、伤害数值是否进入数字显示播放器。</summary>
[HarmonyPatch(typeof(BattleHp), nameof(BattleHp.Damage))]
internal static class BattleDamageProbe_Hp
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;
    private static int _nonZero;

    [HarmonyPrefix]
    private static void Prefix(BattleHp __instance, out int __state) => __state = __instance.Value;

    [HarmonyPostfix]
    private static void Postfix(BattleHp __instance, DamageAttribute damage, int __state)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        int value = damage?.Value ?? 0;
        if (value != 0) _nonZero++;
        if (_calls <= 20 || _calls % 50 == 0 || __instance.Value == 0 ||
            damage?.ActionSkillType == ActionSkillType.ActionSkill)
        {
            try
            {
                string targetInfo = "?";
                string execInfo = "?";
                try
                {
                    var targetReg = damage?.Target;
                    targetInfo = DescribeUnit(targetReg);
                }
                catch (System.Exception te) { targetInfo = "err:" + te.GetType().Name + ":" + te.Message; }
                try
                {
                    var execReg = damage?.Exec;
                    execInfo = DescribeUnit(execReg);
                }
                catch (System.Exception ee) { execInfo = "err:" + ee.GetType().Name + ":" + ee.Message; }
                Plugin.Logger?.LogInfo("[伤害诊断] BattleHp.Damage #" + _calls + " value=" + value +
                    " nonzero=" + _nonZero + " before=" + __state + " hp=" + __instance.Value +
                    " dead=" + __instance.IsDead?.Value + " type=" + damage?.ActionSkillType +
                    " actionId=" + damage?.ExecuteActionId + " ratio=" + __instance.Ratio.ToString("F3") +
                    " critical=" + (damage?.IsCritical ?? false) +
                    " suppressNumber=" + (damage?.SuppressDamageNumber ?? false) +
                    " suppressDealt=" + (damage?.SuppressDealtDamage ?? false) +
                    " target=[" + targetInfo + "] exec=[" + execInfo + "]");
            }
            catch (System.Exception e)
            {
                Plugin.Logger?.LogWarning("[伤害诊断] 记录 BattleHp.Damage 失败: " + e.Message);
            }
        }
    }

    internal static string DescribeUnit(IComponentRegister<IUnitRegister> reg)
    {
        if (reg == null) return "null";
        try
        {
            var list = reg.Components;
            if (list == null) return "no-components";
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null) continue;
                var st = c.TryCast<IUnitBattleStatus>();
                if (st != null)
                    return "side=" + st.Side + " boss=" + st.IsBoss + " target=" + st.IsQuestTarget;
            }
            return "no-status components=" + list.Count;
        }
        catch (System.Exception e)
        {
            return "describeErr:" + e.GetType().Name + ":" + e.Message;
        }
    }
}

/// <summary>记录伤害公式是否被调用、双方阵营以及计算结果，区分“未进入计算”和“算出了 0”。</summary>
[HarmonyPatch(typeof(Project.Ingame.SkillEffectDamageCalculator.UnitDamageCalculator), nameof(Project.Ingame.SkillEffectDamageCalculator.UnitDamageCalculator.Calculate))]
internal static class BattleDamageProbe_Calc
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;
    private static int _positive;

    [HarmonyPostfix]
    private static void Postfix(ref SkillEffectDamageBase.Result __0, SkillExecuteParameter __2)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        int damage = __0.Damage;
        if (damage > 0) _positive++;
        string selfSide = "?";
        string execSide = "?";
        try { selfSide = __2?.SelfStatus?.Side.ToString() ?? "null"; } catch { }
        try { execSide = BattleDamageProbe_Hp.DescribeUnit(__2?.ExecCharacter); } catch { }
        if (_calls <= 25 || _calls % 50 == 0)
        {
            try
            {
                Plugin.Logger?.LogInfo("[伤害诊断] DamageCalc #" + _calls + " result=" + damage +
                    " positive=" + _positive + " selfSide=" + selfSide + " exec=" + execSide +
                    " atk=" + __0.Attack.ToString("F1") + " def=" + __0.Defence.ToString("F1") +
                    " mult=" + __0.PowerMultiplier.ToString("F2") + " suppressNum=" + __0.SuppressBodyDamageNumber);
            }
            catch (System.Exception e)
            {
                Plugin.Logger?.LogWarning("[伤害诊断] 记录 DamageCalc 失败: " + e.Message);
            }
        }
    }
}

[HarmonyPatch(typeof(CharacterDamageView.DamagePlayer), "Play")]
internal static class BattleDamageProbe_NumberView
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;

    [HarmonyPrefix]
    private static void Prefix(CharacterDamageView view, int value, Project.Master.ElementAdvantageQuality elementAdvantage, bool isCritical, Vector3 worldPos)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        if (_calls <= 20 || _calls % 50 == 0)
        {
            Plugin.Logger?.LogInfo("[伤害诊断] DamageNumber.Play #" + _calls + " damage=" + value +
                " quality=" + elementAdvantage + " critical=" + isCritical +
                " view=" + (view == null ? "null" : (view.gameObject == null ? "noGameObject" : view.gameObject.activeInHierarchy.ToString())) +
                " pos=" + worldPos);
        }
    }
}
