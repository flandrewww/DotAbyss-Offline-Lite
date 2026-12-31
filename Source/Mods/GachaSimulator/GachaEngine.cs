using System;
using System.Linq;

namespace DotAbyssGacha;

/// <summary>与 Unity/UI 无关的抽卡结算器。可以先用它验证规则，再接入视觉层。</summary>
public sealed class GachaEngine
{
    private readonly Random _random;

    public GachaEngine(Random random = null)
    {
        _random = random ?? new Random();
    }

    public GachaPullResult Pull(GachaState state, GachaPoolDefinition pool, int count) =>
        Pull(state, pool, count, null);

    public GachaPullResult Pull(GachaState state, GachaPoolDefinition pool, GachaOffer offer) =>
        Pull(state, pool, offer?.Count ?? throw new ArgumentNullException(nameof(offer)), null, offer);

    // 所有易失败的工作（包括落盘）只操作副本。原对象在成功时原地接收新状态。
    internal GachaPullResult Pull(GachaState state, GachaPoolDefinition pool, int count, Action<GachaState> save,
        GachaOffer offer = null, GachaCost expectedCost = null)
    {
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (pool == null) throw new ArgumentNullException(nameof(pool));
        if (count != 1 && count != 10) throw new ArgumentOutOfRangeException(nameof(count));
        if (string.IsNullOrWhiteSpace(pool.PoolId) || pool.Entries == null ||
            pool.Entries.Any(x => x == null || x.Weight < 0 || (x.Weight > 0 &&
                (string.IsNullOrWhiteSpace(x.CharacterId) || x.Rarity < GachaRarity.R || x.Rarity > GachaRarity.SSR))) ||
            pool.RequiredPicks < 0 ||
            (pool.RequiredPicks > 0 && pool.Entries.Count(x => x.Featured) != pool.RequiredPicks) ||
            !pool.HasEntriesAtOrAbove(GachaRarity.R))
            throw new InvalidOperationException("卡池缺少有效角色或权重配置有误。");
        var utc = DateTime.UtcNow;
        if (offer != null)
        {
            if (pool.Offers == null || !pool.Offers.Contains(offer) || pool.Offers.Count(x => x?.Id == offer.Id) != 1 ||
                offer.Count != count || !state.OfferAvailable(offer, utc))
                throw new InvalidOperationException("抽卡按钮已变更、不可用或已达次数上限。");
        }
        else if (pool.Offers?.Count > 0)
            throw new InvalidOperationException("此卡池需要指定抽卡按钮。");
        var cost = offer?.ResolveCost(state) ?? pool.ResolveCost(count);
        if (expectedCost != null && !expectedCost.SamePayment(cost))
            throw new InvalidOperationException("抽卡消耗已变更，请取消并重新确认。");
        if (cost.PaidAbyssGems < 0 || cost.FreeAbyssGems < 0 || cost.Tickets < 0 || pool.MileagePointsPerPull < 0)
            throw new InvalidOperationException("抽卡消耗和里程不能为负数。");
        EnsureCanPay(state, cost);

        var draft = Draft(state);
        var result = Settle(draft, pool, count, cost, offer, utc);
        save?.Invoke(draft);
        CopyState(draft, state);
        return result;
    }

    internal static GachaState Draft(GachaState state)
    {
        var draft = new GachaState();
        CopyState(state, draft);
        draft.OtherTickets = new(state.OtherTickets);
        draft.MileageItems = new(state.MileageItems);
        draft.OtherPoints = new(state.OtherPoints);
        draft.OfferUses = new(state.OfferUses);
        draft.ExchangeUses = new(state.ExchangeUses);
        draft.PremiumPickupIds = new(state.PremiumPickupIds);
        draft.SelectPickupIds = new(state.SelectPickupIds);
        draft.CharacterCopies = new(state.CharacterCopies, state.CharacterCopies.Comparer);
        draft.ConvertedItems = new(state.ConvertedItems, state.ConvertedItems.Comparer);
        draft.PoolPullCounts = state.PoolPullCounts == null ? new() : new(state.PoolPullCounts, state.PoolPullCounts.Comparer);
        draft.PoolPityCounters = state.PoolPityCounters == null ? new() : new(state.PoolPityCounters, state.PoolPityCounters.Comparer);
        draft.Pools = state.Pools == null ? new() : state.Pools.ToDictionary(p => p.Key, p =>
            p.Value == null ? null : new GachaPoolState
            {
                PullCount = p.Value.PullCount,
                PityCounter = p.Value.PityCounter,
                MileagePoints = p.Value.MileagePoints
            }, state.Pools.Comparer);
        draft.History = state.History?.ConvertAll(x => new GachaHistoryEntry
        {
            PoolId = x.PoolId, UtcTicks = x.UtcTicks, Count = x.Count,
            OfferId = x.OfferId, PointType = x.PointType, Points = x.Points,
            CharacterIds = new(x.CharacterIds)
        }) ?? new();

        return draft;
    }

    internal static void CopyState(GachaState source, GachaState target)
    {
        target.SchemaVersion = source.SchemaVersion;
        target.TotalPulls = source.TotalPulls;
        target.PaidGems = source.PaidGems;
        target.FreeGems = source.FreeGems;
        target.GachaPoints = source.GachaPoints;
        target.AbyssSeals = source.AbyssSeals;
        target.GachaTickets = source.GachaTickets;
        target.OtherTickets = source.OtherTickets;
        target.MileageItems = source.MileageItems;
        target.OtherPoints = source.OtherPoints;
        target.OfferUses = source.OfferUses;
        target.ExchangeUses = source.ExchangeUses;
        target.PremiumPickupIds = source.PremiumPickupIds;
        target.SelectPickupIds = source.SelectPickupIds;
        target.DuplicatePoints = source.DuplicatePoints;
        target.CharacterCopies = source.CharacterCopies;
        target.ConvertedItems = source.ConvertedItems;
        target.PoolPullCounts = source.PoolPullCounts;
        target.PoolPityCounters = source.PoolPityCounters;
        target.Pools = source.Pools;
        target.History = source.History;
    }

    private GachaPullResult Settle(GachaState state, GachaPoolDefinition pool, int count, GachaCost cost,
        GachaOffer offer, DateTime utc)
    {
        var poolState = state.GetPoolState(pool.PoolId);
        var points = offer?.Points ?? checked(pool.MileagePointsPerPull * count);
        if (offer != null) state.UseOffer(offer, utc);
        var result = new GachaPullResult
        {
            PoolId = pool.PoolId,
            OfferId = offer?.Id ?? 0,
            PointType = offer?.PointType ?? GachaState.PremiumPointType,
            Count = count,
            Cost = cost,
            MileageBefore = offer == null ? poolState.MileagePoints : state.GetPoints(offer.PointType)
        };
        Pay(state, cost);

        for (var index = 0; index < count; index++)
        {
            var lastOfTen = count == 10 && index == count - 1;
            var minimum = lastOfTen && pool.GuaranteedRarityWeights == null && pool.HasEntriesAtOrAbove(pool.TenGuaranteeMinRarity)
                ? pool.TenGuaranteeMinRarity
                : GachaRarity.R;
            var entry = pool.Roll(_random, minimum, lastOfTen);
            var item = ApplyEntry(state, entry);
            result.Items.Add(item);
            checked
            {
                state.TotalPulls++;
                poolState.PullCount++;
                poolState.PityCounter = entry.Rarity == GachaRarity.SSR ? 0 : poolState.PityCounter + 1;
            }
        }

        state.PoolPullCounts[pool.PoolId] = poolState.PullCount;
        state.PoolPityCounters[pool.PoolId] = poolState.PityCounter;

        checked
        {
            poolState.MileagePoints += points;
            if (points > 0) state.SetPoints(result.PointType, state.GetPoints(result.PointType) + points);
        }
        result.MileageAfter = offer == null ? poolState.MileagePoints : state.GetPoints(offer.PointType);
        GachaMileage.Award(state, result);
        state.History.Add(new GachaHistoryEntry
        {
            UtcTicks = utc.Ticks,
            PoolId = pool.PoolId,
            OfferId = result.OfferId,
            PointType = result.PointType,
            Points = points,
            Count = count,
            CharacterIds = result.Items.ConvertAll(x => x.CharacterId)
        });
        if (state.History.Count > 2000)
            state.History.RemoveRange(0, state.History.Count - 2000);
        return result;
    }

    private static void EnsureCanPay(GachaState state, GachaCost cost)
    {
        if (cost.PaidAbyssGems > state.PaidGems ||
            cost.FreeAbyssGems > state.FreeGems ||
            cost.Tickets > state.GetTickets(cost.TicketId))
            throw new InvalidOperationException("抽卡资源不足。");
    }

    private static void Pay(GachaState state, GachaCost cost)
    {
        state.PaidGems -= cost.PaidAbyssGems;
        state.FreeGems -= cost.FreeAbyssGems;
        if (cost.Tickets > 0) state.SetTickets(cost.TicketId, state.GetTickets(cost.TicketId) - cost.Tickets);
    }

    internal static GachaResultItem ApplyEntry(GachaState state, GachaEntryDefinition entry)
    {
        state.CharacterCopies.TryGetValue(entry.CharacterId, out var previousCopies);
        state.CharacterCopies[entry.CharacterId] = checked(previousCopies + 1);
        var item = new GachaResultItem
        {
            CharacterId = entry.CharacterId,
            DisplayName = entry.DisplayName,
            Rarity = entry.Rarity,
            ResultArtKey = entry.ResultArtKey,
            IsNew = previousCopies == 0
        };
        if (previousCopies > 0)
        {
            var rule = entry.DuplicateRule ?? new DuplicateConversionRule();
            if (rule.SealFromCopy > 0 && previousCopies + 1 >= rule.SealFromCopy)
            {
                if (rule.SealsPerDuplicate < 0) throw new InvalidOperationException("重复角色印章数量不能为负数。");
                state.AbyssSeals = checked(state.AbyssSeals + rule.SealsPerDuplicate);
                item.AbyssSealGain = rule.SealsPerDuplicate;
                return item;
            }
            var crystalKey = "crystal:" + entry.CharacterId;
            state.ConvertedItems.TryGetValue(crystalKey, out var currentCrystals);
            var wanted = Math.Max(0, rule.CrystalPerDuplicate);
            var available = rule.CrystalCap > 0 ? Math.Max(0, rule.CrystalCap - currentCrystals) : wanted;
            var crystalGain = Math.Min(wanted, available);
            state.ConvertedItems[crystalKey] = checked(currentCrystals + crystalGain);
            var overflowCrystals = wanted - crystalGain;
            var wantedPoints = checked(overflowCrystals * Math.Max(0, rule.PointsPerCrystalOverflow));
            var availablePoints = rule.PointCap > 0 ? Math.Max(0, rule.PointCap - state.DuplicatePoints) : wantedPoints;
            var pointGain = Math.Min(wantedPoints, availablePoints);
            state.DuplicatePoints = checked(state.DuplicatePoints + pointGain);
            var overflowPoints = wantedPoints - pointGain;
            var sealGain = checked(overflowPoints * Math.Max(0, rule.SealsPerPointOverflow));
            state.AbyssSeals = checked(state.AbyssSeals + sealGain);
            item.DuplicateCrystalGain = crystalGain;
            item.DuplicatePointGain = pointGain;
            item.AbyssSealGain = sealGain;
        }
        return item;
    }
}

