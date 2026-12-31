using System;
using System.Collections.Generic;
using System.Linq;

namespace BattlePractice;

internal record Ally(int Character, string Name, int Weapon, int Level, int Element, string Skill, int Mana, int Crit, int CritDamage, int Combo, int Outfit = 0,
    int SkillLevel = 1, int Passive1 = 0, int Passive2 = 0, int Passive3 = 0, Growth Growth = default, GearLoadout Gear = default)
{
    internal bool Pickaxe => Weapon==1080;
    internal int Bond(int row) => Catalog.BondValues[row==3 && Pickaxe?4:row][Growth.Level(6+row)];
    internal int CriticalBonus => Pickaxe?0:Bond(3);
    internal int CriticalChance => Crit+CriticalBonus;
    internal int ChargeEfficiency => 1000+(Pickaxe?Bond(3):0);
    internal int Rank(int row) => row switch
    {
        0 => SkillLevel, 1 => Passive1, 2 => Passive2, 3 => Passive3,
        _ => throw new ArgumentOutOfRangeException(nameof(row))
    };
}
// Store display levels in the immutable slot snapshot used by swap and undo.
internal readonly record struct Growth(int Burn,int Freeze,int Stone,int Paralysis,int Charm,int Loss,
    int Hp,int Attack,int Defence,int Special)
{
    internal int Level(int row) => row switch
    {
        0=>Burn, 1=>Freeze, 2=>Stone, 3=>Paralysis, 4=>Charm, 5=>Loss,
        6=>Hp, 7=>Attack, 8=>Defence, 9=>Special,
        _=>throw new ArgumentOutOfRangeException(nameof(row))
    };
    internal int Resist(int row) => Level(row)*Catalog.ResistPermille/Catalog.MaxResist;
    internal Growth Change(int row,int value)
    {
        int n=Math.Clamp(value,0,row<6?Catalog.MaxResist:Catalog.MaxBond);
        return row switch
        {
            0=>this with {Burn=n}, 1=>this with {Freeze=n}, 2=>this with {Stone=n},
            3=>this with {Paralysis=n}, 4=>this with {Charm=n}, 5=>this with {Loss=n},
            6=>this with {Hp=n}, 7=>this with {Attack=n}, 8=>this with {Defence=n}, 9=>this with {Special=n},
            _=>throw new ArgumentOutOfRangeException(nameof(row))
        };
    }
}

internal enum AssistMode { Off, Estimate, Manual }
internal readonly record struct Facilities(int Hq,int Hp,int Attack,int Defence)
{
    internal static Facilities Full => new(3,Catalog.ForgeMax,Catalog.ForgeMax,Catalog.ForgeMax);
    internal int Forge(int row) => row switch {0=>Hp,1=>Attack,2=>Defence,_=>throw new ArgumentOutOfRangeException(nameof(row))};
    internal int Rate(int row) => (Hq>row?Catalog.HqRate:0)+Forge(row)*Catalog.ForgeStep;
    internal int Apply(int row,int basic,int bond) => (int)(((long)basic+bond)*(1000+Rate(row))/1000);
    internal Facilities Change(int row,int value)
    {
        int n=Math.Clamp(value,0,Catalog.ForgeMax);
        return row switch
        {
            -1=>this with {Hq=Math.Clamp(value,0,3)},0=>this with {Hp=n},1=>this with {Attack=n},
            2=>this with {Defence=n},_=>throw new ArgumentOutOfRangeException(nameof(row))
        };
    }
}
internal readonly record struct BonusSettings(Facilities Buildings,AssistMode Mode,int[] Manual)
{
    internal static BonusSettings Initial => new(Facilities.Full,AssistMode.Estimate,new int[9]);
    internal BonusSettings SetManual(int row,int value)
    {
        value=Math.Clamp(value,0,row<3?99999:1000);
        if(value==Manual[row]) return this;
        var values=(int[])Manual.Clone();
        values[row]=value;
        return this with {Manual=values};
    }
}

internal record Passive(int Character, int Order, string Name, int Cap, params int[] Effects);
internal record Costume(int Character, string Name, string Asset);
internal record Stage(int Quest, int Battle, int Dungeon, string Name, int Power, int Seconds, int Enemies, string Detail, int Mode, string Group, int StageType=1, string Section="",
    int Difficulty=0,int Layer=0,int Area=0,string AreaName="",bool Survey=false);
internal record Gem(int Id, string Name, int Cost);
internal record EquipmentItem(int Id,string Asset,string Name,int Kind,int EquipmentType,int GroupNo,int Rank,int Rarity,
    int UpParameterType,int BasicParameter,int MinParameter,int MaxParameter,int Power,int ManaType);
internal record EquipmentAffixGroup(int EquipmentId,int Kind,int GroupNo,int Order,bool IsAppraisal);
internal record AffixEffect(int AbilityNo,int EffectId,int Level,int Quality,int BasePower,bool IsUnique,int DisplayOrder);
internal record EquipmentAffix(int GroupNo,int EnchantmentNo,string Name,string Description,int Weight,params AffixEffect[] Effects)
{
    // Version 1 saves store a single ability number. Any old part identifies
    // the whole enchantment in this group. New selections use its first ID.
    internal int SaveId => Effects[0].AbilityNo;
    internal bool Matches(int id) => id!=0 && Array.Exists(Effects,e=>e.AbilityNo==id);
    internal bool IsUnique { get; }=Effects.Any(e=>e.IsUnique);
    internal int Quality { get; }=Effects.Max(e=>e.Quality);
    internal string Summary => Effects.Length==1 ? $"Lv.{Effects[0].Level}" : $"{Effects.Length} 项效果";
}
internal readonly record struct GearPiece(int EquipmentId=0,int AddedParameter=0,int Affix1=0,int Affix2=0,int Affix3=0)
{
    internal int Affix(int order) => order switch {1=>Affix1,2=>Affix2,3=>Affix3,_=>0};
    internal GearPiece WithAffix(int order,int value) => order switch
    {
        1=>this with {Affix1=value},2=>this with {Affix2=value},3=>this with {Affix3=value},
        _=>this
    };
}
internal readonly record struct GearLoadout(GearPiece Weapon,GearPiece Armor,GearPiece Accessory)
{
    internal GearPiece Piece(int slot) => slot switch {0=>Weapon,1=>Armor,2=>Accessory,_=>throw new ArgumentOutOfRangeException(nameof(slot))};
    internal GearLoadout WithPiece(int slot,GearPiece piece) => slot switch
    {
        0=>this with {Weapon=piece},1=>this with {Armor=piece},2=>this with {Accessory=piece},
        _=>this
    };
}
internal static class EquipmentStatCalculator
{
    // Native IEquipmentData.TotalParam is BaseParam + AdditionParam. The master
    // parameter type decides which character stat receives the total.
    internal static int Value(GearLoadout loadout,int parameterType)
    {
        long total=0;
        for(int slot=0;slot<3;slot++)
        {
            var piece=loadout.Piece(slot);
            if(piece.EquipmentId==0) continue;
            var item=Catalog.Equipment.SingleOrDefault(e=>e.Id==piece.EquipmentId && e.Kind==slot);
            if(item==null) throw new InvalidOperationException($"装备槽 {slot} 的装备 ID {piece.EquipmentId} 无效");
            if(item.MinParameter>item.MaxParameter) throw new InvalidOperationException($"装备 {item.Id} 的随机参数范围无效");
            if(item.UpParameterType!=parameterType) continue;
            int addition=Math.Clamp(piece.AddedParameter,item.MinParameter,item.MaxParameter);
            total+=item.BasicParameter+addition;
        }
        return checked((int)total);
    }

    internal static string Name(int parameterType) => parameterType switch
    {
        1=>"生命",2=>"攻击",3=>"防御",4=>"暴击率",5=>"暴击伤害",6=>"连击率",7=>"闪避",
        >=8 and <=13=>"抗性",20=>"属性修正",21=>"技能充能",_=>$"参数 {parameterType}"
    };
}


// Session-only model. This file has no Unity, storage or input dependencies.
internal sealed partial class PracticePanel
{
    private static readonly Dictionary<int, Ally> ById = Catalog.Allies.ToDictionary(a => a.Character);
    private static readonly Ally[] Defaults = Catalog.Default.Select(id => ById[id]).ToArray();
    internal readonly Ally[] Characters = Catalog.Allies.OrderBy(a=>a.Weapon).ThenBy(a=>a.Character).ToArray();
    private readonly Ally[] team = (Ally[])Defaults.Clone();
    private readonly Gem[] gems = new[] {101,102,103}.Select(id=>Catalog.Gems.Single(g=>g.Id==id)).ToArray();
    private Stage selectedStage = Surveys[(1,1)][0];
    // Keep the stage assignment observable so its selection is persisted along
    // with the team even when a stage button does not touch the undo stack.
    private Stage stage
    {
        get => selectedStage;
        set
        {
            if (ReferenceEquals(selectedStage,value) || selectedStage==value) return;
            selectedStage=value;
            MarkConfigurationDirty();
        }
    }
    private static readonly Dictionary<int,Costume[]> Wardrobe = Catalog.Costumes
        .GroupBy(c=>c.Character).ToDictionary(g=>g.Key,g=>g.ToArray());
    private static readonly Dictionary<int,Passive[]> Skills = Catalog.Passives
        .GroupBy(p=>p.Character).ToDictionary(g=>g.Key,g=>g.OrderBy(p=>p.Order).ToArray());
    private static readonly string[] Groups = Catalog.Stages.Select(s=>s.Group).Distinct().OrderBy(g=>g!="主线").ToArray();
    private static readonly Dictionary<string,Stage[]> ByGroup = Catalog.Stages.GroupBy(s=>s.Group)
        .ToDictionary(g=>g.Key,g=>g.ToArray());
    private const int StageSize = 7;
    private int stagePage;
    private bool costumesOnly;
    private int Count => team.Count(a=>a!=null);
    private bool HasFighter => team.Take(7).Any(a=>a!=null);
    private static readonly Stage[] MainStages=ByGroup["主线"];
    private static readonly Dictionary<(int,int),Stage[]> Surveys=MainStages.Where(s=>s.Survey)
        .GroupBy(s=>(s.Difficulty,s.Layer)).ToDictionary(g=>g.Key,g=>g.OrderBy(s=>s.Area).ToArray());
    private static readonly Dictionary<(int,int,int),Stage[]> Missions=MainStages
        .GroupBy(s=>(s.Difficulty,s.Layer,s.Area)).ToDictionary(g=>g.Key,g=>g.OrderByDescending(s=>s.Survey).ThenBy(s=>s.Battle).ToArray());
    private void ChooseLayer(int difficulty,int layer)
    {
        var areas=Surveys[(difficulty,layer)];
        stage=layer==stage.Layer ? areas.FirstOrDefault(a=>a.AreaName==stage.AreaName)??areas[0] : areas[0];
        stagePage=0;
    }
    private bool defenceShortcut;
    private string ActiveGroup => defenceShortcut?"迎击":stage.Group;
    private static readonly string[] DefenceSections = new[]{"主线"}.Concat(ByGroup["迎击"].Select(s=>s.Section).Distinct()).ToArray();
    private static readonly Dictionary<string,Stage[]> DefenceLists = Catalog.Stages.Where(s=>s.StageType==2)
        .GroupBy(s=>s.Mode==2?"主线":s.Section).ToDictionary(g=>g.Key,g=>g.ToArray());
    private Stage[] CurrentList => defenceShortcut ? DefenceLists["主线"] : stage.Group=="迎击" ? DefenceLists[stage.Section] : ByGroup[stage.Group];
    private void ChooseDefence(string section)
    {
        defenceShortcut=section=="主线";
        stage=DefenceLists[section][0];
        stagePage=0;
    }

    private void ChooseGroup(string group)
    {
        if(group!="主线" || !defenceShortcut)
            stage = group=="主线"?Surveys[(1,1)][0]:ByGroup[group][0];
        defenceShortcut=false;
        stagePage = 0;
    }
    private enum Detail { None, Skills, Resist, Bond, Bonus, Equipment }
    private BonusSettings bonuses=BonusSettings.Initial;
    private void ChangeBonus(BonusSettings next)
    {
        if(bonuses==next) return;
        Remember();
        bonuses=next;
    }
    // Estimate the contribution of the three supporters only, without feedback.
    private int Assist(Ally target,int row,Func<Ally,int,int> source)
    {
        if(target?.Pickaxe==true || bonuses.Mode==AssistMode.Off) return 0;
        if(bonuses.Mode==AssistMode.Manual) return bonuses.Manual[row];
        return Estimate(row,source);
    }
    private int Estimate(int row,Func<Ally,int,int> source)
    {
        int sum=0;
        for(int i=7;i<10;i++) if(team[i]!=null) sum+=source(team[i],row);
        return sum/10;
    }
    private int Resistance(Ally a,int row) => Math.Min(1000,a.Growth.Resist(row)+
        EquipmentStatCalculator.Value(a.Gear,8+row)+
        Assist(a,3+row,(support,r)=>support.Growth.Resist(r-3)+EquipmentStatCalculator.Value(support.Gear,8+(r-3))));
    private Detail detail;
    private int manaFilter;
    private bool visible, selectingStage, options, swapping, requested;
    private int slot, page, weapon, element, gemSlot;
    private string error = "";
    private (Ally[] Team, Gem[] Gems, BonusSettings Bonuses)? undo;
    private int equipmentSlot, equipmentPage;
    private string equipmentSearch="";
    private bool equipmentSearchFocused, equipmentSearchImeOn, equipmentSearchTextThisFrame;
    private string equipmentSearchComposition="", equipmentSearchLastComposition="";
    private static readonly string[] EquipmentKinds={"武器","防具","饰品"};
    private static readonly Dictionary<int,EquipmentItem> EquipmentById=Catalog.Equipment.ToDictionary(e=>e.Id);
    private static readonly Dictionary<(int,int),EquipmentAffixGroup[]> EquipmentGroups=Catalog.EquipmentGroups
        .GroupBy(g=>(g.Kind,g.EquipmentId)).ToDictionary(g=>g.Key,g=>g.OrderBy(x=>x.Order).ToArray());
    private static readonly Dictionary<int,EquipmentAffix[]> AffixesByGroup=Catalog.EquipmentAffixes
        .GroupBy(a=>a.GroupNo).ToDictionary(g=>g.Key,g=>g.OrderByDescending(x=>x.Quality).ThenBy(x=>x.SaveId).ToArray());
    private EquipmentItem[] EquipmentChoices => EquipmentCompatibility.Choices(team[slot],Catalog.Equipment,equipmentSlot,equipmentSearch);
    private GearPiece ActivePiece => team[slot]?.Gear.Piece(equipmentSlot) ?? default;
    private EquipmentItem ActiveEquipment => ActivePiece.EquipmentId!=0 && EquipmentById.TryGetValue(ActivePiece.EquipmentId,out var item)?item:null;
    private EquipmentAffixGroup[] ActiveAffixGroups => ActiveEquipment!=null && EquipmentGroups.TryGetValue((ActiveEquipment.Kind,ActiveEquipment.Id),out var groups)?groups:Array.Empty<EquipmentAffixGroup>();
    private static EquipmentAffix[] GroupAffixes(int groupNo) => AffixesByGroup.TryGetValue(groupNo,out var a)?a:Array.Empty<EquipmentAffix>();
    private static EquipmentAffix ResolveAffix(int groupNo,int id) =>
        id==0 ? null : GroupAffixes(groupNo).FirstOrDefault(a=>a.Matches(id));

    private static IEnumerable<AffixEffect> EquippedEffects(GearLoadout gear)
    {
        for(int order=1;order<=3;order++)
        for(int kind=0;kind<3;kind++)
        {
            var piece=gear.Piece(kind);
            int id=piece.Affix(order);
            if(piece.EquipmentId==0 || id==0) continue;
            EquipmentGroups.TryGetValue((kind,piece.EquipmentId),out var groups);
            var group=groups?.SingleOrDefault(g=>g.Order==order);
            var choice=group==null?null:ResolveAffix(group.GroupNo,id);
            if(choice==null || !EquipmentById.TryGetValue(piece.EquipmentId,out var item) || item.Kind!=kind)
                throw new InvalidOperationException($"装备词条无效 {piece.EquipmentId} / {order} / {id}");
            foreach(var effect in choice.Effects) yield return effect;
        }
    }

    private void SelectEquipmentKind(int kind)
    {
        equipmentSlot=Math.Clamp(kind,0,2); equipmentPage=0;
    }
    private void Equip(EquipmentItem item)
    {
        if(team[slot]==null || item==null || item.Kind!=equipmentSlot || !EquipmentCompatibility.CanEquip(team[slot],item)) return;
        GearPiece old=team[slot].Gear.Piece(equipmentSlot);
        if(old.EquipmentId==item.Id) return;
        Remember();
        team[slot]=team[slot] with {Gear=team[slot].Gear.WithPiece(equipmentSlot,new GearPiece(item.Id,item.MinParameter))};
    }
    private void SetEquipmentParameter(int value)
    {
        if(team[slot]==null || ActiveEquipment==null) return;
        value=Math.Clamp(value,ActiveEquipment.MinParameter,ActiveEquipment.MaxParameter);
        if(ActivePiece.AddedParameter==value) return;
        Remember();
        var piece=ActivePiece with {AddedParameter=value};
        team[slot]=team[slot] with {Gear=team[slot].Gear.WithPiece(equipmentSlot,piece)};
    }
    private void Unequip()
    {
        if(team[slot]==null || ActivePiece.EquipmentId==0) return;
        Remember();
        team[slot]=team[slot] with {Gear=team[slot].Gear.WithPiece(equipmentSlot,default)};
    }
    private void CycleAffix(int order,int delta)
    {
        if(team[slot]==null || ActiveEquipment==null) return;
        var group=ActiveAffixGroups.FirstOrDefault(g=>g.Order==order);
        if(group==null) return;
        var choices=GroupAffixes(group.GroupNo);
        if(choices.Length==0) return;
        GearPiece piece=ActivePiece;
        int current=Array.FindIndex(choices,a=>a.Matches(piece.Affix(order)));
        // Treat the unselected state as index zero, then shift the selected
        // affix indices by one. This lets the first right step choose option 1.
        int next=(current+1+delta+choices.Length+1)%(choices.Length+1)-1;
        EquipmentAffix candidate=next<0?null:choices[next];
        int ability=candidate?.SaveId??0;
        if(piece.Affix(order)==ability) return;
        if(candidate?.IsUnique==true && FindUniqueAffixConflict(slot,equipmentSlot,order,candidate,out int conflictSlot))
        {
            error=$"唯一词条已被第 {conflictSlot+1} 位角色装备，不能重复选择";
            return;
        }
        Remember();
        piece=piece.WithAffix(order,ability);
        team[slot]=team[slot] with {Gear=team[slot].Gear.WithPiece(equipmentSlot,piece)};
        error="";
    }

    private bool FindUniqueAffixConflict(int exceptSlot,int exceptKind,int exceptOrder,EquipmentAffix candidate,out int conflictSlot)
    {
        conflictSlot=-1;
        if(candidate==null || !candidate.IsUnique) return false;
        for(int memberSlot=0;memberSlot<team.Length;memberSlot++)
        {
            var ally=team[memberSlot];
            if(ally==null) continue;
            for(int kind=0;kind<3;kind++)
            {
                var piece=ally.Gear.Piece(kind);
                if(piece.EquipmentId==0) continue;
                var groups=EquipmentGroups.TryGetValue((kind,piece.EquipmentId),out var found)?found:Array.Empty<EquipmentAffixGroup>();
                foreach(var group in groups)
                {
                    if(memberSlot==exceptSlot && kind==exceptKind && group.Order==exceptOrder) continue;
                    int selected=piece.Affix(group.Order);
                    if(selected==0) continue;
                    var affix=ResolveAffix(group.GroupNo,selected);
                    if(affix?.EnchantmentNo==candidate.EnchantmentNo)
                    {
                        conflictSlot=memberSlot;
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private void Remember()
    {
        undo = ((Ally[])team.Clone(), (Gem[])gems.Clone(),bonuses);
        MarkConfigurationDirty();
    }
    private void Undo()
    {
        if (!undo.HasValue) return;
        var previous = undo.Value;
        Array.Copy(previous.Team,team,team.Length);
        Array.Copy(previous.Gems,gems,gems.Length);
        bonuses=previous.Bonuses;
        MarkConfigurationDirty();
        undo = null;
        if(team[slot]==null && detail!=Detail.Bonus) detail=Detail.None;
        error = "";
        swapping = false;
    }

    private void ClosePanel()
    {
        detail=Detail.None;
        visible = requested = swapping = false;
    }

    private void TogglePanel(bool canOpen)
    {
        if (visible) ClosePanel();
        else if (canOpen)
        {
            selectingStage = options = false;
            visible = true;
            error = "";
        }
    }

    private void Back()
    {
        requested = false;
        error = "";
        if (swapping) swapping = false;
        else if (detail!=Detail.None) detail=Detail.None;
        else if (options || selectingStage) options = selectingStage = false;
        else ClosePanel();
    }

    private void SelectSlot(int index)
    {
        if (swapping && (index >= 7) != (slot >= 7))
        {
            error = "作战位与ピッケル位不能互换，请选择同组位置";
            return;
        }
        if (swapping && index != slot)
        {
            Remember();
            (team[slot],team[index]) = (team[index],team[slot]);
        }
        if ((slot >= 7) != (index >= 7))
        {
            page = weapon = element = manaFilter = 0;
            costumesOnly = false;
        }
        slot = index;
        if(team[slot]==null && detail!=Detail.Bonus) detail=Detail.None;
        swapping = selectingStage = options = false;
        error = "";
    }

    private void SelectCharacter(Ally a)
    {
        if (swapping || (a!=null && (slot>=7) != (a.Weapon==1080)) || team[slot]==a) return;
        Remember();
        team[slot]=a;
        error="";
    }

    private void ClearTeam()
    {
        if (swapping || Count==0) return;
        Remember();
        Array.Clear(team,0,team.Length);
        SelectSlot(0);
    }

    private void CycleCostume()
    {
        var a=team[slot];
        if(a==null) return;
        SelectCharacter(a with {Outfit=(a.Outfit+1)%Wardrobe[a.Character].Length});
    }

    private void SetLevel(int level, bool all=false)
    {
        if(swapping || team[slot]==null) return;
        level=Math.Clamp(level,1,Catalog.MaxLevel);
        ModifyTeam(a=>a with {Level=level},all);
    }

    private static Ally WithRank(Ally a,int row,int value)
    {
        if(row==0) return a with {SkillLevel=Math.Clamp(value,1,Catalog.MaxSkill)};
        var passives=Skills[a.Character];
        if(row<1 || row>passives.Length) return a;
        int rank=Math.Clamp(value,0,passives[row-1].Cap);
        return row switch
        {
            1=>a with {Passive1=rank}, 2=>a with {Passive2=rank}, 3=>a with {Passive3=rank},
            _=>throw new ArgumentOutOfRangeException(nameof(row))
        };
    }

    private void SetSkill(int row,int value,bool all=false) => ModifyTeam(a=>WithRank(a,row,value),all);

    private void SetSkills(bool max,bool all=false) => ModifyTeam(a=>
    {
        for(int row=0;row<=Skills[a.Character].Length;row++) a=WithRank(a,row,max?int.MaxValue:0);
        return a;
    },all);

    private void SetGrowth(int row,int value,bool all=false)
    {
        // For a single stat sync keep critical chance and charge efficiency independent.
        ModifyTeam(a=>row==9 && a.Pickaxe!=team[slot].Pickaxe ? a :
            a with {Growth=a.Growth.Change(row,value)},all);
    }

    private void SetGrowthPage(bool bond,bool max,bool all=false) => ModifyTeam(a=>
    {
        var next=a.Growth;
        for(int i=bond?6:0;i<(bond?10:6);i++) next=next.Change(i,max?int.MaxValue:0);
        return a with {Growth=next};
    },all);

    private void ModifyTeam(Func<Ally,Ally> change,bool all)
    {
        if(swapping || team[slot]==null) return;
        bool changed=false;
        for(int i=0;i<team.Length;i++)
        {
            var a=team[i];
            if(a==null || (!all && i!=slot)) continue;
            var next=change(a);
            if(a==next) continue;
            if(!changed) Remember();
            team[i]=next;
            changed=true;
        }
        error="";
    }

    private void PickGem(Gem g)
    {
        int other = Array.IndexOf(gems,g);
        if (other == gemSlot) return;
        Remember();
        if (other >= 0) gems[other] = gems[gemSlot];
        gems[gemSlot] = g;
        error = "";
    }

    private static int Type(Ally a) => (a.Weapon-1000)/10;
    private Ally[] Choices() => Characters.Where(a=>(Type(a)==8)==(slot>=7)
        && (manaFilter==0 || a.Mana==manaFilter)
        && (!costumesOnly || Wardrobe[a.Character].Length>1)
        && (weapon==0 || Type(a)==weapon) && (element==0 || a.Element==element)).ToArray();
}
