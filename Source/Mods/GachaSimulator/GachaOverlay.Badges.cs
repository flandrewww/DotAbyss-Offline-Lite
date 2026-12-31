using System;
using UnityEngine;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay
{
    // The caller caches each texture. Coordinates refer only to the supplied 1777x999
    // result screenshot, with the origin at the top left. The portrait and reward
    // amount belong to the live draw, so neither is part of a badge.
    private Texture2D Badge(string key)
    {
        if (key=="loadingBadge")
        {
            var image=PixelsOf("load",out int w,out int h);
            if (image==null || w!=1920 || h!=1080) return null;
            const int sw=316,sh=243;
            int[] outline={5,118,31,112,43,96,43,52,82,15,229,15,274,52,274,96,285,111,312,118,
                288,125,276,141,276,184,232,228,81,228,41,185,41,143,30,126};
            var badge=new Color32[sw*sh];
            for (int i=0;i<badge.Length;i++)
            {
                int x=i%sw,y=i/sw;
                if (Inside(outline,x+.5f,y+.5f)) badge[i]=image[(728+y)*w+1565+x];
            }
            return Upload(sw,sh,badge);
        }
        if (key is "weapon1050" or "weapon1060" or "weapon1080") return DrawTool();
        if (key is "chibi69" or "preview" or "role69" or "pickupSSR")
        {
            var image=PixelsOf("pickup",out int w,out int h);
            if (image==null || w!=1920 || h!=1080) return null;
            var (l,t,sw,sh)=key switch
            {
                "chibi69" => (66,826,168,206), "preview" => (1589,477,116,92),
                "role69" => (578,831,455,84), _ => (578,728,158,126)
            };
            int[] limits=key switch
            {
                "preview"=>new[]{1,58,57,2,115,58,79,91,38,91},
                "role69"=>new[]{2,41,42,1,68,27,85,26,113,1,133,14,153,25,165,41,186,12,209,21,224,23,235,15,254,22,260,26,432,24,454,41,435,58,251,58,239,71,223,62,207,68,186,71,164,43,134,67,115,81,88,55,67,56,43,80},
                "pickupSSR"=>new[]{6,75,17,76,11,55,22,58,18,31,31,42,33,28,54,24,78,0,102,24,121,26,127,39,140,30,138,56,151,54,143,75,151,75,139,90,141,97,122,107,103,104,93,110,79,126,66,111,52,106,44,111,28,102,17,97,21,91},
                _=>new[]{1,135,9,124,30,122,22,113,34,103,44,108,43,98,32,91,39,73,45,61,34,54,42,45,36,24,66,1,73,17,93,10,99,28,122,32,134,46,140,72,149,97,137,103,133,115,121,123,126,145,132,155,162,163,167,182,88,206,11,182,15,161,48,154,42,149,24,145,5,150}
            };
            var data=new Color32[sw*sh];
            for(int i=0;i<data.Length;i++)
            {
                int x=i%sw,y=i/sw;
                if (Inside(limits,x+.5f,y+.5f)) data[i]=image[(t+y)*w+l+x];
            }
            return Upload(sw,sh,data);
        }
        var source=PixelsOf("result",out int width,out int height);
        if (source==null || width!=1777 || height!=999 || source.Length!=width*height) return null;
        if (key=="rates")
        {
            var pixels=new Color32[169*100];
            for(int i=0;i<pixels.Length;i++)
            {
                int x=i%169,y=i/169;
                var p=source[(850+y)*width+1580+x];
                float a=y<75?Sat((51-Math.Abs(x-83)-Math.Abs(y-50))*.7f):Sat((p.b-85)/80f);
                if (y>=74 && y<=78 && p.b>120) a=1;
                p.a=(byte)(255*a);
                pixels[i]=p;
            }
            return Upload(169,100,pixels);
        }

        // All three tiers use the same anchor. Leave an opening for the separate
        // element orb so that changing elements cannot leave a coloured fringe.
        if (key is "tier1" or "tier2" or "tier3")
        {
            int cx=key=="tier1"?446:key=="tier2"?1682:94;
            int[] outline=key switch
            {
                "tier1"=>new[]{46,1,81,39,58,64,34,64,12,39},
                "tier2"=>new[]{46,2,81,40,70,52,74,55,65,57,70,62,60,64,
                    32,64,22,62,26,57,18,55,22,52,11,40},
                _=>new[]{46,5,60,20,74,20,78,24,82,21,86,29,84,39,
                    89,40,85,49,81,52,88,51,83,59,73,62,78,65,69,68,
                    73,71,62,75,29,75,19,71,23,68,14,65,19,62,9,59,
                    4,51,11,52,7,49,3,40,8,39,6,29,10,21,15,24,18,20,32,20}
            };
            return Cut(cx-46,89,92,78,(x,y)=>Inside(outline,x,y) && Radius2(x-46,y-77)>17*17);
        }
        if (key=="new")
        {
            int[] edge={3,7,7,5,16,5,18,6,21,5,48,5,52,3,79,3,82,6,
                81,22,74,30,53,31,48,29,29,30,26,29,18,30,14,28,10,30,4,29};
            return Cut(229,68,84,35,(x,y)=>Inside(edge,x,y));
        }
        if (key=="pointgem")
        {
            int[] edge={36,2,66,32,70,42,70,54,66,65,36,96,6,65,2,54,2,42,6,32};
            return Cut(586,489,72,98,(x,y)=>Inside(edge,x,y));
        }

        int elementX=key switch
        {
            "elem1"=>800,"elem2"=>94,"elem3"=>623,"elem4"=>0,"elem5"=>976,"elem6"=>1153,_=>-1
        };
        if (elementX>0)
            return Cut(elementX-18,148,36,36,(x,y)=>Radius2(x-18,y-18)<17.2f*17.2f);

        // Soil is the orange stone in the game's element scheme. The screenshot
        // has no soil character, so draw a faceted stone with an original outline.
        if (elementX==0)
        {
            var stone=new Color32[36*36];
            for (int i=0;i<stone.Length;i++)
            {
                float x=i%36-17.5f,y=i/36-17.5f,r=MathF.Sqrt(Radius2(x,y));
                if (r>17.5f) continue;
                bool facet=y>=-5 && y<=6 && Math.Abs(x)+Math.Max(0,y+2)*.78f<7;
                int rgb=r>15?0x392837:facet?(y<-1?0xFFFFBD:x<0?0xFFDA66:0xFFB232):
                    y<0?0xBC4509:0xFF8319;
                stone[i]=(Color32)ColorOf(rgb,Math.Clamp(17.5f-r,0,1));
            }
            return Upload(36,36,stone);
        }

        // Keep the diamond plus the parts of each weapon protruding over its rim.
        int weaponX=key switch
        {
            "weapon1010"=>270,"weapon1020"=>446,"weapon1030"=>976,
            "weapon1040"=>800,"weapon1070"=>623,_=>0
        };
        if (weaponX==0) return null;
        int[] profile=key switch
        {
            "weapon1010"=>new[]{10,18,14,16,21,20,30,13,38,9,44,10,49,15,49,27,
                42,35,46,47,44,51,38,50,29,45,22,45,22,39},
            "weapon1020"=>new[]{9,10,20,9,43,29,51,44,50,50,44,51,35,45,10,20},
            "weapon1030"=>new[]{9,32,17,16,25,9,40,11,48,30,50,37,37,50,23,43},
            "weapon1040"=>new[]{9,9,20,13,40,13,51,17,51,22,43,27,48,40,
                47,46,40,48,24,44,20,52,16,52,12,38,14,24,9,16},
            _=>new[]{9,21,32,10,40,12,50,35,33,47,23,50,15,33}
        };
        return Cut(weaponX-31,596,62,62,(x,y)=>
            Math.Abs(x-31)+Math.Abs(y-30.5f)<28.4f || Inside(profile,x,y));

        static float Radius2(float x,float y)=>x*x+y*y;

        static bool Inside(int[] p,float x,float y)
        {
            bool inside=false;
            for (int i=0,j=p.Length-2;i<p.Length;j=i,i+=2)
            {
                if ((p[i+1]>y)!=(p[j+1]>y) &&
                    x<(p[j]-p[i])*(y-p[i+1])/(p[j+1]-p[i+1])+p[i]) inside=!inside;
            }
            return inside;
        }

        Texture2D Cut(int left,int top,int w,int h,Func<float,float,bool> mask)
        {
            var pixels=new Color32[w*h];
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                int n=0;
                for (int k=0;k<4;k++)
                    if (mask(x+.25f+(k%2)*.5f,y+.25f+(k/2)*.5f)) n++;
                if (n==0) continue;
                var pixel=source[(top+y)*width+left+x];
                pixel.a=(byte)((pixel.a*n+2)/4);
                pixels[y*w+x]=pixel;
            }
            return Upload(w,h,pixels);
        }

        // Gun, staff and pickaxe do not occur in the ten captured cards. Signed
        // distances let the silhouettes and rims share a smooth, narrow outline.
        Texture2D DrawTool()
        {
            bool gun=key=="weapon1050",pick=key=="weapon1080";
            int rim=pick?0xF6B444:0x789DF4;
            var pixels=new Color32[62*62];
            for (int i=0;i<pixels.Length;i++)
            {
                float x=i%62-30.5f,y=i/62-30.5f;
                float u=(x+y)*.707107f,v=(y-x)*.707107f;
                float edge=(Math.Abs(x)+Math.Abs(y)-28.5f)*.707107f;
                float d;
                if (gun)
                {
                    float barrel=Math.Max(Math.Abs(u+8)-14,Math.Abs(v+2)-2.5f);
                    float stock=Math.Max(Math.Abs(u-10)-8,Math.Abs(v+1)-4);
                    float grip=Math.Max(Math.Abs(u-6-v*.3f)-3,Math.Abs(v-5)-6);
                    float sight=Math.Max(Math.Abs(u+2)-6,Math.Abs(v+8)-1.4f);
                    d=Math.Min(Math.Min(barrel,grip),Math.Min(stock,sight));
                }
                else if (pick)
                {
                    float shaft=Math.Max(Math.Abs(u-1)-17,Math.Abs(v)-2.7f);
                    float head=Math.Max(Math.Abs(u+10-.022f*v*v)-4.6f+Math.Abs(v)*.17f,Math.Abs(v)-19);
                    d=Math.Min(shaft,head);
                }
                else
                {
                    float shaft=Math.Max(Math.Abs(u-8)-13,Math.Abs(v)-2.2f);
                    float r=MathF.Sqrt(Radius2(u+11,v));
                    d=Math.Min(shaft,Math.Min(Math.Abs(r-8)-1.6f,r-3.4f));
                }
                float opacity=Math.Clamp(.5f-Math.Min(edge,d-3),0,1);
                if (opacity==0) continue;
                var color=ColorOf(edge>-3.6f?rim:0x212235,1);
                color=Color.Lerp(color,ColorOf(0x292934,1),Math.Clamp(3.4f-d,0,1));
                color=Color.Lerp(color,ColorOf(0xFBFAFE,1),Math.Clamp(.5f-d,0,1));
                color.a=opacity;
                pixels[i]=(Color32)color;
            }
            return Upload(62,62,pixels);
        }
    }
}
