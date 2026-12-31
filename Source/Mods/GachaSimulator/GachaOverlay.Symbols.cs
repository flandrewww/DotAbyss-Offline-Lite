using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Project.Outgame.UIParts;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay
{
    // 使用原生 UI 的阵营与稀有度映射，只取对应 Sprite。所有动画和点击仍由独立界面控制。
    private readonly Dictionary<string,Layer> _symbols=new();
    private readonly HashSet<string> _symbolReady=new();

    private void CacheSymbol(string key,Sprite sprite)
    {
        if (sprite==null || sprite.texture==null || sprite.packingRotation!=SpritePackingRotation.None)
            return;
        var uv=UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
        var tex=sprite.texture;
        float w=tex.width,h=tex.height;
        var r=new GachaRect(uv.x*w,(1-uv.w)*h,(uv.z-uv.x)*w,(uv.w-uv.y)*h);
        if (r.Width<1 || r.Height<1 || r.X<0 || r.Y<0 || r.X+r.Width>w+.01f || r.Y+r.Height>h+.01f) return;
        _symbols[key]=new Layer(tex,r);
        if (_smokePath!=null)
            File.AppendAllText(Path.Combine(_smokePath,"symbols.tsv"),$"{key}\t{sprite.name}\t{r.Width:F1}x{r.Height:F1}\n");
    }

    private void GetSymbols(string group)
    {
        if (_symbolReady.Contains(group)) return;
        var entry=GachaBundleAdapter.Symbols[group];
        var root=_assets.Stand(entry);
        if (root==null) return;
        _symbolReady.Add(group);
        try
        {
            if (group=="rank")
            {
                var rarity=root.GetComponent<SpriteRarityViewSwitcher>();
                if (rarity==null) return;
                foreach (var pair in rarity._pairs)
                {
                    var s=pair._sprite;
                    if (s==null) continue;
                    string id=s.name switch { "Rarity_R_LL"=>"1","Rarity_SR_LL"=>"2","Rarity_SSR_LL"=>"3",_=>null };
                    if (id!=null) CacheSymbol("tier"+id,s);
                }
            }
            else
            {
                var union=root.GetComponent<UnionSpriteViewSwitcher>();
                if (union==null) return;
                foreach (var pair in union._pairs)
                    if (pair.Key is >=1 and <=5) CacheSymbol("union"+pair.Key+group,pair.Sprite);
            }
        }
        catch(Exception ex) { _log.LogWarning("无法读取徽记，使用参考图。"+ex.Message); }
    }

    private bool Symbol(string key,GachaRect rect,float alpha)
    {
        if (key.StartsWith("union",StringComparison.Ordinal))
        {
            // 台词大图优先使用录屏中清晰的 Peldion 图层，其余徽记使用客户端图集。
            if (key[5]=='2' && rect.Width>300 && LoadArt("peldion")!=null)
                return false;
            GetSymbols(key.Substring(6));
        }
        else if (key.StartsWith("tier",StringComparison.Ordinal) || key=="pickupSSR")
        {
            GetSymbols("rank");
            if (key=="pickupSSR") key="tier3";
            else
            {
                float w=key=="tier3"?91:65;
                float h=key=="tier3"?78:64;
                rect=new(rect.X+(rect.Width-w)/2,rect.Y+2,w,h);
            }
        }
        else return false;
        if (!_symbols.TryGetValue(key,out var layer)) return false;
        var from=layer.From;
        float scale=Math.Min(rect.Width/from.Width,rect.Height/from.Height);
        float width=from.Width*scale,height=from.Height*scale;
        var fit=new GachaRect(rect.X+(rect.Width-width)/2,rect.Y+(rect.Height-height)/2,width,height);
        return RegionOf(layer.Texture,from,fit,alpha);
    }

    private void ClearSymbols()
    {
        _symbols.Clear();
        _symbolReady.Clear();
    }
}
