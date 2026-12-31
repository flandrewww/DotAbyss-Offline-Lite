using System;
using System.Linq;
using StoryViewer;
using UnityEngine;

namespace BattlePractice;

internal sealed partial class PracticePanel
{
    // Equipment browsing filters are intentionally session-only UI state.
    private int equipmentRarityFilter = -1;
    private int equipmentRankFilter = -1;
    private int equipmentSortMode;

    private static Color Hex(int n) => new Color32((byte)(n >> 16), (byte)(n >> 8), (byte)n, 255);
    private static readonly Color Ground = Hex(0x101822), Panel = Hex(0x182432), Tile = Hex(0x223344),
        Hover = Hex(0x30495c), Ink = Hex(0xf4f7fa), Soft = Hex(0xb2c4d5), Mint = Hex(0x75e4c4),
        Amber = Hex(0xffca7a), Active = Hex(0x1b4748), Line = Hex(0x33475a);
    private static readonly string[] Types = {"全部", "剑", "大剑", "拳", "弓", "枪", "杖", "书", "ピッケル"};
    private static readonly string[] Elements = {"全部属性","Artifact","火","水","地","光","暗"};
    private float scale, left, top;
    private GUIStyle label, blank;
    private Rect Box(int x,int y,int w,int h) => new Rect(left+x*scale,top+y*scale,w*scale,h*scale);
    private void Fill(int x,int y,int w,int h,Color c) => UiKit.Fill(Box(x,y,w,h),c);
    private void Text(int x,int y,int w,string value, int size, Color color)
    {
        var old = GUI.contentColor;
        try
        {
            GUI.contentColor = color;
            label.fontSize = Mathf.Max(10,Mathf.RoundToInt(size*scale));
            GUI.Label(Box(x,y,w,size+11),value,label);
        }
        finally { GUI.contentColor = old; }
    }
    private bool Button(int x,int y,int w,int h,string title,bool on=false,bool primary=false,bool enabled=true)
    {
        Rect r = Box(x,y,w,h);
        bool hover = enabled && r.Contains(Event.current.mousePosition);
        Color bg = primary && enabled ? (hover ? Ink : Mint) : on ? Active : hover ? Hover : Tile;
        UiKit.Fill(r, bg);
        if (on) UiKit.Frame(r, Mint);
        if (title.Length > 0) Text(x+12,y+(h-22)/2,w-18,title,16,!enabled ? Soft : primary ? Ground : on ? Mint : Ink);
        return enabled && GUI.Button(r,"",blank);
    }
    internal void Draw(Font font)
    {
        if (!visible && !showHint && !loading) return;
        if (label == null)
        {
            label = new GUIStyle { font=font,wordWrap=false,clipping=TextClipping.Clip };
            label.normal.textColor=Color.white;
            blank = new GUIStyle();
        }
        scale=Math.Min(Screen.width/1280f,Screen.height/720f);
        left=(Screen.width-1280*scale)/2;
        top=(Screen.height-720*scale)/2;
        if (!visible)
        {
            if (showHint)
            {
                Fill(18,662,206,39,Ground);
                Text(31,670,184,"F6   打开战斗演练",16,Mint);
            }
            else if (loading)
            {
                Fill(475,323,330,66,Ground);
                Text(504,343,297,"正在进入战斗   /   "+stage.Battle,19,Mint);
            }
            return;
        }
        UiKit.Fill(new Rect(0,0,Screen.width,Screen.height),Ground);
        Fill(32,24,5,43,Mint);
        Text(54,24,225,"战斗演练",29,Ink);
        Text(221,36,205,"BATTLE  PRACTICE",14,Soft);
        if(Button(470,24,148,43,"队伍编成",!selectingStage&&!options&&detail!=Detail.Bonus))
        {
            detail=Detail.None;
            selectingStage=options=swapping=false;
        }
        if(Button(627,24,127,43,"魔力水晶",options))
        {
            options=true;
            detail=Detail.None;
            swapping=selectingStage=false;
            error="";
        }
        if(Button(763,24,132,43,"队伍加成",detail==Detail.Bonus))
        {
            detail=Detail.Bonus;
            options=swapping=selectingStage=false;
            error="";
        }
        if(Button(904,24,146,43,"选择关卡",selectingStage))
        {
            selectingStage=true;
            detail=Detail.None;
            options=swapping=false;
            error="";
        }
        if(Button(1106,24,141,43,"关闭     F6  ×"))
        {
            Close();
            return;
        }
        portraitLoads=0;
        HandleEquipmentSearchMouse();
        DrawTeam();
        if (selectingStage) DrawStages(); else if(options) DrawOptions(); else if(detail==Detail.Equipment) DrawEquipment(); else if(detail==Detail.Skills) DrawSkills();
        else if(detail==Detail.Bonus) DrawBonuses();
        else if(detail!=Detail.None) DrawGrowth(); else DrawChoices();
        bool ready = CanStart;
        string status=BattleProbe.Failed ? "初始化失败，请重新启动演练" :
            error!="" ? error : !HasFighter ? "请在 01 – 07 号位至少放入一名作战角色" : !ready ? "正在准备本地战斗资源…" :
            swapping ? "点击左侧同组位置交换，再点原位取消" :
            detail==Detail.Bonus ? "设施影响全队，辅助只加给 01 – 07 号位。" :
            detail is Detail.Resist or Detail.Bond ? "左侧切换队员，重置和最高仅影响当前强化页。" :
            detail==Detail.Skills ? "点击左侧队员切换角色，技能等级随角色一起换位。" :
            detail==Detail.Equipment ? "悬停放大说明。词条内各效果均会带入战斗，唯一词条全队限选一次。" :
            options ? "点击魔力水晶槽选择水晶，重复选择会交换位置" :
            selectingStage ? "在结算页按 F6 可重新编队。配置会自动保存。" : "选择队员后可调整等级、服装、技能与强化。配置会自动保存。";
        Text(35,657,500,status,16,BattleProbe.Failed||error!=""?Amber:Soft);
        if (selectingStage)
        {
            if (Button(839,643,174,49,"返回编队   Esc")) selectingStage=false;
            if (Button(1028,643,218,49,"开始战斗       "+stage.Battle,false,true,ready && HasFighter)) requested=true;
        }
        else
        {
            if (Button(544,643,126,49,"撤销上一步",enabled:undo.HasValue)) Undo();
            if (Button(682,643,143,49,(options||detail!=Detail.None)?"返回编队  Esc":swapping?"取消换位":"交换位置",swapping))
            {
                if(options||detail!=Detail.None) { options=false; detail=Detail.None; }
                else swapping=!swapping;
                error="";
            }
            if (Button(839,643,174,49,"还原初始配置"))
            {
                Remember();
                Array.Copy(Defaults,team,10);
                bonuses=BonusSettings.Initial;
                for(int i=0;i<3;i++) gems[i]=Catalog.Gems.Single(g=>g.Id==101+i);
                detail=Detail.None;
                swapping=false;
                SelectSlot(0);
                page=element=weapon=manaFilter=0;
                costumesOnly=false;
            }
            if (Button(1028,643,218,49,"下一步     选择关卡  >",false,true))
            {
                selectingStage=true;
                detail=Detail.None;
                options=swapping=false;
                error="";
            }
        }
    }
    private void DrawTeam()
    {
        Fill(32,88,284,532,Panel);
        Fill(320,88,132,532,Panel);
        Text(46,103,254,$"出战队伍   {Count} / 10",18,Ink);
        for(int i=0;i<10;i++)
        {
            int y=147+45*i+(i>=7?12:0);
            var a=team[i];
            if (i==7) Fill(45,y-9,257,1,Line);
            if (Button(44,y,260,40,"",!selectingStage&&!options&&slot==i))
            {
                SelectSlot(i);
            }
            Text(50,y+9,25,(i+1).ToString("00"),14,i>=7?Amber:Mint);
            if(a==null)
            {
                Text(81,y+9,211,i>=7?"+   ピッケル位":"+   作战位",14,Soft);
                continue;
            }
            Portrait(78,y+4,32,a);
            int nameWidth=a.Outfit!=0?91:105;
            Text(115,y+9,nameWidth,a.Name,Math.Clamp(nameWidth/a.Name.Length,10,14),Ink);
            if(a.Outfit!=0) Text(208,y+10,15,"衣",12,Amber);
            if(detail==Detail.Skills)
                Text(224,y+10,36,"技",12,Mint);
            else Text(225,y+10,47,Types[Type(a)],11,i>=7?Amber:Soft);
            Text(273,y+10,30,a.Level.ToString(),12,Soft);
        }
        var current=team[slot];
        Text(330,102,111,"装备",17,Ink);
        for(int kind=0;kind<3;kind++)
        {
            int y=136+148*kind;
            var piece=current?.Gear.Piece(kind)??default;
            var item=piece.EquipmentId!=0&&EquipmentById.TryGetValue(piece.EquipmentId,out var found)?found:null;
            if(Button(327,y,118,139,"",detail==Detail.Equipment&&equipmentSlot==kind,enabled:current!=null&&!selectingStage&&!options&&!swapping))
            {
                SelectEquipmentKind(kind);
                detail=Detail.Equipment;
                error="";
            }
            Text(335,y+7,100,EquipmentKinds[kind],14,kind==0?Mint:kind==1?Soft:Amber);
            if(item==null)
            {
                Fill(357,y+31,54,51,Ground);
                Text(366,y+45,36,"＋",24,Soft);
                Text(338,y+91,98,"选择装备",13,Soft);
            }
            else
            {
                DrawEquipmentIcon(354,y+29,60,item);
                UiKit.Frame(Box(353,y+28,62,62),RarityColor(item.Rarity));
                Text(333,y+93,106,item.Name,item.Name.Length>8?11:12,Ink);
                Text(337,y+109,101,$"阶 {item.Rank}   稀有 {item.Rarity}",11,RarityColor(item.Rarity));
                var groups=EquipmentGroups.TryGetValue((item.Kind,item.Id),out var gs)?gs:Array.Empty<EquipmentAffixGroup>();
                if(groups.Length>0)
                {
                    int ability=piece.Affix(1);
                    var affix=ResolveAffix(groups[0].GroupNo,ability);
                    Text(334,y+123,104,affix?.Name??"词条待选",10,Soft);
                }
            }
        }
    }
    private void DrawChoices()
    {
        Fill(470,88,777,532,Panel);
        Text(489,104,267,swapping?"交换第 "+(slot+1)+" 位":"替换第 "+(slot+1)+" 位",21,Ink);
        if(Button(681,99,188,36,(manaFilter==0?"全部纹章":"纹章   "+ManaNames[manaFilter])+"    >",manaFilter!=0))
        {
            manaFilter=manaFilter==0?2:manaFilter==2?3:0;
            page=0;
        }
        if(manaFilter!=0) DrawMark(835,104,25,manaFilter);
        if(Button(880,99,153,36,"仅看可换装",costumesOnly))
        {
            costumesOnly=!costumesOnly;
            page=0;
        }
        if(Button(1043,99,181,36,"属性   "+Elements[element]+"    >",element!=0))
        {
            element=(element+1)%Elements.Length;
            page=0;
        }
        if(slot<7)
        {
            for(int i=0;i<8;i++)
                if(Button(490+93*i,151,85,36,Types[i],weapon==i)) {weapon=i;page=0;}
        }
        else Text(490,154,585,"ピッケル     /     辅助位专属",17,Amber);
        var choices=Choices();
        if (choices.Length==0)
        {
            Text(650,280,520,"当前筛选组合没有可用角色",20,Soft);
            if(Button(765,331,162,41,"清除筛选")) {page=element=weapon=manaFilter=0;costumesOnly=false;}
        }
        const int size=16;
        int pages=Math.Max(1,(choices.Length+size-1)/size);
        var ev=Event.current;
        if(ev.type==EventType.ScrollWheel && Box(470,88,777,532).Contains(ev.mousePosition))
        {
            page=Math.Clamp(page+Math.Sign(ev.delta.y),0,pages-1);
            ev.Use();
        }
        for(int i=0;i<size && page*size+i<choices.Length;i++)
        {
            var a=choices[page*size+i];
            int x=490+186*(i%4),y=197+59*(i/4);
            bool on=team[slot]?.Character==a.Character;
            if(Button(x,y,177,54,"",on,enabled:!swapping) && !on) SelectCharacter(a);
            Portrait(x+4,y+4,46,on?team[slot]:a);
            Text(x+57,y+5,118,a.Name,a.Name.Length>=8?14:15,on?Mint:Ink);
            Text(x+57,y+28,97,Elements[a.Element]+" · "+Types[Type(a)],13,Soft);
            if(Wardrobe[a.Character].Length>1) Text(x+155,y+28,20,"衣",13,Amber);
        }
        Text(492,439,194,$"{choices.Length} 人    第 {page+1} / {pages} 页",15,Soft);
        if(Button(688,431,84,35,"上一页",enabled:page>0))page--;
        if(Button(780,431,84,35,"下一页",enabled:page+1<pages))page++;
        if(Button(961,431,124,35,"移除本位",enabled:team[slot]!=null&&!swapping)) SelectCharacter(null);
        if(Button(1094,431,129,35,"清空队伍",enabled:Count>0&&!swapping)) ClearTeam();
        Fill(490,475,733,1,Line);
        var current=team[slot];
        if(current==null)
        {
            Text(491,505,700,"该位置为空。点击上方角色加入，也可直接留空。",18,Mint);
            Text(491,545,700,"如需单人演练，清空队伍后在 01 – 07 号位任选一人。",16,Soft);
            return;
        }
        var outfits=Wardrobe[current.Character];
        Text(490,485,270,$"{current.Name}    Lv.{current.Level}",17,Ink);
        DrawMark(760,485,25,current.Mana);
        Text(790,487,80,ManaNames[current.Mana],16,ManaColor(current.Mana));
        Text(490,515,380,StatLine(current),15,Mint);
        Text(490,541,380,ExtraStats(current),13,Soft);
        var passives=Skills[current.Character];
        int enabledCount=passives.Count(p=>current.Rank(p.Order)>0);
        if(Button(873,529,168,36,$"技能 Lv.{current.SkillLevel}   {enabledCount}/{passives.Length}  >",enabled:!swapping))
            detail=Detail.Skills;
        if(Button(1050,529,172,36,"觉醒 / 绊强化   >",current.Growth!=default,enabled:!swapping))
            detail=Detail.Resist;
        if(Button(873,486,349,36,"服装   "+outfits[current.Outfit].Name+(outfits.Length>1?"   >":""),current.Outfit!=0,enabled:outfits.Length>1&&!swapping)) CycleCostume();
        Text(490,578,124,"自定义等级",16,Amber);
        int[] steps={1,-10,-1,1,10,Catalog.MaxLevel};
        string[] names={"最低","-10","-1","+1","+10","最高"};
        for(int j=0;j<steps.Length;j++)
        {
            int target=j==0||j==5?steps[j]:current.Level+steps[j];
            if(Button(606+j*68,572,62,36,names[j],enabled:!swapping))
                SetLevel(target);
        }
        if(Button(1021,572,201,36,$"全队设为 Lv.{current.Level}",enabled:!swapping)) SetLevel(current.Level,true);
    }

    private void DrawEquipment()
    {
        Fill(470,88,777,532,Panel);
        var member=team[slot];
        if(member==null)
        {
            Text(490,110,700,"先在左侧选择一名角色，再选择装备。",20,Soft);
            return;
        }
        Text(490,101,260,$"装备    /    {member.Name}",20,Ink);
        for(int kind=0;kind<3;kind++)
            if(Button(748+94*kind,100,87,36,EquipmentKinds[kind],equipmentSlot==kind)) SelectEquipmentKind(kind);
        Text(1035,107,49,"搜索",14,Soft);
        DrawEquipmentSearchField();

        var inSlot=EquipmentCompatibility.Choices(member,Catalog.Equipment,equipmentSlot,"");
        int[] rarities=inSlot.Select(e=>e.Rarity).Distinct().OrderBy(x=>x).ToArray();
        int[] ranks=inSlot.Select(e=>e.Rank).Distinct().OrderBy(x=>x).ToArray();
        if(equipmentRarityFilter>=0 && !rarities.Contains(equipmentRarityFilter)) equipmentRarityFilter=-1;
        if(equipmentRankFilter>=0 && !ranks.Contains(equipmentRankFilter)) equipmentRankFilter=-1;
        if(Button(490,145,122,31,equipmentRarityFilter<0?"稀有度  全部":"稀有度  "+equipmentRarityFilter,equipmentRarityFilter>=0))
        {
            int at=Array.IndexOf(rarities,equipmentRarityFilter);
            equipmentRarityFilter=at<0 || at+1>=rarities.Length?-1:rarities[at+1];
            equipmentPage=0;
        }
        if(Button(619,145,98,31,equipmentRankFilter<0?"阶级  全部":"阶级  "+equipmentRankFilter,equipmentRankFilter>=0))
        {
            int at=Array.IndexOf(ranks,equipmentRankFilter);
            equipmentRankFilter=at<0 || at+1>=ranks.Length?-1:ranks[at+1];
            equipmentPage=0;
        }
        string[] sortNames={"战力优先","阶级优先","参数优先","名称顺序"};
        if(Button(724,145,130,31,"排序  "+sortNames[equipmentSortMode%sortNames.Length]))
        {
            equipmentSortMode=(equipmentSortMode+1)%sortNames.Length;
            equipmentPage=0;
        }

        if(Button(861,145,94,31,"清除筛选",enabled:!string.IsNullOrEmpty(equipmentSearch)||equipmentRarityFilter>=0||equipmentRankFilter>=0||equipmentSortMode!=0))
        { equipmentSearch="";equipmentRarityFilter=equipmentRankFilter=-1;equipmentSortMode=0;equipmentPage=0; }
        var filtered=EquipmentChoices.Where(e=>(equipmentRarityFilter<0||e.Rarity==equipmentRarityFilter) &&
            (equipmentRankFilter<0||e.Rank==equipmentRankFilter));
        EquipmentItem[] choices=(equipmentSortMode%4) switch
        {
            1=>filtered.OrderByDescending(e=>e.Rank).ThenByDescending(e=>e.Rarity).ThenBy(e=>e.Name).ToArray(),
            2=>filtered.OrderByDescending(e=>e.BasicParameter).ThenByDescending(e=>e.Rarity).ThenBy(e=>e.Name).ToArray(),
            3=>filtered.OrderBy(e=>e.Name,StringComparer.Ordinal).ThenBy(e=>e.Id).ToArray(),
            _=>filtered.OrderByDescending(e=>e.Power).ThenByDescending(e=>e.Rarity).ThenByDescending(e=>e.Rank).ThenBy(e=>e.Name).ToArray()
        };
        int pageSize=15;
        int pages=Math.Max(1,(choices.Length+pageSize-1)/pageSize);
        equipmentPage=Math.Clamp(equipmentPage,0,pages-1);
        if(Button(1083,145,67,31,"上一页",enabled:equipmentPage>0)) equipmentPage--;
        if(Button(1156,145,67,31,"下一页",enabled:equipmentPage+1<pages)) equipmentPage++;
        Text(965,152,114,$"{choices.Length} 件  ·  {equipmentPage+1}/{pages}",12,Soft);
        EquipmentItem hovered=null;
        for(int i=0;i<pageSize && equipmentPage*pageSize+i<choices.Length;i++)
        {
            var item=choices[equipmentPage*pageSize+i];
            int x=720+99*(i%5),y=182+90*(i/5);
            bool active=ActivePiece.EquipmentId==item.Id;
            bool hover=Box(x,y,94,84).Contains(Event.current.mousePosition);
            if(hover) hovered=item;
            if(Button(x,y,94,84,"",active)) Equip(item);
            DrawEquipmentIcon(x+20,y+5,52,item);
            UiKit.Frame(Box(x+19,y+4,54,54),RarityColor(item.Rarity));
            Fill(x+1,y+1,30,17,Ground);
            Text(x+4,y+1,27,$"階{item.Rank}",10,RarityColor(item.Rarity));
            if(active) Text(x+73,y+3,18,"✓",14,Mint);
            Text(x+3,y+59,88,item.Name,item.Name.Length>9?10:11,active?Mint:Ink);
            Text(x+3,y+73,88,$"{item.Power:N0}  ·  {item.BasicParameter}",10,Soft);
        }
        if(choices.Length==0)
            Text(752,271,410,"没有符合当前职业与筛选条件的装备",15,Soft);
        EquipmentItem preview=hovered??ActiveEquipment;
        DrawEquipmentPreview(preview,hovered!=null);
        var itemNow=ActiveEquipment;
        Fill(490,451,733,1,Line);
        if(itemNow==null)
        {
            Text(492,469,700,"选中装备后可调整实例附加值与词条。初始队伍不会自动穿戴装备。",14,Soft);
            return;
        }
        int gearTotal=itemNow.BasicParameter+ActivePiece.AddedParameter;
        Text(492,454,208,itemNow.Name,13,RarityColor(itemNow.Rarity));
        Text(492,471,208,$"{EquipmentStatCalculator.Name(itemNow.UpParameterType)}  {itemNow.BasicParameter} + {ActivePiece.AddedParameter} = {gearTotal}",12,Ink);
        Text(704,454,104,$"附加值 +{ActivePiece.AddedParameter}",12,Ink);
        Text(704,471,104,$"范围 {itemNow.MinParameter}–{itemNow.MaxParameter}",11,Soft);
        if(Button(812,456,53,29,"最小",enabled:ActivePiece.AddedParameter>itemNow.MinParameter)) SetEquipmentParameter(itemNow.MinParameter);
        if(Button(869,456,45,29,"−10",enabled:ActivePiece.AddedParameter>itemNow.MinParameter)) SetEquipmentParameter(Math.Max(itemNow.MinParameter,ActivePiece.AddedParameter-10));
        if(Button(918,456,38,29,"−1",enabled:ActivePiece.AddedParameter>itemNow.MinParameter)) SetEquipmentParameter(ActivePiece.AddedParameter-1);
        if(Button(960,456,38,29,"+1",enabled:ActivePiece.AddedParameter<itemNow.MaxParameter)) SetEquipmentParameter(ActivePiece.AddedParameter+1);
        if(Button(1002,456,45,29,"+10",enabled:ActivePiece.AddedParameter<itemNow.MaxParameter)) SetEquipmentParameter(Math.Min(itemNow.MaxParameter,ActivePiece.AddedParameter+10));
        if(Button(1051,456,53,29,"最大",enabled:ActivePiece.AddedParameter<itemNow.MaxParameter)) SetEquipmentParameter(itemNow.MaxParameter);
        if(Button(1109,456,114,29,"卸下当前装备")) Unequip();
        DrawAffixRows();
    }

    private GUIStyle affixLabel;
    private const int AffixWidth=425, AffixHeight=42;
    private float FitAffix(GUIContent content,float uiScale)
    {
        int px=Math.Max(10,Mathf.RoundToInt(12*uiScale));
        affixLabel.fontSize=px;
        float height=affixLabel.CalcHeight(content,AffixWidth*uiScale);
        // A fixed 9px minimum hides the third line below 720p. The hover
        // panel keeps a larger type size and grows vertically instead.
        while(px>6 && height>AffixHeight*uiScale)
        {
            affixLabel.fontSize=--px;
            height=affixLabel.CalcHeight(content,AffixWidth*uiScale);
        }
        return height;
    }

    private void DrawAffixRows()
    {
        if(affixLabel==null)
        {
            affixLabel=new GUIStyle {font=label.font,wordWrap=true,
                clipping=TextClipping.Clip,alignment=TextAnchor.MiddleLeft};
            affixLabel.normal.textColor=Ink;
        }
        if(smoke=="affixes" && smokeStarted && !checkedModels && Event.current.type==EventType.Repaint)
            CheckAffixLayout();
        EquipmentAffix hovered=null;
        var groups=ActiveAffixGroups;
        for(int i=0;i<groups.Length && i<3;i++)
        {
            var group=groups[i];
            var all=GroupAffixes(group.GroupNo);
            int selected=Array.FindIndex(all,a=>a.Matches(ActivePiece.Affix(group.Order)));
            var chosen=selected<0?null:all[selected];
            int y=490+i*43;
            bool hover=chosen!=null && (smoke=="affixes" ? group.Order==2 && Time.realtimeSinceStartup-previewAt>3 :
                Box(528,y+1,606,42).Contains(Event.current.mousePosition));
            if(hover) { hovered=chosen; Fill(528,y+1,606,42,Tile); }
            Fill(490,y,733,1,Line);
            if(Button(490,y+6,34,31,"◀",enabled:all.Length>0)) CycleAffix(group.Order,-1);
            Text(535,y+4,164,chosen?.Name??"未选择",12,chosen==null?Soft:Mint);
            string meta=$"词条 {group.Order}"+(chosen==null?"":"    "+chosen.Summary)+
                (chosen?.IsUnique==true?"    唯一":"")+(group.IsAppraisal?"    鉴定":"");
            Text(535,y+23,164,meta,11,group.IsAppraisal?Amber:Soft);
            if(chosen!=null)
            {
                Rect area=Box(704,y+1,AffixWidth,AffixHeight);
                var content=GUIContent.Temp(AffixDescription(chosen));
                FitAffix(content,scale);
                GUI.Label(area,content,affixLabel);
            }
            Text(1138,y+13,49,$"{selected+1} / {all.Length}",11,Soft);
            if(Button(1189,y+6,34,31,"▶",enabled:all.Length>0)) CycleAffix(group.Order,1);
        }
        if(groups.Length==0) Text(496,503,680,"这件装备没有可选词条组。",12,Soft);
        if(hovered==null) return;
        affixLabel.fontSize=Math.Max(12,Mathf.RoundToInt(16*scale));
        string description=AffixDescription(hovered).Replace("。","。\n").TrimEnd();
        int h=Mathf.CeilToInt(affixLabel.CalcHeight(GUIContent.Temp(description),700*scale)/scale)+8;
        int topY=446-h-44;
        Fill(490,topY,733,h+44,Ground);
        UiKit.Frame(Box(490,topY,733,h+44),Mint);
        string levels=string.Join("  +  ",hovered.Effects.Select(e=>$"Lv.{e.Level}"));
        Text(506,topY+8,700,$"{hovered.Name}    {levels}"+(hovered.IsUnique?"    全队唯一":""),15,Mint);
        GUI.Label(Box(506,topY+34,700,h),description,affixLabel);
    }

    private void DrawEquipmentPreview(EquipmentItem item,bool hovered)
    {
        Fill(490,182,218,264,Ground);
        UiKit.Frame(Box(490,182,218,264),item==null?Line:RarityColor(item.Rarity));
        Text(503,190,194,hovered?"装备预览  ·  指向中":"当前装备预览",13,Mint);
        if(item==null)
        {
            Text(505,294,190,"将鼠标移至装备卡片查看预览",13,Soft);
            return;
        }
        DrawEquipmentIcon(557,211,82,item);
        UiKit.Frame(Box(556,210,84,84),RarityColor(item.Rarity));
        Text(503,297,194,item.Name,item.Name.Length>12?13:15,Ink);
        Text(503,318,194,$"{EquipmentKinds[item.Kind]}  ·  阶 {item.Rank}  ·  稀有 {item.Rarity}",12,RarityColor(item.Rarity));
        bool equipped=ActivePiece.EquipmentId==item.Id;
        int addition=equipped?ActivePiece.AddedParameter:item.MinParameter;
        Text(503,338,194,$"{EquipmentStatCalculator.Name(item.UpParameterType)}  {item.BasicParameter} + {addition} = {item.BasicParameter+addition}",12,Ink);
        Text(503,357,194,$"战力 {item.Power:N0}  ·  附加范围 {item.MinParameter}–{item.MaxParameter}",11,Soft);
        var groups=EquipmentGroups.TryGetValue((item.Kind,item.Id),out var found)?found:Array.Empty<EquipmentAffixGroup>();
        Text(503,377,194,$"词条组  {groups.Length} 组",12,Mint);
        if(groups.Length==0) Text(503,396,194,"没有可选词条组",11,Soft);
        else
        {
            for(int i=0;i<groups.Length&&i<3;i++)
            {
                var g=groups[i];
                var options=GroupAffixes(g.GroupNo);
                int y=396+i*15;
                Text(503,y,194,$"词条 {g.Order}  ·  {options.Length} 项{(g.IsAppraisal?"  ·  鉴定":"")}",10,Soft);
            }
        }
    }

    private void HandleEquipmentSearchMouse()
    {
        if(!visible || detail!=Detail.Equipment) return;
        var ev=Event.current;
        if(ev==null || ev.type!=EventType.MouseDown || ev.button!=0) return;
        Rect search=Box(1080,99,143,36);
        equipmentSearchFocused=search.Contains(ev.mousePosition);
        if(equipmentSearchFocused) ev.Use();
    }

    private void DrawEquipmentSearchField()
    {
        Rect rect=Box(1080,99,143,36);
        UiKit.Fill(rect,equipmentSearchFocused?Hover:Tile);
        UiKit.Frame(rect,equipmentSearchFocused?Mint:Line);
        string value=equipmentSearch??"";
        if(value.Length==0 && equipmentSearchComposition.Length==0)
            Text(1088,107,127,equipmentSearchFocused?"输入名称 / 编号 / 阶级":"名称 / 编号 / 阶级",12,Soft);
        else
        {
            Text(1088,107,127,value,13,Ink);
            if(equipmentSearchComposition.Length>0)
            {
                int x=1088+Math.Min(112,value.Length*7);
                Text(x,107,Math.Max(8,127-(x-1088)),equipmentSearchComposition,13,Amber);
                UiKit.Fill(Box(x,128,Math.Min(112,equipmentSearchComposition.Length*7+2),1),Amber);
            }
            else if(equipmentSearchFocused && ((int)(Time.unscaledTime*2f)&1)==0)
            {
                int x=1088+Math.Min(119,value.Length*7);
                UiKit.Fill(Box(x,107,1,18),Ink);
            }
        }
        if(equipmentSearchFocused)
        {
            try { Input.compositionCursorPos=new Vector2(rect.xMax-7,Screen.height-rect.yMax+18); }
            catch { }
        }
    }

    private void DrawSkills()
    {
        var a=team[slot];
        var passives=Skills[a.Character];
        Fill(470,88,777,532,Panel);
        Portrait(490,105,62,a);
        Text(568,108,438,$"{a.Name}    Lv.{a.Level}",21,Ink);
        Text(568,140,442,$"技能设置    /    第 {slot+1:00} 位    ·    {Types[Type(a)]}",15,Mint);
        if(Button(1062,116,160,38,"返回选人   Esc")) detail=Detail.None;
        for(int row=0;row<=passives.Length;row++)
        {
            var passive=row==0?null:passives[row-1];
            int y=185+row*82, rank=a.Rank(row), cap=passive?.Cap??Catalog.MaxSkill;
            int min=row==0?1:0;
            Fill(490,y,732,75,Ground);
            Text(504,y+8,96,row==0?"主动技能":"被动 "+row,14,row==0?Amber:Mint);
            Text(600,y+8,180,rank==0?"未启用":$"Lv.{rank}  /  {cap}",15,rank==0?Soft:Ink);
            Text(504,y+35,253,passive?.Name??a.Skill,16,Ink);
            for(int j=0;j<cap;j++)
                Fill(772+j*28,y+12,24,4,j<rank?Mint:Line);
            if(Button(772,y+26,70,37,row==0?"最低":"关闭",enabled:rank>min)) SetSkill(row,min);
            if(Button(850,y+26,60,37,"− 1",enabled:rank>min)) SetSkill(row,rank-1);
            if(Button(918,y+26,60,37,"+ 1",enabled:rank<cap)) SetSkill(row,rank+1);
            if(Button(986,y+26,70,37,"最高",enabled:rank<cap)) SetSkill(row,cap);
            if(Button(1068,y+26,141,37,"同步全队同项")) SetSkill(row,rank,true);
        }
        Text(491,517,740,"同步按技能位置生效，缺少该项时跳过。被动关闭时不参与战斗。",15,Soft);
        if(Button(490,557,168,42,"本位技能重置")) SetSkills(false);
        if(Button(667,557,168,42,"本位技能最高")) SetSkills(true);
        if(Button(878,557,168,42,"全队技能重置")) SetSkills(false,true);
        if(Button(1055,557,167,42,"全队技能最高",false,true)) SetSkills(true,true);
    }

    private readonly System.Collections.Generic.HashSet<(int,int)> statErrors = new();
    private static string Percent(int permille) => $"{permille/10f:0.#}%";
    private string ExtraStats(Ally a)
    {
        int element=elementBonus.TryGetValue((a.Character,a.Level),out int value)?value:0;
        return $"会心率 {Percent(a.CriticalChance)}  会心伤害 {Percent(a.CritDamage)}  属性特攻 {Percent(element)}  连击率 {Percent(a.Combo)}";
    }

    private string StatLine(Ally a)
    {
        if(!CanStart) return "正在准备基础属性…";
        var key=(a.Character,a.Level);
        if(!statErrors.Contains(key))
        {
            try
            {
                var v=Stats(a);
                return $"生命 {v.Hp:N0}    攻击 {v.Attack:N0}    防御 {v.Defence:N0}";
            }
            catch(Exception e)
            {
                statErrors.Add(key);
                StoryViewer.Plugin.Logger.LogError($"[演练] 基础属性 {key} {e}");
            }
        }
        return "基础属性加载失败，请检查日志";
    }
    private void DrawOptions()
    {
        Fill(470,88,777,532,Panel);
        Text(490,104,350,"魔力水晶",20,Ink);
        Text(878,110,350,"实际可用槽位以战斗界面为准",15,Soft);
        for(int i=0;i<gems.Length;i++)
        {
            Gem g=gems[i];
            if(Button(490+i*248,146,237,48,$"0{i+1}    {g.Name}    /    消耗 {g.Cost}",gemSlot==i)) gemSlot=i;
        }
        for(int i=0;i<Catalog.Gems.Length;i++)
        {
            Gem g=Catalog.Gems[i];
            int x=490+(i%4)*186,y=210+(i/4)*47;
            int number=Array.IndexOf(gems,g);
            if(Button(x,y,177,40,"",number==gemSlot)) PickGem(g);
            Text(x+12,y+8,70,g.Name,17,Ink);
            Text(x+79,y+10,92,number>=0?"已装 "+(number+1):"消耗 "+g.Cost,14,number>=0?Mint:Soft);
        }
    }
    private void DrawStages()
    {
        Fill(470,88,777,532,Panel);
        int tabWidth=740/Groups.Length;
        for(int i=0;i<Groups.Length;i++)
        {
            string group=Groups[i];
            if(Button(490+i*tabWidth,102,tabWidth-5,36,group,group==ActiveGroup) && group!=ActiveGroup)
                ChooseGroup(group);
        }
        if(ActiveGroup=="主线") { DrawMainStory(); return; }
        var list=CurrentList;
        int pages=(list.Length+StageSize-1)/StageSize;
        var ev=Event.current;
        if(ev.type==EventType.ScrollWheel && Box(470,88,777,532).Contains(ev.mousePosition))
        {
            stagePage=Math.Clamp(stagePage+Math.Sign(ev.delta.y),0,pages-1);
            ev.Use();
        }
        if(ActiveGroup=="迎击")
        {
            for(int i=0;i<DefenceSections.Length;i++)
            {
                var section=DefenceSections[i];
                if(Button(490+i*103,144,98,30,$"{section} {DefenceLists[section].Length}",(defenceShortcut?"主线":stage.Section)==section)
                    && section!=(defenceShortcut?"主线":stage.Section)) ChooseDefence(section);
            }
            list=CurrentList;
            pages=(list.Length+StageSize-1)/StageSize;
        }
        else Text(496,149,395,$"关卡编号       {stage.Group}    /    共 {list.Length} 关",15,Soft);
        Text(921,149,304,"推荐战力        敌人         限时",15,Soft);
        for(int i=0;i<StageSize && stagePage*StageSize+i<list.Length;i++)
        {
            var s=list[stagePage*StageSize+i];
            int y=180+46*i;
            bool active=stage==s;
            if(Button(490,y,735,41,"",active)) stage=s;
            Text(501,y+10,106,s.Battle.ToString(),15,active?Mint:Soft);
            Text(610,y+9,305,s.Name,Math.Clamp(300/Math.Max(1,s.Name.Length),11,16),Ink);
            Text(923,y+10,98,s.Power>0?s.Power.ToString("N0"):"—",15,Ink);
            Text(1030,y+10,64,s.Enemies.ToString(),15,Soft);
            Text(1117,y+10,100,$"{s.Seconds/60:D2}:{s.Seconds%60:D2}",15,Soft);
        }
        Text(492,514,285,$"第 {stagePage+1} / {pages} 页",15,Soft);
        if(pages>5)
        {
            if(Button(616,507,80,35,"-5 页",enabled:stagePage>0))stagePage=Math.Max(0,stagePage-5);
            if(Button(704,507,80,35,"+5 页",enabled:stagePage+1<pages))stagePage=Math.Min(pages-1,stagePage+5);
        }
        if(Button(793,507,82,35,"首页",enabled:stagePage>0))stagePage=0;
        if(Button(880,507,82,35,"上一页",enabled:stagePage>0))stagePage--;
        if(Button(967,507,82,35,"下一页",enabled:stagePage+1<pages))stagePage++;
        if(Button(1054,507,82,35,"末页",enabled:stagePage+1<pages))stagePage=pages-1;
        if(Button(1141,507,82,35,"定位"))stagePage=Array.IndexOf(list,stage)/StageSize;
        Fill(490,551,733,1,Line);
        Text(492,559,730,$"已选   {stage.Battle}    {stage.Name}     /    场地 {stage.Dungeon}",16,Mint);
        Text(492,587,730,stage.Mode==111?"独立伤害试炼，目标 100 万 / 500 万。无深渊代码加成，不记录地图进度。":
            stage.StageType==2?"迎击战使用六道防线、初始防壁和防御设施。结算后按 F6 重新编队。":"切换分类会选中该分类第一关，翻页保留当前选择。",14,Soft);
    }
}
