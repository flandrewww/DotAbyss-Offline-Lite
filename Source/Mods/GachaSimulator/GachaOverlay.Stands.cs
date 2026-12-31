using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay
{
    // 只读原始 RectTransform 和 Sprite，不实例化预制体或启动其脚本。
    private sealed record Layer(Texture2D Texture,GachaRect From);
    private sealed record StandArt(Layer Body,Layer Face,Layer Closed,Vector2 Size,Vector2 FaceSize,Vector2 Offset);
    private readonly Dictionary<string,StandArt> _stands=new();

    private static Transform Child(Transform parent,string name)
    {
        if (parent!=null)
            for(int i=0;i<parent.childCount;i++)
            {
                var child=parent.GetChild(i);
                if (child.name==name) return child;
            }
        return null;
    }

    private static Layer ReadLayer(Transform part)
    {
        if (part==null) return null;
        var image=part.gameObject.GetComponent<UnityEngine.UI.Image>();
        if (image==null || image.sprite==null) return null;
        var sprite=image.sprite;
        var texture=sprite.texture;
        var area=sprite.rect;
        if (texture==null || area.x<0 || area.y<0 || area.width<1 || area.height<1 ||
            area.x+area.width>texture.width || area.y+area.height>texture.height) return null;
        return new Layer(texture,new GachaRect(area.x,texture.height-area.y-area.height,area.width,area.height));
    }

    private StandArt ReadStand(GameObject root)
    {
        var body=Child(Child(Child(root.transform,"StandZoomPos"),"Pose"),"Body");
        var face=Child(body,"FaceContent");
        var normal=Child(face,"Normal");
        var bodyLayer=ReadLayer(body);
        var faceLayer=ReadLayer(normal);
        if (bodyLayer==null || faceLayer==null) return null;
        var size=body.TryCast<RectTransform>().sizeDelta;
        var faceSize=face.TryCast<RectTransform>().sizeDelta;
        if (size.x<=0 || size.y<=0 || faceSize.x<=0 || faceSize.y<=0) return null;
        var m=face.localPosition;
        return new StandArt(bodyLayer,faceLayer,ReadLayer(Child(normal,"Closed")),size,faceSize,new(m.x,m.y));
    }

    private bool PaintStand(GachaBundleEntry entry,GameObject root,GachaRect r,float alpha,bool closeup)
    {
        string key=entry.CachedDataPath;
        if (!_stands.TryGetValue(key,out var art))
        {
            try { art=ReadStand(root); }
            catch (Exception ex) { _log.LogWarning("读取立绘布局失败。"+ex.Message); }
            _stands[key]=art;
            if (art==null) _log.LogWarning($"立绘缺少图层，使用竖图 {root.name}");
            else if (_smokePath!=null && _seen.Add(entry.Name))
                File.AppendAllText(Path.Combine(_smokePath,"stands.tsv"),$"{root.name}\t{art.Size.x}x{art.Size.y}\t{art.FaceSize.x}x{art.FaceSize.y}\t{art.Offset.x},{art.Offset.y}\n");
        }
        if (art==null) return false;
        float scale=closeup?r.Height/1850f:Math.Min(r.Width/art.Size.x,r.Height/art.Size.y);
        float w=art.Size.x*scale,h=art.Size.y*scale;
        float fw=art.FaceSize.x*scale,fh=art.FaceSize.y*scale;
        float ox=art.Offset.x*scale,oy=art.Offset.y*scale;
        float bx=r.X+(r.Width-w)*.5f-(closeup?ox:0);
        float by=r.Y+(r.Height-h)*.5f+(closeup?oy:0);
        var face=new GachaRect(bx+(w-fw)*.5f+ox,by+(h-fh)*.5f-oy,fw,fh);
        RegionOf(art.Body.Texture,art.Body.From,new(bx,by,w,h),alpha);
        RegionOf(art.Face.Texture,art.Face.From,face,alpha);
        if (art.Closed!=null && Time.unscaledTime%4.4f<.085f)
            RegionOf(art.Closed.Texture,art.Closed.From,face,alpha);
        return true;
    }
}
