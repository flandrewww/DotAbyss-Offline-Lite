using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DotAbyssGacha;

/// <summary>路线二界面状态。只保存页面和输入状态，不保存 Unity 对象。</summary>
public enum GachaScreen
{
    Top = 0,
    Confirm = 1,
    Animation = 2,
    Result = 3,
    History = 4,
    NativePlayback = 5
}

public enum GachaAnimationPhase
{
    Idle = 0,
    Door = 1,
    Emblem = 2,
    Cards = 3,
    Complete = 4
}

/// <summary>供界面显示的卡池条目。资源键仍由外层 Addressables/CriMana 适配器解析。</summary>
public sealed class GachaPoolUiEntry
{
    public GachaPoolDefinition Pool { get; set; } = new();
    public string PreviewBannerKey { get; set; } = string.Empty;
    public string TopAnimationId { get; set; } = string.Empty;
    public bool IsAvailable { get; set; } = true;
}

/// <summary>路线二页面流程控制器。确认、演出、结果和历史页均可独立测试。</summary>
public sealed class GachaUiFlow
{
    private readonly GachaEngine _engine;
    private readonly GachaState _state;
    private readonly List<GachaPoolUiEntry> _pools;
    private readonly Action<GachaState> _save;
    private int _confirming;
    private GachaPoolDefinition _pendingPool;
    private int _pendingCount;
    private GachaCost _pendingCost;
    private GachaOffer _pendingOffer;

    public GachaUiFlow(GachaState state, IEnumerable<GachaPoolUiEntry> pools,
        GachaEngine engine = null, Action<GachaState> save = null)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _pools = (pools ?? throw new ArgumentNullException(nameof(pools)))
            .Where(x => !string.IsNullOrWhiteSpace(x?.Pool?.PoolId)).ToList();
        _engine = engine ?? new GachaEngine();
        _save = save;
        Ui = new GachaUiState();
        Ui.SelectedPoolId = _pools.FirstOrDefault(x => x.IsAvailable)?.Pool.PoolId ?? string.Empty;
    }

    public GachaUiState Ui { get; }
    public IReadOnlyList<GachaPoolUiEntry> Pools => _pools;
    public GachaState PersistentState => _state;
    public GachaCost PendingCost => _pendingCost?.Clone();
    public GachaOffer PendingOffer => _pendingOffer == null ? null : _pendingOffer with { };

    public GachaPoolUiEntry SelectedPool =>
        _pools.FirstOrDefault(x => string.Equals(x.Pool.PoolId, Ui.SelectedPoolId, StringComparison.OrdinalIgnoreCase));

    public void SelectPool(string poolId)
    {
        if (Ui.Screen != GachaScreen.Top) return;
        var pool = _pools.FirstOrDefault(x => string.Equals(x.Pool.PoolId, poolId, StringComparison.OrdinalIgnoreCase));
        if (pool == null || !pool.IsAvailable) return;
        Ui.SelectedPoolId = pool.Pool.PoolId;
        Ui.LastError = string.Empty;
    }

    public void MovePoolSelection(int delta)
    {
        if (Ui.Screen != GachaScreen.Top || delta == 0) return;
        var available = _pools.Where(x => x.IsAvailable).ToList();
        if (available.Count == 0) return;
        var index = available.IndexOf(SelectedPool);
        var next = (int)Math.Clamp((long)index + delta, 0, available.Count - 1);
        SelectPool(available[next].Pool.PoolId);
    }

    public bool OpenConfirm(int count)
    {
        if (SelectedPool?.Pool.Offers?.Count > 0) return false;
        return OpenConfirm(count, null);
    }

    public bool OpenConfirm(GachaOffer offer) =>
        offer != null && OpenConfirm(offer.Count, offer);

    private bool OpenConfirm(int count, GachaOffer offer)
    {
        if (Ui.Screen != GachaScreen.Top && Ui.Screen != GachaScreen.Result) return false;
        var selected = SelectedPool;
        if (selected?.IsAvailable != true || (count != 1 && count != 10)) return false;
        var cost = count == 1 ? selected.Pool.SingleCost : selected.Pool.TenCost;
        if (offer != null)
        {
            if (selected.Pool.Offers == null || !selected.Pool.Offers.Contains(offer) ||
                selected.Pool.Offers.Count(x => x?.Id == offer.Id) != 1 || !_state.OfferAvailable(offer))
            {
                Ui.LastError = "抽卡按钮不可用或已达次数上限。";
                return false;
            }
            try { cost = offer.ResolveCost(_state); }
            catch (InvalidOperationException ex)
            {
                Ui.LastError = ex.Message;
                return false;
            }
        }
        if (cost == null) return false;
        _pendingOffer = offer == null ? null : offer with { };
        _pendingCost = cost.Clone();
        _pendingPool = selected.Pool;
        _pendingCount = Ui.PendingCount = count;
        Ui.LastError = string.Empty;
        Ui.Screen = GachaScreen.Confirm;
        return true;
    }

    public bool ConfirmPull() => ConfirmPull(false);

    internal bool ConfirmPull(bool nativePlayback)
    {
        // 同帧重复回调、保存期间的重入和演出后的迟到回调都不得再次扣费。
        if (Ui.Screen != GachaScreen.Confirm || Interlocked.Exchange(ref _confirming, 1) != 0) return false;
        try
        {
            if (Ui.Screen != GachaScreen.Confirm || _pendingPool == null) return false;
            var selected = SelectedPool;
            if (selected?.IsAvailable != true || selected.Pool != _pendingPool || Ui.PendingCount != _pendingCount)
                throw new InvalidOperationException("卡池或消耗已变更，请取消并重新确认。");

            Ui.Result = _engine.Pull(_state, _pendingPool, _pendingCount, _save, _pendingOffer, _pendingCost);
            ClearPending();
            Ui.AnimationPhase = nativePlayback ? GachaAnimationPhase.Idle : GachaAnimationPhase.Door;
            Ui.SkipRequested = false;
            Ui.Screen = nativePlayback ? GachaScreen.NativePlayback : GachaScreen.Animation;
            return true;
        }
        catch (Exception ex)
        {
            Ui.LastError = ex.Message;
            return false;
        }
        finally
        {
            Volatile.Write(ref _confirming, 0);
        }
    }

    private void ClearPending()
    {
        _pendingCount = Ui.PendingCount = 0;
        _pendingPool = null;
        _pendingCost = null;
        _pendingOffer = null;
        Ui.LastError = string.Empty;
    }

    public void CancelConfirm()
    {
        if (Ui.Screen != GachaScreen.Confirm || Volatile.Read(ref _confirming) != 0) return;
        ClearPending();
        Ui.Screen = Ui.Result == null ? GachaScreen.Top : GachaScreen.Result;
    }

    public void AdvanceAnimation(GachaAnimationPhase phase)
    {
        if (Ui.Screen != GachaScreen.Animation || (int)phase != (int)Ui.AnimationPhase + 1) return;
        Ui.AnimationPhase = phase;
        if (phase == GachaAnimationPhase.Complete)
            Ui.Screen = GachaScreen.Result;
    }

    internal bool CompleteNativePlayback(GachaPullResult expected)
    {
        if (Ui.Screen != GachaScreen.NativePlayback || expected==null || !ReferenceEquals(Ui.Result,expected)) return false;
        ResetTop();
        return true;
    }

    public void SkipAnimation()
    {
        if (Ui.Screen != GachaScreen.Animation) return;
        Ui.SkipRequested = true;
        Ui.AnimationPhase = GachaAnimationPhase.Complete;
        Ui.Screen = GachaScreen.Result;
    }

    public void OpenHistory()
    {
        if (Ui.Screen != GachaScreen.Top) return;
        Ui.Screen = GachaScreen.History;
    }

    public void ReturnToTop()
    {
        if (Ui.Screen is GachaScreen.Animation or GachaScreen.NativePlayback || Volatile.Read(ref _confirming) != 0) return;
        ResetTop();
    }

    private void ResetTop()
    {
        ClearPending();
        Ui.Screen = GachaScreen.Top;
        Ui.AnimationPhase = GachaAnimationPhase.Idle;
        Ui.SkipRequested = false;
        Ui.Result = null;
    }
}

public sealed class GachaUiState
{
    public GachaScreen Screen { get; set; } = GachaScreen.Top;
    public GachaAnimationPhase AnimationPhase { get; set; } = GachaAnimationPhase.Idle;
    public string SelectedPoolId { get; set; } = string.Empty;
    public int PendingCount { get; set; }
    public bool SkipRequested { get; set; }
    public string LastError { get; set; } = string.Empty;
    public GachaPullResult Result { get; set; }
}
