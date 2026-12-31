using System;
using System.Linq;
using static DotAbyssGacha.GachaUiLayout;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    private static int Tier(GachaRarity r) => r switch {
        GachaRarity.SSR=>0xFFCD51, GachaRarity.SR=>0xEF62FF, _=>0xB9D4FF };
    private static float Unit(float t) => Math.Clamp(t,0,1);
    private void Backdrop()
    {
        // 27.30 秒的空场镜头。裁掉右上角的录屏指针和 SKIP。
        Fill(Full,0x46251D);
        if (!_c.Region("tavern-floor",new(0,0,1720,1080),Full))
            _c.Region("floor",new(0,0,320,180),Full);
        Fill(Full,0x110709,.51f);
        _c.Art("fxGrad",Full,0x190607,.10f);
        _c.Art("fxShade",Full,0x10040D,.53f);
        for(int i=0;i<47;i++)
        {
            float d=1+4*Noise(i+32);
            float y=996-Fract(Noise(i+19)+_now*(.018f+.027f*Noise(i+16)))*996;
            Fill(Center(Noise(i+39)*1774,y,d,d),0xFFF6E3,.5f+.38f*MathF.Sin(i+_now*3));
        }
    }
    private bool Doors(float t)
    {
        if (t<1.30f)
        {
            Loading(t);
            return false;
        }
        bool far=t<2.86f;
        int light=Gold?0xFFE081:Ui.Result.Items.Any(i=>i.Rarity==GachaRarity.SR)?0xDE83FF:0x95CEFF;
        float k=Ease((t-2.56f)*1.7f);
        float scale=far?1+.22f*k:1+.07f*Ease((t-3.85f)*.29f);
        // 备用帧自带 SKIP，缩放时锚定右上角，保持图标与点击区对齐。
        var frame=new GachaRect(1774*(1-scale),0,1774*scale,996*scale);
        if (_c.Region(far?"room":"door",new(0,0,1920,1080),frame))
        {
            if (far) return true;
            float glow=Ease((t-3.94f)*1.01f);
            float open=Ease((t-5.34f)*2.45f);
            float rise=Ease((t-6.65f)*1.62f);
            if (glow>0)
            {
                // 门缝和光源使用同一镜头坐标。非金门在白闪后逐渐张开，保持原有稀有度判定。
                float x=frame.X+978*scale,y=376*scale;
                float pulse=.87f+.13f*MathF.Cos(7*t);
                _c.Glow(Center(x,y,945,900),light,glow*pulse);
                _c.Glow(Center(x,y,414,596),White,glow*pulse);
                _c.Art("fxRays",Center(x,y,2050,1200),light,glow*(.26f+.68f*open));
                _c.Art("fxColumn",Center(x,y,21+293*open,725),White,.98f*glow);
                if (open>0)
                {
                    _c.Art("fxDoorLight",Center(x,y,214*open*scale,348*scale),White,open);
                    _c.Art("fxBurst",Center(x,y,1682+440*open,912+244*open),light,open*.66f);
                }
                _c.Art("fxStar",Center(x,y,622*glow,644*glow),White,pulse*glow);
                for (int i=0;i<46;i++)
                {
                    float a=i*2.4f,u=Fract(t*(.23f+.47f*Noise(7+i))+Noise(i)),dist=u*767;
                    Flare(x+MathF.Cos(a)*dist*1.8f,y+MathF.Sin(a)*dist,11+39*Noise(i+11),light,glow*MathF.Sin(u*MathF.PI));
                }
                Fill(Full,light,glow*(.09f+.14f*open));
            }
            Fill(Full,White,Math.Max(rise,Unit(1-Math.Abs(t-5.78f)*3)*.81f));
            return true;
        }
        Backdrop();
        int trim=light;
        float zoom=1+.48f*Unit((t-2.5f)/2.5f);
        float w=238*zoom, h=656*zoom, swing=Unit((t-5.6f)/1.46f);
        Fill(new(887-w,498-h/2,2*w,h),0xFFFBE3);
        for(int i=0;i<2;i++)
        {
            var r=new GachaRect(887+(i-1)*w+(2*i-1)*swing*swing*889,498-h/2,w,h);
            Fill(r,0x651733); Border(r,trim,10);
            Border(r.Inset(25),trim,4);
            Text(new(r.X,212,w,351),"◇",176,trim);
            Text(new(r.X,520,w,260),"✦",94,trim);
        }
        Beam(887,498,975,trim,Unit((t-2)/3));
        Fill(Full,0x330535,Unit(1.3f-t));
        Fill(Full,0xFFFEFC,Unit((t-6.45f)*1.4f));
        return false;
    }
    private void Loading(float t)
    {
        Fill(Full,0x090618);
        _c.Art("fxLoad",Full);
        float grid=Ease(t/.24f)*(1-Ease((t-.33f)/.22f));
        if (grid>0)
        {
            Fill(Full,0x360DC5,.81f*grid);
            _c.Glow(Center(511,880,1940,1623),0xCB168B,grid*.67f);
            for(int row=-5;row<=5;row++) for(int col=-10;col<=10;col++)
            {
                float side=96*Unit(.73f+.58f*Ease(t/.46f)-MathF.Sqrt(row*row+col*col)*.096f);
                Fill(Center(887+col*92,498+row*92,side,side),0x080414,grid*.95f);
            }
        }
        for(int n=0;n<29;n++)
        {
            float x=Noise(n+7)*1774,y=996-Fract(t*.19f+Noise(n+88))*996;
            float size=6+31*Noise(n+13);
            Fill(Center(x,y,size,size),n%3==0?0xAE64FF:0x4215B9,.23f+.21f*MathF.Cos(t*9+n));
        }
        float show=Ease(t/.13f)*(1-Ease((t-1.08f)/.22f));
        float s=.54f+.46f*show+.05f*MathF.Sin(t*8);
        _c.Art("loadingBadge",Center(1586,786,292*s,224*s),White,show);
        const string caption="NOW LOADING";
        for(int j=0;j<caption.Length;j++)
        {
            if (caption[j]==' ') continue;
            float a=Unit(1-Math.Abs(t*13-j-4)*.46f);
            Text(Center(1441+j*29,942-a*13,44,52),caption[j].ToString(),31,White,1-a*.55f);
        }
    }
    private void Animation()
    {
        float t=Age;
        var skip=new GachaRect(1571,0,203,92);
        if (Door)
        {
            // 录屏本帧含 SKIP，保留点击区域即可。没有视频帧时使用备用绘制。
            if (t>=1.30f && t<(Gold?7.28f:3.85f) && _c.Tavern(t))
            {
                if (Gold && t>7.10f) Fill(Full,White,Ease((t-7.10f)/.18f));
                Hit(skip,Tap.Skip);
                return;
            }
            if (Doors(t)) { Hit(skip,Tap.Skip); return; }
        }
        else if (Ui.AnimationPhase==GachaAnimationPhase.Emblem) Emblems(t);
        else if (_special.Count>0) Debut(t);
        else
        {
            Results(t);
            return;
        }
        Text(new(1594,4,179,68),"SKIP ▶",36,Ink);
        Text(new(1592,2,179,68),"SKIP ▶",34);
        Hit(skip,Tap.Skip);
    }

    private void Results(float t)
    {
        Backdrop();
        var result=Ui.Result;
        for(int i=0;i<result.Count;++i) ResultCard(result.Items[i],i,t);
        if (t<1.34f) return;
        Fill(new(459,702,856,45),Black,.76f);
        if (result.MileageRewards.Count>0)
        {
            var reward=result.MileageRewards[0];
            Icon(new(470,704,41,41),"mileage_"+reward.ItemId);
            Text(new(513,700,790,48),$"回数特典 {reward.Target}回   {reward.Item} ×{reward.Quantity}",23,0xFFE293);
        }
        else Text(new(456,700,862,48),"すでに獲得済みのキャラクターは「純真結晶」等に変換されます。",22,0xD6D1F6);
        float appear=Ease((t-1.34f)*5.5f);
        float line=1416*(.34f+.66f*appear);
        for (int y=759;y<=865;y+=106)
        {
            Fill(Center(887,y,line,2),0x97B4FF,.83f*appear);
            _c.Glow(Center(887,y,line*1.28f,14),0xB6CDFF,.54f*appear);
        }
        if (result.PointType>0)
        {
            Fill(new(384,778,1007,74),Black,appear);
            Fill(new(384,778,345,74),Violet,appear);
            Fill(new(630,785,5,60),0x00B7AA,appear);
            Text(new(392,777,234,75),"獲得ガチャポイント",22,White,appear);
            Icon(new(650,783,63,63),"point_"+result.PointType);
            PointValue(1040,result.MileageBefore,White,appear);
            Text(new(1040,777,55,75),"≫",39,0xC9D4FF,appear);
            float pulse=Unit(1-Math.Abs(t-1.57f)*6);
            if (pulse>0) _c.Glow(Center(1312,814,270,95),0x33EEB4,pulse*.56f);
            PointValue(1369,result.MileageAfter,Green,appear);
        }
        else Text(new(412,779,950,76),Pool.Name,26);
        if(t<1.62f || Ui.Screen==GachaScreen.Animation) return;
        Button(new(614,889,258,62),"ガチャトップへ",Tap.Top,size:25);
        var offer=Pool.Offers.Single(o=>o.Id==result.OfferId);
        Button(new(900,889,261,62),"もう一度引く",Tap.Again,true,State.OfferAvailable(offer),25);
        if (!_c.Art("rates",new(1580,850,169,100)))
            Text(new(1551,881,218,73),"提供割合/詳細",20);
        Hit(new(1545,866,229,110),Tap.Rates);
    }

    private void PointValue(float right,long points,int color,float alpha)
    {
        string digits=points.ToString("N0");
        float width=Math.Min(262,digits.Length*22+12);
        Text(new(right-width,777,width,75),digits,35,color,alpha);
    }
}
