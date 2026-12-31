using System;
using System.Collections.Generic;

namespace DotAbyssGacha;

/// <summary>抽卡插件专用的本地状态模型。字段只服务于 GachaSimulator。</summary>
public sealed class GachaState
{
    public const int PremiumTicketId = 170001;
    public const int PremiumPointType = 1;
    public int SchemaVersion { get; set; } = 1;
    public int TotalPulls { get; set; }
    public int PaidGems { get; set; }
    public int FreeGems { get; set; }
    public int GachaPoints { get; set; }
    public int AbyssSeals { get; set; }
    /// <summary>可用于票券卡池的独立票券数量。</summary>
    public int GachaTickets { get; set; }
    public Dictionary<int, int> OtherTickets { get; set; } = new();
    /// <summary>回数特典中的非抽卡票道具。抽卡票直接计入对应票券余额。</summary>
    public Dictionary<int, int> MileageItems { get; set; } = new();
    public Dictionary<int, int> OtherPoints { get; set; } = new();
    public Dictionary<int, GachaOfferUsage> OfferUses { get; set; } = new();
    public Dictionary<int, GachaOfferUsage> ExchangeUses { get; set; } = new();
    public List<string> PremiumPickupIds { get; set; } = new();
    public List<string> SelectPickupIds { get; set; } = new();
    /// <summary>重复角色溢出的全局点数。</summary>
    public int DuplicatePoints { get; set; }
    public Dictionary<string, int> CharacterCopies { get; set; } = new();
    public Dictionary<string, int> ConvertedItems { get; set; } = new();
    /// <summary>旧版兼容字段。新代码优先使用 Pools。</summary>
    public Dictionary<string, int> PoolPullCounts { get; set; } = new();
    /// <summary>旧版兼容字段。新代码优先使用 Pools。</summary>
    public Dictionary<string, int> PoolPityCounters { get; set; } = new();
    /// <summary>每个卡池的独立抽数、保底计数与卡池里程。</summary>
    public Dictionary<string, GachaPoolState> Pools { get; set; } = new();
    /// <summary>仅保存抽卡结算摘要，避免把动画或 UI 状态写入存档。</summary>
    public List<GachaHistoryEntry> History { get; set; } = new();

    public int GetTickets(int ticketId) => ticketId == PremiumTicketId ? GachaTickets : OtherTickets.GetValueOrDefault(ticketId);
    public int GetPoints(int pointType) => pointType == PremiumPointType ? GachaPoints : OtherPoints.GetValueOrDefault(pointType);

    public void SetTickets(int ticketId, int value)
    {
        if (ticketId <= 0) throw new ArgumentOutOfRangeException(nameof(ticketId));
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (ticketId == PremiumTicketId) GachaTickets = value;
        else OtherTickets[ticketId] = value;
    }

    public void SetPoints(int pointType, int value)
    {
        if (pointType <= 0) throw new ArgumentOutOfRangeException(nameof(pointType));
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (pointType == PremiumPointType) GachaPoints = value;
        else OtherPoints[pointType] = value;
    }

    // 日服本地模拟日从 JST 05:00 起算，即 UTC 时间加四小时后的日历日。
    internal static int OfferDay(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(4)).DayNumber;

    /// <summary>只判断限次。余额不足时按钮仍能展示需要的消耗。</summary>
    public bool OfferAvailable(GachaOffer offer) => OfferAvailable(offer, DateTime.UtcNow);

    internal bool OfferAvailable(GachaOffer offer, DateTime utc)
    {
        if (offer == null || offer.Id <= 0 || (offer.Count != 1 && offer.Count != 10) ||
            offer.Limit < 0 || (offer.Daily != 0 && offer.Daily != 1) ||
            offer.Points < 0 || offer.PointType < 0 || (offer.Points > 0 && offer.PointType == 0)) return false;
        return offer.Limit == 0 || UsageCount(offer, utc) < offer.Limit;
    }

    private int UsageCount(GachaOffer offer, DateTime utc)
    {
        if (!OfferUses.TryGetValue(offer.Id, out var usage)) return 0;
        return offer.Daily == 1 && usage.Day != OfferDay(utc) ? 0 : usage.Count;
    }

    internal void UseOffer(GachaOffer offer, DateTime utc)
    {
        if (!OfferAvailable(offer, utc)) throw new InvalidOperationException("该抽卡按钮已达上限或配置无效。");
        if (offer.Limit > 0)
            OfferUses[offer.Id] = new GachaOfferUsage(UsageCount(offer, utc) + 1, offer.Daily == 1 ? OfferDay(utc) : 0);
    }

    public GachaPoolState GetPoolState(string poolId)
    {
        if (string.IsNullOrWhiteSpace(poolId)) throw new System.ArgumentException("卡池 ID 不能为空。", nameof(poolId));
        Pools ??= new();
        if (!Pools.TryGetValue(poolId, out var poolState) || poolState == null)
        {
            poolState = new GachaPoolState();
            if (PoolPullCounts != null && PoolPullCounts.TryGetValue(poolId, out var pullCount))
                poolState.PullCount = pullCount;
            if (PoolPityCounters != null && PoolPityCounters.TryGetValue(poolId, out var pityCounter))
                poolState.PityCounter = pityCounter;
            Pools[poolId] = poolState;
        }
        return poolState;
    }
}

public sealed record GachaOfferUsage(int Count, int Day);

/// <summary>某个卡池的持久化进度，不包含临时动画状态。</summary>
public sealed class GachaPoolState
{
    public int PullCount { get; set; }
    public int PityCounter { get; set; }
    public int MileagePoints { get; set; }
}

/// <summary>抽卡历史摘要，用于历史页或调试导出。</summary>
public sealed class GachaHistoryEntry
{
    public long UtcTicks { get; set; }
    public string PoolId { get; set; } = string.Empty;
    public int OfferId { get; set; }
    public int PointType { get; set; }
    public int Points { get; set; }
    public int Count { get; set; }
    public List<string> CharacterIds { get; set; } = new();
}
