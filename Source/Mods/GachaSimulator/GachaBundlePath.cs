using System;
using System.IO;
using System.Text.RegularExpressions;
namespace DotAbyssGacha;
internal sealed partial class GachaBundleAdapter
{
    // 只接受映射中的单图包，不加载场景、脚本、预制体或 USM。
    private static readonly Regex CachePath = new(
        @"\AClient[\\/]ドットアビスX_Data[\\/]Caches[\\/](?<cdn>[0-9a-f]{32})[\\/](?<hash>[0-9a-f]{32})[\\/]__data\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ImageName = new(
        @"\A(?:r18-only-icon-|general-icon-banner|general-icon-gacha_|general-icon-item_|general-icon-token_)[a-z0-9_.-]+\.png_(?<hash>[0-9a-f]{32})\.bundle\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryResolve(GachaBundleEntry entry, string clientPath, out string file, out string bundleName)
        => Resolve(entry,clientPath,ImageName,out file,out bundleName);

    // 仅读取 G 基础服装的静态立绘布局。此入口与普通单图包的白名单分开。
    private static readonly Regex StandName=new(
        @"\Ar18-only-charastand_assets_assets_project_lazyassets_r18-only_charastand_novel_prefabs_g_charastand[0-9]{9}g\.prefab_(?<hash>[0-9a-f]{32})\.bundle\z",
        RegexOptions.CultureInvariant);
    internal static bool TryStand(GachaBundleEntry entry, string clientPath, out string file, out string bundleName)
        => Resolve(entry,clientPath,StandName,out file,out bundleName);

    private static bool Resolve(GachaBundleEntry entry,string clientPath,Regex pattern,out string file,out string bundleName)
    {
        file = null;
        bundleName = null;
        var path = CachePath.Match(entry?.CachedDataPath ?? "");
        var name = pattern.Match(entry?.Name ?? "");
        if (!path.Success || !name.Success || !string.Equals(path.Groups["hash"].Value,
                name.Groups["hash"].Value, StringComparison.OrdinalIgnoreCase)) return false;

        var cdn = path.Groups["cdn"].Value;
        file = Path.Combine(clientPath, "ドットアビスX_Data", "Caches", cdn, path.Groups["hash"].Value, "__data");
        bundleName = cdn + ".bundle";
        return true;
    }

}

