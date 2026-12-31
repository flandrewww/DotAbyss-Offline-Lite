using System;
using System.Collections.Generic;
using System.IO;

using BepInEx;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace DotAbyssGacha;

/// <summary>
/// 主线程按需读取 X 客户端的图片包。首次调用启动异步请求，后续帧再取。
/// 每个界面共用一个实例，图片不再显示后调用 Release，关闭时调用 Clear。
/// </summary>
internal sealed partial class GachaBundleAdapter : IDisposable
{
    internal static string ResourceRoot => Environment.GetEnvironmentVariable("DOTABYSS_LITE_READ_ROOT") ?? Paths.GameRootPath;
    private readonly ManualLogSource _log;
    private readonly Dictionary<string, ImageSlot> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _closing = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;
    private AssetBundle _standTypes;
    private AssetBundleCreateRequest _loadingTypes;
    private bool _ownStandTypes;
    private const string StandTypeVersion="00fecadc5e04028bd81e6eedb4c371d4";

    // 该 X 快照的 1_monoscripts 是 Unity UI 类型引用表，无需注册 Addressables 或创建场景。
    private bool EnsureStandTypes()
    {
        if (_standTypes!=null) return true;
        if (_loadingTypes==null)
        {
            _standTypes=FindLoaded("1_monoscripts.bundle")??FindLoaded("monoscripts.bundle");
            if (_standTypes!=null) return true;
            string path=Path.Combine(ResourceRoot,"ドットアビスX_Data","Caches","1_monoscripts",StandTypeVersion,"__data");
            if (!File.Exists(path)) throw new FileNotFoundException("缺少 X 立绘 UI 类型表");
            _loadingTypes=AssetBundle.LoadFromFileAsync(path)??throw new InvalidDataException("X 类型读取请求失败。");
            return false;
        }
        if (!_loadingTypes.isDone) return false;
        _standTypes=_loadingTypes.assetBundle;
        _loadingTypes=null;
        if (_standTypes==null) throw new InvalidDataException("X 立绘类型表读取失败。");
        _ownStandTypes=true;
        _log.LogInfo("X 立绘类型表 "+_standTypes.name);
        return true;
    }

    private sealed class ImageSlot
    {
        internal string BundleName;
        internal AssetBundle Bundle;
        internal bool Owned;
        internal AssetBundleCreateRequest Opening;
        internal AssetBundleRequest Loading;
        internal bool TextureOnly;
        internal Sprite Sprite;
        internal GameObject Stand;
        internal Texture2D Texture;
        internal bool Failed;
    }

    internal GachaBundleAdapter(ManualLogSource log) => _log = log;

    internal bool TryGetTexture(GachaBundleEntry entry, out Texture2D texture)
    {
        texture = Get(entry)?.Texture;
        return texture != null;
    }

    internal bool TryGetSprite(GachaBundleEntry entry, out Sprite sprite)
    {
        sprite = Get(entry)?.Sprite;
        return sprite != null;
    }

    internal GameObject Stand(GachaBundleEntry entry) => Get(entry,true)?.Stand;

    // 仅允许此 X 版用户素材中五阵营徽记与稀有度的静态 UI。与立绘使用同一异步加载和释放流程。
    internal static readonly Dictionary<string,GachaBundleEntry> Symbols=new()
    {
        ["rank"]=Symbol("rank","1fb46f948d1e88e5ba9554a1a2d43b9d","b4e1c4b45f1ed9f85866ce9b80c6f87f"),
        ["1"]=Symbol("r","3e82ec2ade6f47cbba7b14058986f9a5","8d38888189637c0f7c0046f8f5d96b45"),
        ["2"]=Symbol("sr","29238f1385f1ef14bfc0c9b27f463775","be6a9697d0d5e3c98c066c20895545b6"),
        ["3"]=Symbol("ssr","6f6ab6be376e43e189370fdb575885a3","e3d0ec381c6a9b0e7cbec8180a411ba1")
    };
    private static GachaBundleEntry Symbol(string type,string cdn,string hash) => new()
    {
        Name="symbol_"+type,
        CachedDataPath=Path.Combine("Client","ドットアビスX_Data","Caches",cdn,hash,"__data")
    };

    private ImageSlot Get(GachaBundleEntry entry,bool stand=false)
    {
        if (_disposed || string.IsNullOrEmpty(entry?.CachedDataPath)) return null;
        var key = entry.CachedDataPath.Replace('/', '\\');
        if (_closing.Contains(key)) return null;
        if (!_images.TryGetValue(key, out var slot))
        {
            slot = new ImageSlot();
            _images.Add(key, slot);
        }
        if (slot.Failed) return null;
        try
        {
            if (slot.Texture != null || slot.Stand!=null) return slot;
            if (slot.Opening != null)
            {
                if (!slot.Opening.isDone) return null;
                slot.Bundle = slot.Opening.assetBundle;
                slot.Opening = null;
                slot.Owned = slot.Bundle != null;
                // 客户端可能在异步请求期间先一步加载了同一包。
                if (!slot.Owned) slot.Bundle = FindLoaded(slot.BundleName);
                if (slot.Bundle == null) throw new InvalidDataException("Unity 无法打开图片包");
            }
            if (slot.Bundle == null)
            {
                if (stand && !EnsureStandTypes()) return null;
                string file;
                if (stand && Symbols.ContainsValue(entry))
                {
                    file=Path.Combine(ResourceRoot,entry.CachedDataPath.Substring(7));
                    slot.BundleName=new FileInfo(file).Directory.Parent.Name+".bundle";
                }
                else if (!(stand ? TryStand(entry, ResourceRoot, out file, out slot.BundleName) :
                    TryResolve(entry, ResourceRoot, out file, out slot.BundleName)))
                    throw new InvalidDataException("图片资源类型不匹配");
                slot.Bundle = FindLoaded(slot.BundleName);
                if (slot.Bundle == null)
                {
                    if (!File.Exists(file)) throw new FileNotFoundException("图片包缺失", file);
                    slot.Opening = AssetBundle.LoadFromFileAsync(file)
                        ?? throw new InvalidDataException("无法创建图片包读取请求");
                    return null;
                }
            }

            // 包内资源名可能是 GUID。按类型读取单图，避免依赖不稳定的资源名。
            if (slot.Loading == null)
            {
                slot.Loading = slot.Bundle.LoadAllAssetsAsync(stand ? Il2CppType.Of<GameObject>() : Il2CppType.Of<Sprite>())
                    ?? throw new InvalidDataException("无法请求 Sprite");
                return null;
            }
            if (!slot.Loading.isDone) return null;
            var assets = slot.Loading.allAssets;
            slot.Loading = null;
            if (stand)
            {
                if (assets==null || assets.Length!=1 || (slot.Stand=assets[0].TryCast<GameObject>())==null)
                    throw new InvalidDataException("立绘资源不唯一");
                return slot;
            }
            if (assets != null)
            {
                foreach (var asset in assets)
                {
                    if (asset == null) continue;
                    if (slot.TextureOnly) slot.Texture = asset.TryCast<Texture2D>();
                    else
                    {
                        var sprite = asset.TryCast<Sprite>();
                        if (sprite==null) continue;
                        if (slot.Sprite==null) { slot.Sprite=sprite; slot.Texture=sprite.texture; }
                    }
                    if (slot.Texture != null) return slot;
                }
            }
            if (slot.TextureOnly) throw new InvalidDataException("包内无可用图片");
            slot.TextureOnly = true;
            slot.Loading = slot.Bundle.LoadAllAssetsAsync(Il2CppType.Of<Texture2D>())
                ?? throw new InvalidDataException("无法请求 Texture2D");
        }
        catch (Exception ex)
        {
            slot.Failed = true;
            _log?.LogWarning($"抽卡图片加载失败 {entry.Name}，{ex.Message}");
            Close(key, slot);
        }
        return null;
    }

    private static AssetBundle FindLoaded(string bundleName)
    {
        var loaded = AssetBundle.GetAllLoadedAssetBundles_Native();
        if (loaded != null)
            foreach (var bundle in loaded)
                if (bundle != null && string.Equals(bundle.name, bundleName, StringComparison.OrdinalIgnoreCase))
                    return bundle;
        return null;
    }

    internal void Release(GachaBundleEntry entry)
    {
        var key = entry?.CachedDataPath?.Replace('/', '\\');
        if (key != null && _images.Remove(key, out var slot)) Close(key, slot);
    }

    internal void Clear()
    {
        foreach (var pair in _images) Close(pair.Key, pair.Value);
        _images.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        Clear();
        if (_ownStandTypes && _standTypes!=null) _standTypes.Unload(false);
        if (_loadingTypes!=null)
        {
            var loading=_loadingTypes;
            _loadingTypes=null;
            if (loading.isDone) loading.assetBundle?.Unload(false);
            else loading.add_completed(new Action<AsyncOperation>(_=>loading.assetBundle?.Unload(false)));
        }
        _standTypes=null;
    }

    private void Close(string key, ImageSlot slot)
    {
        try
        {
            // Unity 不能取消读取。只在请求完成后释放本插件自己打开的包。
            AsyncOperation pending = (AsyncOperation)slot.Opening ?? slot.Loading;
            if (pending != null && !pending.isDone)
            {
                // 快速切回同一池时，等旧请求彻底关闭后再开包，避免借用将被卸载的资源。
                if (_closing.Add(key))
                    pending.add_completed(new Action<AsyncOperation>(_ =>
                    {
                        _closing.Remove(key);
                        Close(key, slot);
                    }));
                return;
            }
            var bundle = slot.Opening != null ? slot.Opening.assetBundle : slot.Owned ? slot.Bundle : null;
            slot.Opening = null;
            slot.Loading = null;
            slot.Bundle = null;
            slot.Texture = null;
            slot.Sprite = null;
            slot.Stand=null;
            slot.Owned = false;
            if (bundle != null) bundle.Unload(true);
        }
        catch (Exception ex)
        {
            _closing.Remove(key);
            _log?.LogWarning($"释放抽卡图片包失败 {slot.BundleName}，{ex.Message}");
        }
    }
}

