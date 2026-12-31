using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;
using static DotAbyssGacha.GachaUiLayout;
using Object=UnityEngine.Object;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay : IGachaCanvas, IDisposable
{
    private readonly ManualLogSource _log;
    private readonly GachaBundleAdapter _assets;
    private readonly GachaView _view;
#if !GACHA_TRIAL
    private readonly GachaTavernClip _clip;
    private bool _clipActive;
    private int _portraitSlot;
#endif
    private readonly Dictionary<int,GUIStyle> _styles=new();
    private readonly Dictionary<string,(GachaBundleEntry Entry,float Last)> _active=new();
    private readonly List<string> _expired=new();
    private GameObject _shield;
    private Font _font;
    private float _left,_top,_scale,_lastSweep,_clipX,_clipY;
    private bool _disposed,_fontReady;

    internal GachaOverlay(ManualLogSource log)
    {
        _log=log;
        if (!GachaResourceCatalog.TryLoad(log,out var catalog)) throw new InvalidDataException("R18 索引不可用。");
        var map=GachaUiResourceMap.Load(Paths.ConfigPath,GachaBundleAdapter.ResourceRoot,catalog);
#if GACHA_TRIAL
        string temporary=TrialPath();
        _videoFrames=0;
        _checkStands=Array.Empty<GachaBundleEntry>();
#else
        string temporary=StartSmoke();
        if (temporary!=null)
            _checkStands=map.Portraits.Keys.OrderBy(k=>k).Select(k=>map.Icons["stand_"+k]).ToArray();
#endif
        var store=new GachaStateStore(log,temporary);
#if GACHA_TRIAL
        bool fixture=_auto;
#else
        bool fixture=temporary!=null;
#endif
        bool reverse=fixture && Environment.GetEnvironmentVariable("DOTABYSS_GACHA_REVERSE")=="1";
        // 正式档首次创建和重置后都用 GachaState 的零值。已有档由存档器原样读取。
        var state=temporary==null ? store.Load() :
            store.Load(()=>fixture ? GachaSmokeFixture.Create(map,reverse) : GachaSmokeFixture.Sample(map));
        _view=new GachaView(map,state,s=>(_shopStore??store).Save(s),s=>log.LogWarning(s),
            !fixture?null:GachaSmokeFixture.Engine(reverse));
        _assets=new GachaBundleAdapter(log);
#if !GACHA_TRIAL
        _clip=new GachaTavernClip(log);
#else
        _view.Toggle();
        StoryViewer.Plugin.Start(log);
#endif
        log.LogInfo($"X/R18 卡池 {map.Pools.Count}，预览索引 {catalog.Count}，缺图 {map.MissingImages.Count}，抽卡存档 {store.FilePath}");
    }

    private void Shield()
    {
        if (_shield!=null) return;
        _shield=new GameObject("DotAbyssGacha.Input",Il2CppType.Of<RectTransform>());
        Object.DontDestroyOnLoad(_shield);
        var canvas=_shield.AddComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=32767;
        _shield.AddComponent<GraphicRaycaster>();
        var surface=new GameObject("GachaPanel",Il2CppType.Of<RectTransform>());
        surface.transform.SetParent(_shield.transform,false);
        var image=surface.AddComponent<Image>();
        image.color=new Color(0,0,0,0);
        image.raycastTarget=true;
        var r=image.rectTransform;
        r.anchorMin=Vector2.zero;
        r.anchorMax=Vector2.one;
        r.offsetMin=Vector2.zero;
        r.offsetMax=Vector2.zero;
    }

    internal void Tick()
    {
        if (_disposed) return;
#if GACHA_TRIAL
        if (TrialTick()) return;
#endif
        if (_smokePath==null)
        {
            if (Input.GetKeyDown(KeyCode.F8)) _view.Toggle();
            else if (_view.Visible && Input.GetKeyDown(KeyCode.Escape)) _view.Back();
            else if (_view.EditingSupply)
                _view.TypeAmount(Input.inputString,Input.GetKeyDown(KeyCode.Delete),Input.GetKeyDown(KeyCode.Tab));
        }
        _view.Tick(Time.unscaledTime);
        if (_smokePath!=null) SmokeTick();
        if (!_view.Visible)
        {
            if (_shield!=null) { _shield.SetActive(false); Object.Destroy(_shield); _shield=null; }
            if (_active.Count>0 || _symbolReady.Count>0) { ClearSymbols(); _stands.Clear(); _assets.Clear(); _active.Clear(); }
        }
        else Shield();
#if !GACHA_TRIAL
        if (_view.Visible && (_view.Ui.Screen==GachaScreen.Confirm || _view.Door))
        {
            PrepareLights();
            GetSymbols("rank"); GetSymbols("1"); GetSymbols("2"); GetSymbols("3");
        }
        if (_view.Visible && _view.Ui.Screen==GachaScreen.Animation)
        {
            // 逐帧预取一个竖图，避免十张卡在翻开的同一帧集中读盘。
            var portrait=_view.ResultPortrait(_portraitSlot++ % _view.Ui.Result.Count);
            _active[portrait.CachedDataPath]=(portrait,Time.unscaledTime);
            _assets.TryGetTexture(portrait,out _);
            var stand=_view.DebutStand;
            if (stand!=null)
            {
                _active[stand.CachedDataPath]=(stand,Time.unscaledTime);
                _assets.Stand(stand);
            }
        }
        else _portraitSlot=0;
        bool need=_view.Visible && (_view.Ui.Screen==GachaScreen.Confirm || (_view.Door && (_view.Gold || _view.Age<3.85f)));
        if (need && !_clipActive) _clipActive=true;
        if (need && !_view.Door) _clip.Prepare();
        if (!need && _clipActive) { _clip.Stop(); _clipActive=false; }
#endif
    }

    internal void Render()
    {
#if GACHA_TRIAL
        if (_disposed || _ended || _stage is 7 or 8 or 9 or 10 || _systemDialog) return;
        bool loading=_stage<6 || _stage==11 || !_view.Visible || _view.Ui.Screen==GachaScreen.NativePlayback;
        if (!loading && (_trialHidden || _shield==null)) return;
#else
        if (_disposed || !_view.Visible || _shield==null) return;
#endif
        var e=Event.current;
        if (e==null) return;
        _scale=Math.Min(Screen.width/DesignWidth,Screen.height/DesignHeight);
        if(_scale<=0) return;
        _left=(Screen.width-DesignWidth*_scale)*.5f;
        _top=(Screen.height-DesignHeight*_scale)*.5f;
        if (e.type!=EventType.Repaint)
        {
#if GACHA_TRIAL
            if (loading || _auto) return;
#endif
            if (_smokePath!=null) return;
            float x=(e.mousePosition.x-_left)/_scale, y=(e.mousePosition.y-_top)/_scale;
            switch(e.type)
            {
                case EventType.ScrollWheel: _view.Wheel(x,y,e.delta.y); break;
                case EventType.MouseDown when e.button==0: _view.Down(x,y); break;
                case EventType.MouseDrag when e.button==0: _view.Drag(x,y); break;
                case EventType.MouseUp when e.button==0: _view.Up(x,y); break;
                default: return;
            }
            e.Use();
            return;
        }
        var original=GUI.color;
        var textColor=GUI.contentColor;
        try
        {
            GUI.contentColor=Color.white;
            GUI.color=Color.black;
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
            PrepareFont();
            // 保持全屏特效和特写在设计画布内。内部裁剪仍用相对坐标，鼠标按窗口坐标换算。
            float originLeft=_left,originTop=_top;
            GUI.BeginGroup(new Rect(originLeft,originTop,DesignWidth*_scale,DesignHeight*_scale));
            _left=_top=0;
            try
            {
#if GACHA_TRIAL
                if (loading)
                {
                    _loadingFrames++;
                    _view.PaintLoading(this,_stage==6 && !_view.Visible,_stage==11 ? Time.unscaledTime-_started : -1);
                }
                else
#endif
                    _view.Paint(this);
            }
            finally
            {
                GUI.EndGroup();
                _left=originLeft;
                _top=originTop;
            }
            Sweep();
            if (_smokePath!=null) SmokePainted();
        }
        finally { GUI.color=original; GUI.contentColor=textColor; }
    }

    private void PrepareFont()
    {
        if(_fontReady) return;
        _fontReady=true;
        try
        {
            _font=Resources.GetBuiltinResource(Il2CppType.Of<Font>(),"LegacyRuntime.ttf")?.TryCast<Font>();
            if (_font==null || !_font.HasCharacter('ガ'))
                foreach(var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Font>()))
                {
                    var f=obj?.TryCast<Font>();
                    if(f!=null && f.HasCharacter('ガ') && f.HasCharacter('抽')) { _font=f; break; }
                }
        }
        catch(Exception ex) { _log.LogWarning("字体检查失败，使用默认字体。"+ex.Message); }
        _log.LogInfo($"Gacha GUI {Screen.width}x{Screen.height}, font={_font?.name}");
    }
    private void Sweep()
    {
        float now=Time.unscaledTime;
        if (now-_lastSweep<1) return;
        _lastSweep=now;
        _expired.Clear();
        foreach(var pair in _active) if (now-pair.Value.Last>3f) _expired.Add(pair.Key);
        foreach(var key in _expired)
        {
            _stands.Remove(key);
            _assets.Release(_active[key].Entry);
            _active.Remove(key);
        }
    }

    private Rect R(GachaRect r) => new(_left+r.X*_scale-_clipX,_top+r.Y*_scale-_clipY,r.Width*_scale,r.Height*_scale);
    private static Color ColorOf(int rgb,float alpha) => new(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,alpha);

    public void Fill(GachaRect r,int rgb,float alpha)
    {
        if (r.Width<=0 || r.Height<=0 || alpha<=0) return;
        GUI.color=ColorOf(rgb,alpha);
        GUI.DrawTexture(R(r),Texture2D.whiteTexture);
    }
    public void Label(GachaRect r,string text,int size,int rgb,float alpha)
        => DrawLabel(r,text,size,rgb,alpha,false);

    public void ConfirmationText(GachaRect r,string emphasis,string suffix,int size)
    {
        if (emphasis.Contains('<') || suffix.Contains('<'))
            Label(r,emphasis+suffix,size,0xFFFFFF,1);
        else DrawLabel(r,"<color=#84FFB3>"+emphasis+"</color>"+suffix,size,0xFFFFFF,1,true);
    }

    private void DrawLabel(GachaRect r,string text,int size,int rgb,float alpha,bool rich)
    {
        if (string.IsNullOrEmpty(text) || alpha<=0) return;
        int px=Math.Max(8,(int)Math.Round(size*_scale));
        int key=rich?-px:px;
        if(!_styles.TryGetValue(key,out var style))
        {
            style=new GUIStyle { fontSize=px,fontStyle=FontStyle.Bold,wordWrap=false,richText=rich,
                clipping=TextClipping.Clip,alignment=TextAnchor.MiddleCenter };
            if (_font!=null) style.font=_font;
            style.normal.textColor=Color.white;
            _styles.Add(key,style);
        }
        GUI.color=ColorOf(rgb,alpha);
        GUI.Label(R(r),text,style);
    }
    public bool Image(GachaRect r,GachaBundleEntry entry,float alpha,bool stretch)
    {
        _active[entry.CachedDataPath]=(entry,Time.unscaledTime);
        if (entry.Name.StartsWith("r18-only-charastand_",StringComparison.Ordinal))
        {
            var root=_assets.Stand(entry);
            if (root==null) return false;
            return PaintStand(entry,root,r,alpha,stretch);
        }
        if (!_assets.TryGetTexture(entry,out var tex)) return false;
        if (_smokePath!=null) SmokeTexture(entry,tex);
        GUI.color=new Color(1,1,1,alpha);
        GUI.DrawTexture(R(r),tex,stretch?ScaleMode.StretchToFill:ScaleMode.ScaleToFit,true);
        return true;
    }
    public void Clip(GachaRect r)
    {
        var bound=R(r);
        GUI.BeginGroup(bound);
        _clipX=bound.x; _clipY=bound.y;
    }
    public void EndClip() { _clipX=_clipY=0; GUI.EndGroup(); }
    public bool Tavern(float seconds)
    {
#if GACHA_TRIAL
        throw new InvalidOperationException("原生模式不使用录屏");
#else
        var tex=_clip.Frame(seconds,_view.Gold);
        if (tex==null) return false;
        GUI.color=Color.white;
        GUI.DrawTexture(R(new(0,0,DesignWidth,DesignHeight)),tex,ScaleMode.ScaleAndCrop,false);
        _videoFrames++;
        return true;
#endif
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed=true;
#if GACHA_TRIAL
        StopTrial();
#else
        _clip.Dispose();
#endif
        if (_shield!=null) { _shield.SetActive(false); Object.Destroy(_shield); }
        ClearSymbols();
        _stands.Clear();
        _assets.Dispose();
        foreach (var tex in _skin.Values) if (tex!=null) Object.Destroy(tex);
        _skin.Clear();
        _sources.Clear();
        _styles.Clear();
    }
}

