using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DotAbyssGacha;

// 仅供独立临时档使用。预演和界面抽取各自从同一随机种子开始。
internal static class GachaSmokeFixture
{
    // 两种次序用于比较同两名 SSR 的演出，只影响测试。
    internal static GachaEngine Engine(bool reverse=false) => new(new Random(reverse ? 10841889 : 41093951));

    // 录屏中的示例余额和自选名单只供临时预览及自动化测试使用。
    internal static GachaState Sample(GachaUiResourceMap map) => new()
    {
        GachaTickets = 288, FreeGems = 11730, PaidGems = 3000, GachaPoints = 350,
        PremiumPickupIds = new[] { 1300031, 1300014, 1300010 }.Concat(map.Premium.PickupChoices)
            .Where(map.Premium.PickupChoices.Contains).Distinct().Take(3).Select(x => x.ToString()).ToList()
    };

    internal static GachaState Create(GachaUiResourceMap map,bool reverse=false)
    {
        var state = Sample(map);
        var pool = map.Premium.CloneForSelection();
        if (!pool.SetPremium(state.PremiumPickupIds))
            throw new InvalidDataException("测试自选名单无效。");
        var ten = pool.Offers.Single(o => o.Count == 10 && o.TicketId == GachaState.PremiumTicketId);
        var preview = Engine(reverse).Pull(GachaEngine.Draft(state), pool.Definition, ten).Items;
        var gold = preview.Where(i => i.Rarity == GachaRarity.SSR).ToArray();
        if (gold.Length != 2 || preview.Select(i => i.CharacterId).Distinct().Count() != 10)
            throw new InvalidDataException("测试种子需产生十个不同角色，包含两个 SSR。");
        if (preview[0].CharacterId != (reverse?"1300012":"1300015") ||
            preview[1].CharacterId != (reverse?"1300015":"1300012"))
            throw new InvalidDataException("测试序列与预期阵营顺序不一致。");

        // 仅预置库存。首个 SSR 已持有一份，第二个首次获得，保留银转金演出。
        state.CharacterCopies[gold[0].CharacterId] = 1;
        foreach (var rarity in new[] { GachaRarity.R, GachaRarity.SR })
        {
            var group = preview.Where(i => i.Rarity == rarity).ToArray();
            if (group.Length < 2) throw new InvalidDataException($"测试种子缺少 {rarity} 重复样本。");
            var points = rarity == GachaRarity.R ? group.First() : group.Last();
            foreach (var item in group)
            {
                var id = item.CharacterId;
                var rule = pool.Definition.Entries.Single(e => e.CharacterId == id).DuplicateRule;
                state.ConvertedItems["crystal:" + id] = rule.CrystalCap;
                state.CharacterCopies[id] = item == points ? 1 + rule.CrystalCap : rule.SealFromCopy - 1;
            }
        }
        return state;
    }

    // 在返回首页前比对实际结算、保存前备份和保存后的文件，避免只验证渲染文本。
    internal static void Verify(GachaPullResult result, GachaState before, GachaState after)
    {
        var items = result.Items;
        var gold = items.Where(i => i.Rarity == GachaRarity.SSR).ToArray();
        if (gold.Length != 2 || gold[0].IsNew || gold[0].DuplicateCrystalGain != 1 || !gold[1].IsNew ||
            items.Count(i => i.IsNew) != 1 || items.Count != 10)
            throw new InvalidDataException("首次获得与重复 SSR 不符合测试场景。");
        foreach (var rarity in new[] { GachaRarity.R, GachaRarity.SR })
        {
            if (!items.Any(i => i.Rarity == rarity && i.DuplicatePointGain > 0) ||
                !items.Any(i => i.Rarity == rarity && i.AbyssSealGain > 0))
                throw new InvalidDataException($"{rarity} 积分或印章未触发。");
        }
        if (before.TotalPulls != 0 || before.History.Count != 0 || after.TotalPulls != 10 ||
            after.History.Count != 1 || !after.History[0].CharacterIds.SequenceEqual(items.Select(i => i.CharacterId)) ||
            after.GachaTickets != before.GachaTickets - 10 || after.GachaPoints != before.GachaPoints + 10 ||
            after.DuplicatePoints - before.DuplicatePoints != items.Sum(i => i.DuplicatePointGain) ||
            after.AbyssSeals - before.AbyssSeals != items.Sum(i => i.AbyssSealGain))
            throw new InvalidDataException("测试存档抽数、历史或资源变动与结算不符。");
        foreach (var item in items)
        {
            string id = item.CharacterId, key = "crystal:" + id;
            if (after.CharacterCopies.GetValueOrDefault(id) != before.CharacterCopies.GetValueOrDefault(id) + 1 ||
                after.ConvertedItems.GetValueOrDefault(key) - before.ConvertedItems.GetValueOrDefault(key) != item.DuplicateCrystalGain)
                throw new InvalidDataException($"角色 {id} 的获得次数或结晶存档不符。");
        }
    }
}
