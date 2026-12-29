#if Dy_MINIGAME_BUILD && !UNITY_EDITOR
using TMPro;
using TTSDK;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FrameWork.Platform.DouYin
{
    /// <summary>
    /// 抖音小游戏 TMP_InputField 虚拟键盘适配器。
    /// 自动监听当前 EventSystem 选中的输入框，拉起抖音原生输入键盘并同步文本与确认回调。
    /// </summary>
    public sealed class DouYinMiniGameKeyboard : MonoBehaviour
    {
        private static DouYinMiniGameKeyboard _instance;

        private TMP_InputField _activeInput;
        private bool _keyboardVisible;
        private bool _switchingInput;

        private TTKeyboard.OnKeyboardInputEvent _onInput;
        private TTKeyboard.OnKeyboardConfirmEvent _onConfirm;
        private TTKeyboard.OnKeyboardCompleteEvent _onComplete;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            EnsureInstance();
        }

        internal static DouYinMiniGameKeyboard EnsureInstance()
        {
            if (_instance != null)
                return _instance;

            _instance = FindFirstObjectByType<DouYinMiniGameKeyboard>();
            if (_instance != null)
                return _instance;

            var root = new GameObject(nameof(DouYinMiniGameKeyboard));
            DontDestroyOnLoad(root);
            _instance = root.AddComponent<DouYinMiniGameKeyboard>();
            return _instance;
        }

        /// <summary>发送完成后清空输入，并防止原生键盘的结束回调写回旧内容。</summary>
        public static void ClearInput(TMP_InputField input)
        {
            if (input == null)
                return;

            var keyboard = _instance != null ? _instance : FindFirstObjectByType<DouYinMiniGameKeyboard>();
            if (keyboard != null && ReferenceEquals(keyboard._activeInput, input))
            {
                // HideKeyboard 会触发 complete；必须先解除输入目标，避免旧内容回写。
                keyboard._activeInput = null;
                keyboard._switchingInput = true;
                TT.HideKeyboard(
                    onSuccess: () =>
                    {
                        if (keyboard == null) return;
                        keyboard._keyboardVisible = false;
                        keyboard._switchingInput = false;
                    },
                    onError: _ =>
                    {
                        if (keyboard == null) return;
                        keyboard._keyboardVisible = false;
                        keyboard._switchingInput = false;
                    });
            }

            Deselect(input);

            if (input.isActiveAndEnabled)
                input.DeactivateInputField();
            input.text = string.Empty;
            if (input.isActiveAndEnabled && input.textComponent != null && input.textComponent.textInfo != null)
                input.caretPosition = 0;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            _onInput = OnKeyboardInput;
            _onConfirm = OnKeyboardConfirm;
            _onComplete = OnKeyboardComplete;
            TT.OnKeyboardInput += _onInput;
            TT.OnKeyboardConfirm += _onConfirm;
            TT.OnKeyboardComplete += _onComplete;
        }

        private void Update()
        {
            if (_switchingInput)
                return;

            TMP_InputField selected = GetSelectedInputField();
            if (selected != null && (!selected.isActiveAndEnabled || !selected.interactable || selected.readOnly))
                selected = null;

            if (ReferenceEquals(selected, _activeInput))
            {
                if (_activeInput != null && (!_activeInput.isActiveAndEnabled || !_activeInput.interactable))
                    HideActiveKeyboard(null);
                return;
            }

            if (_keyboardVisible)
            {
                HideActiveKeyboard(selected);
                return;
            }

            _activeInput = null;
            if (selected != null)
                ShowKeyboard(selected);
        }

        private void HideActiveKeyboard(TMP_InputField nextInput)
        {
            _switchingInput = true;
            _activeInput = null;
            void OnHidden()
            {
                _keyboardVisible = false;
                _switchingInput = false;
                if (nextInput != null && nextInput.isActiveAndEnabled && nextInput.interactable && !nextInput.readOnly)
                    ShowKeyboard(nextInput);
            }

            TT.HideKeyboard(
                onSuccess: OnHidden,
                onError: _ => OnHidden());
        }

        private static TMP_InputField GetSelectedInputField()
        {
            GameObject selected = EventSystem.current?.currentSelectedGameObject;
            return selected == null ? null : selected.GetComponentInParent<TMP_InputField>();
        }

        private void ShowKeyboard(TMP_InputField input)
        {
            _activeInput = input;
            input.ActivateInputField();

            bool isMultiple = input.lineType != TMP_InputField.LineType.SingleLine;
            var options = new TTKeyboard.ShowKeyboardOptions
            {
                defaultValue = input.text ?? string.Empty,
                maxLength = input.characterLimit > 0 ? input.characterLimit : 140,
                multiple = isMultiple,
                confirmHold = false,
                confirmType = isMultiple ? "done" : "send"
            };

            TT.ShowKeyboard(
                options,
                onSuccess: () =>
                {
                    if (ReferenceEquals(_activeInput, input))
                        _keyboardVisible = true;
                },
                onError: errMsg =>
                {
                    if (ReferenceEquals(_activeInput, input))
                    {
                        _keyboardVisible = false;
                        _activeInput = null;
                    }
                    Debug.LogWarning($"[DouYinKeyboard] 抖音虚拟键盘打开失败：{errMsg}");
                });
        }

        private void OnKeyboardInput(string value)
        {
            SetInputText(value);
        }

        private void OnKeyboardConfirm(string value)
        {
            SetInputText(value);
            if (_activeInput == null)
                return;

            TMP_InputField input = _activeInput;
            _activeInput = null;
            _keyboardVisible = false;
            input.onSubmit?.Invoke(input.text);
            if (input.isActiveAndEnabled)
                input.DeactivateInputField();
            Deselect(input);
        }

        private void OnKeyboardComplete(string value)
        {
            SetInputText(value);
            if (_activeInput != null)
            {
                TMP_InputField input = _activeInput;
                _activeInput = null;
                if (input.isActiveAndEnabled)
                    input.DeactivateInputField();
                Deselect(input);
            }
            _keyboardVisible = false;
        }

        private void SetInputText(string value)
        {
            if (_activeInput == null || !_activeInput.isActiveAndEnabled)
                return;

            _activeInput.text = value ?? string.Empty;
            if (_activeInput.textComponent != null && _activeInput.textComponent.textInfo != null)
                _activeInput.caretPosition = _activeInput.text.Length;
        }

        private static void Deselect(TMP_InputField input)
        {
            GameObject selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && selected.GetComponentInParent<TMP_InputField>() == input)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            if (_onInput != null)
                TT.OnKeyboardInput -= _onInput;
            if (_onConfirm != null)
                TT.OnKeyboardConfirm -= _onConfirm;
            if (_onComplete != null)
                TT.OnKeyboardComplete -= _onComplete;
        }
    }
}
#endif
