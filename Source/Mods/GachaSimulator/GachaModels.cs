using System;
using System.Collections.Generic;
using System.Linq;

namespace DotAbyssGacha;

public enum GachaPoolKind { Permanent = 0, LimitedUp = 1, Special = 2, Ticket = 3 }
public enum GachaRarity { R = 1, SR = 2, SSR = 3 }

/// <summary>单次或十连消耗。字段允许一个卡池同时配置宝石和票券。</summary>
public sealed class GachaCost
{
    public int PaidAbyssGems { get; set; }
    public int FreeAbyssGems { get; set; }
    public int Tickets { get; set; }
    public int TicketId { get; set; } = GachaState.PremiumTicketId;

    public GachaCost Clone() => new()
    {
        PaidAbyssGems = PaidAbyssGems,
        FreeAbyssGems = FreeAbyssGems,
        Tickets = Tickets,
        TicketId = TicketId
    };

    internal bool SamePayment(GachaCost other) =>
        other != null && PaidAbyssGems == other.PaidAbyssGems && FreeAbyssGems == other.FreeAbyssGems &&
        Tickets == other.Tickets && (Tickets == 0 || TicketId == other.TicketId);
}

/// <summary>一个抽卡按钮。Amount、Tickets 和 Points 均为本次操作的总量。</summary>
public sealed record GachaOffer
{
    public int Id { get; set; }
    public int Count { get; set; }
    public int CostType { get; set; }
    public int Amount { get; set; }
    public int TicketId { get; set; }
    public int Tickets { get; set; }
    public int Limit { get; set; }
    public int Daily { get; set; }
    public int PointType { get; set; }
    public int Points { get; set; }
    public string Badge { get; set; } = string.Empty;

    /// <summary>预览时即使余额不足也返回完整应付金额，实际扣费由结算器再次校验。</summary>
    public GachaCost ResolveCost(GachaState state)
    {
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (Amount < 0 || Tickets < 0 || TicketId < 0 || (Tickets > 0 && TicketId == 0))
            throw new InvalidOperationException("抽卡消耗配置有误。");
        switch (CostType)
        {
            case 0:
                return new GachaCost();
            case 20 when Amount > 0:
                return new GachaCost { PaidAbyssGems = Amount };
            case 10:
                if (Tickets > 0 && (state.GetTickets(TicketId) >= Tickets || Amount == 0))
                    return new GachaCost { TicketId = TicketId, Tickets = Tickets };
                if (Amount <= 0) break;
                int free = Math.Min(state.FreeGems, Amount);
                return new GachaCost { FreeAbyssGems = free, PaidAbyssGems = Amount - free };
        }
        throw new InvalidOperationException($"抽卡按钮 {Id} 的支付方式未配置或不受支持。");
    }
}

/// <summary>重复角色结算。数值全部由卡池配置提供，不在引擎中硬编码。</summary>
public sealed class DuplicateConversionRule
{
    public int CrystalPerDuplicate { get; set; } = 1;
    public int CrystalCap { get; set; }
    public int PointsPerCrystalOverflow { get; set; } = 1;
    public int PointCap { get; set; }
    public int SealsPerPointOverflow { get; set; } = 1;
    public int SealFromCopy { get; set; }
    public int SealsPerDuplicate { get; set; }
}

public sealed class GachaEntryDefinition
{
    public string CharacterId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public GachaRarity Rarity { get; set; }
    public int Weight { get; set; } = 1;
    public bool Featured { get; set; }
    public string ResultArtKey { get; set; } = string.Empty;
    public DuplicateConversionRule DuplicateRule { get; set; } = new();
}

/// <summary>一张卡池的静态数据。BannerKey 使用资源键，不直接绑定原生抽卡场景。</summary>
public sealed class GachaPoolDefinition
{
    public string PoolId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public GachaPoolKind Kind { get; set; }
    public string MainBannerKey { get; set; } = string.Empty;
    public string PreviewBannerKey { get; set; } = string.Empty;
    public string AnimationProfile { get; set; } = "default";
    public GachaCost SingleCost { get; set; } = new();
    public GachaCost TenCost { get; set; } = new();
    public GachaRarity TenGuaranteeMinRarity { get; set; } = GachaRarity.R;
    public int MileagePointsPerPull { get; set; } = 1;
    /// <summary>自选池必须先选出的角色数。零表示普通卡池。</summary>
    public int RequiredPicks { get; set; }
    public List<GachaEntryDefinition> Entries { get; set; } = new();
    public List<GachaOffer> Offers { get; set; } = new();
    /// <summary>依次对应 R、SR、SSR。未配置时沿用旧版的全池角色权重。</summary>
    public int[] RarityWeights { get; set; }
    public int[] GuaranteedRarityWeights { get; set; }

    public GachaCost ResolveCost(int count)
    {
        if (count == 1) return SingleCost.Clone();
        if (count == 10) return TenCost.Clone();
        throw new ArgumentOutOfRangeException(nameof(count), "只支持单抽或十连。");
    }

    public GachaEntryDefinition Roll(Random random, GachaRarity minimumRarity = GachaRarity.R) =>
        Roll(random, minimumRarity, false);

    internal GachaEntryDefinition Roll(Random random, GachaRarity minimumRarity, bool lastOfTen)
    {
        var weights = lastOfTen && GuaranteedRarityWeights != null ? GuaranteedRarityWeights : RarityWeights;
        var candidates = Entries.Where(x => x.Weight > 0 && x.Rarity >= minimumRarity);
        if (weights != null)
        {
            if (weights.Length != 3 || weights.Any(x => x < 0))
                throw new InvalidOperationException($"卡池 {PoolId} 需要 R、SR、SSR 三个非负权重。");
            long total = 0;
            for (int i = (int)minimumRarity - 1; i < 3; i++)
            {
                var rarity = (GachaRarity)(i + 1);
                if (weights[i] > 0 && !candidates.Any(x => x.Rarity == rarity))
                    throw new InvalidOperationException($"卡池 {PoolId} 的 {rarity} 没有可抽角色。");
                total += weights[i];
            }
            if (total == 0) throw new InvalidOperationException($"卡池 {PoolId} 的稀有度权重总和为零。");
            var rarityRoll = Draw(random, total);
            int tier = (int)minimumRarity - 1;
            while (rarityRoll >= weights[tier]) rarityRoll -= weights[tier++];
            var chosen = (GachaRarity)(tier + 1);
            candidates = candidates.Where(x => x.Rarity == chosen);
        }
        long totalWeight = candidates.Sum(x => (long)x.Weight);
        if (totalWeight <= 0) throw new InvalidOperationException($"卡池 {PoolId} 没有可抽取的条目。");
        long roll = Draw(random, totalWeight);
        foreach (var candidate in candidates)
        {
            if (roll < candidate.Weight) return candidate;
            roll -= candidate.Weight;
        }
        throw new InvalidOperationException($"卡池 {PoolId} 的角色权重发生变化。");
    }

    private static long Draw(Random random, long total) =>
        total <= int.MaxValue ? random.Next((int)total) : random.NextInt64(total);

    public bool HasEntriesAtOrAbove(GachaRarity minimumRarity)
    {
        return Entries.Any(x => x.Weight > 0 && x.Rarity >= minimumRarity);
    }
}

public sealed class GachaResultItem
{
    public string CharacterId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public GachaRarity Rarity { get; set; }
    public string ResultArtKey { get; set; } = string.Empty;
    public bool IsNew { get; set; }
    public int DuplicateCrystalGain { get; set; }
    public int DuplicatePointGain { get; set; }
    public int AbyssSealGain { get; set; }
}

/// <summary>本次跨过的回数特典。ItemId 对应 X 主数据道具，Target 为分组累计抽数。</summary>
public sealed record GachaMileageReward(int GroupId, int Target, int ItemId, int Quantity)
{
    public string Item => GachaMileage.ItemName(ItemId);
}

public sealed class GachaPullResult
{
    public string PoolId { get; set; } = string.Empty;
    public int OfferId { get; set; }
    public int PointType { get; set; }
    public int Count { get; set; }
    public GachaCost Cost { get; set; } = new();
    public List<GachaResultItem> Items { get; set; } = new();
    public List<GachaMileageReward> MileageRewards { get; } = new();
    public int MileageBefore { get; set; }
    public int MileageAfter { get; set; }
}
