using System;
using System.Collections.Generic;
using System.Linq;

namespace DotAbyssGacha;

/// <summary>
/// X 版 1.21.0 的回数特典。按 m_gachas[15] 合并抽数，
/// 与可消费的兑换点数相互独立。已知档位发完后不循环。
/// </summary>
internal static class GachaMileage
{
    // m_gacha_mileage_rewards[3,5,6] 对应抽数、道具 ID 与数量。
    // 102、103、104 的内容一致，累计抽数仍按各自分组计算。
    private static readonly (int Target, int ItemId, int Quantity)[] Pickup =
    {
        (20, 41002, 1),
        (50, 80002, 10),
        (100, 170005, 10),
        (140, 20200, 1),
        (180, 170005, 10),
        (220, 80002, 10),
        (260, 170005, 10),
        (300, 80002, 10),
        (370, 80002, 20),
        (400, 41002, 1),
        (440, 170005, 10),
        (520, 170001, 15),
        (600, 170001, 20),
        (700, 170001, 20)
    };

    private static readonly (int Target, int ItemId, int Quantity)[] DoublePickup =
    {
        (20, 41002, 1),
        (50, 80003, 10),
        (100, 170015, 10),
        (140, 20200, 1),
        (180, 170015, 10),
        (220, 20200, 1),
        (260, 170015, 10),
        (300, 80003, 10),
        (370, 20200, 1),
        (400, 80003, 20),
        (440, 170005, 10),
        (520, 170005, 15),
        (600, 170005, 20),
        (700, 170005, 20)
    };

    // 道具显示名来自 m_items[4]。
    internal static string ItemName(int id) => id switch
    {
        20200 => "特級技能元素(万能)",
        41002 => "深・絆の追憶(能力強化)",
        80002 => "【凸】純真結晶引換券(ルクスノヴァ除く)",
        80003 => "【凸】純真結晶引換券(ルクスノヴァ)",
        170001 => "プレミアムガチャチケット",
        170002 => "セレクトSSR確定ガチャのかけら",
        170004 => "リリース記念SSR確定ガチャチケット",
        170005 => "ピックアップガチャチケット",
        170012 => "サマーギフト！SSR確定ガチャチケット",
        170013 => "GAMES STORE記念SSR確定ガチャチケット",
        170014 => "【26ゲーム祭り】SSR確定ガチャチケット",
        170015 => "フレア＆アクア Wピックアップガチャチケット",
        170016 => "新年限定【アビス】ベリサチケット",
        _ => GachaExchange.ItemName(id)
    };

    private static int Count(GachaState state, string key)
    {
        // GetPoolState 会新建进度，界面查询应保持只读。旧存档只作回退，不重复计数。
        if (state.Pools != null && state.Pools.TryGetValue(key, out var pool) && pool != null)
            return pool.PullCount;
        return state.PoolPullCounts != null && state.PoolPullCounts.TryGetValue(key, out var count)
            ? count : 0;
    }

    private static IReadOnlyList<GachaMileageReward> Rewards(int group, (int Target, int ItemId, int Quantity)[] tiers) =>
        Array.AsReadOnly(tiers.Select(t => new GachaMileageReward(group,t.Target,t.ItemId,t.Quantity)).ToArray());

    private static readonly IReadOnlyList<GachaMileageReward> Group101 = Rewards(101,DoublePickup);
    private static readonly IReadOnlyList<GachaMileageReward> Group102 = Rewards(102,Pickup);
    private static readonly IReadOnlyList<GachaMileageReward> Group103 = Rewards(103,Pickup);
    private static readonly IReadOnlyList<GachaMileageReward> Group104 = Rewards(104,Pickup);
    // 仅 100、180 档发新年专用券，260、440 档仍发通用 UP 券。
    private static readonly IReadOnlyList<GachaMileageReward> Group105 = Rewards(105,
        Pickup.Select(t=>t.Target is 100 or 180 ? (t.Target,170016,t.Quantity) : t).ToArray());

    private static (string Regular, string Discount, IReadOnlyList<GachaMileageReward> Tiers) Group(int poolId) =>
        poolId switch
        {
            191 or 192 => ("191", "192", Group101),
            193 or 194 => ("193", "194", Group102),
            195 or 196 => ("195", "196", Group103),
            199 or 200 => ("199", "200", Group104),
            201 or 202 => ("201", "202", Group105),
            _ => (null, null, Array.Empty<GachaMileageReward>())
        };

    internal static IReadOnlyList<GachaMileageReward> Tiers(int poolId) => Group(poolId).Tiers;

    internal static long Total(GachaState state, int poolId)
    {
        var group = Group(poolId);
        return state == null || group.Tiers.Count == 0 ? 0 :
            (long)Count(state, group.Regular) + Count(state, group.Discount);
    }

    internal static bool IsInventoryItem(int id) => id is 20200 or 41002 or 80002 or 80003 || GachaExchange.IsInventoryItem(id);

    internal static int Owned(GachaState state, int id) =>
        IsInventoryItem(id) ? state.MileageItems.GetValueOrDefault(id) : state.GetTickets(id);

    // 在抽数递增后、保存前仅修改本次结算草稿。已越过的档位（含旧存档）不追补，
    // 即使奖励票已经消费，切换半价入口、重启或重绘也不会再次发放。
    internal static void Award(GachaState state, GachaPullResult result)
    {
        if (!int.TryParse(result.PoolId, out int id)) return;
        var group = Group(id);
        if (result.PoolId != group.Regular && result.PoolId != group.Discount) return;
        long total = Total(state,id);
        long previous = total - result.Count;
        foreach (var reward in group.Tiers)
        {
            if (reward.Target <= previous) continue;
            if (reward.Target > total) break;
            int balance = checked(Owned(state,reward.ItemId) + reward.Quantity);
            if (IsInventoryItem(reward.ItemId)) state.MileageItems[reward.ItemId] = balance;
            else state.SetTickets(reward.ItemId,balance);
            result.MileageRewards.Add(reward);
        }
    }

    internal static (int Remaining, string Item, int Quantity, int ItemId)? Next(GachaState state, int poolId)
    {
        if (state == null) return null;
        long total = Total(state,poolId);
        foreach (var tier in Tiers(poolId))
            if (total < tier.Target)
                return ((int)(tier.Target - total), tier.Item, tier.Quantity,tier.ItemId);
        return null;
    }
}
