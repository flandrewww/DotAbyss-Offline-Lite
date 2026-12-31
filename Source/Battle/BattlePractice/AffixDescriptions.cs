using System;
using System.Collections.Generic;
using System.Globalization;
using Project.AbilityEffect;
using StoryViewer;
using Project.Outgame.EquipmentDetail;
using AbilityKey = Project.Outgame.EquipmentDetail.EnchantAbilityDescriptionReplacer.Model;

namespace BattlePractice;

internal sealed partial class PracticePanel
{
    private readonly Dictionary<int, string> affixDescriptions = new();
    private Il2CppSystem.Func<long,Project.Master.NoaMessagePack.MAbilityEffects> resolveAbilityMaster;
    private Il2CppSystem.Func<long,Project.IAbilityEffectData> resolveAbility;

    private string AffixDescription(EquipmentAffix choice)
    {
        string template=choice.Description;
        if(!HasAffixToken(template)) return template;
        var key=choice.EnchantmentNo;
        if(affixDescriptions.TryGetValue(key,out var cached)) return cached;
        if(!CanStart) return BattleProbe.Failed ? "词条数值不可用" : "正在读取词条数值…";
        try
        {
            var parts=choice.Effects;
            var keys=new Il2CppSystem.Collections.Generic.List<AbilityKey>();
            foreach(var part in parts)
                keys.Add(new AbilityKey(part.EffectId,part.Level));
            var ordered=keys.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<AbilityKey>>();
            // Since 1.21 the view supplies both master and asset lookups. The
            // lower-level Replace alone leaves numbered placeholders intact.
            resolveAbilityMaster ??= EnchantViewModel.CreateGetAbilityMaster();
            resolveAbility ??= EnchantViewModel.CreateGetAbility();
            string text=new EnchantViewModel.Replacer().GetEnchantDescription(
                ordered,template,resolveAbilityMaster,resolveAbility);
            // Some native replacers skip direct skill charge (e.g. 11054).
            // Only supply an unresolved percent when the actual effect has this type.
            if(text!=null && text.Contains('{'))
            {
                var store=Absf.Engine.Get<Project.AbilityAssetDataStore>();
                foreach(var part in parts)
                {
                    string token="{"+part.DisplayOrder+"}%";
                    if(!text.Contains(token)) continue;
                    var effect=store.GetAbilityEffectAsset(part.EffectId)?.GetAbilityEffect(part.Level,0);
                    var charge=effect?.TryCast<AbilityEffectSkillCharge>();
                    if(charge!=null)
                        text=text.Replace(token,(charge.ChargePermille/10m).ToString("0.#",CultureInfo.InvariantCulture)+"%");
                }
            }
            if(string.IsNullOrEmpty(text) || HasAffixToken(text))
                throw new InvalidOperationException("未完整解析词条说明 " + text);
            return affixDescriptions[key]=text;
        }
        catch(Exception e)
        {
            Plugin.Logger.LogWarning($"[演练词条] {choice.EnchantmentNo} {e.GetType().Name} {e.Message}");
            return affixDescriptions[key]="词条数值不可用";
        }
    }

    private static bool HasAffixToken(string text) =>
        text.Contains('{') || text.Contains("[ABILITY",StringComparison.Ordinal);
}
