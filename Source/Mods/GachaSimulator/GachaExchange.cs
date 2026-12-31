using System;
using System.Collections.Generic;
using System.Linq;

namespace DotAbyssGacha;

internal sealed record ExchangeItem(int Id, int PointType, int ItemId, int CharacterId,
    int Quantity, int Price, int Limit, bool Monthly, string Name);

/// <summary>X 版历次卡池的积分商店。保留旧商品，仅月限按模拟日历滚动。</summary>
internal static class GachaExchange
{
    internal const int BoxId = 190017;
    internal const int NewYearBoxId = 190055;
    internal static bool IsBox(int id) => id is BoxId or NewYearBoxId;
    private const int TicketId = 170011;
    // m_items[5] 指向 m_item_selectable_groups 的第 17 组，三选一。
    internal static readonly IReadOnlyList<int> BoxChoices = Array.AsReadOnly(new[] {1300030,1300033,1300023});

    // m_exchange_categories 1、11、22、23 以 170 类型的代币 1、2、4、5 结算。
    // m_exchange_lineups[5..7] 为限次周期、上限与价格。203/254 是常驻兑换专属角色。
    private static readonly ExchangeItem[] Items =
    {
        new(101,1,TicketId,0,1,200,2,true,"SSR確定プレミアムガチャチケット"),
        new(102,1,BoxId,0,1,200,2,true,"選べるSSRキャラBOX【プレミアム1弾】"),
        new(256,2,0,1300070,1,200,10,false,"メリノ"),
        new(259,2,0,1300073,1,200,10,false,"【アビス】ベリサ"),
        new(258,2,0,1300072,1,200,10,false,"【新年】マリナ"),
        new(257,2,0,1300071,1,200,10,false,"ツヅラ"),
        new(260,2,0,1300037,1,200,10,false,"クリスティ"),
        new(255,2,0,1300069,1,200,10,false,"バーレント"),
        new(253,2,0,1300068,1,200,10,false,"カテル"),
        new(254,2,0,1300067,1,200,10,false,"チィ"),
        new(203,2,0,1300041,1,200,10,false,"メリッサ"),
        new(1101,4,0,1300065,1,200,10,false,"フレア"),
        new(1102,4,0,1300066,1,200,10,false,"アクア"),
        new(1103,4,160012,0,50,200,2,false,"【SSR確定】探索者の証・大勲"),
        new(1104,4,160005,0,5,20,20,false,"光輝の誓願・招集"),
        new(1105,4,160011,0,5,10,20,false,"【SR以上】探索者の証・招集"),
        new(1201,5,0,1300073,1,150,1,false,"【アビス】ベリサ"),
        new(1202,5,NewYearBoxId,0,1,150,1,false,"選べるSSRキャラBOX【27’新年】"),
        new(1203,5,160011,0,5,10,20,false,"【SR以上】探索者の証・招集")
    };

    private static readonly Dictionary<int,IReadOnlyList<ExchangeItem>> Shops =
        Items.GroupBy(i=>i.PointType).ToDictionary(g=>g.Key,
            g=>(IReadOnlyList<ExchangeItem>)Array.AsReadOnly(g.ToArray()));
    private static readonly HashSet<GachaState> Pending = new();

    internal static IReadOnlyList<ExchangeItem> List(int pointType) =>
        Shops.TryGetValue(pointType,out var items) ? items : Array.Empty<ExchangeItem>();

    internal static bool IsInventoryItem(int id) => IsBox(id) || id is 160012 or 160005 or 160011;

    internal static string ItemName(int id) =>
        (id>0 ? Items.FirstOrDefault(i=>i.ItemId==id)?.Name : null)
            ?? throw new InvalidOperationException($"未知兑换道具 {id}");

    private static int Period(ExchangeItem item, DateTime utc)
    {
        if (!item.Monthly) return 0;
        var date=DateOnly.FromDayNumber(GachaState.OfferDay(utc));
        return date.DayNumber-date.Day+1;
    }

    internal static bool ValidUsage(int id, GachaOfferUsage usage)
    {
        var item=Items.FirstOrDefault(i=>i.Id==id);
        if (item==null || usage==null || usage.Count<0 || usage.Count>item.Limit) return false;
        return item.Monthly ? usage.Day>=0 && usage.Day<=DateOnly.MaxValue.DayNumber &&
            DateOnly.FromDayNumber(usage.Day).Day==1 : usage.Day==0;
    }

    internal static int Remaining(GachaState state, ExchangeItem item, DateTime? utc=null)
    {
        if (!state.ExchangeUses.TryGetValue(item.Id,out var usage)) return item.Limit;
        if (!ValidUsage(item.Id,usage)) throw new InvalidOperationException("兑换次数记录无效。");
        int period=Period(item,utc??DateTime.UtcNow);
        // 系统时间回退时不能再领取上个月的额度。
        if (period<usage.Day) return 0;
        return period==usage.Day ? item.Limit-usage.Count : item.Limit;
    }

    internal static GachaResultItem Buy(GachaState state, GachaUiResourceMap map, int id,
        Action<GachaState> save, DateTime? utc=null)
    {
        var item=Items.FirstOrDefault(i=>i.Id==id) ?? throw new InvalidOperationException("兑换商品不存在。");
        var now=utc??DateTime.UtcNow;
        return Commit(state,save,draft=>
        {
            int left=Remaining(draft,item,now);
            if (left==0) throw new InvalidOperationException("兑换次数已达上限。");
            int points=draft.GetPoints(item.PointType);
            if (points<item.Price) throw new InvalidOperationException("抽卡积分不足。");
            draft.SetPoints(item.PointType,points-item.Price);
            draft.ExchangeUses[id]=new GachaOfferUsage(item.Limit-left+1,Period(item,now));
            if (item.CharacterId!=0) return GrantCharacter(draft,map,item.CharacterId);

            int owned=item.ItemId==TicketId ? draft.GetTickets(TicketId) :
                draft.MileageItems.GetValueOrDefault(item.ItemId);
            int total=checked(owned+item.Quantity);
            if (total>999999) throw new InvalidOperationException("超出道具持有上限。");
            if (item.ItemId==TicketId) draft.SetTickets(TicketId,total);
            else draft.MileageItems[item.ItemId]=total;
            return null;
        });
    }

    internal static GachaResultItem OpenBox(GachaState state,GachaUiResourceMap map,
        int characterId,Action<GachaState> save,int boxId=BoxId)
    {
        if (!IsBox(boxId) || !(boxId==BoxId ? BoxChoices.Contains(characterId) :
            map.NewYearBox.Any(c=>c.Id==characterId)))
            throw new InvalidOperationException("角色不属于此自选箱。");
        return Commit(state,save,draft=>
        {
            int count=draft.MileageItems.GetValueOrDefault(boxId);
            if (count<=0) throw new InvalidOperationException("自选箱数量不足。");
            if (count==1) draft.MileageItems.Remove(boxId);
            else draft.MileageItems[boxId]=count-1;
            return GrantCharacter(draft,map,characterId);
        });
    }

    private static GachaResultItem GrantCharacter(GachaState draft,GachaUiResourceMap map,int id)
    {
        string key=id.ToString();
        var entry=map.Pools.SelectMany(p=>p.Definition.Entries).FirstOrDefault(e=>e.CharacterId==key);
        if (entry==null) map.ExchangeCharacters?.TryGetValue(key,out entry);
        if (entry==null || entry.CharacterId!=key || entry.Rarity!=GachaRarity.SSR || entry.DuplicateRule==null)
            throw new InvalidOperationException("兑换角色配置无效。");
        return GachaEngine.ApplyEntry(draft,entry);
    }

    // 落盘时的回调不能再次消费同一份余额。兑换和开箱都不触发抽数、保底、特典或抽卡历史。
    private static GachaResultItem Commit(GachaState state,Action<GachaState> save,
        Func<GachaState,GachaResultItem> change)
    {
        if (state==null || save==null) throw new InvalidOperationException("兑换缺少存档。");
        lock (Pending)
            if (!Pending.Add(state)) throw new InvalidOperationException("兑换正在进行。");
        try
        {
            var draft=GachaEngine.Draft(state);
            var result=change(draft);
            save(draft);
            GachaEngine.CopyState(draft,state);
            return result;
        }
        finally { lock (Pending) Pending.Remove(state); }
    }
}
