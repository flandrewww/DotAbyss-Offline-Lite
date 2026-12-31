using UnityEngine;

namespace BattlePractice;

internal sealed partial class PracticePanel
{
    private static readonly string[] GrowthLabels={"炎上","冻结","石化","麻痹","魅了","丧失","生命","攻击","防御","会心率","充能"};
    private static readonly int[] Steps={-10,-1,1,10};

    private void DrawGrowth()
    {
        var a=team[slot];
        Fill(470,88,777,532,Panel);
        Portrait(490,103,58,a);
        Text(564,101,357,$"{a.Name}    Lv.{a.Level}",19,Ink);
        Text(564,134,370,StatLine(a),14,Mint);
        if(Button(946,111,130,40,"觉醒强化",detail==Detail.Resist)) detail=Detail.Resist;
        if(Button(1085,111,137,40,"绊强化",detail==Detail.Bond)) detail=Detail.Bond;
        bool bond=detail==Detail.Bond;
        int cap=bond?Catalog.MaxBond:Catalog.MaxResist;
        for(int i=0;i<(bond?4:6);i++)
        {
            int row=bond?i+6:i;
            int y=177+i*(bond?83:55);
            int h=bond?74:49;
            int lv=a.Growth.Level(row);
            string title=GrowthLabels[row==9 && a.Pickaxe?10:row];
            int delta=bond?a.Bond(i):a.Growth.Resist(row);
            string gain=(!bond || row==9)?$"+{delta/10f:0.#}%":$"+{delta:N0}";
            Fill(490,y,732,h,Ground);
            int mid=y+(h-36)/2;
            Text(503,mid+6,70,title,16,Ink);
            Text(580,mid+6,100,$"Lv.{lv} / {cap}",15,Soft);
            Text(682,mid+6,84,gain,16,lv>0?Mint:Soft);
            Fill(503,y+h-6,248,2,Line);
            if(lv>0) Fill(503,y+h-6,248*lv/cap,2,Mint);
            if(Button(768,mid,60,36,"清零",enabled:lv>0)) SetGrowth(row,0);
            for(int j=0;j<4;j++)
            {
                if(bond && (j==0 || j==3)) continue;
                int step=Steps[j];
                int x=bond?834+(j-1)*110:834+j*55;
                if(Button(x,mid,bond?104:50,36,step>0?"+"+step:step.ToString(),enabled:step>0?lv<cap:lv>0))
                    SetGrowth(row,lv+step);
            }
            if(Button(1054,mid,60,36,"最高",enabled:lv<cap)) SetGrowth(row,cap);
            if(Button(1120,mid,94,36,"同步同项")) SetGrowth(row,lv,true);
        }
        Text(491,515,735,bond?"同步同项仅影响相同属性。普通角色强化会心率，镐角色强化充能效率。":
            "六项异常耐性独立强化，每级增加 0.5%，最高 50%。同步同项可应用到全队。",15,Soft);
        if(Button(490,557,168,42,"本位重置")) SetGrowthPage(bond,false);
        if(Button(667,557,168,42,"本位最高")) SetGrowthPage(bond,true);
        if(Button(878,557,168,42,"全队重置")) SetGrowthPage(bond,false,true);
        if(Button(1055,557,167,42,"全队最高",false,true)) SetGrowthPage(bond,true,true);
    }
}
