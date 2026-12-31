using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Logging;

namespace DotAbyssGacha;

/// <summary>
/// X 版/R18 抽卡资源索引。索引只允许带有 _r18 标记的 USM，普通版条目会使整个索引拒绝加载。
/// </summary>
public sealed class GachaResourceCatalog
{
    public const string ManifestFileName = "dotabyss.gacha.r18-assets.json";

    private readonly Dictionary<string, GachaResourceAsset> _assets;

    private GachaResourceCatalog(string manifestPath, Dictionary<string, GachaResourceAsset> assets)
    {
        ManifestPath = manifestPath;
        _assets = assets;
    }

    public string ManifestPath { get; }
    public int Count => _assets.Count;
    public IReadOnlyDictionary<string, GachaResourceAsset> Assets => _assets;

    /// <summary>
    /// 从 BepInEx Config 目录读取索引。任何非 R18、非 USM 或重复 ID 条目都会拒绝整个索引。
    /// </summary>
    public static bool TryLoad(ManualLogSource log, out GachaResourceCatalog catalog)
    {
        return TryLoad(log, Path.Combine(Paths.ConfigPath, ManifestFileName), out catalog);
    }

    /// <summary>显式路径版本，便于离线校验和测试。</summary>
    public static bool TryLoad(ManualLogSource log, string manifestPath, out GachaResourceCatalog catalog)
    {
        catalog = null;
        try
        {
            if (string.IsNullOrWhiteSpace(manifestPath))
                throw new ArgumentException("R18 资源索引路径不能为空。", nameof(manifestPath));
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("找不到 R18 资源索引。", manifestPath);

            var json = File.ReadAllText(manifestPath);
            var manifest = JsonSerializer.Deserialize<GachaResourceManifest>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (manifest?.SchemaVersion != 1) throw new InvalidDataException("R18 资源索引格式错误。");
            if (!string.Equals(manifest.Edition?.Trim(), "X/R18", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("资源索引 edition 不是 X/R18，已拒绝。");
            if (manifest.Items == null || manifest.Items.Count == 0)
                throw new InvalidDataException("R18 资源索引没有条目。");

            var assets = new Dictionary<string, GachaResourceAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in manifest.Items)
            {
                var asset = Validate(item);
                if (assets.ContainsKey(asset.GachaTopId))
                    throw new InvalidDataException("R18 资源索引存在重复 gachaTopId: " + asset.GachaTopId);
                assets.Add(asset.GachaTopId, asset);
            }

            catalog = new GachaResourceCatalog(manifestPath, assets);
            log?.LogInfo("已加载严格 R18 抽卡资源索引: " + assets.Count + " 项。");
            return true;
        }
        catch (Exception ex)
        {
            log?.LogError("拒绝加载 R18 抽卡资源索引: " + ex.Message);
            return false;
        }
    }

    public bool TryGetUsmRelativePath(string gachaTopId, out string relativePath)
    {
        relativePath = null;
        if (string.IsNullOrWhiteSpace(gachaTopId)) return false;
        if (!_assets.TryGetValue(gachaTopId.Trim(), out var asset)) return false;
        relativePath = asset.RelativePath;
        return true;
    }

    public bool TryGetAsset(string gachaTopId, out GachaResourceAsset asset)
    {
        asset = null;
        if (string.IsNullOrWhiteSpace(gachaTopId)) return false;
        return _assets.TryGetValue(gachaTopId.Trim(), out asset);
    }

    private static GachaResourceAsset Validate(GachaResourceManifestItem item)
    {
        if (item == null) throw new InvalidDataException("R18 资源索引包含空条目。");
        var id = (item.GachaTopId ?? string.Empty).Trim();
        var relativePath = NormalizeRelativePath(item.Path);
        var name = (item.Name ?? string.Empty).Trim();
        if (id.Length == 0) throw new InvalidDataException("R18 资源条目缺少 gachaTopId。");
        if (!item.R18) throw new InvalidDataException("资源条目 " + id + " 的 r18=false，已拒绝。");
        var match = Regex.Match(name, @"\A(?:skin_)?gacha_top_(\d{9}g?)_r18\.usm_([a-f0-9]{32})\z");
        if (item.Kind != "usm_r18" || !match.Success || match.Groups[1].Value != id ||
            !Regex.IsMatch(relativePath, @"\AClient/ドットアビスX_Data/Caches/[0-9a-f]{32}/" +
                match.Groups[2].Value + "/" + Regex.Escape(name) + @"\z"))
            throw new InvalidDataException("资源条目 " + id + " 与 X 缓存、文件名或版本不符。");

        return new GachaResourceAsset
        {
            GachaTopId = id,
            RelativePath = relativePath,
            Name = name,
            Size = item.Size,
            Kind = item.Kind ?? string.Empty
        };
    }

    private static string NormalizeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("R18 资源条目缺少相对路径。");
        var normalized = path.Trim().Replace('\\', '/');
        if (Path.IsPathRooted(normalized) || normalized.StartsWith("/", StringComparison.Ordinal))
            throw new InvalidDataException("R18 资源路径必须是相对路径。");
        var parts = normalized.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(x => x == "." || x == ".."))
            throw new InvalidDataException("R18 资源路径不能包含路径穿越段。");
        return string.Join("/", parts);
    }
}

public sealed class GachaResourceManifest
{
    public int SchemaVersion { get; set; }
    public string Edition { get; set; } = string.Empty;
    public List<GachaResourceManifestItem> Items { get; set; } = new();
}

public sealed class GachaResourceManifestItem
{
    public string Path { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long Size { get; set; }
    public string Kind { get; set; } = string.Empty;
    public bool R18 { get; set; }
    public string GachaTopId { get; set; } = string.Empty;
}

/// <summary>通过校验后可供后续视觉层使用的只读资源条目。</summary>
public sealed class GachaResourceAsset
{
    public string GachaTopId { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long Size { get; set; }
    public string Kind { get; set; } = string.Empty;
}
