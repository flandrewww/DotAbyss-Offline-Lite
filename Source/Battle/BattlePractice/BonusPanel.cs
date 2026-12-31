using System;
using System.Linq;
namespace BattlePractice;

internal sealed partial class PracticePanel
{
    private enum BonusTab { Facilities, Assist, Resist, Details }
    private BonusTab bonusTab;
    private static readonly string[] BonusTabs={"设施加成","辅助加成","辅助耐性","属性明细"};
    private static readonly string[] AssistNames={"关闭","自动估算","手动指定"};
    private static readonly string[] BasicNames={"生命","攻击","防御"};
    private static readonly int[] ForgeSteps={-10,-1,1,10};
    private static readonly int[] AssistSteps={-1000,-100,-10,-1,1,10,100,1000};
    private void DrawBonuses()
    {
        Fill(470,88,777,532,Panel);
        for(int i=0;i<BonusTabs.Length;i++)
            if(Button(490+143*i,103,135,38,BonusTabs[i],(int)bonusTab==i)) bonusTab=(BonusTab)i;
        if(Button(1075,103,148,38,"返回编队  Esc")) detail=Detail.None;
        if(!CanStart) {Text(490,175,721,"正在准备战斗数据…",18,Soft);return;}
        if(bonusTab==BonusTab.Facilities) DrawFacilities();
        else if(bonusTab==BonusTab.Details) DrawBreakdown();
        else DrawAssist(bonusTab==BonusTab.Resist);
        Fill(490,518,733,1,Line);
        var a=team[slot];
        if(a==null) {Text(490,551,710,"选择左侧已上阵队员，查看最终属性。",16,Soft);return;}
        Portrait(490,537,58,a);
        Text(560,535,205,a.Name+"  Lv."+a.Level,16,Ink);
        Text(770,535,454,StatLine(a),16,Mint);
        Text(560,570,661,ExtraStats(a)+"    充能 "+Percent(a.ChargeEfficiency),16,Soft);
    }

    private void DrawFacilities()
    {
        var f=bonuses.Buildings;
        Text(490,166,249,"司令本部",20,Ink);
        for(int j=0;j<=3;j++)
            if(Button(704+j*130,160,124,39,j==0?"未启用":$"Lv.{j}  {BasicNames[j-1]}",f.Hq==j))
                ChangeBonus(bonuses with {Buildings=f.Change(-1,j)});
        Text(490,210,728,"依次解锁生命、攻击、防御各 +5%，已解锁的加成保留。",15,Soft);
        Text(490,251,323,"锻冶屋    /    每级 +0.2%",18,Ink);
        Text(1051,254,168,"设施合计",15,Mint);
        for(int r=0;r<3;r++)
        {
            int y=282+r*53,lv=f.Forge(r);
            Fill(490,y,733,46,Ground);
            Text(502,y+12,61,BasicNames[r],16,Ink);
            Text(570,y+12,110,$"Lv.{lv} / 40",16,Soft);
            if(Button(682,y+5,63,36,"清零",enabled:lv>0)) ChangeBonus(bonuses with {Buildings=f.Change(r,0)});
            for(int j=0;j<4;j++)
            {
                int step=ForgeSteps[j];
                if(Button(751+j*56,y+5,51,36,step>0?"+"+step:step.ToString(),enabled:step>0?lv<Catalog.ForgeMax:lv>0))
                    ChangeBonus(bonuses with {Buildings=f.Change(r,lv+step)});
            }
            if(Button(976,y+5,62,36,"最高",enabled:lv<Catalog.ForgeMax)) ChangeBonus(bonuses with {Buildings=f.Change(r,Catalog.ForgeMax)});
            Text(1053,y+10,165,"+"+Percent(f.Rate(r)),17,Mint);
        }
        Text(490,468,399,"基础值与绊加成合计后乘算，再加辅助。",16,Soft);
        if(Button(909,456,144,42,"关闭全部设施")) ChangeBonus(bonuses with {Buildings=default});
        if(Button(1064,456,159,42,"全部设施最高",false,true)) ChangeBonus(bonuses with {Buildings=Facilities.Full});
    }

    private void DrawAssist(bool resists)
    {
        Text(490,163,270,$"辅助加成    /    镐 {team.Skip(7).Count(a=>a!=null)} 人",19,Ink);
        for(int i=0;i<3;i++)
            if(Button(806+i*141,157,135,37,AssistNames[i],(int)bonuses.Mode==i))
                ChangeBonus(bonuses with {Mode=(AssistMode)i});
        bool manual=bonuses.Mode==AssistMode.Manual;
        string info=manual?"手动值替代估算值，未上阵镐角色时仍生效。两页共用同一模式。":
            bonuses.Mode==AssistMode.Off?"已关闭生命、攻击、防御和耐性的辅助加成。":"按镐角色设施后属性及觉醒耐性之和的 10% 估算，向下取整。";
        Text(490,203,730,info,15,Soft);
        for(int i=0;i<(resists?6:3);i++)
        {
            int r=resists?i+3:i, y=236+i*(resists?44:66), val=Assist(null,r,AssistSource);
            Fill(490,y,733,40,Ground);
            Text(502,y+9,74,resists?GrowthLabels[i]:BasicNames[i],16,Ink);
            Text(574,y+9,100,"+"+(resists?Percent(val):val.ToString("N0")),16,Mint);
            if(!manual)
            {
                int x=692;
                for(int n=7;n<10;n++)
                {
                    var a=team[n];
                    Text(x,y+10,169,$"{n+1:00}   "+(a==null?"空位":resists?Percent(AssistSource(a,r)):AssistSource(a,r).ToString("N0")),14,Soft);
                    x+=173;
                }
                continue;
            }
            for(int j=0;j<8;j++)
            {
                int step=AssistSteps[j];
                if(Button(676+68*j,y+3,64,34,(step>0?"+":"")+step,enabled:step>0?val<(resists?1000:99999):val>0))
                    ChangeBonus(bonuses.SetManual(r,val+step));
            }
        }
        if(!resists)
        {
            Text(490,447,376,manual?"单位为最终附加值，耐性在下一页调整。":"右侧列出 08 – 10 号位各自的属性。",15,Soft);
            if(Button(894,438,151,39,"复制估算值"))
            {
                var next=bonuses with {Mode=AssistMode.Manual};
                for(int i=0;i<9;i++)
                    next=next.SetManual(i,Estimate(i,AssistSource));
                ChangeBonus(next);
            }
            if(Button(1055,438,168,39,"清空手动数值"))
                ChangeBonus(bonuses with {Manual=new int[9]});
        }
        else if(manual) Text(490,493,731,"调整单位为千分之一，+1 对应 +0.1%。最终耐性最高 100%。",14,Soft);
    }

    private void DrawBreakdown()
    {
        var a=team[slot];
        if(a==null) return;
        var b=BaseStats(a);
        Text(490,165,726,$"{a.Name}   /   出战属性     ·     辅助  {(a.Pickaxe?"不适用":AssistNames[(int)bonuses.Mode])}",18,Ink);
        string[] columns={"属性","基础","绊强化","设施","设施后","辅助","最终"};
        for(int i=0;i<columns.Length;i++) Text(502+i*104,211,100,columns[i],15,Soft);
        for(int r=0;r<3;r++)
        {
            int y=245+r*57;
            Fill(490,y,733,50,Ground);
            string[] cells={BasicNames[r],(r==0?b.Hp:r==1?b.Attack:b.Defence).ToString("N0"),"+"+a.Bond(r),
                "+"+Percent(bonuses.Buildings.Rate(r)),BeforeAssist(a,r).ToString("N0"),"+"+Assist(a,r,AssistSource),Total(a,r).ToString("N0")};
            for(int i=0;i<cells.Length;i++) Text(502+i*104,y+14,98,cells[i],16,i==6?Mint:Ink);
        }
        Text(490,426,722,"最终耐性    /    含辅助",16,Soft);
        for(int r=0;r<6;r++) Text(490+r*123,461,122,GrowthLabels[r]+" "+Percent(Resistance(a,r)),15,Mint);
    }
}
