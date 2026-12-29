using System;
using DG.Tweening;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace FrameWork
{
    public class UiActor: Actor
    {
        private const float OpenScaleDuration = 0.22f;
        private const float OpenFadeDuration = 0.15f;
        private const float OpenBgFadeDuration = 0.18f;
        private const float OpenStartScale = 0.90f;
        private const float OpenBackOvershoot = 1.15f;

        private const float CloseScaleDuration = 0.14f;
        private const float CloseFadeDuration = 0.12f;
        private const float CloseBgFadeDuration = 0.14f;
        private const float CloseEndScale = 0.92f;

        protected Tweener animTweener;
        protected Tweener viewCanvasTweener;
        protected Tweener bgTweener;
        private bool _animRefsCached;
        private bool _isClosing;
        private Transform _bgTransform;
        private CanvasGroup _bgCanvasGroup;
        private bool _bgInitialBlocksRaycasts = true;
        private Transform _viewTransform;
        private CanvasGroup _viewCanvasGroup;
        private bool _viewInitialBlocksRaycasts = true;
        private RectTransform _rectTransform;

        protected UiActor(): base() {}
        protected UiActor(Transform trans): base(trans) {}

        private void EnsureAnimRefs()
        {
            if (_animRefsCached || GetGameObject() == null) return;
            _animRefsCached = true;
            _bgTransform = transform.Find("Bg");
            if (_bgTransform != null)
            {
                _bgCanvasGroup = _bgTransform.GetComponent<CanvasGroup>();
                if (_bgCanvasGroup != null) _bgInitialBlocksRaycasts = _bgCanvasGroup.blocksRaycasts;
            }
            _viewTransform = transform.Find("View");
            if (_viewTransform != null)
            {
                _viewCanvasGroup = _viewTransform.GetComponent<CanvasGroup>();
                if (_viewCanvasGroup != null) _viewInitialBlocksRaycasts = _viewCanvasGroup.blocksRaycasts;
            }
        }

        private void KillAnimTweens()
        {
            if (animTweener != null)
            {
                animTweener.Kill();
                animTweener = null;
            }
            if (viewCanvasTweener != null)
            {
                viewCanvasTweener.Kill();
                viewCanvasTweener = null;
            }
            if (bgTweener != null)
            {
                bgTweener.Kill();
                bgTweener = null;
            }
        }

        private void SetAnimRaycasts(bool enabled)
        {
            if (_bgCanvasGroup != null)
                _bgCanvasGroup.blocksRaycasts = enabled && _bgInitialBlocksRaycasts;
            if (_viewCanvasGroup != null)
                _viewCanvasGroup.blocksRaycasts = enabled && _viewInitialBlocksRaycasts;
        }


        public virtual void Open(object[] objects)
        {
        }

        public virtual void OpenAnim()
        {
            EnsureAnimRefs();
            _isClosing = false;
            KillAnimTweens();
            SetAnimRaycasts(true);

            var go = GetGameObject();
            if (go == null) return;

            if (_bgCanvasGroup != null)
            {
                _bgCanvasGroup.alpha = 0f;
                bgTweener = _bgCanvasGroup
                    .DOFade(1f, OpenBgFadeDuration)
                    .SetEase(Ease.OutQuad)
                    .SetUpdate(true)
                    .SetLink(go);
            }

            if (_viewTransform != null)
            {
                _viewTransform.localScale = new Vector3(OpenStartScale, OpenStartScale, 1f);
                animTweener = _viewTransform
                    .DOScale(Vector3.one, OpenScaleDuration)
                    .SetEase(Ease.OutBack, OpenBackOvershoot)
                    .SetUpdate(true)
                    .SetLink(go);

                if (_viewCanvasGroup != null)
                {
                    _viewCanvasGroup.alpha = 0f;
                    viewCanvasTweener = _viewCanvasGroup
                        .DOFade(1f, OpenFadeDuration)
                        .SetEase(Ease.OutQuad)
                        .SetUpdate(true)
                        .SetLink(go);
                }
            }
        }


        public void ResetRect()
        {
            if (_rectTransform == null) _rectTransform = transform.GetComponent<RectTransform>();
            if (_rectTransform != null)
            {
                _rectTransform.offsetMin = Vector2.zero;
                _rectTransform.offsetMax = Vector2.zero;
            }
        }
        
        
        public override void Start()
        {
            base.Start();
        }

        public override void OnDisable()
        {
            base.OnDisable();
            _isClosing = false;
            KillAnimTweens();
            SetAnimRaycasts(true);
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            _isClosing = false;
            KillAnimTweens();
            UiManager.ForgetUi(this);
        }

        protected virtual void ShowUi(int index)
        {
            if (index.Equals(GetIndex()))
            {
                if (ReferenceEquals(UiManager.GetUiByType(GetType()), this))
                    UiManager.OpenUi(GetType()).Forget(Debug.LogException);
                else if (GetGameObject() != null) GetGameObject().SetActive(true);
            }
        }

        protected virtual void HideUi(int index)
        {
            if (index.Equals(GetIndex())|| index==-1)
            {
                if (ReferenceEquals(UiManager.GetUiByType(GetType()), this))
                    UiManager.HideUi(GetType());
                else if (GetGameObject() != null) GetGameObject().SetActive(false);
            }
        }
        
        protected virtual void RemoveUi(int index)
        {
            if (index.Equals(GetIndex())||index==-1)
            {
                if (ReferenceEquals(UiManager.GetUiByType(GetType()), this))
                    UiManager.RemoveUi(GetType());
                else ABMrg.ReleaseInstantiate(GetGameObject());
            }
        }
        
        public void CloseUi()
        {
            if (_isClosing) return;
            CloseAnim(() => UiManager.HideUi(GetIndex()));
        }

        protected virtual void CloseAnim(Action end=null)
        {
            EnsureAnimRefs();
            if (_isClosing) return;
            _isClosing = true;
            KillAnimTweens();
            SetAnimRaycasts(false);

            var go = GetGameObject();
            if (go == null)
            {
                _isClosing = false;
                end?.Invoke();
                return;
            }

            if (_bgCanvasGroup != null)
            {
                bgTweener = _bgCanvasGroup
                    .DOFade(0f, CloseBgFadeDuration)
                    .SetEase(Ease.OutQuad)
                    .SetUpdate(true)
                    .SetLink(go);
            }

            if (_viewTransform != null)
            {
                animTweener = _viewTransform
                    .DOScale(new Vector3(CloseEndScale, CloseEndScale, 1f), CloseScaleDuration)
                    .SetEase(Ease.InQuad)
                    .SetUpdate(true)
                    .SetLink(go)
                    .OnComplete(() =>
                    {
                        _isClosing = false;
                        end?.Invoke();
                    });

                if (_viewCanvasGroup != null)
                {
                    viewCanvasTweener = _viewCanvasGroup
                        .DOFade(0f, CloseFadeDuration)
                        .SetEase(Ease.OutQuad)
                        .SetUpdate(true)
                        .SetLink(go);
                }
            }
            else if (bgTweener != null)
            {
                bgTweener.OnComplete(() =>
                {
                    _isClosing = false;
                    end?.Invoke();
                });
            }
            else
            {
                _isClosing = false;
                end?.Invoke();
            }
        }
        
        public virtual void OnClose()
        {
            _isClosing = false;
            KillAnimTweens();
            SetAnimRaycasts(true);
        }
        
    }
}
