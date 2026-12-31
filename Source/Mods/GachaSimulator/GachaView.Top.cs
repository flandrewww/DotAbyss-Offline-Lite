using System;
using System.Linq;
using static DotAbyssGacha.GachaUiLayout;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    private const int White=0xFFFFFF, Ink=0x262447, Violet=0x43204F, GoldColor=0xFFCD00,
        Cyan=0x53F2F5, Red=0xEC003A, Green=0x50F38A, Black=0x05020B;
    private static readonly GachaRect Full=new(0,0,DesignWidth,DesignHeight);
    private VideoPool _lastTop, _previousTop;
    private float _bannerSelectionTime=float.NaN;

    private void Fill(GachaRect r,int color,float a=1) => _c.Fill(r,color,Math.Clamp(a,0,1));
    private void Text(GachaRect r,string s,int size,int color=White,float a=1)
    {
        // Right-size long Japanese names before clipping. No wrapping in balance rows.
        var units=0f;
        foreach(char ch in s) units+=ch<128 ? .65f : 1.02f;
        _c.Label(r,s,Math.Min(size,(int)(r.Width/Math.Max(1,units))),color,Math.Clamp(a,0,1));
    }

    private void Border(GachaRect r,int color,float n=3,float a=1)
    {
        Fill(new(r.X,r.Y,r.Width,n),color,a);
        Fill(new(r.X,r.Y+r.Height-n,r.Width,n),color,a);
        Fill(new(r.X,r.Y+n,n,r.Height-2*n),color,a);
        Fill(new(r.X+r.Width-n,r.Y+n,n,r.Height-2*n),color,a);
    }

    // 仅裁掉四角。框、文字和命中区域始终使用同一设计矩形。
    private void Bevel(GachaRect r,int color,float cut=4,float alpha=1)
    {
        Fill(new(r.X+cut,r.Y,r.Width-2*cut,cut),color,alpha);
        Fill(new(r.X,r.Y+cut,r.Width,r.Height-2*cut),color,alpha);
        Fill(new(r.X+cut,r.Y+r.Height-cut,r.Width-2*cut,cut),color,alpha);
    }

    private void Pressed(GachaRect r,Tap op,int index=0)
    {
        if (!_drag && _pressed==new Target(op,index) && r.Contains(_downX,_downY))
            Fill(r,Ink,.19f);
    }

    private void Button(GachaRect r, string s, Tap op, bool primary=false, bool enabled=true, int size=24, int index=0)
    {
        Bevel(new(r.X,r.Y+5,r.Width,r.Height),primary?0x89411A:0x392457);
        Bevel(r,primary?0xFFF5BF:0xB6AFD1);
        Bevel(r.Inset(4),primary?GoldColor:0xFBFAFF,3);
        Fill(new(r.X+7,r.Y+3,r.Width-14,2),White,.83f);
        Text(r.Inset(3),s,size,Ink);
        if (enabled)
        {
            Hit(r,op,index);
            Pressed(r,op,index);
        }
        else Fill(r,Ink,.5f);
    }

    private void FixedArtButton(GachaRect rect,GachaRect source,string label,Tap op,int size)
    {
        if (!_c.Region("home",source,rect)) { Button(rect,label,op,size:size); return; }
        Hit(rect,op);
        Pressed(rect,op);
    }

    private void Gem(GachaRect rect,bool onButton=false)
    {
        var icon=onButton?new GachaRect(1090,912,28,28):new GachaRect(1392,18,45,46);
        if (!_c.Region("home",icon,rect))
            Text(rect,"◆",(int)(rect.Height*.79f),Cyan);
    }

    // 余额向右贴齐，数字变化时保留相同的右边距，并为较长的存档数值缩小字号。
    private void RightAmount(GachaRect rect,long value,int color=White)
    {
        var digits=value.ToString("N0");
        float width=Math.Min(rect.Width,8+digits.Sum(c=>char.IsDigit(c)?18:9));
        Text(new(rect.X+rect.Width-width,rect.Y,width,rect.Height),digits,30,color);
    }

    private bool Icon(GachaRect r,string key) => _map.Icons.TryGetValue(key,out var icon) && _c.Image(r,icon,1,false);

    internal void Paint(IGachaCanvas canvas)
    {
        _c=canvas;
        _hits.Clear();
        if (!Visible || Ui.Screen==GachaScreen.NativePlayback) return;
#if GACHA_TRIAL
        if (Ui.Screen==GachaScreen.Animation) return;
#endif
        Fill(Full,Black);
#if !GACHA_TRIAL
        if (Ui.Screen==GachaScreen.Animation) { Animation(); return; }
        if (Ui.Screen==GachaScreen.Result || (Ui.Screen==GachaScreen.Confirm && Ui.Result!=null))
            Results(Ui.Screen==GachaScreen.Result ? Age : 2f);
        else
#endif
            Top();
        if (Ui.Screen is GachaScreen.History or GachaScreen.Confirm || Modal!=Sheet.None)
        {
            _hits.Clear(); // 弹层独占输入，底下的按钮不能响应。
            if (Ui.Screen == GachaScreen.Confirm) Confirmation();
            else if (Ui.Screen == GachaScreen.History) History();
            else switch (Modal)
            {
                case Sheet.Picks: Picks(); break;
                case Sheet.Supply: Supply(); break;
                case Sheet.Inventory: Inventory(); break;
                case Sheet.Shop: Shop(); break;
                case Sheet.Buy: Purchase(); break;
                case Sheet.Goods: Goods(); break;
                case Sheet.Box: Box(); break;
                case Sheet.Redeem: BoxConfirm(); break;
                case Sheet.Milestones: Milestones(); break;
                case Sheet.Rates: Rates(); break;
                case Sheet.Character: Character(); break;
            }
        }
        if (_message!=null && _now<_messageUntil)
        {
            Fill(new(420,27,934,60),Black,.95f);
            Text(new(435,27,904,60),_message,23,0xFFDE93);
        }
        TouchFeedback(_now-_tapAt);
    }

    // 只在本界面实际命中控件时出现。拖动及点击空白处不产生特效。
    private void TouchFeedback(float age)
    {
        if (age<0 || age>=.36f) return;
        float k=Ease(age/.36f);
        for (int i=0;i<4;i++)
        {
            float x=i%2==0?0:i==1?1:-1;
            float y=i%2==1?0:i==2?1:-1;
            for(int j=0;j<4;j++)
            {
                float r=16+38*k, u=j*.25f;
                float px=_tapX+(x*(1-u)-y*u)*r,py=_tapY+(y*(1-u)+x*u)*r;
                float side=(j==0?19:12)*(1-.66f*k);
                _c.Glow(Center(px,py,side*3,side*3),0xBD49FF,.62f*(1-k));
                _c.Art("fxDiamond",Center(px,py,side,side),j%2==0?0xDDCDFF:0x6BDBFF,1-k);
            }
        }
    }

    private static GachaRect BannerFrame(VideoPool pool,float enter)
    {
        // 与用户录屏的常驻、限定两帧对齐。卡池切换时只给主图一段短推近，按钮始终固定。
        bool premium=pool.Id==120;
        float scale=(premium?1.106f:1.10f)-.024f*(1-enter);
        float w=MainBanner.Width*scale, h=MainBanner.Height*scale;
        return new((DesignWidth-w)/2+(premium?3:0),(DesignHeight-h)/2-(premium?2:6.6f),w,h);
    }

    private void Banner(float time)
    {
        if (_lastTop!=Pool || _bannerSelectionTime!=_selectedAt)
        {
            _previousTop=_lastTop;
            _lastTop=Pool;
            _bannerSelectionTime=_selectedAt;
        }
        bool same=_previousTop?.Background.Name==Pool.Background.Name;
        float enter=same?1:Ease(time/.24f);
        // 放大的主图不能溢出到宽屏或竖屏窗口的留黑区域。
        _c.Clip(Full);
        try
        {
            Fill(Full,0x291035);
            _c.Glow(new(-290,-280,1750,1290),0xFF83DD,.58f);
            _c.Glow(new(450,-300,1610,1360),0xFFD69B,.67f);
            if (enter<1 && _previousTop!=null)
                _c.Image(BannerFrame(_previousTop,1),_previousTop.Background,1,true);
            if (!_c.Image(BannerFrame(Pool,enter),Pool.Background,enter,true))
                Text(new(475,410,792,115),Pool.Name,40);
        }
        finally { _c.EndClip(); }
    }

    private void Top()
    {
        var time=_now-_selectedAt;
        Banner(time);
        // 斜切的侧栏和压暗的底部区域。背景保留自身构图。
        _c.PanelArt(false);
        _c.PanelArt(true);
        Bevel(new(34,108,280,503),0x22001F,6,.67f);
        Rail();
        FixedArtButton(new(19,10,92,72),new(19,10,92,72),"◀",Tap.Hide,34);
        Text(new(130,13,153,68),"ガチャ",35,0x29143F);
        Text(new(128,10,153,68),"ガチャ",34);
        FixedArtButton(new(1666,10,92,71),new(1666,10,92,71),"戻る",Tap.Hide,23);
        float historyX=Ticket>0?859:1134;
        FixedArtButton(new(historyX-1,16,224,52),new(858,16,224,52),"ガチャ履歴",Tap.History,22);
        if (Ticket>0) Balance(1106,State.GetTickets(Ticket),Ticket);
        Balance(1383,(long)State.FreeGems+State.PaidGems,0);
        if (Point>0)
        {
            Fill(new(41,616,291,64),0x160620);
            Border(new(41,616,291,64),0x8A307F,5);
            Button(new(50,622,88,48),"交換",Tap.Shop);
            Hit(new(140,619,187,58),Tap.Inventory);
            Icon(new(141,623,48,48),"point_"+Point);
            RightAmount(new(190,619,130,58),State.GetPoints(Point));
            Pressed(new(140,619,187,58),Tap.Inventory);
        }
        else Button(new(49,619,195,50),"所持アイテム",Tap.Inventory,size:20);

        _c.Image(new(1297,100,458,183),Pool.Logo,Ease((time-.07f)/.21f),false);
        bool limited=!string.IsNullOrEmpty(Pool.Expires);
        if (limited) Period();
        FixedArtButton(new(1427,limited?384:296,205,54),new(1427,296,205,54),"詳細/提供割合",Tap.Rates,21);
        if (Pool.Definition.RequiredPicks>0) Selection();
        else if (Pool.Pickup.Length>0)
        {
            PickupInfo();
        }
        for(int i=0;i<Pool.Offers.Count;i++) Offer(i);
        if (GachaMileage.Next(State,Pool.Id) is { } reward)
        {
            var panel=new GachaRect(676,854,289,98);
            Hit(panel,Tap.Milestones);
            Bevel(new(676,859,289,98),0x392457);
            Bevel(panel,0xC1B6DB);
            Bevel(panel.Inset(4),White,3);
            Fill(new(685,865,73,76),0x190D25);
            Border(new(685,865,73,76),0x913875,3);
            Icon(new(688,869,69,68),"mileage_"+reward.ItemId);
            Text(new(687,920,70,25),"×"+reward.Quantity,17,Ink);
            Text(new(687,918,70,25),"×"+reward.Quantity,16);
            Text(new(761,858,196,28),"ガチャ回数特典",18,Ink);
            Fill(new(761,889,196,54),0x332542);
            Fill(new(768,888,182,3),0xDB4CF4);
            Text(new(763,891,191,51),"獲得まで "+reward.Remaining+" 回",20);
            Pressed(panel,Tap.Milestones);
        }
        else if (GachaMileage.Tiers(Pool.Id).Count>0)
            Button(new(676,872,289,64),"ガチャ回数特典  達成",Tap.Milestones,size:21);
    }

    private void Period()
    {
        // 末尾时间沿用侧栏数据，换活动时不沿用旧卡池的截止时刻。
        string date=Pool.StartDate.Substring(2)+"～"+Pool.EndDate.Substring(2);
        int split=Pool.Expires.IndexOf(' ');
        string end=split>=0?Pool.Expires.Substring(split+1):Pool.Expires;
        Fill(new(1330,293,391,36),0x390075);
        _c.Art("fxDiamond",new(1312,293,36,36),0x390075);
        _c.Art("fxDiamond",new(1703,293,36,36),0x390075);
        Text(new(1327,291,397,40),date,25);
        Fill(new(1417,329,216,37),0x162538);
        _c.Art("fxDiamond",new(1399,329,36,37),0x162538);
        _c.Art("fxDiamond",new(1615,329,36,37),0x162538);
        Text(new(1424,329,202,37),end,23);
    }

    private void Rail()
    {
        _c.Clip(PoolRail);
        try
        {
            for(int i=0;i<_map.Pools.Count;++i)
            {
                var p=_map.Pools[i];
                float y=137+117*i-Scroll;
                bool dated=!string.IsNullOrEmpty(p.Expires);
                float top=Math.Max(PoolRail.Y,dated?y-14:y);
                float bottom=Math.Min(PoolRail.Y+PoolRail.Height,y+102);
                // 每档按 117 移动。整档停住时，裁掉仅剩的边线，不留一条可误触的窄带。
                if (bottom-top<8) continue;
                var r=new GachaRect(69,y,272,102);
                Fill(r.Inset(-2),0x250A39);
                if (!_c.Image(r,p.Banner,1,true)) Text(r.Inset(6),p.Name,19);
                if (Pool.Id==p.Id)
                {
                    Border(r.Inset(-4),Cyan,4);
                    Border(r,White,2,.9f);
                    _c.Art("fxDiamond",new(47,y+39,23,23),Cyan);
                }
                if (dated)
                {
                    var badge=new GachaRect(70,y-14,151,28);
                    Bevel(new(70,y-12,153,30),Black,4,.7f);
                    Bevel(badge,White,4);
                    Bevel(badge.Inset(3),Red,3);
                    Text(badge,p.Expires,16);
                }
                Pressed(r,Tap.Banner,i);
                Hit(new(65,top,280,bottom-top),Tap.Banner,i);
            }
        }
        finally { _c.EndClip(); }
    }

    private void Balance(float x,long value,int ticket)
    {
        var r=new GachaRect(x,11,270,61);
        Fill(r,0x17061A); Border(r,0x76246F,6);
        if(ticket>0) Icon(new(x+11,17,49,48),"ticket_"+ticket);
        else
        {
            Gem(new(x+9,18,45,46));
            if (!_c.Region("home",new(1606,26,34,33),new(x+223,26,34,33)))
                Text(new(x+218,9,45,61),"＋",36,0x39D9FF);
            Hit(new(x+217,10,52,62),Tap.Supply);
            Pressed(new(x+217,10,52,62),Tap.Supply);
        }
        RightAmount(new(x+61,12,ticket>0?193:160,57),value);
    }

    private void Selection()
    {
        Bevel(PickupPanel,0xDDC35F,6);
        Bevel(PickupPanel.Inset(3),0x3F1849,4);
        int n=Pool.Definition.RequiredPicks;
        float w=310f/n;
        for(int i=0;i<n;++i)
        {
            var r=new GachaRect(55+i*w,787,w-4,98);
            Fill(r,0x28142D); Border(r,0xFFCA5A,2);
            if(i<Saved.Count && _people.TryGetValue(Saved[i],out var spec))
            {
                Icon(r.Inset(2),"face_"+Saved[i]);
                Text(new(r.X+1,r.Y+2,40,24),"SSR",17,Black);
                Text(new(r.X,r.Y,40,24),"SSR",16,0xFFE994);
                _c.Art("elem"+spec.Element,new(r.X+r.Width-22,r.Y-1,24,24));
                Fill(new(r.X+10,r.Y+78,41,17),spec.Position==1?0xF06687:0x89B0FF);
                _c.Art("weapon"+spec.Weapon,new(r.X-2,r.Y+73,28,28));
                Text(new(r.X+23,r.Y+77,28,18),spec.Position==1?"F":spec.Position==2?"B":"A",15,Ink);
            }
            else Text(r,"＋",28);
        }
        Hit(PickupPanel,Tap.Picks);
        if (Pool.Id==120)
            FixedArtButton(new(64,895,285,49),new(64,895,285,49),"ピックアップ設定",Tap.Picks,22);
        else Button(new(64,894,285,46),"セレクト設定",Tap.Picks,size:22);
    }

    private void Offer(int i)
    {
        var offer=Pool.Offers[i];
        var cost=offer.ResolveCost(State);
        var r=(Pool.Offers.Count-1-i) switch { 0=>TenPullButton, 1=>TicketPullButton, _=>SinglePullButton };
        bool paid=offer.CostType==20;
        Bevel(new(r.X,r.Y+5,r.Width,r.Height),0x85401B);
        Bevel(r,0xFFF7BE);
        Bevel(r.Inset(5),paid?0xFFAB00:GoldColor);
        Text(new(r.X,r.Y+9,245,49),offer.Count+"回引く",31,Ink);
        Fill(new(r.X+23,r.Y+55,200,34),Violet);
        if (cost.Tickets>0)
        {
            Icon(new(r.X+88,r.Y+54,36,36),"ticket_"+cost.TicketId);
            Text(new(r.X+120,r.Y+55,43,34),cost.Tickets.ToString(),21);
        }
        else
        {
            if (paid) Text(new(r.X+47,r.Y+55,56,34),"有償",19);
            Gem(new(r.X+(paid?103:71),r.Y+58,28,28),onButton:true);
            Text(new(r.X+(paid?131:99),r.Y+55,77,34),offer.Amount.ToString(),22,paid?0xFF6091:White);
        }
        if (!string.IsNullOrEmpty(offer.Badge))
        {
            float width=Math.Min(238,Math.Max(173,offer.Badge.Length*25+21));
            var badge=new GachaRect(r.X+(r.Width-width)*.5f,r.Y-29,width,42);
            Bevel(badge.Inset(-6),Black,8,.25f);
            Bevel(badge.Inset(-3),Black,6,.75f);
            Bevel(badge,White,5);
            Bevel(badge.Inset(5),Red,3);
            Text(badge.Inset(4),offer.Badge,23);
        }
        if (State.OfferAvailable(offer)) { Hit(r,Tap.Pull,i); Pressed(r,Tap.Pull,i); }
        else { Fill(r,Black,.8f); Text(r,"終了",28); }
    }
}
