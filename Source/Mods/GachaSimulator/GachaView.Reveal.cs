using System;
using System.Linq;
using static DotAbyssGacha.GachaUiLayout;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    private static GachaRect Center(float x,float y,float w,float h) => new(x-w*.5f,y-h*.5f,w,h);
    private static float Fract(float f)=> f-MathF.Floor(f);
    private static float Noise(int i) => Fract(MathF.Sin(i*127.1f+311.7f)*43758.5453f);
    private static float Ease(float x) { float t=Unit(x); return t*t*(3-2*t); }
    private void Flare(float x,float y,float size,int color,float alpha)
    {
        if (alpha<=0 || size<=0) return;
        _c.Glow(Center(x,y,size*2.8f,size*2.8f),color,.8f*alpha);
        _c.Art("fxStar",Center(x,y,size,size),0xFFFDF1,alpha);
    }

    // 稀有度、阵营、NEW 各自独立。仅决定演出，不使用池内权重，也不改动结算。
    internal bool Luxnova(GachaResultItem item) =>
        item.Rarity==GachaRarity.SSR && _map.Profiles[item.CharacterId].IsLuxnova;

    internal GachaRarity ShownRank(GachaResultItem item)
    {
        if (!item.IsNew || item.Rarity!=GachaRarity.SSR || Luxnova(item)) return item.Rarity;
        // 本地演示规则。已有明金时，其余新普通 SSR 在登场时升金。
        foreach (var other in Ui.Result.Items)
            if (other.Rarity==GachaRarity.SSR && (!other.IsNew || Luxnova(other))) return GachaRarity.R;
        foreach (var other in Ui.Result.Items)
            if (other.Rarity==GachaRarity.SSR) return other==item ? item.Rarity : GachaRarity.R;
        return item.Rarity;
    }

    private void Crest(int faction,GachaRarity rarity,float x,float y,float size,float alpha=1)
    {
        if (size<=0 || alpha<=0) return;
        if (size>300 && faction==2) size/=rarity==GachaRarity.R?1.34f:1.25f;
        var r=Center(x,y,size,size);
        if (!_c.Art("union"+faction+(int)rarity,r,White,alpha))
            Text(r,faction switch {1=>"♜",2=>"✧",3=>"◈",4=>"◇",_=>"✦"},(int)(size*.77f),Tier(rarity),alpha);
    }

    private void Beam(float x,float y,float h,int color,float a)
    {
        if (a<=0 || h<=0) return;
        _c.Glow(Center(x,y,221,h),color,.88f*a);
        _c.Art("fxColumn",Center(x,y,131,h*.92f),color,a);
        _c.Art("fxColumn",Center(x,y,12,h*1.05f),White,.92f*a);
    }

    private void LuxLines(float x,float y,float scale,float t,float a)
    {
        if (scale<=0 || a<=0) return;
        float pulse=.89f+.1f*MathF.Cos(t*6);
        _c.Art("fxCircuit",Center(x,y,198*scale,813*scale),0xFFD04C,a*pulse);
        _c.Art("fxCircuit",Center(x,y,174*scale,(797+16*MathF.Sin(t*4))*scale),0xFFF9C2,.94f*a);
        _c.Art("fxRing",Center(x,y,211*scale,211*scale),0xFFDA73,.9f*a);
        _c.Art("fxRing",Center(x,y,198*scale*pulse,198*scale*pulse),0xFFFDB2,.6f*a);
        for(int j=0;j<26;++j)
        {
            float k=Fract(t*(.36f+.22f*Noise(j+3))+Noise(j));
            float d=(2+7*Noise(j+21))*scale;
            float px=x+(Noise(j+9)-.5f)*105*scale;
            float py=y+((j%2)*2-1)*(50+k*304)*scale;
            float bright=Unit((1-k)*2)*a;
            _c.Glow(Center(px,py,d*6,d*6),0xFFBE22,bright);
            Fill(Center(px,py,d,d),0xFFFFD9,bright);
        }
    }

    private void Emblems(float t)
    {
        Backdrop();
        Fill(Full,0x120507,.16f);
        for(int i=0;i<Ui.Result.Count;i++)
        {
            var item=Ui.Result.Items[i];
            var rank=ShownRank(item);
            float x=Ui.Result.Count==1 ? 887 : 99+i*175;
            float age=t-i*.036f;
            float k=Ease(age/.14f), p=.91f+.09f*MathF.Sin(t*6+i);
            if (k<=0) continue;
            bool silver=rank==GachaRarity.R, gold=rank==GachaRarity.SSR;
            int color=gold?0xFFAB20:silver?0x879CFF:0xB41CFF;
            float h=(silver?670:818)*k;
            _c.Art("fxSilver",Center(x,512,silver?98:123,h*.88f),silver?0xB5C2FF:color,.88f*k);
            _c.Art("fxColumn",Center(x,512,146,h),color,.84f*p*k);
            _c.Art("fxColumn",Center(x,512,80,h*.96f),silver?0xD9E9FF:0xFFF7DA,.82f*k);
            _c.Art("fxColumn",Center(x,512,14,h*1.24f),White,p*k);
            if (!silver)
            {
                // 金紫光柱的亮芯位于徽记上下，保留徽记中央的深色轮廓。
                _c.Glow(Center(x,512,247,h),color,.83f);
                _c.Art("fxColumn",Center(x,512,126,h),gold?0xFFDB68:0xF36FFF,p);
                for (int side=-1;side<=1;side+=2)
                {
                    float y=512+side*(89+10*MathF.Sin(t*4+i));
                    _c.Glow(Center(x,y,165,324*k),gold?0xFFF9AD:0xFFAAF9,p);
                    _c.Art("fxStar",Center(x,y,123,366*k),White,p);
                    _c.Art("fxColumn",Center(x,y,39,287*k),White,p);
                }
            }
            if (Luxnova(item)) LuxLines(x,512,k,t,k);
            float flash=Unit(1-Math.Abs(age-.15f)*7);
            if (flash>0) _c.Glow(Center(x,512,241,340),White,flash);
            Crest(_map.Profiles[item.CharacterId].UnionId,rank,x,512,(silver?157:146)*k*(1+.14f*(1-k)),k);
            if (flash>0) Flare(x,512,208,White,flash);
            // 入场碎光向槽位外扩散，停稳后只保留稀有槽的局部闪点。
            int sparks=silver?6:20;
            float wave=Unit(age*1.62f);
            if (silver && wave>=1) continue;
            for(int j=0;j<sparks;j++)
            {
                int seed=i*47+j;
                float u=Fract(Noise(seed+61)+t*.37f);
                float px=x+(94+311*wave*(1-wave)*3)*(Noise(seed+4)-.5f);
                float py=512+(u-.5f)*(498+195*wave);
                float life=k*MathF.Sin(u*MathF.PI)*(silver?1-wave:1-.35f*wave);
                Flare(px,py,5+24*Noise(seed+8),color,life);
            }
        }
        Fill(Full,White,Unit(1-t*5));
    }

    // 用户录屏中按下 SKIP 为相对零点。缩入、亮起、爆光、升金和台词分别计时。
    private void Debut(float t)
    {
        var item=_special[_specialIndex];
        var profile=_map.Profiles[item.CharacterId];
        if (t>=4.87f)
        {
            RevealCharacter(t-4.87f,item,profile);
            return;
        }
        if(t<.43f)
        {
            Backdrop();
            Fill(Full,0x0C0813,Ease(t/.42f)*.72f);
        }
        else Fill(Full,0x18151F);
        _c.Art("fxNight",Full,White,Ease((t-.11f)/.32f));
        if(t<.43f) return;

        bool lux=Luxnova(item), silver=ShownRank(item)==GachaRarity.R;
        float settle=Ease((t-.43f)/.32f);
        float light=Ease((t-1.03f)/.18f);
        float flash=Ease((t-2.11f)/.11f)*(1-Ease((t-3.24f)/.18f));
        float gold=silver?Ease((t-3.30f)/.13f):1;
        float fade=Ease((t-3.72f)/.26f);
        float burst=Unit(1-Math.Abs(t-3.39f)*6.4f);
        float grow=Ease((t-3.42f)/.41f);
        float size=466+1510*(1-settle)+80*light+65*flash;
        int color=gold>.5f?0xFFDD50:0xC7D4FF;
        _c.Glow(Center(887,498,1190,1170),color,(.36f*light+flash*.26f)*(1-fade));
        if (flash>0)
        {
            float sweep=Fract((t-2.11f)*2.25f);
            float scale=1+.33f*sweep;
            float wide=1-Ease((t-2.38f)/.56f);
            _c.Art("fxBurst",Full,0xFF9D43,flash*(.61f+.36f*wide));
            _c.Art("fxBurst",Center(887,498,1774*scale,996*scale),0xFFF9CC,
                flash*(.39f+.58f*wide)*MathF.Sin(sweep*MathF.PI));
            _c.Art("fxRays",Full,0xFFDB81,flash);
            _c.Art("fxRays",Center(887,498,1870,1040),0xFFFFF1,flash*.91f);
            Fill(Full,0xFFD578,(.12f+.12f*wide)*flash);
        }
        if (burst>0||grow>0 && grow<1)
        {
            _c.Art("fxRays",Full,0xFFBC58,1-grow);
            _c.Art("fxRing",Center(887,498,614+996*grow,614+996*grow),0xFFBD39,.86f*(1-grow));
            _c.Glow(Center(887,498,1266,1266),0xFFE139,.85f*(1-grow));
        }
        if (lux) LuxLines(887,498,1+flash*.18f,t,(1-.51f*fade)*light);
        float opacity=Ease((t-.43f)/.075f)*(.22f+.78f*Math.Max(1-settle,light));
        // 升金时碎光先收拢再扩散，底色随显示稀有度改变。
        if (light>0) CrestDust(t,size,light*(1-.22f*fade)*(1-burst),color,flash);
        if (silver && gold<1) Crest(profile.UnionId,GachaRarity.R,887,498,size*1.34f,opacity*(1-gold));
        if (gold>0) Crest(profile.UnionId,GachaRarity.SSR,887,498,size*1.25f,opacity*gold);
        if (flash>0)
        {
            float echo=flash*(.11f+.10f*MathF.Sin(22*t));
            Crest(profile.UnionId,silver?GachaRarity.R:GachaRarity.SSR,887,498,
                size*(silver?1.43f:1.34f),echo);
        }
        float ignite=Unit(1-Math.Abs(t-2.21f)*9);
        if (ignite>0 || burst>0)
        {
            float a=Math.Max(ignite,burst);
            _c.Glow(Center(887,498,1466,1466),0xFFF8CE,a);
            _c.Art("fxStar",Center(887,498,1190,1190),White,a);
            Fill(Full,0xFFF6D4,a*.34f);
        }
        Fill(Full,0x100D15,fade*.53f);
        if(t>3.52f) DebutLine(t-3.52f,profile.Line,item.DisplayName);
    }

    private void CrestDust(float t,float size,float alpha,int color,float flash)
    {
        float expansion=Ease((t-1.05f)/.41f)*(1-.71f*Unit(1-Math.Abs(t-3.47f)*2.2f));
        float speed=flash*(.5f+.5f*MathF.Sin(t*20));
        for(int i=0;i<210;i++)
        {
            float q=Fract(Noise(i)+t*(.26f+Noise(i+31)*.33f));
            float angle=i*2.39996f+t*.17f;
            float dist=size*(.395f+(.26f+.28f*Noise(i+3))*q*expansion);
            float dx=dist*MathF.Cos(angle),dy=dist*MathF.Sin(angle);
            float s=4+57*Noise(i+17)*MathF.Sin(q*MathF.PI);
            float a=alpha*MathF.Sin(q*MathF.PI);
            if (i%3==1) _c.Glow(Center(887+dx,498+dy,s*3.9f,s*3.9f),color,a*.93f);
            if (speed>.05f && i%2==0)
                Fill(Center(887+dx*(1+.16f*speed),498+dy*(1+.16f*speed),s,s),White,.41f*a);
            Fill(Center(887+dx,498+dy,s,s),color==0xFFDD50?i%4==0?0xFFF7A2:color:i%3==0?color:White,a);
        }
    }

    private void DebutLine(float t,string line,string name)
    {
        float fade=Ease((t-.12f)/.19f);
        float spread=Ease(t/.86f);
        float sweep=Unit(t/.36f);
        if (sweep<1)
        {
            float x=-100+sweep*2200;
            _c.Glow(Center(x,498,868,89),0xFFBE36,1-sweep);
            _c.Glow(Center(x,498,830,16),White,1-sweep);
        }
        for(int i=0;i<134;i++)
        {
            float q=Fract((i+Noise(i+772))/134+t*.045f);
            float py=498+(Noise(i+119)-.5f)*(9+spread*(i%8==0?492:203));
            float s=(.54f+.46f*MathF.Sin(t*6+i*35))*Noise(i+23);
            float a=Unit((sweep-q)*6)*(.47f+.52f*s);
            if (q>.32f && q<.68f) a*=1-.73f*fade;
            Flare(q*1774,py,9+36*s,0xFFBF40,a);
        }
        if(fade<=0) return;
        var lines=(string.IsNullOrWhiteSpace(line)?name:line).Split('\n');
        for(int i=0;i<lines.Length;i++)
        {
            float y=498+(i-(lines.Length-1)*.5f)*87;
            Text(Center(889,y+3,1450,71),lines[i],45,0x241C30,fade);
            Text(Center(887,y,1450,71),lines[i],43,0xFFFCF3,fade);
        }
    }

    // 两块斜面按同一条切线分开。使用普通 IMGUI 贴图，不旋转或变形立绘。
    private void Wipe(float progress,int color)
    {
        if (progress>=1) return;
        float d=532+1320*progress;
        _c.Art("fxSlice",new(-d,0,1774,996),color);
        _c.Art("fxSliceBack",new(d,0,1774,996),color);
    }

    private void RevealCharacter(float t,GachaResultItem item,VideoProfile profile)
    {
        var stand=DebutStand;
        if (t<.35f)
        {
            // 首次登场先给面部特写，按每名角色的表情定位，避免空白和切掉眼睛。
            Backdrop();
            _c.Glow(Full,0xFFE894,.74f);
            if (!_c.Image(Center(874,460,2330,3580),stand,1,true))
                _c.Image(Center(887,1487,860,3600),_map.Portraits[item.CharacterId],1,false);
            Wipe(Ease(t/.28f),0xFFFEF7);
            Fill(Full,White,.75f*Unit(1-t*7));
            return;
        }

        float k=Ease((t-.35f)/.31f);
        float shine=Unit(1-Math.Abs(t-.64f)*6f);
        float drift=4*MathF.Sin(t*1.63f);
        Backdrop();
        Fill(Full,0x632552,.27f);
        _c.Glow(Center(309,357,1820,1712),0xED52D1,.75f);
        _c.Glow(Center(863,624,1200,1370),0xFFAE5B,.82f);
        _c.Art("fxGrad",Full,0x240E33,.34f);
        _c.Art("fxRays",Full,0xFFE28F,.27f);
        _c.Clip(new(0,0,574,996));
        try
        {
            if (!_c.Image(Center(259-(1-k)*152,274,1510,2040),stand,.95f,true))
                _c.Image(new(-25-(1-k)*152,-105,685,2670),_map.Portraits[item.CharacterId],.94f,false);
        }
        finally { _c.EndClip(); }
        _c.Glow(Center(574,475,237,1730),0xF891BF,.64f);
        _c.Art("fxColumn",Center(574,498,17,1992),0xFFEFAC,.86f);
        _c.Art("fxColumn",Center(574,498,4,1770),White,.84f);
        for(int i=0;i<56;i++)
        {
            float x=Noise(i+33)*1774,y=996-Fract(Noise(i)+t*.13f)*996;
            float a=.51f+.43f*MathF.Sin(i+t*4);
            if (x>1110 && x<1670 && y>121 && y<691) a*=.26f;
            Flare(x,y,14+67*Noise(i+55),0xFFD690,a);
        }
        float cx=808+117*(1-k),cy=499+drift;
        Crest(profile.UnionId,GachaRarity.SSR,1370,484,682,.13f);
        _c.Art("fxRing",Center(cx,cy,902,902),0xFFE08D,.38f);
        _c.Glow(Center(cx,cy,758,1254),0xFFF7C6,.92f);
        if (!Icon(Center(cx,cy,1130,1026+100*(1-k)),"stand_"+item.CharacterId))
            _c.Image(Center(cx,cy,320,982+100*(1-k)),_map.Portraits[item.CharacterId],1,false);

        // 姓名避开主立绘的手臂与武器。保留长角色名的自适应字号和日文文本回退。
        float x0=1384+168*(1-k);
        _c.Glow(Center(x0,457,912,806),0x230D24,.80f);
        _c.Glow(Center(x0,180,422,334),0xFFB51F,.45f+.51f*shine);
        if (!_c.Art("pickupSSR",Center(x0,188,241,192)))
            _c.Art("tier3",Center(x0,188,244,207));
        float title=Ease((t-.435f)/.11f);
        _c.Glow(Center(x0,89,182,71),0xFF4280,.64f*title);
        if (!_c.Art("new",Center(x0,90,115,48),White,title))
            Text(Center(x0,90,185,58),"NEW",43,0xFF6390,title);
        Fill(Center(x0,401,501*title,2),0xFFDE83,title);
        Text(Center(x0+1,359,538,70),profile.Title,33,0x3E2031,title);
        Text(Center(x0,356,538,70),profile.Title,32,0xFFE8A6,title);
        Text(Center(x0+3,481,598,114),item.DisplayName,61,Ink,title);
        Text(Center(x0,476,598,114),item.DisplayName,61,White,title);
        if(t>=.62f)
        {
            Text(new(1177,893,509,72),"タップで続ける  ▶",27,White,.81f+.19f*MathF.Sin(t*5));
            Hit(Full,Tap.Reveal);
        }
        if(shine>0)
        {
            _c.Art("fxStar",Center(x0,188,365,365),White,shine);
            _c.Glow(Center(x0,188,248,248),0xFFFBD0,.78f*shine);
        }
        Wipe(k,0xFFE370);
        if (k<1)
        {
            Fill(Full,0xFFF7CC,.88f*(1-k));
            for(int i=0;i<72;i++)
            {
                float a=2.39996f*i;
                float r=(.4f+Noise(i+28))*(224+786*k);
                float size=10+64*Noise(i+44);
                float x=887+MathF.Cos(a)*r*1.5f,y=498+MathF.Sin(a)*r;
                Fill(Center(x,y,size,size),i%4==0?0xFFC0FD:White,1-k);
            }
        }
    }
}
