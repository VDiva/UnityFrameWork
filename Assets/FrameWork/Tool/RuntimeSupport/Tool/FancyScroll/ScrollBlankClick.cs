using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FancyScrollView
{
    /// <summary>挂在滑动区域上：点击空白处（非拖动）时回调，用于点击空白关闭界面。</summary>
    public sealed class ScrollBlankClick : MonoBehaviour, IPointerClickHandler
    {
        public event Action Clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging)
                return;
            Clicked?.Invoke();
        }
    }
}
