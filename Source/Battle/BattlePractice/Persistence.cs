using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BattlePractice;

// The save file records user-editable inputs only. Character names, weapon
// types, effects, and catalog values are always reloaded from the current
// bundled catalog so updates cannot leave stale master data in the save.
internal sealed class PracticeConfiguration
{
    public int Version { get; set; } = 1;
    public List<MemberConfiguration> Team { get; set; }
    public int?[] Gems { get; set; }
    public BonusConfiguration Bonuses { get; set; }
    public StageConfiguration Stage { get; set; }
}

internal sealed class MemberConfiguration
{
    public int CharacterId { get; set; }
    public int? Level { get; set; }
    public int? Outfit { get; set; }
    public int? SkillLevel { get; set; }
    public int? Passive1 { get; set; }
    public int? Passive2 { get; set; }
    public int? Passive3 { get; set; }
    public GrowthConfiguration Growth { get; set; }
    public GearConfiguration Gear { get; set; }
}

internal sealed class GrowthConfiguration
{
    public int? Burn { get; set; }
    public int? Freeze { get; set; }
    public int? Stone { get; set; }
    public int? Paralysis { get; set; }
    public int? Charm { get; set; }
    public int? Loss { get; set; }
    public int? Hp { get; set; }
    public int? Attack { get; set; }
    public int? Defence { get; set; }
    public int? Special { get; set; }
}

internal sealed class GearConfiguration
{
    public GearPieceConfiguration Weapon { get; set; }
    public GearPieceConfiguration Armor { get; set; }
    public GearPieceConfiguration Accessory { get; set; }
}

internal sealed class GearPieceConfiguration
{
    public int? EquipmentId { get; set; }
    public int? AddedParameter { get; set; }
    public int? Affix1 { get; set; }
    public int? Affix2 { get; set; }
    public int? Affix3 { get; set; }
}

internal sealed class BonusConfiguration
{
    public int? Hq { get; set; }
    public int? Hp { get; set; }
    public int? Attack { get; set; }
    public int? Defence { get; set; }
    public int? Mode { get; set; }
    public int?[] Manual { get; set; }
}

internal sealed class StageConfiguration
{
    public int? Quest { get; set; }
    public int? Battle { get; set; }
    public int? Dungeon { get; set; }
    public int? Mode { get; set; }
    public int? StageType { get; set; }
}

internal sealed partial class PracticePanel
{
    private const int ConfigurationVersion = 1;
    private bool configurationDirty;

    private static readonly JsonSerializerOptions ConfigurationJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private void MarkConfigurationDirty()
    {
        configurationDirty = true;
    }

    internal string ExportConfiguration()
    {
        var config = new PracticeConfiguration
        {
            Version = ConfigurationVersion,
            Team = team.Select(a => a == null ? null : new MemberConfiguration
            {
                CharacterId = a.Character,
                Level = a.Level,
                Outfit = a.Outfit,
                SkillLevel = a.SkillLevel,
                Passive1 = a.Passive1,
                Passive2 = a.Passive2,
                Passive3 = a.Passive3,
                Growth = new GrowthConfiguration
                {
                    Burn = a.Growth.Burn, Freeze = a.Growth.Freeze, Stone = a.Growth.Stone,
                    Paralysis = a.Growth.Paralysis, Charm = a.Growth.Charm, Loss = a.Growth.Loss,
                    Hp = a.Growth.Hp, Attack = a.Growth.Attack, Defence = a.Growth.Defence,
                    Special = a.Growth.Special
                },
                Gear = new GearConfiguration
                {
                    Weapon = ExportPiece(a.Gear.Weapon),
                    Armor = ExportPiece(a.Gear.Armor),
                    Accessory = ExportPiece(a.Gear.Accessory)
                }
            }).ToList(),
            Gems = gems.Select(g => (int?)g.Id).ToArray(),
            Bonuses = new BonusConfiguration
            {
                Hq = bonuses.Buildings.Hq,
                Hp = bonuses.Buildings.Hp,
                Attack = bonuses.Buildings.Attack,
                Defence = bonuses.Buildings.Defence,
                Mode = (int)bonuses.Mode,
                Manual = bonuses.Manual == null ? Array.Empty<int?>() : bonuses.Manual.Select(v => (int?)v).ToArray()
            },
            Stage = stage == null ? null : new StageConfiguration
            {
                Quest = stage.Quest, Battle = stage.Battle, Dungeon = stage.Dungeon,
                Mode = stage.Mode, StageType = stage.StageType
            }
        };
        return JsonSerializer.Serialize(config, ConfigurationJsonOptions);
    }

    private static GearPieceConfiguration ExportPiece(GearPiece piece) => new()
    {
        EquipmentId = piece.EquipmentId,
        AddedParameter = piece.AddedParameter,
        Affix1 = piece.Affix1,
        Affix2 = piece.Affix2,
        Affix3 = piece.Affix3
    };

    // Deserialize and normalize into temporary values first. A malformed or
    // future-version file therefore never leaves the live panel half-restored.
    internal bool ImportConfiguration(string json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            var config = JsonSerializer.Deserialize<PracticeConfiguration>(json, ConfigurationJsonOptions);
            if (config == null || config.Version < 0 || config.Version > ConfigurationVersion) return false;

            Ally[] nextTeam = (Ally[])Defaults.Clone();
            var uniqueAffixes = new RestoredAffixes();
            if (config.Team != null)
            {
                int count = Math.Min(team.Length, config.Team.Count);
                for (int i = 0; i < count; i++)
                {
                    var member = config.Team[i];
                    if (member == null)
                    {
                        // Null is an intentional empty slot written by this version.
                        nextTeam[i] = null;
                        continue;
                    }
                    if (!ById.TryGetValue(member.CharacterId, out var baseAlly)) continue;
                    if ((i >= 7) != (baseAlly.Weapon == 1080)) continue;
                    uniqueAffixes.Slot=i+1;
                    nextTeam[i] = RestoreMember(baseAlly, member, uniqueAffixes);
                }
            }

            Gem[] nextGems = RestoreGems(config.Gems);
            BonusSettings nextBonuses = RestoreBonuses(config.Bonuses);
            Stage nextStage = RestoreStage(config.Stage);

            Array.Copy(nextTeam, team, team.Length);
            Array.Copy(nextGems, gems, gems.Length);
            bonuses = nextBonuses;
            stage = nextStage;
            undo = null;
            error = uniqueAffixes.Warning;
            configurationDirty = false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Two legacy saves of different component IDs can now refer to the same
    // unique enchantment. Restore in party order, without dropping the gear.
    private sealed class RestoredAffixes
    {
        private readonly Dictionary<int,int> owners=new();
        internal int Slot;
        internal string Warning="";
        internal bool Accept(EquipmentAffix affix,int kind,int order)
        {
            if(!affix.IsUnique || owners.TryAdd(affix.EnchantmentNo,Slot)) return true;
            Warning=$"唯一词条已由第 {owners[affix.EnchantmentNo]} 位使用，第 {Slot} 位{EquipmentKinds[kind]}词条 {order} 已留空";
            return false;
        }
    }

    private Ally RestoreMember(Ally source, MemberConfiguration config, RestoredAffixes uniqueAffixes)
    {
        int level = Math.Clamp(config.Level ?? source.Level, 1, Catalog.MaxLevel);
        int outfitCount = Wardrobe.TryGetValue(source.Character, out var wardrobe) ? wardrobe.Length : 0;
        int outfit = outfitCount == 0 ? 0 : Math.Clamp(config.Outfit ?? source.Outfit, 0, outfitCount - 1);
        var passives = Skills.TryGetValue(source.Character, out var list) ? list : Array.Empty<Passive>();
        int p1 = RestorePassive(config.Passive1, source.Passive1, passives, 0);
        int p2 = RestorePassive(config.Passive2, source.Passive2, passives, 1);
        int p3 = RestorePassive(config.Passive3, source.Passive3, passives, 2);
        int skill = Math.Clamp(config.SkillLevel ?? source.SkillLevel, 1, Catalog.MaxSkill);
        Growth growth = RestoreGrowth(source.Growth, config.Growth);
        var gearConfig = config.Gear;
        var gear = new GearLoadout(
            RestorePiece(source, gearConfig?.Weapon, 0, uniqueAffixes),
            RestorePiece(source, gearConfig?.Armor, 1, uniqueAffixes),
            RestorePiece(source, gearConfig?.Accessory, 2, uniqueAffixes));
        return source with
        {
            Level = level, Outfit = outfit, SkillLevel = skill,
            Passive1 = p1, Passive2 = p2, Passive3 = p3,
            Growth = growth, Gear = gear
        };
    }

    private static int RestorePassive(int? value, int fallback, Passive[] passives, int index)
    {
        if (index >= passives.Length) return 0;
        return Math.Clamp(value ?? fallback, 0, passives[index].Cap);
    }

    private static Growth RestoreGrowth(Growth fallback, GrowthConfiguration config)
    {
        if (config == null) return fallback;
        return new Growth(
            Math.Clamp(config.Burn ?? fallback.Burn, 0, Catalog.MaxResist),
            Math.Clamp(config.Freeze ?? fallback.Freeze, 0, Catalog.MaxResist),
            Math.Clamp(config.Stone ?? fallback.Stone, 0, Catalog.MaxResist),
            Math.Clamp(config.Paralysis ?? fallback.Paralysis, 0, Catalog.MaxResist),
            Math.Clamp(config.Charm ?? fallback.Charm, 0, Catalog.MaxResist),
            Math.Clamp(config.Loss ?? fallback.Loss, 0, Catalog.MaxResist),
            Math.Clamp(config.Hp ?? fallback.Hp, 0, Catalog.MaxBond),
            Math.Clamp(config.Attack ?? fallback.Attack, 0, Catalog.MaxBond),
            Math.Clamp(config.Defence ?? fallback.Defence, 0, Catalog.MaxBond),
            Math.Clamp(config.Special ?? fallback.Special, 0, Catalog.MaxBond));
    }

    private GearPiece RestorePiece(Ally owner, GearPieceConfiguration config, int kind, RestoredAffixes uniqueAffixes)
    {
        int id = config?.EquipmentId ?? 0;
        if (id == 0 || !EquipmentById.TryGetValue(id, out var item) || item.Kind != kind || !EquipmentCompatibility.CanEquip(owner,item)) return default;
        int added = Math.Clamp(config.AddedParameter ?? item.MinParameter, item.MinParameter, item.MaxParameter);
        GearPiece piece = new(id, added);
        EquipmentGroups.TryGetValue((kind, id), out var groups);
        for (int order = 1; order <= 3; order++)
        {
            var group = groups?.FirstOrDefault(g => g.Order == order);
            int ability = order switch
            {
                1 => config.Affix1 ?? 0,
                2 => config.Affix2 ?? 0,
                _ => config.Affix3 ?? 0
            };
            if (ability == 0 || group == null) continue;
            var affix = ResolveAffix(group.GroupNo,ability);
            if (affix == null || !uniqueAffixes.Accept(affix,kind,order)) continue;
            piece = piece.WithAffix(order, affix.SaveId);
        }
        return piece;
    }

    private Gem[] RestoreGems(int?[] ids)
    {
        var result = new Gem[gems.Length];
        var used = new HashSet<int>();
        for (int i = 0; i < result.Length; i++)
        {
            int? requested = ids != null && i < ids.Length ? ids[i] : null;
            Gem gem = requested.HasValue ? Catalog.Gems.FirstOrDefault(g => g.Id == requested.Value) : null;
            if (gem == null || used.Contains(gem.Id))
            {
                int defaultId = 101 + i;
                gem = Catalog.Gems.FirstOrDefault(g => g.Id == defaultId && !used.Contains(g.Id))
                    ?? Catalog.Gems.FirstOrDefault(g => !used.Contains(g.Id));
            }
            if (gem == null) throw new InvalidOperationException("魔力水晶目录无可用项");
            result[i] = gem;
            used.Add(gem.Id);
        }
        return result;
    }

    private static BonusSettings RestoreBonuses(BonusConfiguration config)
    {
        BonusSettings fallback = BonusSettings.Initial;
        if (config == null) return fallback;
        var buildings = fallback.Buildings
            .Change(-1, config.Hq ?? fallback.Buildings.Hq)
            .Change(0, config.Hp ?? fallback.Buildings.Hp)
            .Change(1, config.Attack ?? fallback.Buildings.Attack)
            .Change(2, config.Defence ?? fallback.Buildings.Defence);
        int modeValue = config.Mode ?? (int)fallback.Mode;
        AssistMode mode = modeValue >= (int)AssistMode.Off && modeValue <= (int)AssistMode.Manual
            ? (AssistMode)modeValue : fallback.Mode;
        var manual = new int[9];
        if (config.Manual != null)
            for (int i = 0; i < Math.Min(manual.Length, config.Manual.Length); i++)
                manual[i] = Math.Clamp(config.Manual[i] ?? 0, 0, i < 3 ? 99999 : 1000);
        return new BonusSettings(buildings, mode, manual);
    }

    private static Stage RestoreStage(StageConfiguration config)
    {
        Stage fallback = Surveys[(1, 1)][0];
        if (config?.Quest == null || config.Battle == null) return fallback;
        return Catalog.Stages.FirstOrDefault(s => s.Quest == config.Quest && s.Battle == config.Battle &&
            (!config.Dungeon.HasValue || s.Dungeon == config.Dungeon.Value) &&
            (!config.Mode.HasValue || s.Mode == config.Mode.Value) &&
            (!config.StageType.HasValue || s.StageType == config.StageType.Value)) ?? fallback;
    }
}
