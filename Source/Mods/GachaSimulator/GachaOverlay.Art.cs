using System;
using System.IO;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay
{
    // Only in-game UI decorations from the supplied reference screenshots.
    // Every number, cost, choice, portrait and result is drawn independently.
    private readonly Dictionary<string,Texture2D> _skin=new();

    private Texture2D LoadArt(string id)
    {
        if (_skin.TryGetValue(id,out var ready)) return ready;
        Texture2D tex=null;
        try
        {
            bool left=id=="rail";
            if (left || id=="bottom" || id=="glow" || id=="floor")
            {
                int w=left?355:id=="bottom"?1566:id=="floor"?320:128;
                int h=left?996:id=="bottom"?186:id=="floor"?180:128;
                var rgba=new Color32[w*h];
                for (int y=0;y<h;y++)
                for (int x=0;x<w;x++)
                {
                    float u=x/(float)w,v=y/(float)h;
                    int color=0xFFFFFF;
                    float a=1;
                    if (id=="glow")
                    {
                        float dx=2*u-1,dy=2*v-1;
                        float k=Math.Max(0,1-MathF.Sqrt(dx*dx+dy*dy));
                        a=k*k*(.35f+.65f*k);
                    }
                    else if (left)
                    {
                        float edge=335-y*.139f-x;
                        int dx=(x+((y/8)%2)*4)%8-4,dy=y%8-4;
                        float band=Math.Clamp(Math.Min((y-132)/166f,(794-y)/150f),0,1);
                        float top=Math.Clamp((x-189)/100f,0,1)*Math.Clamp((155-y)/52f,0,1);
                        float dots=Math.Max(top,Math.Max(0,1-Math.Abs(y-689)/118f));
                        bool dot=dx*dx+dy*dy<10*dots;
                        color=edge<5 ? 0x300621 : dot?0x460733 : band>.55f?0x570637:0x750474;
                        a=Math.Clamp((edge+1)*.65f,0,.97f);
                    }
                    else if (id=="bottom")
                    {
                        int dx=(x+((y/4)%2)*4)%8-4,dy=y%4-2;
                        color=0x281638;
                        float dot=Math.Clamp((y-31)/39f,0,1);
                        a=.64f*Math.Clamp((y-46)/61f,0,1);
                        if (dx*dx+dy*dy<9*dot) a+=.54f*Math.Clamp(1-Math.Abs(y-66)/37f,0,1);
                    }
                    else
                    {
                        // Out-of-focus floor, table, red carpet and notice board behind drawn cards.
                        float ry=v+.73f*u;
                        float rx=v-.67f*u;
                        float Edge(float d) => Math.Clamp(.5f+12*d,0,1);
                        float Stripe(float p,float start,float end) => Edge(p-start)*Edge(end-p);
                        float light=.28f+.44f*v+.12f*MathF.Cos(32*ry)+.04f*MathF.Cos(53*rx);
                        float tile=Stripe(ry,.39f,.97f);
                        float runner=Stripe(rx,.19f,.48f)*Edge(ry-.94f);
                        float paper=Edge(v-.67f-u*.64f)*Edge(.35f-u);
                        float board=Stripe(u,.495f,.69f)*Stripe(rx,.28f,.59f);
                        float table=Stripe(ry,.37f,.69f)*Edge(rx-.11f);
                        float r=.19f+.21f*light+.17f*tile+.18f*runner+.24f*table+.26f*paper;
                        float g=.09f+.17f*light+.18f*tile+.24f*table+.28f*paper;
                        float b=.05f+.12f*light+.13f*tile+.18f*table+.26f*paper;
                        rgba[(h-y-1)*w+x]=(Color32)new Color(r-.06f*board,g+.06f*board,b+.05f*board,1);
                        continue;
                    }
                    rgba[(h-y-1)*w+x]=(Color32)ColorOf(color,a);
                }
                tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
                tex.SetPixels32(rgba);
                tex.wrapMode=TextureWrapMode.Clamp;
                tex.Apply(false,true);
            }
            else
            {
                string ext=id is "tavern-floor" or "peldion" or "pickup" or "load" or "room" or "door"?".jpg":".png";
                string file=Path.Combine(Environment.GetEnvironmentVariable("DOTABYSS_LITE_ART") ??
                    Path.Combine(Paths.GameRootPath,"..","Data","Source","GachaPlugin","Reference"),id+ext);
                if (!File.Exists(file)) return _skin[id]=null;
                tex=new Texture2D(2,2,TextureFormat.RGBA32,false);
                bool readable=id is "emblems" or "result" or "peldion" or "pickup" or "load";
                if (!ImageConversion.LoadImage(tex,File.ReadAllBytes(file),!readable)) throw new IOException("Reference image");
            }
            tex.hideFlags=HideFlags.HideAndDontSave;
        }
        catch(Exception ex)
        {
            _log.LogWarning($"UI 装饰 {id} 不可用。"+ex.Message);
            if(tex!=null) Object.Destroy(tex);
            tex=null;
        }
        return _skin[id]=tex;
    }

    public bool Region(string source,GachaRect from,GachaRect to,float alpha=1)
    {
        if (from.Width<=0 || from.Height<=0 || to.Width<=0 || to.Height<=0 || alpha<=0) return false;
        var tex=LoadArt(source);
        if (tex==null) return false;
        return RegionOf(tex,from,to,alpha);
    }
    private bool RegionOf(Texture2D tex,GachaRect from,GachaRect to,float alpha)
    {
        // 当前 X 客户端的 IL2CPP 在 DrawTextureWithTexCoords 中会发生访问冲突。
        // 在目标矩形内平移整张贴图，复用卡池栏已验证的 IMGUI 裁剪路径。
        var target=R(to);
        GUI.color=new Color(1,1,1,alpha);
        if (from.X==0 && from.Y==0 && from.Width==tex.width && from.Height==tex.height)
        {
            GUI.DrawTexture(target,tex,ScaleMode.StretchToFill,true);
            return true;
        }
        float sx=target.width/from.Width, sy=target.height/from.Height;
        GUI.BeginGroup(target);
        try
        {
            var image=new Rect(-from.X*sx,-from.Y*sy,tex.width*sx,tex.height*sy);
            GUI.DrawTexture(image,tex,ScaleMode.StretchToFill,true);
        }
        finally { GUI.EndGroup(); }
        return true;
    }

    public void Glow(GachaRect r,int color,float strength=1)
    {
        var tex=LoadArt("glow");
        if (tex==null || strength<=0) return;
        GUI.color=ColorOf(color,strength);
        GUI.DrawTexture(R(r),tex);
    }
    public void PanelArt(bool left)
    {
        var tex=LoadArt(left?"rail":"bottom");
        if (tex==null) return;
        GUI.color=Color.white;
        GUI.DrawTexture(R(left?new(0,0,355,996):new(208,810,1566,186)),tex);
    }
}
