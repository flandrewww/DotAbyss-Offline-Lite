namespace BattlePractice;

internal sealed partial class PracticePanel
{
    private static readonly string[] Difficulties={"","Normal","Hard","Very Hard"};
    private static readonly string[] Layers={"","砂暴","冰河","火山","暗","废墟","光","炼狱","遗迹","虚像"};
    private static readonly string[] Numerals={"","一","二","三","四","五","六","七","八","九"};

    private void DrawMainStory()
    {
        for(int d=1;d<=3;d++)
            if(Button(490+112*(d-1),150,105,35,Difficulties[d],stage.Difficulty==d) && stage.Difficulty!=d)
                ChooseLayer(d,stage.Layer);
        Text(855,154,363,$"第{Numerals[stage.Layer]}阶层     /     {Layers[stage.Layer]}的阶层",19,Mint);
        for(int n=1;n<=9;n++)
            if(Button(490+82*(n-1),197,75,35,$"{n} 层",stage.Layer==n) && n!=stage.Layer)
                ChooseLayer(stage.Difficulty,n);
        var areas=Surveys[(stage.Difficulty,stage.Layer)];
        Text(491,246,204,$"探索区域    {areas.Length}",15,Soft);
        Text(727,246,94,"编号",15,Soft);
        Text(786,246,54,"类型",15,Soft);
        Text(842,246,270,"区域内战斗",15,Soft);
        Text(1128,246,92,"推荐战力",15,Soft);
        for(int i=0;i<areas.Length;i++)
        {
            var a=areas[i];
            int y=277+51*i;
            if(Button(490,y,211,45,"",stage.Area==a.Area)) stage=a;
            Text(501,y+11,46,$"{a.Layer}-{a.Area}",16,stage.Area==a.Area?Mint:Soft);
            Text(551,y+11,148,a.AreaName,16,stage.Area==a.Area?Mint:Ink);
        }
        var missions=Missions[(stage.Difficulty,stage.Layer,stage.Area)];
        for(int i=0;i<missions.Length;i++)
        {
            var m=missions[i];
            bool active=stage==m;
            int y=277+i*43;
            if(Button(717,y,506,39,"",active)) stage=m;
            Text(727,y+8,58,m.Battle.ToString(),15,active?Mint:Soft);
            Text(786,y+8,54,m.Section,15,m.Section=="探索"?Mint:Amber);
            Text(842,y+8,278,m.Survey?m.AreaName+" · 调查":m.Name,15,Ink);
            Text(1128,y+8,92,m.Power.ToString("N0"),15,Soft);
        }
        Fill(490,544,733,1,Line);
        Text(492,553,730,$"{Difficulties[stage.Difficulty]}    {stage.Layer}-{stage.Area}   {stage.AreaName}     /     {stage.Section}  {stage.Battle}      敌人 {stage.Enemies}      限时 {stage.Seconds/60:D2}:{stage.Seconds%60:D2}",16,Mint);
        Text(492,584,730,$"原名   {stage.Name}     /     场地 {stage.Dungeon}",14,Soft);
    }
}
