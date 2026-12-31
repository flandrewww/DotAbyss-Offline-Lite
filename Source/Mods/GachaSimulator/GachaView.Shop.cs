using System;
using System.Collections.Generic;
using System.Linq;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    private ExchangeItem _product;
    private Sheet _boxFrom, _goodsFrom;
    private int _boxChoice, _boxId=GachaExchange.BoxId;
    private int Boxes => GachaMileage.Owned(State,_boxId);
    private string Currency => Point switch { 2=>"ピックアップ", 4=>"Wピックアップ", 5=>"【アビス】ベリサ", _=>"プレミアム" };

    private void ItemIcon(GachaRect r,int itemId,int characterId=0)
    {
        if (characterId!=0) Icon(r,"face_"+characterId);
        else if (!Icon(r,"ticket_"+itemId) && !Icon(r,"shop_"+itemId)) Icon(r,"mileage_"+itemId);
    }

    private void Shop()
    {
        Panel("ガチャポイント交換所");
        Button(new(369,147,206,42),"所持アイテム",Tap.Goods,size:19);
        Button(new(1164,147,181,42),"所持キャラ",Tap.Inventory,size:19);
        Text(new(395,210,636,62),Currency+"ガチャポイント",25);
        Fill(new(1035,217,342,49),Violet);
        Icon(new(1058,220,43,43),"point_"+Point);
        Text(new(1107,217,256,49),State.GetPoints(Point).ToString("N0"),26,Green);
        int i=0;
        var items=GachaExchange.List(Point);
        const int per=5;
        if (items.Count>per) Pager(items.Count,per);
        foreach (var item in items.Skip(_page*per).Take(per))
        {
            int left=GachaExchange.Remaining(State,item);
            float y=285+95*i++;
            Fill(new(382,y,1011,89),0x27243C);
            Fill(new(391,y+6,77,77),0x100C1E);
            ItemIcon(new(393,y+8,73,73),item.ItemId,item.CharacterId);
            Text(new(478,y+4,516,44),item.Name+"  ×"+item.Quantity,22);
            Text(new(478,y+46,516,35),(item.Monthly?"今月の残り":"残り")+"   "+left+" / "+item.Limit+" 回",19,0xD4C6EF);
            Icon(new(1007,y+23,44,44),"point_"+Point);
            Text(new(1057,y+11,117,64),item.Price.ToString("N0"),25,State.GetPoints(Point)>=item.Price?White:0xFF889A);
            Button(new(1184,y+15,188,55),left>0?"交換":"交換済",Tap.Buy,true,left>0,23,item.Id);
        }
        if (Point is 1 or 5)
        {
            if (Point==1) Text(new(381,527,1015,58),"月ごとの交換回数は毎月1日 5:00（日本時間）にリセットされます。",21,0xCFBDE6);
            int box=Point==1?GachaExchange.BoxId:GachaExchange.NewYearBoxId;
            int count=GachaMileage.Owned(State,box);
            Text(new(387,596,1004,62),GachaExchange.ItemName(box)+"       所持数  "+count,25);
            Button(new(688,685,398,63),"BOXを開ける",Tap.Box,true,count>0,index:box);
        }
        else if (items.Count<=per) Text(new(380,768,1014,55),"交換したキャラやアイテムは所持一覧で確認できます。",21,0xCFBDE6);
    }

    private void Purchase()
    {
        var item=_product;
        Panel("交換確認");
        var points=State.GetPoints(Point);
        int remaining=GachaExchange.Remaining(State,item);
        ItemIcon(new(829,223,121,121),item.ItemId,item.CharacterId);
        Text(new(408,352,962,59),item.Name+"  ×"+item.Quantity,30,GoldColor);
        Text(new(391,414,995,56),Currency+"ガチャポイントを消費して交換しますか？",26);
        Fill(new(490,496,799,87),0x2F2944);
        Icon(new(535,506,66,66),"point_"+Point);
        Text(new(619,498,272,83),points.ToString("N0"),31);
        Text(new(897,498,69,83),"▶",29,0xBFADDB);
        Text(new(974,498,285,83),(points-item.Price).ToString("N0"),31,0xFF9749);
        Text(new(408,595,960,61),remaining<1?"交換回数が上限に達しました。":
            points<item.Price?"ガチャポイントが不足しています。":"交換可能回数    あと "+remaining+" 回",
            24,remaining<1 || points<item.Price?0xFF7795:Green);
        if (item.CharacterId>0) Ownership(item.CharacterId,666);
        if (item.ItemId==GachaExchange.BoxId)
            Text(new(395,663,986,61),"選択対象     "+string.Join("  /  ",GachaExchange.BoxChoices.Select(x=>_names[x.ToString()])),21);
        if (item.ItemId==GachaExchange.NewYearBoxId)
            Text(new(395,663,986,61),$"対象SSRキャラ {_map.NewYearBox.Count} 体から1体を選択できます。",21);
        Actions(remaining>0 && points>=item.Price);
    }

    private void Trade()
    {
        var item=_product;
        if (item.PointType!=Point || State.GetPoints(Point)<item.Price || GachaExchange.Remaining(State,item)<1) return;
        var granted=GachaExchange.Buy(State,_map,item.Id,_save);
        Modal=Sheet.Shop;
        Notice(granted==null?item.Name+"  ×"+item.Quantity+"  を獲得しました。":GrantMessage(granted));
    }

    private static string GrantMessage(GachaResultItem item)
    {
        if (item.IsNew) return "NEW     "+item.DisplayName+" を獲得しました。";
        var payments=new List<string>();
        if (item.DuplicateCrystalGain>0) payments.Add("純真結晶 ×"+item.DuplicateCrystalGain);
        if (item.DuplicatePointGain>0) payments.Add("重複ポイント +"+item.DuplicatePointGain);
        if (item.AbyssSealGain>0) payments.Add("印章 ×"+item.AbyssSealGain);
        return item.DisplayName+"    "+string.Join("  /  ",payments);
    }

    private void Goods()
    {
        Panel("所持アイテム");
        Button(new(366,147,206,42),"所持キャラ",Tap.Inventory,size:19);
        if (Point>0) Button(new(1186,147,159,42),"交換所",Tap.Shop,size:20);
        var items=_map.Pools.SelectMany(p=>p.Offers).Select(o=>o.TicketId).Where(id=>id>0)
            .Concat(State.MileageItems.Keys).Distinct().Where(id=>GachaMileage.Owned(State,id)>0)
            .OrderByDescending(GachaExchange.IsBox).ThenBy(id=>id).ToList();
        const int per=6;
        Pager(items.Count,per);
        if (items.Count==0) Text(new(392,386,993,117),"所持アイテムはありません",26);
        int n=0;
        foreach (int id in items.Skip(_page*per).Take(per))
        {
            float y=228+n++*87;
            Fill(new(382,y,1011,81),0x27243C);
            ItemIcon(new(401,y+6,69,69),id);
            Text(new(488,y,531,81),GachaMileage.ItemName(id),22);
            Text(new(1027,y,151,81),"× "+GachaMileage.Owned(State,id).ToString("N0"),23,Green);
            if (GachaExchange.IsBox(id)) Button(new(1192,y+11,173,54),"開ける",Tap.Box,true,index:id);
        }
    }

    private void Box()
    {
        bool newYear=_boxId==GachaExchange.NewYearBoxId;
        Panel(newYear?"選べるSSRキャラBOX【27’新年】":"選べるSSRキャラBOX");
        Text(new(407,223,962,54),"キャラを1体選択してください。     BOX所持数  "+Boxes,24);
        int i=0;
        if (newYear)
        {
            const int per=12;
            Pager(_map.NewYearBox.Count,per);
            foreach (var member in _map.NewYearBox.Skip(_page*per).Take(per))
            {
                float x=382+i%4*255, y=286+i/4*155;
                i++;
                Fill(new(x,y,246,147),0x29233C);
                Icon(new(x+76,y+4,94,94),"face_"+member.Id);
                Text(new(x,y+98,246,45),member.Name,20,GoldColor);
                if (State.CharacterCopies.GetValueOrDefault(member.Id.ToString())>0)
                    Text(new(x+169,y+4,75,36),"獲得済",16,Green);
                if (Boxes>0) Hit(new(x,y,246,147),Tap.Redeem,member.Id);
            }
            return;
        }
        foreach (var id in GachaExchange.BoxChoices)
        {
            float y=294+i++*147;
            Fill(new(389,y,996,137),0x29233C);
            Icon(new(409,y+8,121,121),"face_"+id);
            Text(new(546,y+10,535,54),"SSR    "+_names[id.ToString()],29,GoldColor);
            int owned=State.CharacterCopies.GetValueOrDefault(id.ToString());
            Text(new(546,y+71,535,48),owned>0?"獲得済み    ×"+owned:"未獲得",22,owned>0?White:Green);
            Button(new(1121,y+35,226,61),"選択",Tap.Redeem,true,Boxes>0,25,id);
        }
        Text(new(401,753,971,66),"獲得済みのキャラは重複報酬に変換されます。",22,0xD4C6EF);
    }

    private void Ownership(int id,float y) =>
        Text(new(400,y,975,61),State.CharacterCopies.GetValueOrDefault(id.ToString())>0?
            "獲得済みのため、重複報酬に変換されます。":"未獲得のキャラです。",22,0xE3C4FF);

    private void BoxConfirm()
    {
        Panel("キャラ選択確認");
        Icon(new(763,245,250,250),"face_"+_boxChoice);
        Text(new(403,497,971,60),"SSR    "+_names[_boxChoice.ToString()],32,GoldColor);
        Text(new(399,565,977,63),"BOXを1個消費して、このキャラを獲得しますか？",27);
        Ownership(_boxChoice,648);
        Actions(Boxes>0);
    }

    private void Redeem()
    {
        if (Boxes<1) return;
        var item=GachaExchange.OpenBox(State,_map,_boxChoice,_save,_boxId);
        _page=0;
        Modal=Sheet.Inventory;
        Notice(GrantMessage(item));
    }

    private void Milestones()
    {
        Panel("ガチャ回数特典");
        long total=GachaMileage.Total(State,Pool.Id);
        var tiers=GachaMileage.Tiers(Pool.Id);
        const int per=7;
        Pager(tiers.Count,per);
        Text(new(388,211,686,47),Pool.Name,23);
        Text(new(1078,211,307,47),"累計   "+total.ToString("N0")+" 回",24,Green);
        Text(new(383,261,1008,42),"同じピックアップの通常・半額ガチャの合計回数に応じて自動で獲得します。",19,0xD5C3F1);
        int n=0;
        foreach(var t in tiers.Skip(_page*per).Take(per))
        {
            bool done=t.Target<=total;
            float y=311+n++*63;
            Fill(new(376,y,1024,59),done?0x143A3C:0x28233B);
            Text(new(382,y,136,59),t.Target+" 回",22,done?Green:GoldColor);
            ItemIcon(new(535,y+2,55,55),t.ItemId);
            Text(new(596,y,495,59),t.Item,21);
            Text(new(1097,y,96,59),"×"+t.Quantity,22);
            Text(new(1196,y,186,59),done?"達成":"あと "+(t.Target-total)+" 回",21,done?Green:White);
        }
    }
}
