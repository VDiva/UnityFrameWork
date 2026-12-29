using System;
using UnityEngine;

namespace FancyScrollView
{
    public enum CommonGridStartCorner
    {
        UpperLeft,
        UpperRight,
        LowerLeft,
        LowerRight,
        /// <summary>交叉轴居中（竖向滚动=靠上水平居中；横向滚动=靠左垂直居中）</summary>
        UpperCenter,
        /// <summary>交叉轴居中（竖向滚动=靠下水平居中；横向滚动=靠右垂直居中）</summary>
        LowerCenter
    }

    public sealed class CommonGridScrollContext : FancyGridViewContext
    {
        public Action<int, GameObject> BindItem;
        public Action<int, GameObject> ClickItem;
        public RectTransform Viewport;
        public ScrollDirection Direction;
        public CommonGridStartCorner StartCorner;
        public int CrossAxisCount;
        public float CrossAxisSpacing;
        public Vector2 CellSize;
        public int TotalCount;
    }
}
