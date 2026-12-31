using System;
using System.Linq;
using System.Collections.Generic;
using Absf.Cri;
using HarmonyLib;
using Project;
using System.IO;
using CT=Il2CppSystem.Threading.CancellationToken;
using Task=Cysharp.Threading.Tasks.UniTask;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay
{
    private CriSoundManager _cri;
    private string[] _sounds;
    private Task[] _loads;
    private int _nextSound;
    private const int Se=(int)Absf.SoundCategory.Se;

    private void StartSounds()
    {
        // 独立模式没有登录后的音效预载。只选游戏清单中抽卡演出使用的音效。
        var sound=Absf.Engine.Get<OutgameSound>();
        _cri=sound._criSoundManager ?? Absf.Engine.Get<CriSoundManager>();
        if (sound._criSoundManager==null) sound.Initialize(_cri);
        _sounds=OutgameSound.PreloadSeCueSheetNames
            .Where(x=>x?.IndexOf("/gacha/",StringComparison.OrdinalIgnoreCase)>=0).Distinct().ToArray();
        if (_sounds.Length==0) throw new InvalidDataException("原生清单缺少抽卡音效");
        _loads=_sounds.Where(x=>!_cri.IsSoundLoaded(Se,x)).Select(x=>_cri.LoadSoundAsync(Se,x,CT.None)).ToArray();
        Trace($"SE preload={_loads.Length} total={_sounds.Length}");
        if (_auto) SoundLog.Start();
    }

    private bool TickSounds()
    {
        while (_nextSound<_loads.Length)
        {
            var awaiter=_loads[_nextSound].GetAwaiter();
            if (!awaiter.IsCompleted) return false;
            _nextSound++;
            try { awaiter.GetResult(); }
            catch(Exception ex) { Trace("SE load error "+ex.Message); }
        }
        var missing=_sounds.Where(x=>!_cri.IsSoundLoaded(Se,x)).ToArray();
        Trace($"SE ready={_sounds.Length-missing.Length}/{_sounds.Length}");
        if (missing.Length!=0)
        {
            Trace("SE missing "+string.Join(", ",missing));
            if (_auto) throw new IOException("抽卡音效有缺失");
        }
        return true;
    }
}

// 仅在自动自检记录现有播放句柄，不修改事件或重复触发声音。
[HarmonyPatch(typeof(OutgameSound),nameof(OutgameSound.PlaySe))]
internal static class SoundLog
{
    private static readonly Dictionary<ICriSoundPlayback,string> Pending=new();
    private static readonly HashSet<string> Played=new();
    private static Harmony _harmony;
    internal static void Start()
    {
        _harmony=new Harmony("dotabyss.gacha.test.sound");
        _harmony.CreateClassProcessor(typeof(SoundLog)).Patch();
    }
    internal static void Stop()
    {
        _harmony?.UnpatchSelf();
        Pending.Clear();
        Played.Clear();
    }
    [HarmonyPostfix]
    private static void Postfix(string __0,ICriSoundPlayback __result)
    {
        if (__result!=null && __0?.IndexOf("/gacha/",StringComparison.OrdinalIgnoreCase)>=0)
            Pending[__result]=Path.GetFileNameWithoutExtension(__0);
    }

    internal static void Tick()
    {
        if (Pending.Count==0) return;
        foreach (var pair in Pending.ToArray())
        {
            var status=pair.Key.GetStatus();
            if (status==CriWare.CriAtomExPlayback.Status.Prep) continue;
            if (status==CriWare.CriAtomExPlayback.Status.Playing) Played.Add(pair.Value);
            StoryViewer.Plugin.Logger.LogInfo($"[SE] {pair.Value} {status}");
            Pending.Remove(pair.Key);
        }
    }
    internal static string Report()
    {
        if (!Played.Contains("door_open") || !Played.Contains("result_thumbnail_place") ||
            !Played.Any(x=>x.StartsWith("emblem_appear_")))
            throw new InvalidOperationException("缺少开门、徽章或结果页音效的播放记录");
        return string.Join(", ",Played.OrderBy(x=>x));
    }
}

