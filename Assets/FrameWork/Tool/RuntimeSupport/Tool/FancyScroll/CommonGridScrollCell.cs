using System;
using UnityEngine;
using UnityEngine.UI;

namespace FancyScrollView
{
    /// <summary>直接挂在 Grid Cell Prefab 根节点。</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class CommonGridScrollCell : FancyGridViewCell<int, CommonGridScrollContext>
    {
        [SerializeField] private Button clickButton;

        public event Action<int, GameObject> ContentUpdated;
        public event Action<int, GameObject> Clicked;

        public override void Initialize()
        {
            if (clickButton != null)
                clickButton.onClick.AddListener(OnClicked);
        }
        
        public override void UpdateContent(int index)
        {
            Context.BindItem?.Invoke(index, gameObject);
            ContentUpdated?.Invoke(index, gameObject);
        }

        private void OnClicked()
        {
            Context.ClickItem?.Invoke(Index, gameObject);
            Clicked?.Invoke(Index, gameObject);
        }

        protected override void UpdatePosition(float normalizedPosition, float localPosition)
        {
            base.UpdatePosition(normalizedPosition, localPosition);
            if (Context.Viewport == null)
                return;

            bool fromRight = Context.StartCorner is CommonGridStartCorner.UpperRight or
                CommonGridStartCorner.LowerRight;
            bool fromLower = Context.StartCorner is CommonGridStartCorner.LowerLeft or
                CommonGridStartCorner.LowerRight or CommonGridStartCorner.LowerCenter;
            bool center = Context.StartCorner is CommonGridStartCorner.UpperCenter or
                CommonGridStartCorner.LowerCenter;
            Vector3 position = transform.localPosition;

            // 居中模式：未排满的行整体居中
            float rowShift = 0f;
            int crossCount = Mathf.Max(1, Context.CrossAxisCount);
            if (center && Context.TotalCount > 0)
            {
                int rowStart = Index / crossCount * crossCount;
                int itemsInRow = Mathf.Clamp(Context.TotalCount - rowStart, 1, crossCount);
                float cellCross = Context.Direction == ScrollDirection.Vertical
                    ? Context.CellSize.x : Context.CellSize.y;
                rowShift = (crossCount - itemsInRow) * (cellCross + Context.CrossAxisSpacing) * 0.5f;
            }

            if (Context.Direction == ScrollDirection.Vertical)
            {
                if (fromRight) position.x = -position.x;
                float groupWidth = Context.CrossAxisCount * Context.CellSize.x +
                                   (Context.CrossAxisCount - 1) * Context.CrossAxisSpacing;
                float offset = center ? 0f : Mathf.Max(0f, Context.Viewport.rect.width - groupWidth) * 0.5f;
                position.x += fromRight ? offset : -offset;
                position.x += rowShift;
                if (fromLower) position.y = -position.y;
            }
            else
            {
                if (fromLower) position.y = -position.y;
                float groupHeight = Context.CrossAxisCount * Context.CellSize.y +
                                    (Context.CrossAxisCount - 1) * Context.CrossAxisSpacing;
                float offset = center ? 0f : Mathf.Max(0f, Context.Viewport.rect.height - groupHeight) * 0.5f;
                position.y += fromLower ? -offset : offset;
                position.y += fromLower ? rowShift : -rowShift;
                if (fromRight || Context.StartCorner == CommonGridStartCorner.LowerCenter)
                    position.x = -position.x;
            }

            transform.localPosition = position;
        }
    }
}
