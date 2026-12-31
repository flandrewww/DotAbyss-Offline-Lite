using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotAbyssGacha;

// 只在首次使用时生成图层。参考图原点在左上，Unity 的贴图原点在左下。
internal sealed partial class GachaOverlay
{
    private readonly Dictionary<string,(Color32[] Pixels,int W,int H)> _sources=new();
    private Color32[] PixelsOf(string name,out int w,out int h)
    {
        if (!_sources.TryGetValue(name,out var src))
        {
            var tex=LoadArt(name);
            if (tex==null) { w=h=0; return null; }
            w=tex.width; h=tex.height;
            Color32[] raw=tex.GetPixels32();
            FlipRows(raw,w,h);
            src=(raw,w,h);
            _sources[name]=src;
        }
        w=src.W; h=src.H;
        return src.Pixels;
    }

    private static void FlipRows(Color32[] a,int w,int h)
    {
        var row=new Color32[w];
        for(int y=0;y<h/2;y++)
        {
            int top=y*w,bottom=(h-y-1)*w;
            Array.Copy(a,top,row,0,w);
            Array.Copy(a,bottom,a,top,w);
            Array.Copy(row,0,a,bottom,w);
        }
    }

    private static Texture2D Upload(int w,int h,Color32[] data)
    {
        FlipRows(data,w,h);
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
        tex.SetPixels32(data);
        tex.wrapMode=TextureWrapMode.Clamp;
        tex.filterMode=FilterMode.Bilinear;
        tex.Apply(false,true);
        tex.hideFlags=HideFlags.HideAndDontSave;
        return tex;
    }
    public bool Art(string key,GachaRect r,int tint=0xFFFFFF,float alpha=1)
    {
        if (alpha<=0 || r.Width<=0 || r.Height<=0) return false;
        if (key=="union53" && r.Width>300) key="fxLux";
        if (tint==0xFFFFFF && Symbol(key,r,alpha)) return true;
        if (!_skin.TryGetValue(key,out var tex))
        {
            try
            {
                if (key.StartsWith("union",StringComparison.Ordinal)) tex=UnionArt(key[5]-'0',key[6]-'0');
                else if (key.StartsWith("fx",StringComparison.Ordinal)) tex=Light(key);
                else tex=Badge(key);
            }
            catch (Exception ex) { _log.LogWarning($"抽卡演出图层 {key} 无法加载。{ex.Message}"); }
            _skin[key]=tex;
            if (tex==null) _log.LogWarning($"缺少抽卡装饰 {key}，显示备用样式。");
        }
        if (tex==null) return false;
        GUI.color=ColorOf(tint,Math.Min(1,alpha));
        GUI.DrawTexture(R(r),tex,ScaleMode.StretchToFill,true);
        return true;
    }

    private static float Sat(float t)=>Math.Clamp(t,0,1);
    private static Color32 Shade(int rgb,float a)=> (Color32)ColorOf(rgb,Sat(a));

    // 从用户提供的十连画面分别取出五种阵营徽记。颜色按当前显示稀有度决定。
    private Texture2D UnionArt(int faction,int rank)
    {
        bool detailed=faction==2;
        var src=PixelsOf(detailed?"peldion":"emblems",out int w,out int h);
        if (src==null || (detailed?(w!=1920||h!=1080):(w!=1781||h!=998))) return null;
        int cx=faction switch {1=>452,2=>960,3=>804,4=>628,_=>101};
        int cy=detailed?537:515;
        int size=detailed?544:128;
        var pixels=new Color32[size*size];
        // 轮廓坐标来自用户提供的未标注画面，不带光柱或相邻槽位。
        int[] shape=faction switch {
            1=>new[]{64,1,77,14,92,17,82,38,94,47,103,42,123,44,103,55,91,86,64,120,37,86,25,55,5,44,25,42,34,47,46,38,36,17,51,14},
            3=>new[]{4,117,21,79,44,66,14,39,31,37,64,8,97,37,114,39,84,66,106,76,125,117,71,117,62,111,42,117,48,99,25,117},
            4=>new[]{64,3,78,15,88,10,116,40,111,47,125,64,111,79,116,88,88,118,80,112,64,125,49,112,40,118,12,88,17,79,3,64,17,47,12,40,40,10,49,15},
            5=>new[]{9,10,33,17,64,10,95,17,119,10,107,36,112,70,102,83,116,111,80,101,73,118,55,118,48,101,12,111,26,83,16,70,21,36},
            _=>Array.Empty<int>()};
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++)
        {
            int dx=x-size/2,dy=y-size/2;
            var col=src[(cy+dy)*w+cx+dx];
            float lum=(col.r*.3f+col.g*.6f+col.b*.1f);
            if (detailed)
            {
                if(dx*dx+dy*dy>266*266) continue;
                // The high-resolution silhouette is visible against the dim pre-flash frame.
                float edge=Sat((18-lum)/9f);
                float outline=Sat((col.b-col.r-3)*.16f);
                if(edge+outline<=0) continue;
                float k=Sat(.56f-(dx+dy)*.00155f);
                int dark=rank==3?0x612C29:rank==2?0x571D61:0x343858;
                int hi=rank==3?0xFFF6AF:rank==2?0xFFF2FA:0xF8FFFF;
                int lo=rank==3?0xDC9216:rank==2?0xDA67C4:0x8093DE;
                var metal=Color.Lerp(ColorOf(lo,1),ColorOf(hi,1),k);
                var c=Color.Lerp(ColorOf(dark,1),metal,edge);
                c.a=Sat(edge+outline);
                pixels[y*size+x]=(Color32)c;
                continue;
            }
            bool inside=false;
            for(int k=0,j=shape.Length-2;k<shape.Length;j=k,k+=2)
                if ((shape[k+1]>y)!=(shape[j+1]>y) &&
                    x<(shape[j]-shape[k])*(y-shape[k+1])/(float)(shape[j+1]-shape[k+1])+shape[k]) inside=!inside;
            if (!inside) continue;
            if ((rank==1 && faction!=5) || (rank==3 && faction==5)) pixels[y*size+x]=col;
            else
            {
                var low=ColorOf(rank==3?0x56291B:rank==2?0x632369:0x303955,1);
                var mid=ColorOf(rank==3?0xFFB328:rank==2?0xEC6CE5:0x979EDD,1);
                float blend=Sat((lum-57)/190);
                pixels[y*size+x]=(Color32)(blend<.57f?Color.Lerp(low,mid,blend/.57f):Color.Lerp(mid,Color.white,(blend-.57f)/.43f));
            }
        }
        return Upload(size,size,pixels);
    }

    // 大图在确认和开门期间分帧准备，避免在升金的第一帧才计算整张光束图。
    private static readonly string[] WarmLights={"fxNight","fxRays","fxBurst","fxCircuit","fxSilver","fxColumn","fxSlice","fxLux"};
    private int _warmLight;
    private void PrepareLights()
    {
        if (_warmLight>=WarmLights.Length) return;
        string key=WarmLights[_warmLight++];
        if (_skin.ContainsKey(key)) return;
        try { _skin[key]=Light(key); }
        catch (Exception ex) { _log.LogWarning($"抽卡光效 {key} 预加载失败。{ex.Message}"); }
    }

    // 多个尺度的菱形网格在边缘叠色，中央保持暗色以便阅读台词。
    private static Color32 Night(float u,float v)
    {
        float p=u+v*.5625f, q=u-v*.5625f;
        float edge=Sat((Math.Abs(u)+.29f*Math.Abs(v)-.38f)*1.65f);
        float blue=0,pink=0;
        for (int i=0;i<3;++i)
        {
            float freq=i==0?4.1f:i==1?8.2f:13.3f;
            float x=p*freq+.33f*i,y=q*freq+.17f*i;
            float m=MathF.Floor(x),n=MathF.Floor(y);
            float f=.5f+.5f*MathF.Sin(m*72.2f+n*37.8f+i*8.5f);
            float fade=Sat(1.28f-1.25f*Math.Max(Math.Abs(x-m-.5f),Math.Abs(y-n-.5f)));
            float light=f*f*fade*(i==0?1.0f:i==1?.74f:.43f);
            if (MathF.Sin(m*3.1f+n*11+i)>0) pink+=light;
            else blue+=light;
        }
        float baseValue=24-12*edge;
        return new Color32((byte)(baseValue+edge*(58*pink+9*blue)),(byte)(baseValue+edge*(6*pink+14*blue)),
            (byte)(baseValue+4+edge*(46*pink+43*blue)),255);
    }

    // 在极坐标上绘制宽光斑与细光线，距中心越远，射线越窄。
    private static float Spokes(float u,float v,bool broad)
    {
        float x=1.77778f*u,r=MathF.Sqrt(x*x+v*v);
        if (r<.31f) return 0;
        float sector=(MathF.Atan2(v,x)/MathF.Tau+.5f)*(broad?35:79);
        float k=MathF.Floor(sector);
        float seed=.5f+.5f*MathF.Cos(17.71f*k+5.6f);
        float side=Math.Abs(sector-k-.5f+.29f*MathF.Sin(k*9.41f));
        float width=broad?.035f+.10f*seed:.010f+.020f*seed;
        float t=side*(.65f+.32f*r)/width;
        float beam=1/(1+t*t);
        float peak=1.08f-Math.Abs(r-(.55f+.68f*seed))*(broad?1.7f:.7f);
        return Sat((r-.31f)*4)*(.38f+.62f*seed)*Sat(peak)
            *(beam+.32f/(1+.07f*t*t));
    }

    // 大特写单独绘制高分辨率轮廓。十连小徽记继续使用原有图集。
    private static Color32 LuxEmblem(float x,float y)
    {
        float a=Math.Abs(x),b=Math.Abs(y);
        float r=MathF.Sqrt(x*x+y*y);
        float outer=.049f-Math.Abs(r-.591f);
        float inner=.025f-Math.Abs(r-.411f);
        // 保留四个尖角的弧形负空间，底部两条短带覆盖外环。
        float corner=Math.Min(.622f-Math.Max(a,b)-.305f*(.622f-Math.Min(a,b)),
            Math.Max(a,b)-.457f+.42f*(.623f-Math.Min(a,b)));
        corner=Math.Min(corner,Math.Min(a,b)-.27f);
        float band=.047f-Math.Abs(a-(.324f*y-.003f));
        band=Math.Min(band,Math.Min(y-.23f,.68f-y-.17f*a));
        float diagonal=Math.Abs(a-b)*.7071f;
        float center=Math.Min(.393f-r,.067f-diagonal-.105f*r);
        float ray=.024f-diagonal;
        float d=Math.Max(Math.Max(inner,outer),Math.Max(corner,Math.Max(band,Math.Max(center,Math.Min(ray,.63f-r)))));
        if (y>.4f && r>.49f) d=Math.Min(d,a-.324f*y+.036f);
        if (Math.Abs(x)<.15f && y<-.36f && y>-.57f) d=Math.Max(d,.022f-Math.Abs(y+.445f+.32f*a));
        if (d<-.023f) return default;
        float alpha=Sat((d+.023f)*310);
        float shine=Sat(.56f-.74f*y-.19f*x+.14f*MathF.Sin(13*y-5*x));
        float bevel=Sat((d+.003f)*250);
        float lip=Sat(1-Math.Abs(d-.005f)*88);
        return new Color32((byte)(67+184*bevel),(byte)(26+bevel*(117+108*shine)),
            (byte)(24+bevel*(17+137*shine+65*lip)),(byte)(255*alpha));
    }

    private static Texture2D Light(string id)
    {
        if (id=="fxLux")
        {
            const int size=640;
            var emblem=new Color32[size*size];
            for (int i=0;i<emblem.Length;i++)
                emblem[i]=LuxEmblem(((i%size)+.5f-size/2)*1.8f/size,((i/size)+.5f-size/2)*1.8f/size);
            return Upload(size,size,emblem);
        }
        int w=id switch { "fxRays"=>896,"fxBurst" or "fxNight"=>640,"fxSlice" or "fxSliceBack"=>512,"fxLoad"=>320,
            "fxCircuit" or "fxRing"=>256,_=>128 };
        int h=id switch { "fxCircuit"=>800,"fxSilver" or "fxColumn"=>512,"fxLoad"=>180,
            "fxNight" or "fxRays" or "fxBurst" or "fxSlice" or "fxSliceBack"=>w*9/16,_=>w };
        var data=new Color32[w*h];
        for(int y=0;y<h;y++) for(int x=0;x<w;x++)
        {
            float u=(x+.5f)*2/w-1,v=(y+.5f)*2/h-1,a=Math.Abs(u),b=Math.Abs(v);
            float d=MathF.Sqrt(a*a+b*b);
            float opacity;
            switch(id)
            {
                case "fxColumn":
                    float side=Sat(1-b*b);
                    opacity=(.92f*MathF.Exp(-4*a*a)+.46f*MathF.Exp(-1000*a*a))*side*side*side;
                    break;
                case "fxSilver":
                    float width=.93f-.23f*b;
                    float rim=Sat((width-a)*16);
                    float grain=.87f+.09f*MathF.Cos(u*31)+.04f*MathF.Sin(u*83);
                    opacity=(.88f-.37f*a)*grain*rim*Sat((1-b)*2.25f)*Sat(1.22f-b*b);
                    break;
                case "fxShade": opacity=Sat((.69f*a*a+.49f*b*b-.11f)*1.05f); break;
                case "fxLoad":
                    float f=Sat((v+.48f)/1.48f);
                    float pixel=.5f+.5f*MathF.Sin(MathF.Floor(x/8f)*48.5f+MathF.Floor(y/8f)*31.6f);
                    float z=pixel*4+f*f*(1-.15f*a)*62;
                    data[y*w+x]=new Color32((byte)(4+1.37f*z),(byte)(3+.66f*z),(byte)(9+1.32f*z),255);
                    continue;
                case "fxDoorLight":
                    float wall=Sat(68*(.82f-a));
                    opacity=wall*Sat(60*(.80f-Math.Abs(v-.185f*u)));
                    break;
                case "fxSlice": opacity=Sat(140*(.30f-u-.445f*v)); break;
                case "fxSliceBack": opacity=Sat(140*(.30f+u+.445f*v)); break;
                case "fxRing":
                    float r=Math.Abs(d-.83f);
                    opacity=Sat(1-r*85)+.42f*Sat(1-r*14)+.4f*Sat(1-Math.Abs(d-.89f)*105);
                    break;
                case "fxStar":
                    float axis=Math.Abs(a-b);
                    opacity=Sat(1-12*d)+.76f*Sat(1-14*axis)*Sat(1-d)*Sat(1-d)
                        +.48f*Sat(1-24*Math.Min(a,b))*Sat(1-1.9f*d)+MathF.Exp(-30*d*d);
                    break;
                case "fxBurst":
                case "fxRays": opacity=Spokes(u,v,id=="fxBurst"); break;
                case "fxCircuit":
                    opacity=0;
                    for (int i=0;i<12;++i)
                    {
                        float height=.62f+((i*37)%17)*.022f;
                        if (b>height || b<.1f) continue;
                        float bend=.27f+(i%5)*.08f;
                        float line=.07f+i*.045f-.16f*Sat((b-bend)*11)+.18f*Sat((.26f-b)*12);
                        float diff=Math.Abs(a-line);
                        opacity=Math.Max(opacity,(.96f*Sat(1-diff*93)+.2f*Sat(1-diff*23))*Sat((height-b)*8));
                    }
                    break;
                case "fxNight": data[y*w+x]=Night(u,v); continue;
                case "fxGrad": opacity=Sat(.5f+.5f*v); break;
                case "fxDiamond": opacity=Sat((1-a-b)*70); break;
                default:return null;
            }
            data[y*w+x]=Shade(0xFFFFFF,opacity);
        }
        return Upload(w,h,data);
    }
}
