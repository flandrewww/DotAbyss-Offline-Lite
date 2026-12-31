using System;
using System.Collections.Generic;

namespace DotAbyssGacha;

internal sealed partial class GachaView
{
    private static string Role(int position) => position switch
    {
        1=>"フロント", 2=>"バック", _=>"フロント・バック"
    };

    private void PickupInfo()
    {
        var id=Pool.Pickup[_focus].ToString();
        var spec=_people[id];
        var profile=_map.Profiles[id];
        var art=new GachaRect(1468,441,107,85);
        if (!_c.Art("preview",art))
        {
            Fill(art,Violet,.8f);
            Text(art,"▶",35);
        }
        Text(new(1476,515,94,39),"1/2",27,Ink);
        Text(new(1474,513,94,39),"1/2",24);
        Hit(new(1465,439,115,121),Tap.Skill,_focus);
        Pressed(art,Tap.Skill,_focus);
        Bevel(new(43,905,386,61),0xCCAC50,6);
        Bevel(new(46,908,380,55),Violet,4);
        for(int i=0;i<Pool.Pickup.Length;i++)
        {
            bool single=Pool.Pickup.Length==1;
            float x=single?75:53+i*96;
            var target=new GachaRect(single?61:x,762,single?155:91,191);
            if (Pool.Pickup[i]!=1300069 || !_c.Art("chibi69",new(61,762,155,191)))
            {
                // 无小人图的角色保留头像。深底与边框把选中项和主图分开。
                var tile=single?new GachaRect(x,820,121,121):new GachaRect(x,851,89,89);
                int edge=i==_focus?0xFFDD66:0xB699CB;
                Bevel(tile,edge);
                Bevel(tile.Inset(3),0x32193E);
                Icon(tile.Inset(4),"face_"+Pool.Pickup[i]);
                if (!single && i==_focus) _c.Art("fxDiamond",new(x+35,833,19,19),edge);
                target=tile.Inset(-3);
            }
            Hit(target,Tap.Character,i);
            Pressed(target,Tap.Character,i);
        }
        Button(new(247,897,161,48),"キャラ詳細",Tap.Character,size:21,index:_focus);
        if (!_c.Art("pickupSSR",new(534,671,146,116))) Text(new(534,673,146,107),"SSR",43,GoldColor);
        if (!Icon(new(620,632,530,194),"name_"+id))
            Text(new(668,686,408,91),spec.Name,44,0xDBFCFF);
        Text(new(561,664,365,38),profile.Title,23,Ink);
        Text(new(559,661,365,38),profile.Title,21);
        if (id!="1300069" || !_c.Art("role69",new(534,767,420,77)))
        {
            int tone=spec.Position==1?0xF34D88:0x8ADAFE;
            Fill(new(566,786,365,32),tone);
            _c.Art("fxDiamond",new(915,786,32,32),tone);
            _c.Art("fxDiamond",new(535,766,72,72),0x321634);
            _c.Art("elem"+spec.Element,new(547,778,48,48));
            _c.Art("fxDiamond",new(605,767,70,70),0x321634);
            _c.Art("weapon"+spec.Weapon,new(611,773,58,58));
            Text(new(683,784,247,36),Role(spec.Position),21,Ink);
        }
        if (Pool.Pickup.Length>1)
        {
            // 头像旁切换。原来在角色名末端的按钮会盖住双人池的立绘和徽记。
            Button(new(249,830,156,47),"次のキャラ ▶",Tap.Character,size:19,index:(_focus+1)%Pool.Pickup.Length);
        }
    }

    // 单人卡池的参考截图也显示 1/2。本地先分为角色和技能两页，保留原始预览时间字段。
    private void Character()
    {
        var preview=Pool.Previews[_focus];
        string id=preview.CharacterId.ToString();
        var spec=_people[id];
        var profile=_map.Profiles[id];
        Panel(_skill?"スキル紹介    2/2":"キャラ詳細    1/2");
        var art=new GachaRect(372,227,455,589);
        Fill(art,0x231B3B);
        _c.Glow(art,0xFD9F39,.78f);
        _c.Art("fxRays",art,GoldColor,.25f);
        if (!Icon(art,"stand_"+id)) _c.Image(art,_map.Portraits[id],1,false);
        Border(art,0xD1AD62,3);
        Text(new(842,232,553,44),profile.Title,22,0xF2DBFC);
        Text(new(848,279,539,72),"SSR    "+spec.Name,33,GoldColor);
        _c.Art("elem"+spec.Element,new(943,359,48,48));
        _c.Art("weapon"+spec.Weapon,new(1015,352,62,62));
        Text(new(1090,354,240,58),Role(spec.Position),24);
        Fill(new(856,428,529,2),0x896880);
        _c.Art("fxDiamond",new(1113,422,14,14),0xF6DB95);
        if (_skill)
        {
            Bevel(new(855,457,533,59),0x292342);
            Text(new(846,451,550,71),preview.Skill,27,Green);
            int i=0;
            foreach (string line in preview.Description.Split('\n'))
                Text(new(841,539+49*i++,556,47),line.Trim(),20);
        }
        else
        {
            Text(new(858,461,526,76),$"獲得数    {State.CharacterCopies.GetValueOrDefault(id)}",26);
            Text(new(858,545,526,76),$"純真結晶    {State.ConvertedItems.GetValueOrDefault("crystal:"+id)}",26);
        }
        if (Pool.Previews.Length>1)
        {
            int next=(_focus+1)%Pool.Previews.Length;
            Button(new(866,674,501,56),_people[Pool.Previews[next].CharacterId.ToString()].Name+" へ   ▶",
                _skill?Tap.Skill:Tap.Character,index:next);
        }
        Button(new(866,757,501,55),_skill?"キャラ詳細   1/2":"スキル紹介   2/2",_skill?Tap.Character:Tap.Skill,true,index:_focus);
    }
}
