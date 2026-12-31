using System;
using static DotAbyssGacha.GachaUiLayout;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    // 录屏 34.0–36.0s。先按槽位依次亮起，再统一显示 NEW 和重复奖励。
    // 动画只消费本次抽取结果，单抽使用同一时间轴的中央槽。
    private void ResultCard(GachaResultItem item,int i,float t)
    {
        float age=t-.044f*i;
        if (age<=0) return;
        float cx=DesignWidth*.5f+(i-(Ui.Result.Count-1)*.5f)*176.4f;
        float cy=ResultCards.Y+ResultCards.Height*.5f;
        var rank=item.Rarity;
        bool gold=rank==GachaRarity.SSR, rare=rank!=GachaRarity.R;
        int shine=gold?0xFF961F:rare?0xAC30FF:0x9BAFFF;
        float pulse=Ease(age/.095f)*(1-Ease((age-.43f)/.34f));
        if (pulse>0)
        {
            // 卡片出现前，短暂保留近乎满高的亮带，先看见稀有度颜色。
            _c.Art("fxSilver",Center(cx,cy,218,760),shine,pulse);
            _c.Art("fxColumn",Center(cx,cy,296,936),gold?0xFFF036:rare?0xFF5DEA:0xBDCCFF,pulse);
            Fill(Center(cx,cy,151,540),White,pulse*(rare ? .86f : .55f));
        }
        if (rare)
        {
            float rim=Ease((age-.38f)/.43f)*(.9f+.1f*MathF.Sin(i+_now*3));
            CardLight(cx,ResultCards.Y,-1,shine,gold,rim,pulse,i);
            CardLight(cx,ResultCards.Y+ResultCards.Height,1,shine,gold,rim,pulse,i);
        }

        // 竖向揭开整幅肖像，避免把一排人物从画面中央挤出。
        float open=Ease((age-.074f)/.095f);
        var frame=Center(cx,cy,166,ResultCards.Height*open);
        if (frame.Height<36) return;
        Fill(frame,0xB1C0D6);
        Fill(frame.Inset(4),0x1B1D31);
        var inset=frame.Inset(12);
        int edge=gold?0xFFEB66:rare?0xBB2786:0x6178A3;
        Fill(inset,gold?0xD88F15:rare?0x540C53:0x20294B);
        _c.Art("fxGrad",inset,gold?0xFFF274:rare?0xD82194:0x6681B9,.6f);
        if (gold)
        {
            _c.Glow(Center(cx,cy,235,inset.Height),0xFFF785,.95f);
            for(int j=0;j<6;j++)
            {
                float size=4+10*Noise(i*13+j);
                float y=inset.Y+inset.Height*Fract(Noise(j+9)+_now*.11f);
                _c.Art("fxDiamond",Center(cx+118*(Noise(j+4)-.5f),y,size,size),0xFFFBB6,.69f);
            }
        }

        if (open<1) _c.Clip(inset);
        try
        {
            var portrait=Center(cx,cy,inset.Width,ResultCards.Height-24);
            if (!_c.Image(portrait,_map.Portraits[item.CharacterId],1,true) && open>=1)
                Text(portrait,item.DisplayName,18);
        }
        finally { if (open<1) _c.EndClip(); }

        if (open>=1)
        {
            var spec=_people[item.CharacterId];
            if (!item.IsNew) Fill(inset,0x080917,.44f*Ease((t-1.32f)/.16f));
            int stripe=gold?0xFFC03C:rare?0xCB1984:0x8693B4;
            _c.Art("fxGrad",new(inset.X,inset.Y+inset.Height-162,inset.Width,162),stripe,.85f);
            Border(inset,edge,3);
            if (!_c.Art("tier"+(int)rank,new(cx-46,89,92,78)))
                Text(new(cx-67,84,134,78),rank.ToString(),41,Tier(rank));
            if (!_c.Art("elem"+spec.Element,new(cx-18,148,36,36))) Text(new(cx-21,146,42,39),"◆",26,edge);
            _c.Art("weapon"+spec.Weapon,new(cx-31,596,62,62));
        }
        if (pulse>0)
        {
            Fill(frame,gold?0xFFE24F:rare?0xF46CFF:0xA8BFFF,.56f*pulse);
            Fill(inset,White,(rare ? .77f : .52f)*pulse);
            Border(frame,rare?edge:White,5,pulse);
            _c.Glow(frame,White,.92f*pulse);
        }
        if (item.IsNew)
        {
            if (t<=1.24f) return;
            float k=Ease((t-1.24f)/.11f);
            float s=.45f+.7f*k-.15f*Ease((t-1.35f)/.10f);
            _c.Glow(Center(cx,85,142,63),0xFF346A,k*(.55f+.18f*MathF.Sin(_now*5)));
            if (!_c.Art("new",Center(cx,85,84*s,35*s),White,k))
                Text(Center(cx,85,124,56),"NEW",31,0xFF4F8C,k);
        }
        else if (t>1.36f) Conversion(item,cx,t-1.36f);
    }

    private void CardLight(float x,float y,int side,int tint,bool gold,float rim,float pulse,int slot)
    {
        if (rim>0)
        {
            float radius=gold?366:304;
            _c.Glow(Center(x,y,radius,radius),tint,rim);
            _c.Glow(Center(x,y,radius*.65f,radius*.73f),gold?0xFFDC5E:0xF694FF,rim);
            _c.Art("fxColumn",Center(x,y,47,418),tint,rim);
            _c.Art("fxColumn",Center(x,y,16,344),White,rim);
            _c.Art("fxStar",Center(x,y,251,255),White,rim);
            _c.Glow(Center(x,y,169,189),White,rim);
        }
        if (!gold) return;
        for(int j=0;j<7;j++)
        {
            int seed=slot*29+j+side*11;
            float q=Fract(Noise(seed)+_now*(.49f+.38f*Noise(seed+8)));
            float size=3+9*Noise(seed+34);
            float a=MathF.Sin(q*MathF.PI)*Math.Max(pulse,rim*.82f);
            _c.Art("fxDiamond",Center(x+(Noise(seed+45)-.5f)*138,y+side*(5+79*q),size,size),0xFFFAB1,a);
        }
    }

    private void Conversion(GachaResultItem item,float cx,float age)
    {
        float s=.20f+.93f*Ease(age/.15f)-.13f*Ease((age-.15f)/.085f);
        float a=Ease((age-.16f)/.09f);
        if (item.DuplicateCrystalGain>0)
        {
            var r=Center(cx,538,104*s,104*s);
            _c.Glow(Center(cx,538,190*s,190*s),0xFFBE40,.85f);
            Fill(r,0xFFC73E);
            Fill(r.Inset(5*s),0x311D3F);
            // 结晶特写采用本次重复角色的头像，裁去头像外围，保留两侧闪边。
            _c.Clip(r.Inset(6*s));
            try
            {
                if (!Icon(Center(cx,538-6*s,139*s,139*s),"face_"+item.CharacterId))
                    Text(r,"◆",47,GoldColor);
            }
            finally { _c.EndClip(); }
            Border(r,0xFFFFDC,3*s);
            Flare(cx-43*s,538+43*s,60*s,0xFFCD42,.95f);
            Flare(cx+40*s,538-40*s,49*s,White,.95f);
            if (item.DuplicateCrystalGain>1) Amount(cx,"×"+item.DuplicateCrystalGain,a);
        }
        else if (item.AbyssSealGain>0)
        {
            if (!Icon(Center(cx,538,106*s,106*s),"seal")) Text(Center(cx,537,95,99),"◆",70,GoldColor);
            if (item.AbyssSealGain>1) Amount(cx,"×"+item.AbyssSealGain,a);
        }
        else if (item.DuplicatePointGain>0)
        {
            if (!_c.Art("pointgem",Center(cx,538,72*s,98*s)))
                Text(Center(cx,538,84,100),"◆",69,0xFA2458);
            Amount(cx,item.DuplicatePointGain+"pt",a);
        }
    }

    private void Amount(float cx,string text,float alpha)
    {
        if (alpha<=0) return;
        float y=583+7*(1-alpha);
        Text(Center(cx+33,y+2,94,42),text,31,0x171028,alpha);
        Text(Center(cx+33,y,94,42),text,27,White,alpha);
    }
}
