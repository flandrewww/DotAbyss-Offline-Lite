using System;
using System.Collections.Generic;
using System.Linq;
using static DotAbyssGacha.GachaUiLayout;

namespace DotAbyssGacha;

// 所有坐标都是视频设计坐标。渲染器仅在与引擎交界处换算一次。
internal interface IGachaCanvas
{
    void Fill(GachaRect r, int rgb, float alpha);
    void Label(GachaRect r, string text, int size, int rgb, float alpha);
    void ConfirmationText(GachaRect r,string emphasis,string suffix,int size) =>
        Label(r,emphasis+suffix,size,0xFFFFFF,1);
    bool Image(GachaRect r, GachaBundleEntry entry, float alpha, bool stretch);
    void Clip(GachaRect r);
    void EndClip();
    bool Tavern(float seconds);
    bool Art(string key,GachaRect r,int tint=0xFFFFFF,float alpha=1) => false;
    bool Region(string source, GachaRect from, GachaRect to, float alpha=1) => false;
    void Glow(GachaRect r, int color, float strength=1) { }
    void PanelArt(bool left) { }
}

internal enum Sheet { None, Rates, Picks, Supply, Inventory, Character, Shop, Buy, Goods, Box, Redeem, Milestones }
internal enum Tap { None, Hide, Banner, Pull, History, Rates, Picks, Inventory, Supply, Character, Close, Apply, Pick, Prev, Next, Skip, Reveal, Again, Top,
    Shop, Buy, Goods, Box, Redeem, Milestones, Skill, CustomSupply, SelectAmount, AdjustAmount, ResetAmounts }
internal readonly record struct Target(Tap Op, int Index = 0);

internal sealed partial class GachaView
{
    private readonly GachaUiResourceMap _map;
    private readonly Action<GachaState> _save;
    private readonly GachaUiFlow _flow;
    private readonly List<(GachaRect Rect, Target Action)> _hits = new();
    private readonly Dictionary<string,string> _names;
    private readonly Dictionary<string,VideoCharacter> _people;
    private readonly List<string> _choices = new();
    private readonly Action<string> _warn;
    private readonly List<GachaResultItem> _special = new();
    private IGachaCanvas _c;
    private Target _pressed;
    private float _downX, _downY, _downScroll, _now, _entered, _selectedAt = -10, _messageUntil;
    private bool _drag, _scrolling;
    private float _tapX,_tapY,_tapAt=-1;
    private string _message;
    private int _page, _pages, _focus, _specialIndex;
    private bool _skill;
    internal Sheet Modal { get; private set; }
    internal float Scroll { get; private set; }
    internal bool Visible { get; private set; } = true;
    internal GachaUiState Ui => _flow.Ui;
    internal GachaState State => _flow.PersistentState;
    internal VideoPool Pool { get; private set; }
    internal float Age => _now - _entered;
    internal bool Gold => Ui.Result?.Items.Any(x => x.Rarity == GachaRarity.SSR) == true;
    internal bool Door => Ui.Screen == GachaScreen.Animation && Ui.AnimationPhase == GachaAnimationPhase.Door;
    internal GachaBundleEntry DebutStand => Ui.Screen==GachaScreen.Animation &&
        Ui.AnimationPhase==GachaAnimationPhase.Cards && _specialIndex<_special.Count
        ? _map.Icons["stand_"+_special[_specialIndex].CharacterId] : null;
    internal GachaBundleEntry ResultPortrait(int slot) => _map.Portraits[Ui.Result.Items[slot].CharacterId];
    private int Ticket => Pool.Offers.FirstOrDefault(o => o.Tickets > 0)?.TicketId ?? 0;
    private int Point => Pool.Offers[0].PointType;
    private List<string> Saved => Pool.Id == 107 ? State.SelectPickupIds : State.PremiumPickupIds;
    private bool RailActive => Ui.Screen == GachaScreen.Top && Modal == Sheet.None;
    private float MaxScroll => Math.Max(0, _map.Pools.Count * 117 + 8 - PoolRail.Height);

    internal GachaView(GachaUiResourceMap map, GachaState state, Action<GachaState> save,
        Action<string> warn, GachaEngine engine = null)
    {
        _map = map;
        _save = save;
        _warn = warn;
        _people = map.Pools.SelectMany(x=>x.Characters).GroupBy(x=>x.Id).ToDictionary(g=>g.Key.ToString(),g=>g.First());
        _names = _people.ToDictionary(p=>p.Key,p=>p.Value.Name);
        foreach (var p in map.ExchangeCharacters) _names.TryAdd(p.Key,p.Value.DisplayName);
        foreach (var p in map.Pools.Where(x=>x.Definition.RequiredPicks > 0))
        {
            p.Prepare();
            p.SetPremium(p.Id == 107 ? state.SelectPickupIds : state.PremiumPickupIds);
        }
        _flow = new GachaUiFlow(state, map.Pools.Select(p=>new GachaPoolUiEntry {
            Pool = p.Definition, PreviewBannerKey = p.Banner.Name, TopAnimationId = p.Id.ToString()
        }), engine, save);
        Pool = map.Premium;
        _flow.SelectPool(Pool.Definition.PoolId);
    }

    private void Notice(string text)
    {
        _message = text;
        _messageUntil = _now + 3;
    }

    internal void Toggle()
    {
        Visible = !Visible;
        ResetPress();
        _hits.Clear();
    }

    internal void Back()
    {
        ResetPress();
        _hits.Clear();
        _message = null;
        if (Modal != Sheet.None)
        {
            if (Modal is not (Sheet.Redeem or Sheet.Buy)) _page=0;
            Modal=Modal switch
            {
                Sheet.Buy=>Sheet.Shop,
                Sheet.Redeem=>Sheet.Box,
                Sheet.Box=>_boxFrom,
                Sheet.Goods=>_goodsFrom,
                _=>Sheet.None
            };
            return;
        }
        switch (Ui.Screen)
        {
            case GachaScreen.Confirm: _flow.CancelConfirm(); break;
            case GachaScreen.Top: Toggle(); break;
            case GachaScreen.Animation: Skip(); break;
            default: _flow.ReturnToTop(); break;
        }
    }

    private void Hit(GachaRect r, Tap op, int index = 0) => _hits.Add((r, new Target(op,index)));
    private Target At(float x, float y)
    {
        for (int i = _hits.Count-1; i >= 0; --i)
            if (_hits[i].Rect.Contains(x,y)) return _hits[i].Action;
        return default;
    }
    private void ResetPress() { _pressed = default; _drag = _scrolling = false; }
    internal void Down(float x, float y)
    {
        ResetPress();
        _pressed = At(x,y);
        _downX=x; _downY=y; _downScroll=Scroll;
        _scrolling = RailActive && PoolRail.Contains(x,y);
    }
    internal void Drag(float x, float y)
    {
        if (Math.Abs(x-_downX)+Math.Abs(y-_downY) > 9) _drag=true;
        if (_drag && _scrolling && RailActive)
            Scroll=Math.Clamp(_downScroll+_downY-y,0,MaxScroll);
    }
    internal void Wheel(float x, float y, float delta)
    {
        ResetPress();
        if (RailActive && PoolRail.Contains(x,y))
            Scroll=Math.Clamp(Scroll+delta*39,0,MaxScroll);
        else if (Modal is Sheet.Rates or Sheet.Inventory or Sheet.Goods or Sheet.Milestones ||
                 (Modal==Sheet.Shop && GachaExchange.List(Point).Count>5) ||
                 (Modal==Sheet.Box && _boxId==GachaExchange.NewYearBoxId) || Ui.Screen == GachaScreen.History)
            _page=Math.Clamp(_page+Math.Sign(delta),0,Math.Max(0,_pages-1));
        _hits.Clear();
    }
    internal void Up(float x, float y)
    {
        Drag(x,y);
        var target=_pressed;
        bool valid = !_drag && Visible && target.Op != Tap.None && target == At(x,y);
        ResetPress();
        if (!valid) return;
        _tapX=x; _tapY=y; _tapAt=_now;
        _hits.Clear();
        _message=null;
        try { Activate(target); }
        catch (Exception ex)
        {
            _warn?.Invoke(ex.ToString());
            Notice("操作を保存できませんでした。ログを確認してください。");
        }
    }

    private void Activate(Target target)
    {
        int i = target.Index;
        _page = target.Op is Tap.Next or Tap.Prev or Tap.Pick or Tap.Apply or Tap.Buy or Tap.Redeem or Tap.Close ? _page : 0;
        switch (target.Op)
        {
            case Tap.Hide: Toggle(); break;
            case Tap.Close: Back(); break;
            case Tap.Banner:
                Pool = _map.Pools[i];
                _flow.SelectPool(Pool.Definition.PoolId);
                _focus=0;
                _skill=false;
                _selectedAt = _now;
                if (Pool.Id == 120) Scroll=0;
                break;
            case Tap.History: _flow.OpenHistory(); break;
            case Tap.Rates: Modal=Sheet.Rates; break;
            case Tap.Inventory: Modal=Sheet.Inventory; break;
            case Tap.Goods: _goodsFrom=Modal; Modal=Sheet.Goods; break;
            case Tap.Shop: Modal=Sheet.Shop; break;
            case Tap.Buy: _product=GachaExchange.List(Point).Single(p=>p.Id==i); Modal=Sheet.Buy; break;
            case Tap.Box: _boxFrom=Modal; _boxId=i; Modal=Sheet.Box; break;
            case Tap.Redeem: _boxChoice=i; Modal=Sheet.Redeem; break;
            case Tap.Milestones:
                Modal=Sheet.Milestones;
                _page=Math.Min(1,GachaMileage.Tiers(Pool.Id).Count(t=>t.Target<=GachaMileage.Total(State,Pool.Id))/7);
                break;
            case Tap.Supply: _customSupply = false; Modal=Sheet.Supply; break;
            case Tap.CustomSupply:
            case Tap.ResetAmounts: StartCustomSupply(); break;
            case Tap.SelectAmount: _field=i; _replaceAmount=true; break;
            case Tap.AdjustAmount: AdjustSupply(i); break;
            case Tap.Character:
            case Tap.Skill: _focus=i; _skill=target.Op==Tap.Skill; Modal=Sheet.Character; break;
            case Tap.Prev: _page=Math.Max(0,_page-1); break;
            case Tap.Next: _page=Math.Min(_pages-1,_page+1); break;
            case Tap.Picks: OpenPicks(); break;
            case Tap.Pick:
                var id=Pool.PickupChoices[i].ToString();
                if (!_choices.Remove(id))
                {
                    if (_choices.Count < Pool.Definition.RequiredPicks) _choices.Add(id);
                    else Notice("選択を解除してから他のキャラを選んでください。");
                }
                break;
            case Tap.Pull: Begin(Pool.Offers[i]); break;
            case Tap.Again: Begin(Pool.Offers.Single(o=>o.Id == Ui.Result.OfferId)); break;
            case Tap.Top: _flow.ReturnToTop(); break;
            case Tap.Apply:
                if (Modal is Sheet.Picks or Sheet.Supply) Commit();
                else if (Modal==Sheet.Buy) Trade();
                else if (Modal==Sheet.Redeem) Redeem();
                else if (Ui.Screen == GachaScreen.Confirm)
                {
#if GACHA_TRIAL
                    BeforePull=GachaEngine.Draft(State);
                    if (!_flow.ConfirmPull(true)) { Notice(Ui.LastError); break; }
                    _hits.Clear();
#else
                    if (!_flow.ConfirmPull()) { Notice(Ui.LastError); break; }
                    _special.Clear();
                    _special.AddRange(Ui.Result.Items.Where(x=>x.IsNew && x.Rarity==GachaRarity.SSR));
                    _specialIndex=0;
                    _entered=_now;
#endif
                }
                break;
            case Tap.Skip: Skip(); break;
            case Tap.Reveal:
                if (++_specialIndex == _special.Count) Finish();
                else _entered=_now;
                break;
        }
    }

    private void OpenPicks()
    {
        Modal=Sheet.Picks;
        _choices.Clear();
        _choices.AddRange(Saved.Where(x=>Pool.PickupChoices.Any(id=>id.ToString()==x))
            .Distinct().Take(Pool.Definition.RequiredPicks));
    }

    private void Begin(GachaOffer offer)
    {
        if (Pool.Definition.RequiredPicks>0 &&
            Pool.Definition.Entries.Count(x=>x.Featured)!=Pool.Definition.RequiredPicks) OpenPicks();
        else if (!_flow.OpenConfirm(offer)) Notice(Ui.LastError);
    }

    // 只有落盘成功后才替换余额、自选名单及生效中的概率表。
    private void Commit()
    {
        var draft=GachaEngine.Draft(State);
        if (Modal == Sheet.Picks)
        {
            if (_choices.Count != Pool.Definition.RequiredPicks) return;
            var testPool=Pool.CloneForSelection();
            if (!testPool.SetPremium(_choices)) throw new InvalidOperationException("自选数据无效。");
            if (Pool.Id==107) draft.SelectPickupIds=new(_choices);
            else draft.PremiumPickupIds=new(_choices);
            _save(draft);
            Pool.Definition.Entries = testPool.Definition.Entries;
        }
        else
        {
            if (_customSupply)
            {
                if (!AmountsValid()) { Notice("请输入 0 到 999999999 之间的整数。"); return; }
                draft.FreeGems = int.Parse(_amounts[0]);
                draft.PaidGems = int.Parse(_amounts[1]);
                if (Ticket>0) draft.SetTickets(Ticket,int.Parse(_amounts[2]));
                if (Point>0) draft.SetPoints(Point,int.Parse(_amounts[3]));
            }
            else checked
            {
                draft.FreeGems+=3000;
                draft.PaidGems+=1500;
                if (Ticket>0) draft.SetTickets(Ticket,draft.GetTickets(Ticket)+GiftTickets);
            }
            _save(draft);
        }
        GachaEngine.CopyState(draft,State);
        Modal=Sheet.None;
    }
    private int GiftTickets => Pool.Id==107 ? 50 : 10;

    internal void Tick(float seconds)
    {
        _now=seconds;
        if (!Visible || Ui.Screen!=GachaScreen.Animation) return;
        if (Door && Age>=7.38f) Phase(GachaAnimationPhase.Emblem);
        else if (Ui.AnimationPhase==GachaAnimationPhase.Emblem && Age>=2.4f) Reveal();
        else if (Ui.AnimationPhase==GachaAnimationPhase.Cards && _special.Count==0 && Age>=1.7f) Finish();
    }

    private void Phase(GachaAnimationPhase phase)
    {
        _flow.AdvanceAnimation(phase);
        _hits.Clear();
        _entered=_now;
    }
    private void Reveal() => Phase(GachaAnimationPhase.Cards);
    private void Finish()
    {
        bool cardsShown=_special.Count==0;
        Phase(GachaAnimationPhase.Complete);
        if (cardsShown) _entered=_now-1.75f;
    }
    private void Skip()
    {
        if (_special.Count>0 && Ui.AnimationPhase!=GachaAnimationPhase.Cards)
        {
            if (Door) Phase(GachaAnimationPhase.Emblem);
            Reveal();
        }
        else
        {
            _flow.SkipAnimation();
            _entered=_now-1.75f;
        }
    }
}
