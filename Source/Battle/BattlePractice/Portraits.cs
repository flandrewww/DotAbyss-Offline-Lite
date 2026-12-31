using System;
using System.Collections.Generic;
using StoryViewer;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Project.Outgame.UIParts;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace BattlePractice;

internal sealed partial class PracticePanel
{
    // One retained handle per requested outfit, bounded by the session catalog.
    private readonly Dictionary<string,AsyncOperationHandle<Texture2D>> portraits = new();
    private readonly HashSet<string> portraitErrors = new();
    private int portraitLoads;

    private Texture2D PortraitTexture(string asset)
    {
        if (!AssetBootstrap.Done || portraitErrors.Contains(asset)) return null;
        try
        {
            if (!portraits.TryGetValue(asset,out var op))
            {
                if (portraitLoads>=4) return null;
                portraitLoads++;
                string key="Assets/Project/LazyAssets/R18-Only/Icon/CharaIcon/M/G/Common_CharaIcon_M_"+asset+".png";
                op=Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)key);
                portraits.Add(asset,op);
            }
            if (!op.IsDone) return null;
            var texture=op.Result;
            if (texture!=null) return texture;
            throw new InvalidOperationException(op.OperationException?.Message ?? "未找到纹理");
        }
        catch(Exception e)
        {
            if(portraitErrors.Add(asset) && portraitErrors.Count<=3)
                StoryViewer.Plugin.Logger.LogWarning($"[演练头像] {asset} {e.Message}");
            return null;
        }
    }

    private static Color RarityColor(int rarity) => rarity switch
    {
        >=4=>Hex(0xffca68),3=>Hex(0xc797ff),2=>Hex(0x82bdff),_=>Hex(0x9baab7)
    };

    private Texture2D EquipmentTexture(EquipmentItem item)
    {
        if(item==null) return null;
        string key=$"equipment:{item.Kind}:{item.Asset}";
        if(!AssetBootstrap.Done || portraitErrors.Contains(key)) return null;
        try
        {
            if(!portraits.TryGetValue(key,out var op))
            {
                if(portraitLoads>=4) return null;
                portraitLoads++;
                string kind=item.Kind switch {0=>"Weapon",1=>"Armor",2=>"Accessory",_=>throw new ArgumentOutOfRangeException()};
                string prefix=item.Kind switch {0=>"Weapon",1=>"Armor",2=>"Accessory",_=>throw new ArgumentOutOfRangeException()};
                string address=$"Assets/Project/LazyAssets/General/Icon/{kind}/M/Common_{prefix}_M_{item.Asset}.png";
                op=Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)address);
                portraits.Add(key,op);
            }
            if(!op.IsDone) return null;
            if(op.Result!=null) return op.Result;
            throw new InvalidOperationException(op.OperationException?.Message??"未找到装备图标");
        }
        catch(Exception e)
        {
            if(portraitErrors.Add(key)) StoryViewer.Plugin.Logger.LogWarning($"[演练装备图标] {item.Asset} {e.Message}");
            return null;
        }
    }

    private void DrawEquipmentIcon(int x,int y,int side,EquipmentItem item)
    {
        if(Event.current.type!=EventType.Repaint) return;
        Fill(x,y,side,side,Ground);
        var texture=EquipmentTexture(item);
        if(texture!=null) UiKit.Image(Box(x,y,side,side),texture,ScaleMode.ScaleToFit);
        else Text(x+1,y+(side-18)/2,side-2,item.Kind==0?"武器":item.Kind==1?"防具":"饰品",12,Soft);
    }

    // Use the same standalone sprites as the client character list.
    private AsyncOperationHandle<GameObject> manaIcons;
    private readonly Dictionary<int,Texture2D> marks=new();
    private bool marksDone;
    private static readonly string[] ManaNames={"全部纹章","","热情","冲击"};
    private static Color ManaColor(int type) => type==2?Hex(0xff999f):Hex(0x96bfff);

    private void DrawMark(int x,int y,int side,int type)
    {
        if(Event.current.type!=EventType.Repaint) return;
        if(AssetBootstrap.Done && !marksDone)
        {
            try
            {
                const string key="Assets/Project/LazyAssets/General/UI/CommonUI/Prefabs/SpriteSwitch/SpriteManaType_M.prefab";
                manaIcons??=Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.Object)key);
                if(manaIcons.IsDone)
                {
                    marksDone=true;
                    var view=manaIcons.Result.GetComponentInChildren<ManaTypeSpriteViewSwitcher>(true);
                    foreach(var pair in view._pairs)
                        if((int)pair.Key is 2 or 3) marks[(int)pair.Key]=pair.Sprite.texture;
                    StoryViewer.Plugin.Logger.LogInfo($"[演练纹章] 已加载 {marks.Count} 种");
                }
            }
            catch(Exception e)
            {
                marksDone=true;
                StoryViewer.Plugin.Logger.LogWarning("[演练纹章] "+e.Message);
            }
        }
        if(marks.TryGetValue(type,out var tex) && tex!=null)
            UiKit.Image(Box(x,y,side,side),tex,ScaleMode.ScaleToFit);
        else
        {
            Text(x+1,y-2,side,ManaNames[type].Substring(0,1),side-3,ManaColor(type));
        }
    }

    private void Portrait(int x,int y,int side,Ally a)
    {
        if(Event.current.type!=EventType.Repaint) return;
        var outfits=Wardrobe[a.Character];
        var texture=PortraitTexture(outfits[a.Outfit].Asset);
        if(texture==null && a.Outfit!=0) texture=PortraitTexture(outfits[0].Asset);
        Fill(x,y,side,side,Ground);
        if(texture!=null) UiKit.Image(Box(x,y,side,side),texture,ScaleMode.ScaleToFit);
        else Text(x+(side-16)/2,y+(side-23)/2,24,a.Name.Substring(0,1),16,Soft);
        int badge=side<=36?19:side<=46?23:28;
        DrawMark(x-4,y+side-badge+1,badge,a.Mana);
    }
}
