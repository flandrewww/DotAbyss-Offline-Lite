using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;

namespace StoryViewer;

// 直入场景时已有的 Loading 任务可能一直等待 Title。只放行这些任务留下的透明 Back。
internal static class BattleLoadingGuard
{
    private static Absf.Loading _loading;
    private static Project.TransitionService _transition;
    private static readonly List<Absf.Loading.RunningElementInfo> Pending = new();
    private static GameObject _back;
    private static bool _reported;
    private static bool _titleReported;
    private static int _fixedCompleted;
    private static MethodInfo _refreshDisplay;

    private static T Active<T>() where T : MonoBehaviour
    {
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>()))
        {
            var item = obj.TryCast<T>();
            if (item != null && item.gameObject.scene.IsValid() && item.gameObject.activeInHierarchy)
                return item;
        }
        return null;
    }

    internal static void OnScene(string scene)
    {
        _back = null;
        Pending.Clear();
        _reported = false;
        if (!BattleProbe.IsBattle(scene) && !BattleProbe.IsResult(scene)) return;
        try
        {
            _loading = Active<Absf.Loading>();
            _transition = Active<Project.TransitionService>();
            var tasks = _loading?._runningElementInfos;
            if (tasks == null) return;
            for (int i = 0; i < tasks.Count; ++i) Pending.Add(tasks[i]);
            var root = _loading.transform;
            var back = root.Find("Back");
            Plugin.Logger.LogInfo($"[BattleUI] scene={scene} root={root.name} display={_loading._loadingDisplay?.name} back={back?.name} pending={Pending.Count} transition={_transition?.name}");
            if (root.name == "Loading(Clone)" && back != null) _back = back.gameObject;
        }
        catch (Exception e) { Plugin.Logger.LogWarning("[BattleUI] " + e.Message); }
    }

    internal static string Summary()
    {
        try
        {
            if (_loading == null) return "loading=null";
            var tasks = _loading._runningElementInfos;
            if (tasks == null) return "tasks=null";
            var sb = new StringBuilder();
            sb.Append("display=").Append(_loading._loadingDisplay != null && _loading._loadingDisplay.activeInHierarchy)
              .Append(" pending=").Append(tasks.Count).Append(" [");
            for (int i = 0; i < tasks.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                var entry = tasks[i];
                var elem = entry?._loadingElement;
                string type = elem == null ? "null" : elem.GetType().Name;
                string state = "";
                try
                {
                    var uni = elem?.TryCast<Absf.LoadingUniTaskElement>();
                    if (uni != null) state = ":U:status=" + uni._task.Status + ":succeeded=" + uni.IsSucceeded + ":canceled=" + uni.IsCanceled;
                    var lazy = elem?.TryCast<Absf.LoadingAsyncLazyElement>();
                    if (lazy != null) state = ":L:status=" + lazy._task.Task.Status + ":succeeded=" + lazy.IsSucceeded + ":canceled=" + lazy.IsCanceled;
                    if (uni == null && lazy == null) state = ":otherOrGeneric";
                }
                catch { }
                bool finished = false;
                try { finished = entry.IsFinished(); } catch { }
                sb.Append(type).Append(state).Append(finished ? ":done" : ":waiting");
            }
            sb.Append("]");
            return sb.ToString();
        }
        catch (Exception e) { return "summaryErr:" + e.GetType().Name + ":" + e.Message; }
    }

    internal static void Filter(Il2CppSystem.Collections.Generic.List<RaycastResult> hits)
    {
        if (BattleProbe.WaitingForTitleDialog)
        {
            FilterTitleDialog(hits);
            return;
        }
        if (_back == null || hits.Count == 0) return;
        try
        {
            if (hits[0].gameObject != _back || _loading == null || _transition == null ||
                _transition._showingTransitionTypes?.Count != 0 ||
                _loading._loadingDisplay == null || _loading._loadingDisplay.activeInHierarchy)
                return;
            var tasks = _loading._runningElementInfos;
            if (tasks == null || tasks.Count == 0 || tasks.Count > Pending.Count) return;
            for (int i = 0; i < tasks.Count; ++i)
            {
                var entry = tasks[i];
                bool known = false;
                foreach (var old in Pending)
                    if (entry.Pointer == old.Pointer) { known = true; break; }
                if (!known) return;
            }
            hits.RemoveAt(0);
            if (!_reported)
            {
                _reported = true;
                Plugin.Logger.LogInfo("[BattleUI] 已排除残留透明遮罩 Loading(Clone)/Back");
            }
        }
        catch (Exception e)
        {
            _back = null;
            Plugin.Logger.LogWarning("[BattleUI] " + e.Message);
        }
    }

    // 标题的 Loading 在等声音提示结束时，隐藏的 Back 仍可能排在确认按钮前。
    // 只调整本次命中列表，保留加载任务、弹窗回调和其它区域的遮挡。
    private static void FilterTitleDialog(Il2CppSystem.Collections.Generic.List<RaycastResult> hits)
    {
        if (hits.Count < 2) return;
        try
        {
            var back = hits[0].gameObject;
            if (back == null || back.name != "Back") return;
            var root = back.transform.parent;
            if (root == null || root.name != "Loading(Clone)") return;
            var loading = root.GetComponent<Absf.Loading>();
            if (loading == null || loading._loadingDisplay == null || loading._loadingDisplay.activeInHierarchy) return;
            var target = hits[1].gameObject;
            if (target == null) return;
            var popup = target.GetComponentInParent<Project.PopupBase>();
            if (popup == null || !popup.gameObject.activeInHierarchy ||
                (popup.TryCast<Project.Notice.SoundCautionPopup>() == null && popup.TryCast<Project.ErrorPopup>() == null))
                return;
            hits.RemoveAt(0);
            if (_titleReported) return;
            _titleReported = true;
            Plugin.Logger.LogInfo("[BattleUI] 标题透明 Loading 已让出点击给 " + popup.name);
        }
        catch (Exception e)
        {
            if (_titleReported) return;
            _titleReported = true;
            Plugin.Logger.LogWarning("[BattleUI] 检查标题遮罩失败: " + e.Message);
        }
    }

    /// <summary>
    /// 直入场景下部分 LoadingUniTaskElement 的底层任务已经是 Succeeded，但包装类的完成标志没有更新，
    /// 导致 Loading 遮罩和透明 Back 永远不消失。只移除底层 UniTask/AsyncLazy 状态确实为 Succeeded 的条目，
    /// 不触碰仍在 Pending 的任务，然后调用原生 RefreshLoadingDisplay 刷新显示。
    /// </summary>
    internal static void SweepCompleted()
    {
        if (_loading == null) return;
        try
        {
            var tasks = _loading._runningElementInfos;
            if (tasks == null) return;
            bool removed = false;
            for (int i = tasks.Count - 1; i >= 0; i--)
            {
                var entry = tasks[i];
                if (entry == null) continue;
                bool finished = false;
                try { finished = entry.IsFinished(); } catch { }
                if (finished) continue;
                var elem = entry._loadingElement;
                var uni = elem?.TryCast<Absf.LoadingUniTaskElement>();
                bool succeeded = false;
                string taskState = "";
                try
                {
                    if (uni != null)
                    {
                        var st = uni._task.Status;
                        taskState = "UniTask:" + st;
                        succeeded = st == UniTaskStatus.Succeeded;
                    }
                    else
                    {
                        var lazy = elem?.TryCast<Absf.LoadingAsyncLazyElement>();
                        if (lazy != null)
                        {
                            var st = lazy._task.Task.Status;
                            taskState = "AsyncLazy:" + st;
                            succeeded = st == UniTaskStatus.Succeeded;
                        }
                    }
                }
                catch { }
                if (!succeeded) continue;
                try
                {
                    tasks.RemoveAt(i);
                    removed = true;
                    _fixedCompleted++;
                    if (_fixedCompleted <= 10)
                        Plugin.Logger?.LogInfo("[BattleUI] 已移除底层已完成但包装未收尾的加载任务 #" + _fixedCompleted +
                            " kind=" + taskState + " remaining=" + tasks.Count);
                }
                catch (Exception e)
                {
                    if (_fixedCompleted < 3)
                        Plugin.Logger?.LogWarning("[BattleUI] 移除已完成加载任务失败: " + e.GetType().Name + ": " + e.Message);
                }
            }
            if (removed)
            {
                try
                {
                    if (_refreshDisplay == null)
                        _refreshDisplay = AccessTools.Method(typeof(Absf.Loading), "RefreshLoadingDisplay");
                    _refreshDisplay?.Invoke(_loading, null);
                }
                catch (Exception e) { Plugin.Logger?.LogWarning("[BattleUI] RefreshLoadingDisplay 失败: " + e.Message); }
            }
        }
        catch (Exception e)
        {
            if (_fixedCompleted < 3)
                Plugin.Logger?.LogWarning("[BattleUI] SweepCompleted 失败: " + e.GetType().Name + ": " + e.Message);
        }
    }
}
