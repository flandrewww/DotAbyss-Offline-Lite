using HarmonyLib;
using Project.Ingame;
using Project.Ingame.AI.Fsm.AdventurerState;
using Project.Ingame.AI.Fsm.AdventurerState.SkillSequences;
using Project.Ingame.Skills;

namespace StoryViewer;

/// <summary>只读诊断：观察玩家/敌方角色是否真正进入 ActionState 并执行技能序列。</summary>
[HarmonyPatch(typeof(ActionState), "StateBeginInternal")]
internal static class BattleActionProbe_Begin
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _player;
    private static int _enemy;

    [HarmonyPrefix]
    private static void Prefix(ActionState __instance)
    {
        if (!BattleProbe.Enabled || __instance == null) return;
        try
        {
            string name = __instance.GetType().Name;
            if (name.Contains("Player")) _player++; else _enemy++;
            if ((name.Contains("Player") && _player <= 20) || _enemy <= 5 || (_player + _enemy) % 25 == 0)
                Plugin.Logger?.LogInfo("[行动诊断] ActionState.Begin type=" + name + " player=" + _player + " enemy=" + _enemy);
        }
        catch (System.Exception e) { Plugin.Logger?.LogWarning("[行动诊断] Begin 记录失败: " + e.Message); }
    }
}

[HarmonyPatch(typeof(ActionState), nameof(ActionState.ExecuteSkill))]
internal static class BattleActionProbe_Execute
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _player;
    private static int _enemy;

    [HarmonyPrefix]
    private static void Prefix(ActionState __instance)
    {
        if (!BattleProbe.Enabled || __instance == null) return;
        try
        {
            string name = __instance.GetType().Name;
            if (name.Contains("Player")) _player++; else _enemy++;
            if ((name.Contains("Player") && _player <= 25) || _enemy <= 5 || (_player + _enemy) % 25 == 0)
            {
                string seq = "?";
                try { seq = __instance._currentSkillSequence?.GetType().Name ?? "null"; } catch { }
                Plugin.Logger?.LogInfo("[行动诊断] ActionState.ExecuteSkill type=" + name + " seq=" + seq +
                    " player=" + _player + " enemy=" + _enemy);
            }
        }
        catch (System.Exception e) { Plugin.Logger?.LogWarning("[行动诊断] Execute 记录失败: " + e.Message); }
    }
}

[HarmonyPatch(typeof(PlayerActionState), nameof(PlayerActionState.GetSkillSequence))]
internal static class BattleActionProbe_PlayerSequence
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;

    [HarmonyPostfix]
    private static void Postfix(ref AdventurerSkillSequenceBase __result)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        if (_calls <= 25 || _calls % 25 == 0)
            Plugin.Logger?.LogInfo("[行动诊断] PlayerActionState.GetSkillSequence #" + _calls + " result=" + (__result == null ? "null" : __result.GetType().Name));
    }
}

[HarmonyPatch(typeof(NormalActionSequence), nameof(NormalActionSequence.ExecuteSkillInternal))]
internal static class BattleActionProbe_Normal
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;
    private static int _playerCalls;
    private static int _enemyCalls;

    [HarmonyPrefix]
    private static void Prefix(NormalActionSequence __instance)
    {
        if (!BattleProbe.Enabled || __instance == null) return;
        _calls++;
        string side = "?";
        try { side = BattleDamageProbe_Hp.DescribeUnit(__instance._register); } catch { }
        if (side.Contains("Player")) _playerCalls++; else if (side.Contains("Enemy")) _enemyCalls++;
        if (_calls <= 25 || _calls % 50 == 0)
        {
            string skill = "?";
            try { skill = __instance._skill == null ? "null" : __instance._skill.ToString(); } catch { }
            Plugin.Logger?.LogInfo("[行动诊断] NormalActionSequence.ExecuteSkillInternal #" + _calls + " side=[" + side + "] playerCalls=" + _playerCalls + " enemyCalls=" + _enemyCalls + " skill=" + skill);
        }
    }
}

[HarmonyPatch(typeof(ActionSkillSequence), nameof(ActionSkillSequence.ExecuteSkillInternal))]
internal static class BattleActionProbe_ActionSkill
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;
    private static int _playerCalls;
    private static int _enemyCalls;

    [HarmonyPrefix]
    private static void Prefix(ActionSkillSequence __instance)
    {
        if (!BattleProbe.Enabled || __instance == null) return;
        _calls++;
        string side = "?";
        try { side = BattleDamageProbe_Hp.DescribeUnit(__instance._register); } catch { }
        if (side.Contains("Player")) _playerCalls++; else if (side.Contains("Enemy")) _enemyCalls++;
        if (_calls <= 25 || _calls % 50 == 0)
        {
            string skill = "?";
            try { skill = __instance._skill == null ? "null" : __instance._skill.ToString(); } catch { }
            string charge = "";
            try
            {
                var ask = __instance._skill?.TryCast<ActionSkill>();
                if (ask != null)
                {
                    var c = ask.Charge;
                    var par = ask.Parameter?.TryCast<ActionSkillParameter>();
                    charge = " name=" + ask.Name + " ready=" + ask.ReadyToAction() +
                        " charge=" + (c == null || c.ChargeCount == null ? "null" : c.ChargeCount.Value.ToString("F2")) +
                        "/" + (c == null || c.MaxChargeCount == null ? "null" : c.MaxChargeCount.Value.ToString()) +
                        " readyProp=" + (c == null || c.ReadyToActionSkill == null ? "null" : c.ReadyToActionSkill.Value.ToString()) +
                        " rawReady=" + (c == null || c._readyToActionSkill == null ? "null" : c._readyToActionSkill.Value.ToString()) +
                        " chargePoint=" + (par == null ? -1 : par.ChargePoint);
                }
            }
            catch (System.Exception ce) { charge = " chargeErr=" + ce.GetType().Name + ":" + ce.Message; }
            Plugin.Logger?.LogInfo("[行动诊断] ActionSkillSequence.ExecuteSkillInternal #" + _calls + " side=[" + side + "] playerCalls=" + _playerCalls + " enemyCalls=" + _enemyCalls + " skill=" + skill + charge);
        }
    }
}

[HarmonyPatch(typeof(ActionSkillCharge), nameof(ActionSkillCharge.AddChargeCount))]
internal static class BattleActionProbe_ChargeAdd
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;

    [HarmonyPrefix]
    private static void Prefix(ActionSkillCharge __instance, float __0)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        if (_calls <= 5 || _calls % 1000 == 0)
        {
            try
            {
                Plugin.Logger?.LogInfo("[行动诊断] ActionSkillCharge.AddChargeCount #" + _calls + " add=" + __0 +
                    " before charge=" + __instance.ChargeCount.Value.ToString("F2") + "/" + __instance.MaxChargeCount.Value +
                    " ready=" + __instance.ReadyToActionSkill.Value + " elapsed=" + __instance._elapsedTime.ToString("F2"));
            }
            catch (System.Exception e) { Plugin.Logger?.LogWarning("[行动诊断] AddCharge 记录失败: " + e.Message); }
        }
    }

    [HarmonyPostfix]
    private static void Postfix(ActionSkillCharge __instance, float __0)
    {
        if (!BattleProbe.Enabled) return;
        if (_calls <= 5 || _calls % 1000 == 0)
        {
            try
            {
                Plugin.Logger?.LogInfo("[行动诊断] ActionSkillCharge.AddChargeCount AFTER add=" + __0 +
                    " charge=" + __instance.ChargeCount.Value.ToString("F2") + "/" + __instance.MaxChargeCount.Value +
                    " ready=" + __instance.ReadyToActionSkill.Value +
                    " rawReady=" + (__instance._readyToActionSkill == null ? "null" : __instance._readyToActionSkill.Value.ToString()) +
                    " rawCharge=" + (__instance._chargeCount == null ? "null" : __instance._chargeCount.Value.ToString("F2")) +
                    " rawMax=" + (__instance._maxChargeCount == null ? "null" : __instance._maxChargeCount.Value.ToString()) +
                    " elapsed=" + __instance._elapsedTime.ToString("F2"));
            }
            catch (System.Exception e) { Plugin.Logger?.LogWarning("[行动诊断] AddCharge AFTER 记录失败: " + e.Message); }
        }
    }

    [HarmonyFinalizer]
    private static System.Exception Finalizer(System.Exception __exception)
    {
        if (BattleProbe.Enabled && __exception != null)
            Plugin.Logger?.LogWarning("[行动诊断] AddChargeCount 抛出异常: " + __exception.GetType().FullName + ": " + __exception.Message + "\n" + __exception.StackTrace);
        return __exception;
    }
}

[HarmonyPatch(typeof(ActionSkillCharge), nameof(ActionSkillCharge.MaxCharge))]
internal static class BattleActionProbe_ChargeMax
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;

    [HarmonyPrefix]
    private static void Prefix(ActionSkillCharge __instance)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        if (_calls <= 5)
        {
            try
            {
                Plugin.Logger?.LogInfo("[行动诊断] ActionSkillCharge.MaxCharge #" + _calls +
                    " before charge=" + __instance.ChargeCount.Value.ToString("F2") + "/" + __instance.MaxChargeCount.Value +
                    " ready=" + __instance.ReadyToActionSkill.Value);
            }
            catch { }
        }
    }
}

[HarmonyPatch(typeof(ActionSkillCharge), nameof(ActionSkillCharge.ResetChargeCount))]
internal static class BattleActionProbe_ChargeReset
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;

    [HarmonyPrefix]
    private static void Prefix(ActionSkillCharge __instance)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        if (_calls <= 5)
        {
            try
            {
                Plugin.Logger?.LogInfo("[行动诊断] ActionSkillCharge.ResetChargeCount #" + _calls +
                    " before charge=" + __instance.ChargeCount.Value.ToString("F02") + "/" + __instance.MaxChargeCount.Value +
                    " ready=" + __instance.ReadyToActionSkill.Value);
            }
            catch { }
        }
    }
}

[HarmonyPatch(typeof(ActionSkillCharge), nameof(ActionSkillCharge.UpdateTimer))]
internal static class BattleActionProbe_ChargeTimer
{
    public static bool Enabled => BattleProbe.Diagnostics;
    private static int _calls;

    [HarmonyPrefix]
    private static void Prefix(ActionSkillCharge __instance)
    {
        if (!BattleProbe.Enabled) return;
        _calls++;
        if (_calls <= 5 || _calls % 5000 == 0)
        {
            try
            {
                Plugin.Logger?.LogInfo("[行动诊断] ActionSkillCharge.UpdateTimer #" + _calls +
                    " charge=" + __instance.ChargeCount.Value.ToString("F02") + "/" + __instance.MaxChargeCount.Value +
                    " ready=" + __instance.ReadyToActionSkill.Value + " elapsed=" + __instance._elapsedTime.ToString("F2"));
            }
            catch { }
        }
    }
}
