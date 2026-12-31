using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BepInEx;
using UnityEngine;

namespace DotAbyssGacha;

// 仅限启动器的 -SmokeTest。只调用本插件的输入处理，不向窗口或其他场景发送按键。
internal sealed partial class GachaOverlay
{
    private string _smokePath;
    private GachaStateStore _shopStore;
    private bool _loadingShot;
    private int _beforeBox;
    private GachaBundleEntry[] _checkStands;
    private int _standIndex;
    private double _checkingAt;

    // 逐个验证布局，拒绝把备用竖图算成立绘成功。每次只保留一个额外测试包。
    private bool CheckedStands()
    {
        if (_standIndex==_checkStands.Length) return true;
        if (_checkingAt==0) _checkingAt=_watch.Elapsed.TotalSeconds;
        var entry=_checkStands[_standIndex];
        var root=_assets.Stand(entry);
        if (root==null)
        {
            if (_watch.Elapsed.TotalSeconds-_checkingAt>3) throw new TimeoutException("无法读取 "+entry.Name);
            return false;
        }
        var art=ReadStand(root);
        bool active=_active.ContainsKey(entry.CachedDataPath);
        if (!active) _assets.Release(entry);
        if (art==null || Math.Abs(art.Offset.x)+art.FaceSize.x*.5f>art.Size.x*.5f ||
            Math.Abs(art.Offset.y)+art.FaceSize.y*.5f>art.Size.y*.5f)
            throw new InvalidDataException("角色表情缺失或越界 "+entry.Name);
        File.AppendAllText(Path.Combine(_smokePath,"stand-checks.tsv"),
            $"{entry.Name}\t{art.Size.x}x{art.Size.y}\t{art.FaceSize.x}x{art.FaceSize.y}\t{art.Closed!=null}\n");
        ++_standIndex;
        _checkingAt=0;
        return false;
    }
    private readonly HashSet<string> _seen = new();
    private readonly Stopwatch _watch = new();
    private int _step,_videoFrames,_painted;
    private float _stepAt;
    private int _revealShot,_resultShot;
    private static readonly (float Age,string Name)[] RevealShots = {
        (.89f,"07-dark"),(1.45f,"07a-emblem"),(2.7f,"07b-upgrade"),
        (3.52f,"07b-gold"),(4.3f,"07c-reveal"),(5.09f,"07d-closeup"),(5.39f,"07e-wipe")
    };
    private static readonly (float Age,string Name)[] ResultShots = {
        (.30f,"08a-columns"),(.72f,"08b-cards"),(1.46f,"08c-loot")
    };
    private bool Sample((float Age,string Name)[] shots,ref int next)
    {
        if (next>=shots.Length) return false;
        var sample=shots[next];
        if (_view.Age>=sample.Age)
        {
            Shot(sample.Name);
            if (!File.Exists(Path.Combine(_smokePath,sample.Name+".png")))
                throw new IOException($"未生成测试截图 {sample.Name}");
            next++;
        }
        return true;
    }

    private string StartSmoke()
    {
        if (Environment.GetEnvironmentVariable("DOTABYSS_GACHA_SMOKE")!="1") return null;
        var folder=new DirectoryInfo(Path.Combine(Paths.GameRootPath,"..","Data","Build","GachaSmoke"));
        for(var d=folder; d!=null && d.Name!="DotAbyssGacha" && d.Name!="DotAbyssGachaline2";d=d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException("测试目录不能使用链接。");
        _smokePath=Path.Combine(folder.FullName,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_smokePath);
        _watch.Start();
        Application.runInBackground=true;
        return Path.Combine(_smokePath,"test.json");
    }
    private void SmokeTexture(GachaBundleEntry entry,Texture2D tex)
    {
        if(_seen.Add(entry.Name))
        {
            File.AppendAllText(Path.Combine(_smokePath,"images.tsv"),$"{tex.width}\t{tex.height}\t{entry.Name}\n");
        }
    }
    private void SmokePainted() => _painted++;

    private void Shot(string name)
    {
        _log.LogInfo($"GachaSmoke {name} frames={_painted} textures={_seen.Count} video={_videoFrames} age={_view.Age:F2}");
        Texture2D shot=null;
        try
        {
            shot=ScreenCapture.CaptureScreenshotAsTexture();
            if(shot==null) throw new IOException("Unity 返回空截图。");
            byte[] bytes=ImageConversion.EncodeToPNG(shot);
            File.WriteAllBytes(Path.Combine(_smokePath,name+".png"),bytes);
        }
        catch (Exception ex) { _log.LogWarning("GachaSmoke 截图失败 "+ex.Message); }
        finally { if (shot!=null) UnityEngine.Object.Destroy(shot); }
    }
    private void Click(int x,int y) { _view.Down(x,y); _view.Up(x,y); }
    private void CheckSheet(Sheet sheet,string name=null)
    {
        if (_view.Modal!=sheet) throw new InvalidDataException($"步骤 {_step}，预期 {sheet}，实际 {_view.Modal}");
        if (name!=null) Shot(name);
    }

    private void SmokeTick()
    {
        if (_step<0) return;
        if (_watch.Elapsed.TotalSeconds>78) throw new TimeoutException($"GachaSmoke 超时 {_step}, frames={_painted}, size={Screen.width}x{Screen.height}");
        float elapsed=Time.unscaledTime-_stepAt;
        if (_painted<3 || (elapsed<.55f && _step!=16)) return;
        switch (_step)
        {
            case 0:
                if (_watch.Elapsed.TotalSeconds<3 || (_seen.Count<10 && _watch.Elapsed.TotalSeconds<9)) return;
                Shot("01-home"); _view.Wheel(134,210,24); break;
            case 1: Click(194,171); break;
            case 2:
                if (_view.Pool.Id!=196) throw new Exception("选择卡池失败");
                Shot("02-pickup"); Click(1520,484); break;
            case 3: CheckSheet(Sheet.Character); _view.Back(); _view.Wheel(134,210,18); break;
            case 4: Click(200,205); break;
            case 5:
                if (_view.Pool.Id!=120) throw new Exception("返回常驻池失败");
                Click(166,918); break;
            case 6: Shot("03-choices"); break;
            case 7: Click(725,798); break;
            case 8: Click(1650,899); break;
            case 9:
                if (_view.Ui.Screen!=GachaScreen.Confirm) throw new Exception("确认框未打开");
                Shot("04-confirm"); break;
            case 10: Click(1011,795); break;
            case 11:
                if (!_loadingShot && _view.Age>.72f) { Shot("04b-loading"); _loadingShot=true; }
                if (_view.Age<2.3f) return;
                Shot("05-door"); break;
            case 12:
                if (_view.Ui.AnimationPhase!=GachaAnimationPhase.Emblem || _view.Age<.8f) return;
                Shot("06-emblems"); break;
            case 13: Click(1665,42); break;
            case 14:
                if (_view.Ui.AnimationPhase!=GachaAnimationPhase.Cards) return;
                if (Sample(RevealShots,ref _revealShot) || _view.Age<5.89f) return;
                Shot("07-ssr"); break;
            // 按完整登场页继续，实测逐张展开。后面的两组抽取另测右上角跳过。
            case 15: Click(895,708); break;
            case 16:
                if (_view.Ui.Screen!=GachaScreen.Result) throw new Exception("未到达结果页");
                if (Sample(ResultShots,ref _resultShot) || _view.Age<1.94f) return;
                var file=Path.Combine(_smokePath,"test.json");
                GachaState ReadState(string path) => new GachaStateStore(_log,path)
                    .Load(()=>throw new FileNotFoundException("抽卡测试存档缺失。",path));
                var settled=ReadState(file);
                GachaSmokeFixture.Verify(_view.Ui.Result,ReadState(file+".bak"),settled);
                _log.LogInfo($"GachaSmoke 混合结算已核对，重复积分 {settled.DuplicatePoints}，印章 {settled.AbyssSeals}");
                Shot("08-result"); break;
            case 17: Click(737,917); break;
            case 18:
                if (_view.Ui.Screen!=GachaScreen.Top || _view.State.GachaTickets!=278 ||
                    _view.State.GachaPoints!=360 || _view.State.TotalPulls!=10 || _seen.Count<25)
                    throw new Exception("测试状态或贴图加载不符合预期");
                Shot("09-back"); break;
            case 19:
                _shopStore=new GachaStateStore(_log,Path.Combine(_smokePath,"shop.json"));
                _beforeBox=_view.State.CharacterCopies.GetValueOrDefault("1300030");
                Click(93,642); break;
            case 20: CheckSheet(Sheet.Shop,"10-shop"); Click(1258,427); break;
            case 21: CheckSheet(Sheet.Buy,"11-buy"); Click(1031,798); break;
            case 22: CheckSheet(Sheet.Shop); Click(464,166); break;
            case 23: CheckSheet(Sheet.Goods,"12-items"); Click(1251,260); break;
            case 24: CheckSheet(Sheet.Box,"13-box"); Click(1222,359); break;
            case 25: CheckSheet(Sheet.Redeem,"14-choose"); Click(1031,798); break;
            case 26:
                CheckSheet(Sheet.Inventory,"15-stock");
                var saved=_shopStore.Load(()=>throw new FileNotFoundException("缺少兑换测试存档"));
                if (saved.TotalPulls!=10 || saved.GachaTickets!=278 || saved.GachaPoints!=160 ||
                    saved.CharacterCopies["1300030"]!=_beforeBox+1 || saved.History.Count!=1 ||
                    GachaMileage.Owned(saved,GachaExchange.BoxId)!=0 || saved.ExchangeUses[102].Count!=1)
                    throw new InvalidDataException("兑换或开箱出现结算偏差");
                Click(1400,162); _view.Wheel(134,210,24); break;
            case 27: Click(202,175); break;
            case 28: Click(815,906); break;
            case 29: CheckSheet(Sheet.Milestones,"16-mileage"); Click(1160,797); break;
            case 30: CheckSheet(Sheet.Milestones,"17-mileage-end"); Click(1400,162); break;
            case 31: Click(1520,484); break;
            case 32: CheckSheet(Sheet.Character,"18-skill"); Click(1110,785); break;
            case 33: CheckSheet(Sheet.Character,"19-profile"); Click(1400,162); break;
            case 34: Click(88,647); break;
            case 35: CheckSheet(Sheet.Shop,"20-up"); Click(1400,162); break;
            case 36: _view.Wheel(134,210,12); break;
            case 37: Click(204,176); break;
            case 38:
                if (_view.Pool.Id!=192) throw new InvalidDataException("双人 UP 切换失败");
                Shot("21-double"); Click(1520,484); break;
            case 39: CheckSheet(Sheet.Character,"22-double-a"); Click(1085,697); break;
            case 40: CheckSheet(Sheet.Character,"23-double-b"); Click(1400,162); break;
            case 41: Click(95,645); break;
            case 42: CheckSheet(Sheet.Shop,"24-double-shop"); Click(1400,162); break;
            case 43:
                _shopStore=new GachaStateStore(_log,Path.Combine(_smokePath,"pickup.json"));
                _view.Wheel(134,210,-12); break;
            case 44: Click(199,168); break;
            case 45:
                if (_view.Pool.Id!=196) throw new InvalidDataException("半价池切换失败");
                Click(1622,918); break;
            case 46: Click(1015,797); break;
            case 47:
                if (!_view.Door || _view.State.TotalPulls!=20 || _view.State.PaidGems!=1500)
                    throw new InvalidDataException("半价池结算失败");
                if (_view.Age<5.1f) return;
                Shot("25-discount-door"); Click(1668,38); break;
            case 48:
                if (_view.Ui.Screen==GachaScreen.Animation) Click(1668,38);
                break;
            case 49:
                if (_view.Ui.Screen!=GachaScreen.Result) throw new InvalidDataException("半价池跳过演出失败");
                Click(724,923); break;
            case 50: Shot("26-discount-used"); Click(191,295); break;
            case 51:
                if (_view.Pool.Id!=195) throw new InvalidDataException("同组通常池切换失败");
                Click(1626,914); break;
            case 52: Shot("27-gems"); Click(1015,797); break;
            case 53:
                if (!_view.Door || _view.State.TotalPulls!=30) throw new InvalidDataException("常规 UP 抽卡失败");
                Click(1668,38); break;
            case 54:
                if (_view.Ui.Screen==GachaScreen.Animation) Click(1668,38);
                break;
            case 55:
                var last=_shopStore.Load(()=>throw new FileNotFoundException("缺少特典测试存档"));
                if (_view.Ui.Screen!=GachaScreen.Result || last.FreeGems!=8730 || last.PaidGems!=1500 ||
                    GachaMileage.Total(last,195)!=20 || last.GetPoints(2)!=20 || last.GachaPoints!=160 ||
                    GachaMileage.Owned(last,41002)!=1 || _view.Ui.Result.MileageRewards.Count!=1)
                    throw new InvalidDataException("两池合计 20 抽特典结算失败");
                Shot("28-milestone-result"); Click(735,923); break;
            case 56: Click(796,912); break;
            case 57: CheckSheet(Sheet.Milestones,"29-milestone-earned"); Click(1400,157); break;
            default:
                CheckSheet(Sheet.None);
                if (_symbols.Count!=18) throw new InvalidDataException("原生稀有度或阵营图标不全。");
                if (!CheckedStands()) return;
                _log.LogInfo($"GachaSmoke 立绘 {_standIndex} 人逐一读取通过。");
                var result=$"PASS images={_seen.Count} videoFrames={_videoFrames} tickets=278 points=360";
                File.WriteAllText(Path.Combine(_smokePath,"result.txt"),result);
                _log.LogInfo("GachaSmoke "+result);
                _step=-1;
                Application.Quit(0);
                return;
        }
        ++_step; _stepAt=Time.unscaledTime; _painted=0;
    }
}
