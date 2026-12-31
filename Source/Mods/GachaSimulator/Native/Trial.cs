using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using Absf.Master.Default;
using BepInEx;
using Project.Master;
using Project.Master.NoaMessagePack;
using Project.Gacha;
using Project.Api;
using StoryViewer;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.UI;
using Project.Gacha.BarEffect;
using Project.Gacha.UnionEffect;
using Project.Gacha.Reward;
using CT = Il2CppSystem.Threading.CancellationToken;
using Task = Cysharp.Threading.Tasks.UniTask;
using Object = UnityEngine.Object;

namespace DotAbyssGacha;

internal sealed partial class GachaOverlay
{
    private string _run;
    private bool _auto, _trialHidden=true, _ended;
    private readonly Stopwatch _clock=new();
    // 0–5、12 准备资源，6 待机/自制页面，11 确认过渡，7–10 原生播放和结果。
    private int _stage, _frames, _rows;
    private string _scene;
    private int _loadingFrames, _loadingAtStart, _round;
    private bool _systemDialog;
    private Task _task;
    private MasterDataStore _master;
    private DefaultMasterLoader<MFirstDownload> _loader;
    private GachaState _before;
    private GameObject _root;
    private AsyncOperationHandle<SceneInstance> _stageScene;
    private Transform _template;
    private Image _floor;
    private Animator _backdrop;
    private GameObject _page;
    private bool _skipped;
    private bool _testSkip;
    private float _nextSample;
    private float _nextGlow;
    private int _litCards, _dimmedCards, _sparklingCards;
    private const string SceneKey="Assets/Project/LazyAssets/Scenes/Gacha.unity";
    private BarEffectView _tavern;
    private UnionEffectView _emblems;
    private GachaRewardModel _model;
    private int _checkedStage;
    private float _started;
    private float _nextInspect, _prizeAt;
    private string _popups;
    private int _prizes;
    private IntPtr _lastPrize;
    private AsyncOperationHandle<GameObject> _bar, _union;
    private AsyncOperationHandle<GameObject> _reward;
    private GachaRewardView _rewardView;
    private string _action;
    private GachaPullResult _current;
    private const string RewardKey="e49f4500c6d9cf244afe4aca2567fd89";
    private const string AnimationKey="7e2d01a738cf31945b2817ca4d27da49";
    private const string UnionKey="0b1450e355cc517408ff887a776e62cf";

    private string TrialPath()
    {
        var token=Environment.GetEnvironmentVariable("DOTABYSS_GACHA_TRIAL")?.Split('-');
        if (token?.Length!=2 || token[0] is not ("play" or "test" or "preview") || !Guid.TryParseExact(token[1],"N",out _))
            throw new InvalidDataException("原生抽卡启动标记无效");
        _auto=token[0]=="test";
        var session=Environment.GetEnvironmentVariable("DOTABYSS_LITE_SESSION");
        if (session!=null && session!=token[1]) throw new InvalidDataException("抽卡运行编号不符");
        var root=session==null ? Directory.GetParent(Paths.GameRootPath).FullName : Paths.BepInExRootPath;
        _run=session==null ? Path.Combine(root,"Data","Build","GachaNative",token[1]) :
            Path.Combine(root,"trial",token[1]);
        var dir=new DirectoryInfo(_run);
        if (!dir.Exists || dir.GetFiles("*.json*").Length!=0) throw new IOException("需要新建独立试验目录");
        for (var d=dir; d!=null && d.FullName!=root; d=d.Parent)
            if ((d.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException("试验目录不支持链接");
        Application.runInBackground=true;
        _clock.Start();
        Trace("原生抽卡 "+token[0]);
        // 仅管理器的正常启动复用独立抽卡档。自检和预览仍在各自的运行目录新建临时档。
        return token[0]=="play" ? null : Path.Combine(_run,"test.json");
    }
    private void Trace(string text)
    {
        string line=$"{_clock.Elapsed.TotalSeconds:F2} [{_stage}] {text}";
        _log.LogInfo("[原生抽卡] "+line);
        File.AppendAllText(Path.Combine(_run,"trace.log"),line+Environment.NewLine);
    }
    private void EndTrial(string message)
    {
        if (_ended) return;
        _ended=true;
        Trace(message);
        File.WriteAllText(Path.Combine(_run,"result.txt"),message);
        if (Project.QuitGameManager.Instance!=null) Project.QuitGameManager.Instance._quitConfirmed=true;
        Application.Quit(0);
    }
    private void StopTrial()
    {
        if (_root!=null) Object.Destroy(_root);
        if (_auto) SoundLog.Stop();
        StoryViewer.Plugin.Stop();
    }
    private void HideTrial()
    {
        _trialHidden=true;
        if (_shield!=null) { _shield.SetActive(false); Object.Destroy(_shield); _shield=null; }
    }
    private bool TrialTick()
    {
        if (_ended) return true;
        try
        {
            if (_auto) SoundLog.Tick();
            if (_auto && _clock.Elapsed.TotalSeconds>99) throw new TimeoutException($"阶段 {_stage}");
            if (Project.QuitGameManager.Instance!=null && Project.QuitGameManager.Instance._isShowPopup)
            {
                HideTrial();
                _systemDialog=true;
                _nextInspect=0;
                return true;
            }
            var scene=SceneManager.GetActiveScene().name;
            if (_scene!=scene) { _scene=scene; Trace("scene="+scene); }
            if (Time.unscaledTime>=_nextInspect) InspectPopups();
            if (_auto && _stage==10 && Time.unscaledTime>=_nextGlow && Time.unscaledTime-_started<=1.5f)
                SampleGlow();
            if (_auto && _stage is 7 or 8 or 9 or 10 && Time.unscaledTime>=_nextSample)
                SampleLight();
            if (_auto && _stage is 7 or 8 or 9 && _checkedStage!=_stage && Time.unscaledTime-_started>1.45f)
            {
                _checkedStage=_stage;
                AuditPresentation();
            }
            switch (_stage)
            {
                case 0:
                    if (scene!="Title" || Time.realtimeSinceStartup<3.8f) return true;
                    AssetBootstrap.Want("抽卡试验");
                    StartMaster();
                    _stage=1;
                    break;
                case 1:
                    AssetBootstrap.Tick();
                    if (!Done()) break;
                    ApplyRows();
                    _stage=2;
                    break;
                case 2:
                    AssetBootstrap.Tick();
                    if (AssetBootstrap.Failed) throw new IOException("资源目录未就绪");
                    if (!AssetBootstrap.Done) break;
                    Trace("catalog ready");
                    _task=Absf.Engine.Get<Project.TextDataStore>().Absf_IEngineBoot_OnBootAsync(CT.None);
                    _stage=3;
                    break;
                case 3:
                    if (!Done()) break;
                    _task=Absf.Engine.Get<Project.TextDataStore>().Absf_IEngineDataInitialized_OnDataInitializedAsync(CT.None);
                    _stage=4;
                    break;
                case 4:
                    if (!Done()) break;
                    Trace("text ready");
                    StartSounds();
                    _stage=12;
                    break;
                case 12:
                    if (!TickSounds()) break;
                    _bar=Addressables.LoadAssetAsync<GameObject>(AnimationKey);
                    _union=Addressables.LoadAssetAsync<GameObject>(UnionKey);
                    _reward=Addressables.LoadAssetAsync<GameObject>(RewardKey);
                    _stageScene=Addressables.LoadSceneAsync(SceneKey,LoadSceneMode.Additive,true,100);
                    _stage=5;
                    break;
                case 5:
                    if (!_stageScene.IsDone) break;
                    if (_template==null) PrepareBackdrop();
                    if (!_bar.IsDone || !_union.IsDone || !_reward.IsDone) break;
                    Trace($"prefabs {_bar.Status} {_bar.Result?.name} {_bar.OperationException} / {_union.Status} {_union.Result?.name} {_union.OperationException}");
                    if (_bar.Result==null || _union.Result==null || _reward.Result==null) throw new IOException("演出资源加载失败");
                    _trialHidden=false;
                    Trace($"standby F8 loadingFrames={_loadingFrames}");
                    File.WriteAllText(Path.Combine(_run,"ready.txt"),$"原生抽卡已就绪，按 F8 打开卡池。累计 {_view.State.TotalPulls} 抽。");
                    _stage=6;
                    return false;
                case 6:
                    if (_systemDialog) { HideTrial(); return true; }
                    _trialHidden=false;
                    if (_auto && ++_frames==30 && !_view.Visible) _view.Toggle();
                    if (_auto && _frames==60 && _view.Ui.Screen==GachaScreen.Top)
                    {
                        Click(_round==2 ? 1350 : 1650,899);
                        if (_view.Ui.Screen!=GachaScreen.Confirm) throw new InvalidOperationException("抽卡确认框未打开");
                    }
                    if (_view.Ui.Screen==GachaScreen.Confirm)
                    {
                        if (_auto && _frames==85) Click(1011,795);
                    }
                    if (_view.Ui.Screen!=GachaScreen.NativePlayback) return false;
                    HideTrial();
                    ClearSymbols(); _stands.Clear(); _assets.Clear(); _active.Clear();
                    _started=Time.unscaledTime;
                    _loadingAtStart=_loadingFrames;
                    _stage=11;
                    break;
                case 11:
                    if (Time.unscaledTime-_started<1.3f) break;
                    Trace($"transition loadingFrames={_loadingFrames-_loadingAtStart}");
                    if (_auto && _loadingFrames==_loadingAtStart) throw new InvalidOperationException("缺少过渡帧");
                    var result=_view.Ui.Result;
                    _current=result;
                    _before=_view.BeforePull;
                    if (_auto && _round==0) GachaSmokeFixture.Verify(result,_before,_view.State);
                    Trace($"confirm saved offer={result.OfferId} items={result.Items.Count} shield={_shield!=null}");
                    _model=Reward(result);
                    Trace($"model rewards={_model.RewardCount} display={_model.DisplayRewards.Count}");
                    if (_model.DisplayRewards.Count!=result.Count || _model.Rewards.Count!=result.Count) throw new InvalidDataException("原生奖励数量不符");
                    for (var i=0;i<_model.DisplayRewards.Count;i++)
                    {
                        var item=_model.DisplayRewards[i];
                        var expected=result.Items[i];
                        if (item.MCharacterId!=long.Parse(expected.CharacterId) || (int)item.OriginRarity!=(int)expected.Rarity)
                            throw new InvalidDataException("第 "+(i+1)+" 张奖励与本地结算不符");
                        item.IsNew=expected.IsNew;
                        _model.Rewards[i].IsNew=expected.IsNew;
                        if (_model.Rewards[i].Origin!=null) _model.Rewards[i].Origin.IsNew=expected.IsNew;
                        Trace($"display {i} id={item.MCharacterId} new={item.IsNew} rarity={item.OriginRarity} union={item.UnionType}");
                    }
                    StartEffects();
                    break;
                case 7:
                    if (!Done(true)) break;
                    _skipped|=_tavern.IsAllSkipped;
                    Trace($"bar complete skip={_tavern.IsAllSkipped}");
                    _tavern._allSkipButton.gameObject.SetActive(false);
                    _tavern._stateSkipButton.gameObject.SetActive(false);
                    _stage=8;
                    if (!_skipped)
                    {
                        _emblems.gameObject.SetActive(true);
                        _task=_emblems.PlayAsync(UnionEffectViewModel.CreateModel(_model));
                        _started=Time.unscaledTime;
                        Trace("union started");
                    }
                    break;
                case 8:
                    if (_auto && _round==1 && !_testSkip && !_skipped && Time.unscaledTime-_started>1.55f &&
                        CanTap(_emblems._allSkipButton))
                    {
                        _testSkip=true;
                        Trace("test tap union SKIP");
                        _emblems._allSkipButton.onClick.Invoke();
                    }
                    if (!_skipped && !Done(true)) break;
                    _skipped|=_emblems.IsAllSkipped;
                    Trace($"union complete skip={_emblems.IsAllSkipped}");
                    _emblems.gameObject.SetActive(false);
                    _stage=9;
                    _task=GachaCommon.PlayCharacterPrizeAsync(_model,_skipped,CT.None);
                    _started=Time.unscaledTime;
                    Trace("prize started");
                    break;
                case 9:
                    if (!Done(true)) break;
                    Trace("prize complete");
                    OpenNativeResult();
                    break;
                case 10:
                    if (!_auto)
                    {
                        if (Input.GetKeyDown(KeyCode.Escape)) _action="top";
                        if (_action!=null) FinishEffects();
                        break;
                    }
                    if (Time.unscaledTime-_started<3.4f) break;
                    if (!_skipped && _round==0 && _prizes<1) throw new InvalidOperationException("没有检测到角色登场");
                    CheckNativeResult();
                    FinishEffects();
                    if (_round==0)
                    {
                        if (_view.Ui.Screen!=GachaScreen.Confirm) throw new InvalidOperationException("再抽一次未显示确认");
                    }
                    else
                    {
                        if (_view.Ui.Screen!=GachaScreen.Top) throw new InvalidOperationException("未恢复抽卡主界面");
                        _view.Toggle();
                    }
                    _round++;
                    int expectedCount=_round==3 ? 21 : 10*_round;
                    if (_view.State.TotalPulls!=expectedCount || _view.State.History.Count!=_round ||
                        _view.State.GachaTickets!=288-expectedCount) throw new InvalidOperationException("结算次数不符");
                    Trace($"round {_round} finished screen={_view.Ui.Screen} pulls={expectedCount}");
                    if (_round==3)
                    {
                        Trace("SE played "+SoundLog.Report());
                        EndTrial("PASS native 2x10 + 1");
                        break;
                    }
                    return false;
            }
        }
        catch(Exception ex)
        {
            Trace(ex.ToString());
            if (!_auto && _view.Ui.Screen==GachaScreen.NativePlayback && _view.Ui.Result!=null)
            {
                // 结算成功后如缺少某个演出资源，回到本地卡池。禁止重抽或切回自制动画。
                _task=default;
                _current=_view.Ui.Result;
                _action="failed";
                FinishEffects();
                return false;
            }
            EndTrial("FAIL "+ex.Message.Split('\n')[0]);
        }
        return true;
    }
    private void PrepareBackdrop()
    {
        if (_stageScene.Status!=AsyncOperationStatus.Succeeded)
            throw new IOException("抽卡场景加载失败 "+_stageScene.OperationException);
        // 保留场景资源引用，停用原场景相机和交互，只取 RootUI 下的背景。
        foreach(var obj in _stageScene.Result.Scene.GetRootGameObjects())
        {
            obj.SetActive(false);
            if (obj.name=="Gacha") _template=obj.transform.Find("UICanvas/RootUI");
        }
        if (_template==null || _template.Find("BGGroup/Bg_Gacha")==null)
            throw new IOException("抽卡场景缺少 BGGroup/Bg_Gacha");
        Trace("backdrop template "+_template.GetComponent<Animator>()?.runtimeAnimatorController?.name);
    }
    private void AttachBackdrop()
    {
        var bg=Object.Instantiate(_template.Find("BGGroup").gameObject,_root.transform,false);
        bg.name="BGGroup";
        bg.transform.SetAsFirstSibling();
        bg.GetComponent<CanvasGroup>().blocksRaycasts=false;
        _floor=bg.GetComponentsInChildren<Image>(true).First(x=>x.name=="Bg" && x.sprite!=null);
        foreach (var gfx in bg.GetComponentsInChildren<Graphic>(true)) gfx.raycastTarget=false;
        // 场景控制器按相对路径找节点，包括 Reward/CharaList/List01..10 的入场曲线。
        var group=new GameObject("UIGroup",Il2CppInterop.Runtime.Il2CppType.Of<RectTransform>());
        group.layer=_root.layer;
        var ui=group.GetComponent<RectTransform>();
        ui.SetParent(_root.transform,false);
        ui.anchorMin=Vector2.zero;
        ui.anchorMax=Vector2.one;
        ui.offsetMin=ui.offsetMax=Vector2.zero;
        _page=Object.Instantiate(_reward.Result,ui,false);
        _page.name="GachaReward";
        _rewardView=_page.GetComponentInChildren<GachaRewardView>(true);
        _page.SetActive(false);
        _backdrop=_root.AddComponent<Animator>();
        _backdrop.runtimeAnimatorController=_template.GetComponent<Animator>().runtimeAnimatorController;
        _backdrop.updateMode=AnimatorUpdateMode.UnscaledTime;
        Trace($"floor sprite={_floor.sprite.name} material={_floor.material.name} size={_floor.sprite.rect} canvas={_floor.rectTransform.rect}");
        _backdrop.Play("Base Layer.In",0,0);
        _backdrop.Update(0);
        _page.SetActive(false);
    }
    private void InspectPopups()
    {
        _nextInspect=Time.unscaledTime+.35f;
        if (_auto && Time.unscaledTime-_started>1 && Time.unscaledTime-_started<1.5f)
        {
            if (_stage==7) CanTap(_tavern._allSkipButton);
            if (_stage==8) CanTap(_emblems._allSkipButton);
        }
        string visible="";
        _systemDialog=false;
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Project.PopupBase>()))
        {
            var popup=obj.TryCast<Project.PopupBase>();
            if (popup==null || !popup.gameObject.activeInHierarchy) continue;
            visible+=" "+popup.name;
            var error=popup.TryCast<Project.ErrorPopup>();
            if (error!=null) { _systemDialog=true; visible+=" "+error._title?.text; }
            var prize=popup.TryCast<Project.Outgame.CharacterPrizePopup>();
            if (_stage!=9 || prize==null) continue;
            if (_lastPrize!=prize.Pointer)
            {
                _lastPrize=prize.Pointer;
                _prizes++;
                _prizeAt=Time.unscaledTime;
                Trace($"prize #{_prizes} animator={prize._prizeAnimator?.isActiveAndEnabled}");
            }
            if (_auto && Time.unscaledTime-_prizeAt>5.2f)
            {
                CanTap(prize._allSkipButton);
                _prizeAt=Time.unscaledTime-4;
                Trace("test tap prize");
                if (prize._allSkipButton!=null && prize._allSkipButton.gameObject.activeInHierarchy)
                    prize._allSkipButton.onClick.Invoke();
                else prize.TrySkipAnimation();
            }
        }
        if (visible!=_popups) { _popups=visible; Trace("visible popups:"+visible); }
        if (_auto && visible.Contains("Popup_SystemMessage")) throw new InvalidOperationException("发现标题提示"+visible);
    }
    private void StartEffects()
    {
        var canvas=Object.FindObjectsOfType<Canvas>().First(c=>c.name=="UICanvas" && c.gameObject.scene.name=="Title");
        Trace($"using {canvas.name} {canvas.renderMode} camera={canvas.worldCamera?.name} pos={canvas.transform.position} scale={canvas.transform.lossyScale}");
        _root=new GameObject("NativeGacha",Il2CppInterop.Runtime.Il2CppType.Of<RectTransform>());
        _root.layer=canvas.gameObject.layer;
        var rect=_root.GetComponent<RectTransform>();
        rect.SetParent(canvas.transform,false);
        rect.anchorMin=Vector2.zero;
        rect.anchorMax=Vector2.one;
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        rect.SetAsLastSibling();
        var title=canvas.transform.Find("RootUI");
        if (title!=null) title.gameObject.SetActive(false);
        AttachBackdrop();
        _skipped=false;
        _prizes=0;
        _lastPrize=IntPtr.Zero;
        _action=null;
        _nextSample=0;
        _checkedStage=0;
        var tavern=Object.Instantiate(_bar.Result,_root.transform,false);
        var union=Object.Instantiate(_union.Result,_root.transform,false);
        _tavern=tavern.GetComponentInChildren<BarEffectView>(true);
        _emblems=union.GetComponentInChildren<UnionEffectView>(true);
        Trace($"views tavern={_tavern?.name} union={_emblems?.name} active={tavern.activeSelf}/{union.activeSelf}");
        _tavern.Initialize();
        _emblems.Initialize();
        union.SetActive(false);
        tavern.SetActive(true);
        _stage=7;
        _started=Time.unscaledTime;
        _task=_tavern.PlayAsync(_model);
        Trace("bar started");
    }
    private void OpenNativeResult()
    {
        _stage=10;
        _tavern.gameObject.SetActive(false);
        _emblems.gameObject.SetActive(false);
        _litCards=_dimmedCards=_sparklingCards=0;
        _nextGlow=0;
        var page=_page;
        var groupId=long.Parse(_current.PoolId);
        var group=new GachaGroupModel {
            _masterDataStore=_master, _mGachaGroup=_master.GetCache<MGachaGroups>().First(g=>g.id==groupId),
            _mGachas=new(), _mGachaPickupCharacters=new(), _gachaButtonViewModels=new(), Wishlist=new()
        };
        foreach (var g in _master.GetCache<MGachas>()) if (g.m_gacha_group_id==groupId) group._mGachas.Add(g);
        _model.CanGachaAgain=_view.State.OfferAvailable(_view.Pool.Offers.Single(o=>o.Id==_current.OfferId));
        _rewardView.Initialize();
        Trace("result initialized");
        _rewardView.ResetView();
        page.SetActive(true);
        _rewardView.UpdateView(group,_model);
        Trace("result updated");
        _backdrop.Play(_current.Count==1 ? "Base Layer.RewardOneIn" : "Base Layer.RewardIn",0,0);
        _backdrop.Update(0);
        // Resume 用于重新打开已经看完的结果，会隐藏 OpenEffectRoot。
        // 初次进入时让每格的 Init → Open 播完，再由原生动画切到 New 或 Item。
        _rewardView._topButton.onClick.AddListener((UnityEngine.Events.UnityAction)(()=>_action="top"));
        _rewardView._againButton.onClick.AddListener((UnityEngine.Events.UnityAction)(()=>_action="again"));
        _rewardView._rateButton.onClick.AddListener((UnityEngine.Events.UnityAction)(()=>_action="rates"));
        _rewardView._rateButton.gameObject.SetActive(true);
        _rewardView._detailButton.gameObject.SetActive(false);
        _started=Time.unscaledTime;
    }
    private void FinishEffects()
    {
        if (_root!=null) { _root.SetActive(false); Object.Destroy(_root); }
        _root=_page=null;
        _floor=null;
        _backdrop=null;
        _rewardView=null;
        _emblems=null;
        _tavern=null;
        _model=null;
        _before=null;
        _view.EndNative(_current,_action);
        _current=null;
        _trialHidden=false;
        _stage=6;
        _frames=0;
    }
    private bool Done(bool playing=false)
    {
        var awaiter=_task.GetAwaiter();
        if (!awaiter.IsCompleted) return false;
        _task=default;
        try { awaiter.GetResult(); }
        catch (Il2CppInterop.Runtime.Il2CppException ex) when (playing &&
            ex.Message.StartsWith("System.OperationCanceledException:",StringComparison.Ordinal))
        {
            // 原生 SKIP 会取消当前 UniTask。奖励已经落盘，不重放也不再次结算。
            Trace("native playback canceled");
            _skipped=true;
        }
        return true;
    }
    private void StartMaster()
    {
        _master=Absf.Engine.Get<MasterDataStore>() ?? throw new IOException("缺少 MasterDataStore");
        _loader=_master._masterLoader ?? new DefaultMasterLoader<MFirstDownload>();
        _master._masterLoader=_loader;
        var data=Environment.GetEnvironmentVariable("DOTABYSS_LITE_SESSION")==null
            ? NativeMaster.Read(Directory.GetParent(Paths.GameRootPath).FullName)
            : NativeMaster.Read(Paths.BepInExRootPath, Environment.GetEnvironmentVariable("DOTABYSS_MASTER_DAT"));
        _loader.PrepareFirstDownloadFromDiskCache(data,"offline-local");
        _task=_loader.DeserializeMasterDataAsync(CT.None);
        Trace("master started");
    }
    private void ApplyRows()
    {
        Exception error=null;
        _loader.EnumerateRow(Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Il2CppSystem.Type,Il2CppSystem.Object,bool>>(
            new Action<Il2CppSystem.Type,Il2CppSystem.Object,bool>((type,row,flag)=>{
                try { _master._DownloadFirstAsync_b__8_0(type,row,flag); _rows++; }
                catch(Exception ex) { error??=ex; }
            })));
        if (error!=null) throw error;
        var offers=_master.GetCache<MGachas>();
        Trace($"master rows={_rows} offers={offers.Length} chars={_master.GetCache<MCharacters>().Length}");
        foreach (var id in new[]{12002,19702,19801,19902,20001,20102,20201,20302,20802})
            if (!offers.Any(o=>o.id==id && o.m_gacha_group_id==id/100)) throw new IOException($"抽卡主表缺少 {id}");
    }
    private GachaRewardModel Reward(GachaPullResult pull)
    {
        var owned=new Il2CppSystem.Collections.Generic.List<long>();
        foreach (var kv in _before.CharacterCopies) if (kv.Value>0) owned.Add(long.Parse(kv.Key));
        var response=new GachaExecResponseEntity {
            received_content_list=new(), dropped_data=new(), gacha_token_list=new(), mileage_list=new()
        };
        var items=_master.GetCache<MItems>();
        foreach (var item in pull.Items)
        {
            long id=long.Parse(item.CharacterId);
            var entry=GachaRewardModel.CreateGachaReceivedEntity((int)ContentType.Character,id,1);
            if (!item.IsNew)
            {
                if (item.DuplicateCrystalGain>0)
                {
                    var core=items.First(x=>x.type==10 && x.value==id);
                    entry=GachaRewardModel.CreateGachaReceivedEntity((int)ContentType.Item,core.id,item.DuplicateCrystalGain);
                }
                else if (item.AbyssSealGain>0)
                    entry=GachaRewardModel.CreateGachaReceivedEntity((int)ContentType.Item,220001,item.AbyssSealGain);
                else if (item.DuplicatePointGain>0)
                    entry=GachaRewardModel.CreateGachaReceivedEntity((int)ContentType.CharacterLimitBreakCorePoint,id,item.DuplicatePointGain);
                entry.origin_content=new GachaExecResponseContentEntity{content_type=(int)ContentType.Character,content_id=id,amount=1};
            }
            response.received_content_list.Add(entry);
        }
        Project.LazyLoadThumbnail token=null;
        if (pull.PointType>0)
        {
            var loader=new Project.ThumbnailLoader.GachaTokenThumbnailLoader();
            var asset=_master.GetCache<MGachaTokens>().First(x=>x.id==pull.PointType).icon;
            token=new Project.LazyLoadThumbnail(loader.LoadThumbnailAsync(Project.AppDefine.IconSize.M,asset,Absf.CacheType.Scene),CT.None);
            response.gacha_token_list.Add(new GachaExecResponseTokenEntity{m_gacha_token_id=pull.PointType,token_num=pull.MileageAfter});
        }
        return GachaRewardModel.CreateModel(response,pull.OfferId,owned,pull.PointType,pull.MileageBefore,token,CT.None,false,false);
    }
}

internal sealed partial class GachaView
{
    internal GachaState BeforePull { get; private set; }
    internal void PaintLoading(IGachaCanvas canvas,bool ready,float transition)
    {
        _c=canvas;
        _hits.Clear();
        float t=Time.unscaledTime;
        Loading(transition<0 ? .82f+.21f*MathF.Sin(t*3) : Math.Min(1.26f,transition));
        if (ready) Text(new GachaRect(40,895,700,74),"F8   打开抽卡模拟",32,White);
    }
    internal void EndNative(GachaPullResult current,string action)
    {
        ResetPress();
        _hits.Clear();
        if (!_flow.CompleteNativePlayback(current)) throw new InvalidOperationException("原生演出未持有当前奖励");
        BeforePull=null;
        if (action=="failed") Notice("原生演出中断，本次已结算，可在抽卡履历查看。");
        if (action=="rates") { Modal=Sheet.Rates; _page=0; }
        if (action=="again") Begin(Pool.Offers.Single(x=>x.Id==current.OfferId));
        _entered=Time.unscaledTime;
    }
}
