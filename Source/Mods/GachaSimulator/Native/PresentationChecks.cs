using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DotAbyssGacha;

// 只在 -NativeTest 下采样原生组件，不读屏、不额外绘制任何效果。
internal sealed partial class GachaOverlay
{
    private void SampleGlow()
    {
        _nextGlow=Time.unscaledTime+.05f;
        for (int i=0;i<_current.Count;i++)
        {
            var slot=_current.Count==1 ? _rewardView._thumbnailOne : _rewardView._thumbnails[i];
            var fx=slot._effectRoot;
            if (fx==null || !fx.activeInHierarchy) continue;
            var image=fx.GetComponentsInChildren<Image>().FirstOrDefault(x=>x.isActiveAndEnabled);
            if (image==null || image.canvasRenderer.cull) continue;
            int bit=1<<i;
            float alpha=image.color.a*image.canvasRenderer.GetInheritedAlpha();
            if (alpha>.7f && (_litCards & bit)==0)
            {
                _litCards|=bit;
                Trace($"glow {i+1} {image.name} alpha={alpha:F2} t={Time.unscaledTime-_started:F2} material={image.material?.name}");
            }
            if (alpha<.1f && (_litCards & bit)!=0) _dimmedCards|=bit;
            if ((_sparklingCards & bit)!=0) continue;
            int particles=fx.GetComponentsInChildren<ParticleSystem>().Sum(p=>p.particleCount);
            if (particles>0)
            {
                _sparklingCards|=bit;
                Trace($"particles {i+1} {image.name} count={particles} t={Time.unscaledTime-_started:F2}");
            }
        }
    }
    private void SampleLight()
    {
        _nextSample=Time.unscaledTime+.28f;
        if (Time.unscaledTime-_started>1f) return;
        var images=_root.GetComponentsInChildren<Image>();
        var masks=images.Where(x=>x!=_floor && x.isActiveAndEnabled && !x.canvasRenderer.cull &&
            x.rectTransform.rect.width>=1680 && x.rectTransform.rect.height>=920).Take(5)
            .Select(x=>$"{x.name}({x.sprite?.name})={x.color.r:F2}/{x.color.a*x.canvasRenderer.GetInheritedAlpha():F2}");
        Trace($"light {Time.unscaledTime-_started:F2} floor={_floor.canvasRenderer.GetInheritedAlpha():F2} "+string.Join(" ",masks));
    }
    private void CheckFloor()
    {
        var alpha=_floor.canvasRenderer.GetInheritedAlpha()*_floor.color.a;
        Trace($"floor visible={_floor.isActiveAndEnabled} cull={_floor.canvasRenderer.cull} alpha={alpha:F3} tint={_floor.color} pos={_floor.transform.position} scale={_floor.transform.lossyScale} state={_backdrop.GetCurrentAnimatorStateInfo(0).shortNameHash}");
        if (!_floor.isActiveAndEnabled || _floor.canvasRenderer.cull || alpha<.95f)
            throw new InvalidOperationException("场景背景未正常显示");
    }
    private void AuditPresentation()
    {
        if (_shield!=null || _view.Ui.Screen!=GachaScreen.NativePlayback || _view.Ui.AnimationPhase!=GachaAnimationPhase.Idle)
            throw new InvalidOperationException("检测到自制动画或输入冲突");
        CheckFloor();
        if (_stage==9) return;
        var go=_stage==7 ? _tavern.gameObject : _emblems.gameObject;
        var meshes=go.GetComponentsInChildren<Renderer>();
        Trace($"active meshes={meshes.Length} visible={meshes.Count(r=>r.isVisible)}");
    }
    private bool CanTap(Project.AppButton button)
    {
        if (button==null || !button.gameObject.activeInHierarchy) return false;
        var rect=button.GetComponent<RectTransform>();
        var c=button.GetComponentInParent<Canvas>().rootCanvas;
        var camera=c.renderMode==RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        var point=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));
        var ev=EventSystem.current;
        if (ev==null) { Trace("no EventSystem"); return false; }
        var data=new PointerEventData(ev){position=point};
        var hits=new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        ev.RaycastAll(data,hits);
        var hit=hits.Count==0 ? null : hits[0].gameObject;
        bool ok=hit!=null && hit.GetComponentInParent<Project.AppButton>()==button;
        Trace($"ray {button.name} ({point.x:F0},{point.y:F0}) active={button.interactable} canvas={c.name} top={hit?.name} root={hit?.transform.root.name} ok={ok}");
        return ok && button.interactable;
    }
    private void CheckNativeResult()
    {
        if (_shield!=null || _view.Ui.Screen!=GachaScreen.NativePlayback) throw new InvalidOperationException("自制页抢占原生结果");
        CheckFloor();
        var slots=_rewardView._thumbnails;
        var single=_rewardView._thumbnailOne;
        var token=_rewardView._tokenUI;
        int count=0;
        for (int i=0;i<_current.Count;i++)
        {
            var slot=_current.Count==1 ? single : slots[i];
            var image=slot._characterImage;
            if (image.isActiveAndEnabled && image.sprite!=null && !image.canvasRenderer.cull &&
                image.canvasRenderer.GetInheritedAlpha()>.95f) count++;
            if (slot._effectRoot.activeInHierarchy) throw new InvalidOperationException($"第 {i+1} 张入场高光未消失");
            if (_current.Items[i].IsNew) continue;
            if (!slot._itemImage.isActiveAndEnabled || slot._itemImage.sprite==null)
                throw new InvalidOperationException($"第 {i+1} 张缺少重复转换图标");
        }
        int mask=(1<<_current.Count)-1;
        Trace($"glow summary lit={_litCards:X} faded={_dimmedCards:X} spark={_sparklingCards:X}");
        if (_litCards!=mask || _dimmedCards!=mask || (_round==0 && (_sparklingCards & 3)!=3))
            throw new InvalidOperationException("卡片高光、淡出或 SSR 粒子不完整");
        Trace($"result thumbnails={count} current={_rewardView.CurrentGachaId} single={single.gameObject.activeInHierarchy} again={_rewardView._againButton.gameObject.activeInHierarchy}");
        Trace($"token visible={token.activeInHierarchy} {_rewardView._tokenImage.sprite?.name} {_rewardView._tokenBeforeCount.text} -> {_rewardView._tokenAfterCount.text}");
        if (_current.PointType>0 && (!token.activeInHierarchy || _rewardView._tokenImage.sprite==null ||
            _rewardView._tokenBeforeCount.text!=_current.MileageBefore.ToString() ||
            !_rewardView._tokenAfterCount.text.Contains(_current.MileageAfter.ToString())))
            throw new InvalidOperationException("抽卡点数未显示");
        if (count!=_current.Count || single.gameObject.activeInHierarchy!=(_current.Count==1) ||
            !CanTap(_rewardView._topButton)) throw new InvalidOperationException("原生结果页尚未就绪");
        if (!CanTap(_rewardView._rateButton)) throw new InvalidOperationException("提供割合按钮不可点击");
        if (_round==0)
        {
            if (!CanTap(_rewardView._againButton)) throw new InvalidOperationException("再抽一次不可点击");
            _rewardView._againButton.onClick.Invoke();
            if (_action!="again") throw new InvalidOperationException("再抽一次回调无效");
        }
        else
        {
            _rewardView._topButton.onClick.Invoke();
            if (_action!="top") throw new InvalidOperationException("原生返回按钮回调无效");
        }
    }
}
