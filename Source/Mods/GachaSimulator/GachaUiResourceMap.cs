using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DotAbyssGacha;

internal sealed class GachaBundleEntry
{
    public string Name { get; set; }
    public string CachedDataPath { get; set; }
}

internal sealed class VideoProfile
{
    public int UnionId { get; set; }
    public string Title { get; set; }
    public string Line { get; set; }
    internal bool IsLuxnova => UnionId == 5;
}

internal sealed class VideoCharacter
{
    public int LotteryClass { get; set; }
    public int Element { get; set; }
    public int Weapon { get; set; }
    public int Position { get; set; }
    public int Id { get; set; }
    public string Name { get; set; }
    public int Weight { get; set; }
    public GachaRarity Rarity { get; set; }
}

internal sealed class VideoPreview
{
    public int CharacterId { get; set; }
    public string Skill { get; set; }
    public string Description { get; set; }
    public string GachaTopId { get; set; }
    public int StartMs { get; set; }
    public int EndMs { get; set; }
}

internal sealed class VideoPool
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Expires { get; set; }
    public string StartDate { get; set; }
    public string EndDate { get; set; }
    public GachaBundleEntry Banner { get; set; }
    public GachaBundleEntry Logo { get; set; }
    public GachaBundleEntry Background { get; set; }
    public List<GachaOffer> Offers { get; set; }
    public int[] RarityWeights { get; set; }
    public int[] GuaranteedRarityWeights { get; set; }
    public List<VideoCharacter> Characters { get; set; }
    public int[] Pickup { get; set; }
    public VideoPreview[] Previews { get; set; } = Array.Empty<VideoPreview>();
    public int[] PickupChoices { get; set; } = Array.Empty<int>();
    public int PickupRate { get; set; }
    internal GachaPoolDefinition Definition { get; private set; }

    internal VideoPool CloneForSelection()
    {
        var pool = (VideoPool)MemberwiseClone();
        pool.Prepare();
        return pool;
    }

    internal void Prepare()
    {
        if (Id <= 0 || string.IsNullOrWhiteSpace(Name) || Offers.Count is < 1 or > 3 ||
            RarityWeights.Length != 3 || RarityWeights.Any(x => x < 0) || RarityWeights.Sum() != 10000 ||
            GuaranteedRarityWeights.Length != 3 || GuaranteedRarityWeights.Any(x => x < 0) ||
            (Offers.Any(x => x.Count == 10) && (GuaranteedRarityWeights[0] != 0 || GuaranteedRarityWeights.Sum() != 10000)) ||
            Characters.Count == 0 || Characters.Any(c => c.Weight <= 0 || c.Id <= 0 ||
                string.IsNullOrWhiteSpace(c.Name) || (int)c.Rarity is < 1 or > 3 ||
                c.LotteryClass is < 1 or > 4 || c.Element is < 1 or > 6 ||
                c.Weapon is < 1010 or > 1080 || c.Weapon%10 != 0) ||
            Characters.Select(c => c.Id).Distinct().Count() != Characters.Count)
            throw new InvalidDataException($"卡池 {Id} 的角色或权重无效。");
        if (Pickup == null || Previews == null || Previews.Length != Pickup.Length ||
            Pickup.Distinct().Count() != Pickup.Length)
            throw new InvalidDataException($"卡池 {Id} 的预览数量与推荐角色不符。");
        for (int i = 0; i < Previews.Length; i++)
        {
            var preview = Previews[i];
            if (preview == null || preview.CharacterId != Pickup[i] ||
                !Characters.Any(c => c.Id == preview.CharacterId) ||
                string.IsNullOrWhiteSpace(preview.Skill) || string.IsNullOrWhiteSpace(preview.Description) ||
                preview.StartMs < 0 || preview.EndMs <= preview.StartMs ||
                !Regex.IsMatch(preview.GachaTopId ?? "", @"\A[0-9]{9}\z"))
                throw new InvalidDataException($"卡池 {Id} 的第 {i + 1} 个角色预览无效。");
        }
        for (int i = 0; i < 3; ++i)
            if ((RarityWeights[i] != 0 || GuaranteedRarityWeights[i] != 0) &&
                !Characters.Any(x => (int)x.Rarity == i + 1))
                throw new InvalidDataException($"卡池 {Id} 缺少可抽角色。");
        foreach (var offer in Offers)
        {
            // 券池原表中的 0 表示不收宝石，仍需扣除指定票券。
            if (offer.CostType == 0 && offer.Tickets > 0) offer.CostType = 10;
            if (offer.Id / 100 != Id || !new GachaState().OfferAvailable(offer) ||
                offer.CostType == 0)
                throw new InvalidDataException($"卡池 {Id} 的消耗或限次无效。");
            offer.ResolveCost(new GachaState());
        }
        Definition = new GachaPoolDefinition
        {
            PoolId = Id.ToString(), DisplayName = Name, Offers = Offers,
            RequiredPicks = Id == 120 ? 3 : Id == 107 ? 5 : 0,
            Kind = Id == 120 ? GachaPoolKind.Permanent :
                Pickup.Length > 0 ? GachaPoolKind.LimitedUp : GachaPoolKind.Special,
            MainBannerKey = Background.Name, PreviewBannerKey = Banner.Name,
            RarityWeights = RarityWeights, GuaranteedRarityWeights = GuaranteedRarityWeights,
            TenGuaranteeMinRarity = GachaRarity.SR,
            Entries = Characters.Select(c => new GachaEntryDefinition
            {
                CharacterId = c.Id.ToString(), DisplayName = c.Name, Weight = c.Weight, Rarity = c.Rarity,
                ResultArtKey = c.Id.ToString(), Featured = Pickup.Contains(c.Id),
                DuplicateRule = Conversion(c.Rarity)
            }).ToList()
        };
    }

    // X 主数据 m_character_convert_contents。每个角色按累计获得次数单独结算。
    internal static DuplicateConversionRule Conversion(GachaRarity rarity) => new()
    {
        CrystalCap = 9,
        PointsPerCrystalOverflow = rarity switch { GachaRarity.R => 2, GachaRarity.SR => 5, _ => 10 },
        SealFromCopy = rarity == GachaRarity.SSR ? 61 : 52,
        SealsPerDuplicate = rarity switch { GachaRarity.R => 1, GachaRarity.SR => 2, _ => 100 }
    };

    // 百万分权重。常驻 36 位中选三位，各 3500，其余均分余量。五位固定 600 保持不变。
    // 这是基于主表的本地推定。用整型等比扩展，避免余数使靠前的角色获益。
    internal bool SetPremium(IReadOnlyCollection<string> selection)
    {
        int required = Id == 107 ? 5 : 3;
        if (Id is not (107 or 120) || selection.Count != required || selection.Distinct().Count() != required) return false;
        var choices = PickupChoices.Select(x => x.ToString()).ToHashSet();
        if (selection.Any(x => !choices.Contains(x))) return false;
        if (Id == 107)
        {
            foreach (var entry in Definition.Entries)
            {
                entry.Featured = selection.Contains(entry.CharacterId);
                entry.Weight = entry.Featured ? 1 : 0;
            }
            return true;
        }
        var members = Definition.Entries.Where(x => choices.Contains(x.CharacterId)).ToList();
        int remaining = members.Count - selection.Count;
        int balance = Characters.Where(x => PickupChoices.Contains(x.Id)).Sum(x => x.Weight) - 3 * PickupRate;
        if (remaining <= 0 || balance <= 0 || PickupRate <= 0 || members.Count != choices.Count)
            throw new InvalidDataException("常驻自选权重无效。");
        foreach (var entry in Definition.Entries.Where(x => x.Rarity == GachaRarity.SSR))
        {
            entry.Featured = selection.Contains(entry.CharacterId);
            int original = Characters.Single(x => x.Id.ToString() == entry.CharacterId).Weight;
            entry.Weight = checked(entry.Featured ? PickupRate * remaining :
                choices.Contains(entry.CharacterId) ? balance : original * remaining);
        }
        return true;
    }
}

internal sealed record BoxCharacter(int Id, string Name);

internal sealed class GachaUiResourceMap
{
    public int SchemaVersion { get; set; }
    public string Edition { get; set; }
    public List<VideoPool> Pools { get; set; }
    public Dictionary<string, GachaBundleEntry> Portraits { get; set; }
    public Dictionary<string, VideoProfile> Profiles { get; set; }
    public List<BoxCharacter> NewYearBox { get; set; }
    // 兑换与自选箱独有的角色不加入任何抽取列表。
    internal Dictionary<string,GachaEntryDefinition> ExchangeCharacters { get; } =
        GachaExchange.List(2).Where(i=>i.Id is 203 or 254).ToDictionary(i=>i.CharacterId.ToString(),
            i=>new GachaEntryDefinition { CharacterId=i.CharacterId.ToString(),DisplayName=i.Name,
                Rarity=GachaRarity.SSR,Weight=0, DuplicateRule=VideoPool.Conversion(GachaRarity.SSR) });
    public Dictionary<string, GachaBundleEntry> Icons { get; set; }
    internal int PrefabCount { get; private set; }
    internal int PairedCount { get; private set; }
    internal List<string> MissingImages { get; } = new();
    internal VideoPool Premium => Pools.Single(x => x.Id == 120);

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    internal static GachaUiResourceMap Load(string config, string client, GachaResourceCatalog catalog = null)
    {
        var data = JsonSerializer.Deserialize<GachaUiResourceMap>(
            File.ReadAllText(Path.Combine(config, "dotabyss.gacha.video-pools.json")), Options);
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(config, "dotabyss.gacha.ui-resource-map.json")));
        var root = doc.RootElement;
        var policy = root.GetProperty("resourcePolicy");
        if (data?.SchemaVersion != 1 || data.Edition != "X/R18" || root.GetProperty("schemaVersion").GetInt32() != 1 ||
            root.GetProperty("edition").GetString() != "X/R18" || policy.GetProperty("ordinaryVersionAllowed").GetBoolean() ||
            policy.GetProperty("requiredEdition").GetString() != "X/R18")
            throw new InvalidDataException("界面资源仅支持 X/R18。");
        var confirmed = root.GetProperty("confirmed");
        var backgrounds = new Dictionary<string,string>();
        foreach (var item in confirmed.GetProperty("backgroundPoolResources").EnumerateArray())
        {
            string id = item.GetProperty("poolId").GetString();
            if (item.GetProperty("prefabBundles").GetArrayLength() != 0) data.PrefabCount++;
            foreach (var image in item.GetProperty("r18PreviewIconBundles").EnumerateArray())
            {
                var entry = image.Deserialize<GachaBundleEntry>(Options);
                if (!Regex.IsMatch(id, @"\A[0-9]{7}\z") ||
                    !entry.Name.Contains("_r18-only_icon_charaicon_gacha_bg_gachabg_" + id + ".png_"))
                    throw new InvalidDataException("主图编号无效。");
                backgrounds.Add(entry.Name, entry.CachedDataPath);
            }
        }
        data.PairedCount = backgrounds.Count;
        if (data.NewYearBox?.Count!=44 || data.NewYearBox.Select(c=>c.Id).Distinct().Count()!=44 ||
            !data.Icons.ContainsKey("shop_"+GachaExchange.NewYearBoxId))
            throw new InvalidDataException("新年 SSR 自选箱配置不完整。");
        foreach (var member in data.NewYearBox)
        {
            if (member.Id<=0 || string.IsNullOrWhiteSpace(member.Name) || !data.Icons.ContainsKey("face_"+member.Id))
                throw new InvalidDataException("新年 SSR 自选箱角色资料不完整。");
            string key=member.Id.ToString();
            if (!data.Portraits.ContainsKey(key))
                data.ExchangeCharacters.TryAdd(key,new GachaEntryDefinition {
                    CharacterId=key, DisplayName=member.Name, Rarity=GachaRarity.SSR,
                    Weight=0, DuplicateRule=VideoPool.Conversion(GachaRarity.SSR) });
        }
        if (data.Profiles == null || data.Profiles.Count != data.Portraits.Count ||
            data.Portraits.Keys.Any(id => !data.Profiles.TryGetValue(id,out var p) || p==null ||
                p.UnionId is < 1 or > 5 || p.Line == null || p.Title == null || !data.Icons.ContainsKey("face_"+id) ||
                !data.Icons.ContainsKey("stand_"+id)))
            throw new InvalidDataException("缺少角色、阵营或结晶头像，请同步更新卡池配置。");
        if (catalog == null &&
            !GachaResourceCatalog.TryLoad(null, Path.Combine(config, GachaResourceCatalog.ManifestFileName), out catalog))
            throw new InvalidDataException("X 版预览资源索引不可用。");
        var offers = new HashSet<int>();
        var ids = new HashSet<int>();
        foreach (var pool in data.Pools)
        {
            if (!ids.Add(pool.Id) || pool.Offers.Any(o => !offers.Add(o.Id)) ||
                !backgrounds.TryGetValue(pool.Background.Name, out var cache) || cache != pool.Background.CachedDataPath ||
                pool.Characters.Any(c => !data.Portraits.ContainsKey(c.Id.ToString())))
                throw new InvalidDataException($"卡池 {pool.Id} 缺少映射或 ID 重复。");
            data.Check(client, pool.Banner, @"general-icon-banners_assets_assets_project_lazyassets_general_icon_banners_banners_7[0-9]{6}(?:_[0-9]+)?");
            data.Check(client, pool.Logo, @"general-icon-gacha_assets_assets_project_lazyassets_general_icon_gacha_logo_gachalogo_[0-9]{7}");
            data.Check(client, pool.Background, @"r18-only-icon-charaicon_assets_assets_project_lazyassets_r18-only_icon_charaicon_gacha_bg_gachabg_[0-9]{7}");
            pool.Prepare();
            foreach (var preview in pool.Previews)
            {
                var key = preview.GachaTopId;
                if (!catalog.TryGetAsset(key, out var movie) ||
                    !movie.Name.StartsWith($"gacha_top_{key}_r18.usm_", StringComparison.Ordinal) ||
                    !data.Portraits[preview.CharacterId.ToString()].Name.Contains($"_charaicon_gacha_{key}g.png_") ||
                    !data.Icons.TryGetValue("name_" + preview.CharacterId, out var title) ||
                    !title.Name.Contains($"_charaname_{key}.png_"))
                    throw new InvalidDataException($"卡池 {pool.Id} 的 X 版预览与角色 {preview.CharacterId} 不匹配。");
            }
        }
        foreach (var portrait in data.Portraits.Values)
            data.Check(client, portrait, @"r18-only-icon-charaicon_assets_assets_project_lazyassets_r18-only_icon_charaicon_gacha_g_common_charaicon_gacha_[0-9]{9}g");
        foreach (var icon in data.Icons)
        {
            if (icon.Key.StartsWith("stand_",StringComparison.Ordinal))
            {
                if (!data.Portraits.TryGetValue(icon.Key.Substring(6),out var portrait) ||
                    !GachaBundleAdapter.TryStand(icon.Value,client,out var standPath,out _) ||
                    !icon.Value.Name.Contains("_charastand"+Regex.Match(portrait.Name,@"([0-9]{9}g)\.png_").Groups[1].Value+".prefab_"))
                    throw new InvalidDataException("角色立绘与对应 X 资源不匹配。");
                if (!File.Exists(standPath)) data.MissingImages.Add(icon.Value.Name);
                continue;
            }
            var pattern = icon.Key.Split('_')[0] switch
            {
                "ticket" => @"general-icon-item_assets_assets_project_lazyassets_general_icon_item_ss_common_item_ss_[0-9]{9}",
                "mileage" when icon.Key=="mileage_20200" => @"general-icon-item_assets_assets_project_lazyassets_general_icon_item_m_common_item_m_510201504",
                "shop" => @"general-icon-item_assets_assets_project_lazyassets_general_icon_item_m_common_item_m_511[0-9]{6}",
                "mileage" or "seal" => @"general-icon-item_assets_assets_project_lazyassets_general_icon_item_ss_common_item_ss_[0-9]{9}",
                "name" => @"general-icon-gacha_assets_assets_project_lazyassets_general_icon_gacha_charaname_charaname_[0-9]{9}",
                "point" => @"general-icon-token_assets_assets_project_lazyassets_general_icon_token_common_icon_token_[0-9]{9}",
                "face" => @"r18-only-icon-charaicon-m_assets_assets_project_lazyassets_r18-only_icon_charaicon_m_g_common_charaicon_m_[0-9]{9}g",
                _ => throw new InvalidDataException("未知图标类型。")
            };
            data.Check(client, icon.Value, pattern);
        }
        if (data.Premium.PickupChoices.Length < 4 ||
            data.Premium.PickupChoices.Any(id => !data.Premium.Characters.Any(c => c.Id == id && c.Rarity == GachaRarity.SSR)))
            throw new InvalidDataException("常驻自选名单无效。");
        return data;
    }

    private void Check(string client, GachaBundleEntry entry, string pattern)
    {
        if (!Regex.IsMatch(entry.Name, @"\A" + pattern + @"\.png_[a-f0-9]{32}\.bundle\z") ||
            !GachaBundleAdapter.TryResolve(entry, client, out var file, out _))
            throw new InvalidDataException("图片与 X 缓存或用途不符，拒绝加载。");
        if (!File.Exists(file)) MissingImages.Add(entry.Name);
    }
}

