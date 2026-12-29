using System;
using System.Runtime.InteropServices;
using AOT;
using UnityEngine;

namespace WeChatWASM
{
    /// <summary>微信小游戏畅玩权益（免广告卡 AdSkipCard）AOT 桥接层。</summary>
    public static class WXAdSkipCardBridge
    {
        [Serializable]
        private sealed class JsEventPayload
        {
            public string type;
            public bool ok;
            public bool hasEquity;
            public string endDate;
            public string result;
            public int errCode;
            public string errMsg;
            public string raw;
        }

        public struct LoadCallbackData
        {
            public bool Success;
            public int ErrCode;
            public string ErrMsg;
            public string RawJson;
        }

        public struct CloseCallbackData
        {
            public bool Success;
            /// <summary>微信返回的关闭结果，例如 pay_success / pay_cancel。</summary>
            public string Result;
            public int ErrCode;
            public string ErrMsg;
            public string RawJson;
        }

        public struct BenefitCallbackData
        {
            public bool Success;
            public bool HasEquity;
            public string EndDate;
            public int ErrCode;
            public string ErrMsg;
            public string RawJson;
        }

        private static bool _callbackRegistered;
        private static Action<LoadCallbackData> _pendingLoad;
        private static Action<CloseCallbackData> _pendingShow;
        private static Action<BenefitCallbackData> _pendingBenefit;

        /// <summary>畅玩卡被核销使用成功时触发（参数为微信原始 JSON）。</summary>
        public static event Action<string> OnCardUsed;

        /// <summary>畅玩卡组件出现异步错误时触发（errCode, errMsg）。</summary>
        public static event Action<int, string> OnCardError;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void WX_AdSkipCard_SetCallback(Action<string> callback);

        [DllImport("__Internal")]
        private static extern int WX_AdSkipCard_IsSupported();

        [DllImport("__Internal")]
        private static extern void WX_AdSkipCard_Load();

        [DllImport("__Internal")]
        private static extern void WX_AdSkipCard_Show();

        [DllImport("__Internal")]
        private static extern void WX_AdSkipCard_GetBenefitInfo();
#endif

        public static bool IsSupported()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return WX_AdSkipCard_IsSupported() == 1;
#else
            return false;
#endif
        }

        public static void Load(Action<LoadCallbackData> onComplete)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            EnsureCallbackRegistered();
            _pendingLoad += onComplete;
            WX_AdSkipCard_Load();
#else
            onComplete?.Invoke(new LoadCallbackData
            {
                Success = false,
                ErrCode = -9000,
                ErrMsg = "仅微信小游戏真机/WebGL 环境支持 AdSkipCard"
            });
#endif
        }

        public static void Show(Action<CloseCallbackData> onComplete)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            EnsureCallbackRegistered();
            _pendingShow += onComplete;
            WX_AdSkipCard_Show();
#else
            onComplete?.Invoke(new CloseCallbackData
            {
                Success = false,
                ErrCode = -9000,
                ErrMsg = "仅微信小游戏真机/WebGL 环境支持 AdSkipCard"
            });
#endif
        }

        public static void GetBenefitInfo(Action<BenefitCallbackData> onComplete)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            EnsureCallbackRegistered();
            _pendingBenefit += onComplete;
            WX_AdSkipCard_GetBenefitInfo();
#else
            onComplete?.Invoke(new BenefitCallbackData
            {
                Success = false,
                HasEquity = false,
                EndDate = string.Empty,
                ErrCode = -9000,
                ErrMsg = "仅微信小游戏真机/WebGL 环境支持 AdSkipCard"
            });
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static void EnsureCallbackRegistered()
        {
            if (_callbackRegistered) return;
            _callbackRegistered = true;
            WX_AdSkipCard_SetCallback(OnJsEvent);
        }

        [MonoPInvokeCallback(typeof(Action<string>))]
        private static void OnJsEvent(string json)
        {
            if (string.IsNullOrEmpty(json)) return;

            JsEventPayload evt;
            try
            {
                evt = JsonUtility.FromJson<JsEventPayload>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WXAdSkipCard] 解析事件失败：{ex.Message}");
                return;
            }

            if (evt == null) return;

            switch (evt.type)
            {
                case "load":
                {
                    var cb = _pendingLoad;
                    _pendingLoad = null;
                    cb?.Invoke(new LoadCallbackData
                    {
                        Success = evt.ok,
                        ErrCode = evt.errCode,
                        ErrMsg = evt.errMsg,
                        RawJson = evt.raw
                    });
                    break;
                }
                case "show":
                    Debug.Log($"[WXAdSkipCard] 购买半屏弹窗已展示");
                    break;
                case "close":
                {
                    var cb = _pendingShow;
                    _pendingShow = null;
                    cb?.Invoke(new CloseCallbackData
                    {
                        Success = true,
                        Result = evt.result,
                        ErrCode = 0,
                        ErrMsg = string.Empty,
                        RawJson = evt.raw
                    });
                    break;
                }
                case "benefit":
                {
                    var cb = _pendingBenefit;
                    _pendingBenefit = null;
                    cb?.Invoke(new BenefitCallbackData
                    {
                        Success = evt.ok,
                        HasEquity = evt.hasEquity,
                        EndDate = evt.endDate,
                        ErrCode = evt.errCode,
                        ErrMsg = evt.errMsg,
                        RawJson = evt.raw
                    });
                    break;
                }
                case "use":
                    Debug.Log($"[WXAdSkipCard] 畅玩卡消耗成功");
                    OnCardUsed?.Invoke(evt.raw);
                    break;
                case "error":
                {
                    Debug.LogWarning($"[WXAdSkipCard] 组件错误：code={evt.errCode}, msg={evt.errMsg}");
                    OnCardError?.Invoke(evt.errCode, evt.errMsg);

                    var loadCb = _pendingLoad;
                    if (loadCb != null)
                    {
                        _pendingLoad = null;
                        loadCb.Invoke(new LoadCallbackData
                        {
                            Success = false,
                            ErrCode = evt.errCode,
                            ErrMsg = evt.errMsg,
                            RawJson = evt.raw
                        });
                    }

                    var showCb = _pendingShow;
                    if (showCb != null)
                    {
                        _pendingShow = null;
                        showCb.Invoke(new CloseCallbackData
                        {
                            Success = false,
                            Result = string.Empty,
                            ErrCode = evt.errCode,
                            ErrMsg = evt.errMsg,
                            RawJson = evt.raw
                        });
                    }
                    break;
                }
            }
        }
#endif
    }
}
