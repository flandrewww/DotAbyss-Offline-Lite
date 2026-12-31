using System;
using System.Linq;
using System.Collections.Generic;
using static DotAbyssGacha.GachaUiLayout;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    private void Panel(string title)
    {
        Fill(Full,Black,.61f);
        var r=ConfirmDialog;
        Bevel(r.Inset(-6),Black,10,.63f);
        Bevel(r,0xA4E5FF,7);
        Bevel(r.Inset(5),0x446389,5);
        Bevel(r.Inset(9),0x07040B);
        Fill(new(344,139,1092,61),0x302963);
        Fill(new(344,139,1092,3),0x65549B);
        Text(new(424,137,928,65),title,32);
        Text(new(1371,134,66,65),"×",55,Ink);
        Text(new(1369,131,66,65),"×",54,Cyan);
        Hit(new(1367,135,69,67),Tap.Close);
        Pressed(new(1367,135,69,67),Tap.Close);
    }

    private void Actions(bool enabled=true)
    {
        Button(new(618,768,258,63),"キャンセル",Tap.Close,size:27);
        Button(new(901,768,269,63),"決定",Tap.Apply,true,enabled,27);
    }

    // 整行交给字体统一排版。中日文混排与缩放时避免两个独立文本框相互挤压。
    private void ConfirmLine(float y,string emphasis,string suffix)
    {
        static float Units(string s) => s.Sum(c=>c<128 ? .65f : 1.02f);
        int size=Math.Min(30,(int)(930/(Units(emphasis)+Units(suffix))));
        _c.ConfirmationText(new(386,y,1008,60),emphasis,suffix,size);
    }

    private void Confirmation()
    {
        Panel("ガチャ確認");
        var c=_flow.PendingCost;
        bool ticket=c.Tickets>0;
        bool paid=_flow.PendingOffer.CostType==20;
        long before=ticket?State.GetTickets(c.TicketId):paid?State.PaidGems:(long)State.FreeGems+State.PaidGems;
        long cost=ticket?c.Tickets:(long)c.FreeAbyssGems+c.PaidAbyssGems;
        string item=ticket ? c.TicketId is GachaState.PremiumTicketId or 170016 ? GachaMileage.ItemName(c.TicketId) : "専用チケット"
            : paid?"有償アビスジェム":"アビスジェム";
        ConfirmLine(249,$"{item}×{cost:N0}","を消費して");
        ConfirmLine(310,$"{Pool.Name}を{Ui.PendingCount}回","実行しますか？");
        var box=new GachaRect(429,417,922,228);
        Fill(box,0x211A2F); Border(box,0x522061,4);
        Fill(new(518,493,746,76),Black);
        Fill(new(518,493,147,76),Violet);
        Fill(new(591,500,6,62),0x00A0A3);
        Text(new(521,493,68,76),"所持",22);
        if(ticket) Icon(new(600,500,61,61),"ticket_"+c.TicketId);
        else Gem(new(607,508,46,46));
        RightAmount(new(673,493,263,76),before);
        Text(new(938,491,54,76),"▶",27,0xCCDAFA);
        if (before>=cost) RightAmount(new(997,493,252,76),before-cost,0xFF9745);
        else
        {
            Text(new(998,493,248,76),$"不足  {cost-before:N0}",27,0xFF7098);
            Text(new(405,661,970,64),item+"が不足しています。  ＋ から補充できます。",24,0xFF7098);
        }
        if (!ticket)
            Text(new(464,573,850,55),$"消費内訳    無償  {c.FreeAbyssGems:N0}    /    有償  {c.PaidAbyssGems:N0}",22,0xDED5F0);
        Actions(before>=cost);
    }

    private void Supply()
    {
        if (_customSupply) { CustomSupply(); return; }
        Panel("シミュレーター専用  /  補充");
        Text(new(418,235,940,64),"ローカルの所持数に追加しますか？",29,Green);
        Text(new(401,318,974,78),$"無償ジェム     {State.FreeGems:N0}    →    {State.FreeGems+3000L:N0}",29);
        Text(new(401,402,974,78),$"有償ジェム     {State.PaidGems:N0}    →    {State.PaidGems+1500L:N0}",29);
        if (Ticket>0)
        {
            Icon(new(483,496,66,66),"ticket_"+Ticket);
            Text(new(554,493,696,76),$"チケット     {State.GetTickets(Ticket):N0}    →    {State.GetTickets(Ticket)+(long)GiftTickets:N0}",28);
        }
        Text(new(397,570,981,55),"このシミュレーター内だけで使用できます。",22,0xD9C9F3);
        Button(new(693,640,388,64),"自定义数量",Tap.CustomSupply,size:27);
        Actions();
    }

    // 只编辑当前池关联的资源，按保存前不触碰原存档。
    private readonly string[] _amounts = new string[4];
    private bool _customSupply, _replaceAmount;
    private int _field;
    internal bool EditingSupply => Visible && Modal == Sheet.Supply && _customSupply;

    private void StartCustomSupply()
    {
        _customSupply = _replaceAmount = true;
        _field = 0;
        _amounts[0] = State.FreeGems.ToString();
        _amounts[1] = State.PaidGems.ToString();
        _amounts[2] = State.GetTickets(Ticket).ToString();
        _amounts[3] = State.GetPoints(Point).ToString();
    }

    private bool HasAmount(int i) => i < 2 || (i == 2 ? Ticket > 0 : Point > 0);
    private static bool ValidAmount(string s) => s.Length is > 0 and <= 9 && s.All(c => c >= '0' && c <= '9');
    private bool AmountsValid()
    {
        for (int i=0; i<_amounts.Length; i++)
            if (HasAmount(i) && !ValidAmount(_amounts[i])) return false;
        return true;
    }

    internal void TypeAmount(string text, bool clear, bool next)
    {
        if (!EditingSupply) return;
        string value = clear ? "" : _amounts[_field];
        foreach (char c in text ?? "")
        {
            if (c == '\b')
                value = _replaceAmount || value.Length == 0 ? "" : value[..^1];
            else if (c is >= '0' and <= '9' or '-' or '.' or '+')
            {
                if (_replaceAmount || value == "0") value = "";
                if (value.Length < 10) value += c;
            }
            else continue;
            _replaceAmount = false;
        }
        _amounts[_field] = value;
        if (next)
        {
            do { _field = (_field + 1) % 4; } while (!HasAmount(_field));
            _replaceAmount = true;
        }
    }

    private void AdjustSupply(int index)
    {
        _field = index / 2;
        int unit = _field < 2 ? 3000 : _field == 2 ? GiftTickets : 10;
        int before = ValidAmount(_amounts[_field]) ? int.Parse(_amounts[_field]) : 0;
        _amounts[_field] = Math.Clamp(before + (index%2 == 0 ? -unit : unit),0,999999999).ToString();
        _replaceAmount = true;
    }

    private void CustomSupply()
    {
        Panel("自定义抽卡物资");
        Text(new(381,212,1018,49),Pool.Name,24,Green);
        int row = 0;
        for (int i=0; i<4; i++)
        {
            if (!HasAmount(i)) continue;
            int y = 273 + row++ * 94;
            string label = i switch
            {
                0 => "免费宝石", 1 => "付费宝石",
                2 => (Ticket == 170002 ? "碎片" : "抽卡券") + "  " + Ticket,
                _ => "兑换积分  " + Point
            };
            Text(new(379,y,271,64),label,26);
            var r = new GachaRect(672,y,332,65);
            Fill(r,0x211A2F);
            Border(r,!ValidAmount(_amounts[i]) ? Red : _field == i ? Cyan : Violet);
            string cursor = _field == i && !_replaceAmount && _now % 1 < .5f ? "|" : "";
            Text(r, _amounts[i]+cursor,28,_field == i ? Cyan : White);
            Hit(r,Tap.SelectAmount,i);
            int step = i < 2 ? 3000 : i == 2 ? GiftTickets : 10;
            Button(new(1030,y,155,60),"-"+step,Tap.AdjustAmount,index:i*2);
            Button(new(1203,y,155,60),"+"+step,Tap.AdjustAmount,index:i*2+1);
        }
        bool valid = AmountsValid();
        Text(new(371,658,1030,66),valid ? "点击数字后直接输入目标数量，Tab 切换。相同编号的券和积分在各池共用。"
            : "请输入 0 到 999999999 之间的整数。",23,valid ? 0xD9C9F3 : 0xFF7098);
        Button(new(467,768,248,63),"还原",Tap.ResetAmounts);
        Button(new(761,768,248,63),"取消",Tap.Close);
        Button(new(1055,768,248,63),"保存",Tap.Apply,true,valid);
    }

    private void Picks()
    {
        int need=Pool.Definition.RequiredPicks;
        Panel($"ピックアップ設定     {_choices.Count} / {need}");
        for (int i=0;i<Pool.PickupChoices.Length;i++)
        {
            string id=Pool.PickupChoices[i].ToString();
            int n=_choices.IndexOf(id);
            var r=new GachaRect(370+i%6*174,218+i/6*88,167,83);
            Fill(r,n>=0?0x795229:0x27243C);
            Icon(new(r.X+3,r.Y+3,76,76),"face_"+id);
            Text(new(r.X+79,r.Y+14,85,51),_names[id],17);
            Border(r,n>=0?GoldColor:0x504568,n>=0?4:2);
            if (n>=0)
            {
                Fill(new(r.X+2,r.Y+2,25,25),GoldColor);
                Text(new(r.X+2,r.Y+2,25,25),(n+1).ToString(),18,Ink);
            }
            Hit(r,Tap.Pick,i);
        }
        Actions(_choices.Count==need);
    }

    private void Pager(int count, int per)
    {
        _pages=Math.Max(1,(count+per-1)/per);
        _page=Math.Clamp(_page,0,_pages-1);
        Button(new(529,773,181,54),"前へ",Tap.Prev,enabled:_page>0);
        Text(new(722,766,333,65),$"{_page+1}  /  {_pages}",25);
        Button(new(1068,773,181,54),"次へ",Tap.Next,enabled:_page+1<_pages);
    }

    private void Rates()
    {
        Panel("詳細 / 提供割合");
        var entries=Pool.Definition.Entries;
        if (Pool.Definition.RequiredPicks>0 && entries.All(x=>!x.Featured))
        {
            Text(new(420,350,925,115),"キャラを選択してから提供割合を確認してください。",27);
            Button(new(641,680,493,61),"ピックアップ設定",Tap.Picks,true);
            return;
        }
        var list=entries.Where(x=>x.Weight>0).OrderByDescending(x=>x.Featured).ThenByDescending(x=>x.Rarity).ToList();
        const int per=9;
        Pager(list.Count,per);
        Text(new(380,205,1014,55),Pool.Name,27,Green);
        bool ten=Pool.Offers.Any(x=>x.Count==10);
        Text(new(516,258,401,43),"キャラ",21,0xD9C5FD);
        Text(new(920,258,205,43),"通常",21,0xD9C5FD);
        if (ten) Text(new(1134,258,246,43),"10連の10枠目",21,0xD9C5FD);
        int n=0;
        foreach(var e in list.Skip(_page*per).Take(per))
        {
            float y=305+46*n++;
            Fill(new(382,y,1011,43),n%2==1?0x29223E:0x19152B);
            long sum=list.Where(x=>x.Rarity==e.Rarity).Sum(x=>(long)x.Weight);
            string Rate(int[] weights) => (weights[(int)e.Rarity-1]/100d*e.Weight/sum).ToString("F4")+"%";
            Text(new(390,y,124,43),e.Rarity.ToString(),22,Tier(e.Rarity));
            Text(new(516,y,401,43),(e.Featured?"★  ":"")+e.DisplayName,20);
            Text(new(920,y,205,43),Rate(Pool.RarityWeights),20);
            if (ten) Text(new(1134,y,246,43),Rate(Pool.GuaranteedRarityWeights),20);
        }
        Text(new(388,719,1004,42),Pool.Id==120?"ローカル推定値  /  選択したキャラの提供割合を反映":"シミュレーター内の提供割合",18,0xBBAAD3);
    }

    private void History()
    {
        Panel($"ガチャ履歴     累計 {State.TotalPulls:N0} 回");
        const int per=5;
        Pager(State.History.Count,per);
        if(State.History.Count==0) Text(new(416,362,938,117),"履歴はありません",29);
        int n=0;
        foreach(var h in State.History.AsEnumerable().Reverse().Skip(_page*per).Take(per))
        {
            float y=224+n++*106;
            var p=_map.Pools.FirstOrDefault(x=>x.Definition.PoolId==h.PoolId);
            Fill(new(376,y,1020,99),0x231C39);
            var time=new DateTime(h.UtcTicks,DateTimeKind.Utc).ToLocalTime();
            Text(new(389,y,993,45),$"{time:MM/dd HH:mm}     {p?.Name??h.PoolId}     ×{h.Count}    +{h.Points} pt",21,Green);
            Text(new(392,y+44,981,46),string.Join("  /  ",h.CharacterIds.Select(id=>_names.GetValueOrDefault(id,id))),20);
        }
    }

    private void Inventory()
    {
        Panel("所持キャラ / ガチャポイント");
        Button(new(366,147,206,42),"所持アイテム",Tap.Goods,size:19);
        if (Point>0) Button(new(1186,147,159,42),"交換所",Tap.Shop,size:20);
        Text(new(370,217,1034,55),$"ガチャポイント    {State.GachaPoints:N0}     UP    {State.GetPoints(2):N0}     W UP    {State.GetPoints(4):N0}",26,Green);
        Text(new(380,275,1014,47),$"重複ポイント   {State.DuplicatePoints:N0}       印章   {State.AbyssSeals:N0}       キャラ   {State.CharacterCopies.Count:N0} 体",23);
        var list=State.CharacterCopies.OrderByDescending(x=>x.Value).ThenBy(x=>x.Key).ToArray();
        const int per=8;
        Pager(list.Length,per);
        if (list.Length==0) Text(new(404,421,975,108),"獲得したキャラはありません",24);
        int i=0;
        foreach (var pair in list.Skip(per*_page).Take(per))
        {
            float y=331+i++*52;
            Fill(new(382,y,1011,49),0x29223E);
            Icon(new(394,y+1,47,47),"face_"+pair.Key);
            Text(new(452,y,449,49),_names.GetValueOrDefault(pair.Key,pair.Key),22);
            Text(new(907,y,481,49),$"獲得  {pair.Value}     純真結晶  {State.ConvertedItems.GetValueOrDefault("crystal:"+pair.Key)}",22,0xFFDF8B);
        }
    }
}
