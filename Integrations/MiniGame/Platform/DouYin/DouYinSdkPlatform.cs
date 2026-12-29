#if Dy_MINIGAME_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using Cysharp.Threading.Tasks;
using TTSDK;
using TTSDK.UNBridgeLib.LitJson;
using UnityEngine;

namespace FrameWork.Sdk
{
    /// <summary>抖音小游戏平台 SDK 实现（基于 TTSDK）。</summary>
    public sealed class DouYinSdkPlatform : DefaultSdkPlatform
    {
        private SdkRuntimeInfo _cachedRuntimeInfo;
        private TTRewardedVideoAd _rewardedAd;
        private string _rewardedAdUnitId;
        private bool _isRewardedLoaded;
        private bool _isShowingRewardedAd;

        private TTInterstitialAd _preloadedInterstitialAd;
        private string _preloadedInterstitialAdUnitId;
        private bool _isShowingInterstitialAd;

        public DouYinSdkPlatform() : base(SdkPlatformType.DouYinMiniGame)
        {
        }

        // ==================== 窗口、胶囊与运行环境信息 ====================

        public override SdkWindowMetrics GetWindowMetrics()
        {
            TTSystemInfo sys = null;
            try
            {
                sys = TT.GetSystemInfo();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SdkMrg][DY] GetSystemInfo 失败：{ex.Message}");
            }

            if (sys == null || sys.screenHeight <= 0 || sys.screenWidth <= 0)
            {
                float fallbackWidth = Screen.width;
                float fallbackHeight = Screen.height;
                Rect unitySafe = Screen.safeArea;
                float topInset = fallbackHeight > 0f ? Mathf.Max(0f, fallbackHeight - unitySafe.yMax) : 0f;
                return new SdkWindowMetrics
                {
                    WindowWidth = fallbackWidth,
                    WindowHeight = fallbackHeight,
                    ScreenWidth = fallbackWidth,
                    ScreenHeight = fallbackHeight,
                    PixelRatio = 1f,
                    StatusBarHeight = topInset,
                    SafeArea = new Rect(unitySafe.x, topInset, unitySafe.width > 0f ? unitySafe.width : fallbackWidth, unitySafe.height > 0f ? unitySafe.height : Mathf.Max(0f, fallbackHeight - topInset))
                };
            }

            float screenWidth = sys.screenWidth;
            float screenHeight = sys.screenHeight;
            float pixelRatio = sys.pixelRatio > 0 ? (float)sys.pixelRatio : 1f;
            float statusBarHeight = sys.statusBarHeight > 0 ? sys.statusBarHeight : 0f;

            var safe = sys.safeArea;
            float safeW = safe.width > 0 ? safe.width : Mathf.Max(0f, safe.right - safe.left);
            float safeH = safe.height > 0 ? safe.height : Mathf.Max(0f, safe.bottom - safe.top);
            Rect safeArea;
            if (safeW > 0f && safeH > 0f)
                safeArea = new Rect(safe.left, safe.top, safeW, safeH);
            else if (safe.top > 0)
                safeArea = new Rect(0f, safe.top, screenWidth, Mathf.Max(0f, screenHeight - safe.top));
            else
                safeArea = new Rect(0f, statusBarHeight, screenWidth, Mathf.Max(0f, screenHeight - statusBarHeight));

            return new SdkWindowMetrics
            {
                WindowWidth = screenWidth,
                WindowHeight = screenHeight,
                ScreenWidth = screenWidth,
                ScreenHeight = screenHeight,
                PixelRatio = pixelRatio,
                StatusBarHeight = statusBarHeight,
                SafeArea = safeArea
            };
        }

        public override SdkMenuButtonRect GetMenuButtonRect()
        {
            try
            {
                JsonData layout = TT.GetMenuButtonLayout();
                if (layout == null || !layout.IsObject)
                    return default;
                if (layout.ContainsKey("data") && layout["data"] != null && layout["data"].IsObject)
                    layout = layout["data"];

                float left = ReadJsonFloat(layout, "left");
                float top = ReadJsonFloat(layout, "top");
                float right = ReadJsonFloat(layout, "right");
                float bottom = ReadJsonFloat(layout, "bottom");
                float width = ReadJsonFloat(layout, "width");
                float height = ReadJsonFloat(layout, "height");

                if (width <= 0f && right > left) width = right - left;
                if (height <= 0f && bottom > top) height = bottom - top;
                if (right <= 0f && width > 0f) right = left + width;
                if (bottom <= 0f && height > 0f) bottom = top + height;

                return new SdkMenuButtonRect
                {
                    Left = left,
                    Top = top,
                    Right = right,
                    Bottom = bottom,
                    Width = width,
                    Height = height
                };
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SdkMrg][DY] GetMenuButtonLayout 失败：{ex.Message}");
                return default;
            }
        }

        public override SdkRuntimeInfo GetRuntimeInfo()
        {
            if (_cachedRuntimeInfo != null && !string.IsNullOrEmpty(_cachedRuntimeInfo.SdkVersion))
                return _cachedRuntimeInfo;

            var info = new SdkRuntimeInfo();
            try
            {
                var sys = TT.GetSystemInfo();
                if (sys != null)
                {
                    info.SdkVersion = sys.sdkVersion ?? string.Empty;
                    info.HostVersion = sys.hostVersion ?? string.Empty;
                    info.OsPlatform = sys.platform ?? string.Empty;
                    info.System = sys.system ?? string.Empty;
                    info.Brand = sys.brand ?? string.Empty;
                    info.Model = sys.model ?? string.Empty;
                }
            }
            catch (Exception)
            {
            }

            if (!string.IsNullOrEmpty(info.SdkVersion) || !string.IsNullOrEmpty(info.OsPlatform))
                _cachedRuntimeInfo = info;

            return info;
        }

        private static float ReadJsonFloat(JsonData data, string key)
        {
            if (data == null || !data.IsObject || !data.ContainsKey(key))
                return 0f;

            JsonData value = data[key];
            if (value == null) return 0f;
            if (value.IsDouble) return (float)(double)value;
            if (value.IsInt) return (int)value;
            if (value.IsLong) return (long)value;
            if (value.IsString && float.TryParse((string)value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
                return parsed;
            return 0f;
        }

        // ==================== 用户信息与授权 ====================

        private static Dictionary<string, bool> CopyAuthSetting(AuthSetting authSetting)
        {
            // 注意：抖音 AOT 主包已裁剪 AuthSetting.UserInfo 等快捷属性，此处必须按基类 Dictionary<string, bool> 遍历读取。
            var dict = new Dictionary<string, bool>();
            if (authSetting != null)
            {
                foreach (var kv in authSetting)
                    dict[kv.Key] = kv.Value;
            }
            return dict;
        }

        public override UniTask<Dictionary<string, bool>> GetAuthSettingAsync(bool withSubscriptions = false)
        {
            var tcs = new UniTaskCompletionSource<Dictionary<string, bool>>();
            TT.GetSetting(
                authSetting => tcs.TrySetResult(CopyAuthSetting(authSetting)),
                errMsg => tcs.TrySetException(new InvalidOperationException($"获取抖音授权设置失败：{errMsg}")));
            return tcs.Task;
        }

        public override UniTask<bool> AuthorizeAsync(string scope)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            TT.Authorize(
                scope,
                (_, _) => tcs.TrySetResult(true),
                (code, errMsg) =>
                {
                    Debug.LogWarning($"[SdkMrg][DY] Authorize({scope}) 失败：code={code}, msg={errMsg}");
                    tcs.TrySetResult(false);
                });
            return tcs.Task;
        }

        public override UniTask<Dictionary<string, bool>> OpenSettingAsync(bool withSubscriptions = false)
        {
            var tcs = new UniTaskCompletionSource<Dictionary<string, bool>>();
            TT.OpenSetting(
                authSetting => tcs.TrySetResult(CopyAuthSetting(authSetting)),
                errMsg => tcs.TrySetException(new InvalidOperationException($"打开抖音设置页失败：{errMsg}")));
            return tcs.Task;
        }

        public override UniTask<SdkUserInfo> GetUserInfoAsync(string lang = "zh_CN", bool withCredentials = true)
        {
            var tcs = new UniTaskCompletionSource<SdkUserInfo>();

            void OnSuccess(ref TTUserInfo u)
            {
                tcs.TrySetResult(new SdkUserInfo
                {
                    NickName = u?.nickName,
                    AvatarUrl = u?.avatarUrl,
                    Gender = u != null ? u.gender : 0,
                    Country = u?.country,
                    Province = u?.province,
                    City = u?.city,
                    Language = u?.language,
                    Signature = u?.signature,
                    EncryptedData = u?.encryptedData,
                    Iv = u?.iv,
                    CloudId = u?.cloudId
                });
            }

            void OnFailed(string errMsg)
            {
                tcs.TrySetException(new InvalidOperationException($"获取抖音用户信息失败：{errMsg}"));
            }

            if (withCredentials)
                TT.GetUserInfo(true, false, OnSuccess, OnFailed);
            else
                TT.GetUserInfo(OnSuccess, OnFailed);

            return tcs.Task;
        }

        // ==================== 剪贴板、提示与弹窗 ====================

        public override UniTask<bool> SetClipboardDataAsync(string text)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            TT.SetClipboardData(text ?? string.Empty, (success, errMsg) =>
            {
                if (!success)
                    Debug.LogWarning($"[SdkMrg][DY] 写入剪贴板失败：{errMsg}");
                tcs.TrySetResult(success);
            });
            return tcs.Task;
        }

        public override UniTask<string> GetClipboardDataAsync()
        {
            var tcs = new UniTaskCompletionSource<string>();
            TT.GetClipboardData((success, data) =>
            {
                if (!success)
                {
                    Debug.LogWarning($"[SdkMrg][DY] 读取剪贴板失败：{data}");
                    tcs.TrySetResult(string.Empty);
                    return;
                }
                tcs.TrySetResult(data ?? string.Empty);
            });
            return tcs.Task;
        }

        public override void ShowToast(string title, SdkToastIcon icon = SdkToastIcon.None, int durationMs = 1500, bool mask = false)
        {
            // 注意：当前抖音 AOT 主包已裁剪 TTShowToastParam 构造函数，直接复用 UNBridge.Call("showToast") 保持兼容。
            string iconName = icon == SdkToastIcon.Success ? "success"
                : icon == SdkToastIcon.Error ? "fail"
                : icon == SdkToastIcon.Loading ? "loading"
                : "none";
            var data = new JsonData
            {
                ["title"] = title ?? string.Empty,
                ["icon"] = iconName,
                ["duration"] = durationMs
            };
            UNBridge.Call("showToast", data);
        }

        public override void HideToast()
        {
            // 注意：当前抖音 AOT 主包已裁剪 TTHideToastParam 构造函数，直接复用 UNBridge.Call("hideToast")。
            UNBridge.Call("hideToast");
        }

        public override UniTask<SdkModalResult> ShowModalAsync(
            string title,
            string content,
            bool showCancel = true,
            string confirmText = "确定",
            string cancelText = "取消")
        {
            var tcs = new UniTaskCompletionSource<SdkModalResult>();
            TT.ShowModal(new TTShowModalParam
            {
                title = title ?? string.Empty,
                content = content ?? string.Empty,
                showCancel = showCancel,
                confirmText = confirmText ?? "确定",
                cancelText = cancelText ?? "取消",
                success = res => tcs.TrySetResult(new SdkModalResult
                {
                    Confirm = res != null && res.confirm,
                    Cancel = res != null && res.cancel
                }),
                fail = err => tcs.TrySetException(new InvalidOperationException($"显示抖音弹窗失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        // ==================== 广告（激励视频 / 插屏 / Banner） ====================

        public override void PreloadRewardedVideoAd(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId)) return;

            var ad = GetOrCreateRewardedVideoAd(adUnitId);
            if (_isRewardedLoaded) return;

            AdLoadDelegate onLoad = null;
            AdErrorDelegate onError = null;

            onLoad = () =>
            {
                ad.OnLoad -= onLoad;
                ad.OnError -= onError;
                _isRewardedLoaded = true;
                Debug.Log($"[SdkMrg][DY] 激励视频预加载成功：{adUnitId}");
            };

            onError = (code, msg) =>
            {
                ad.OnLoad -= onLoad;
                ad.OnError -= onError;
                _isRewardedLoaded = false;
                Debug.LogWarning($"[SdkMrg][DY] 激励视频预加载失败：{adUnitId}, code={code}, msg={msg}");
            };

            ad.OnLoad += onLoad;
            ad.OnError += onError;
            ad.Load();
        }

        public override UniTask<SdkAdResult> ShowRewardedVideoAdAsync(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId))
                return UniTask.FromResult(SdkAdResult.Unsupported("抖音激励视频广告位 ID 为空"));

            if (_isShowingRewardedAd)
                return UniTask.FromResult(SdkAdResult.Fail(-1, "已有激励视频正在展示中"));

            _isShowingRewardedAd = true;
            var ad = GetOrCreateRewardedVideoAd(adUnitId);
            var tcs = new UniTaskCompletionSource<SdkAdResult>();

            AdLoadDelegate onLoad = null;
            RewardedAdClosedDelegate onClose = null;
            AdErrorDelegate onError = null;

            void Finish(SdkAdResult result)
            {
                if (onLoad != null) ad.OnLoad -= onLoad;
                if (onClose != null) ad.OnClose -= onClose;
                if (onError != null) ad.OnError -= onError;
                _isRewardedLoaded = false;
                _isShowingRewardedAd = false;
                tcs.TrySetResult(result);
            }

            onClose = (isEnded, count) =>
            {
                if (isEnded)
                    Finish(SdkAdResult.Ok(count > 0 ? count : 1));
                else
                    Finish(SdkAdResult.ClosedEarly(0));
            };

            onError = (code, msg) =>
            {
                Debug.LogWarning($"[SdkMrg][DY] 激励视频错误：code={code}, msg={msg}");
                Finish(SdkAdResult.Fail(code, msg ?? "抖音激励视频异常"));
            };

            ad.OnClose += onClose;
            ad.OnError += onError;

            if (_isRewardedLoaded)
            {
                ad.Show();
            }
            else
            {
                onLoad = () =>
                {
                    ad.OnLoad -= onLoad;
                    _isRewardedLoaded = true;
                    ad.Show();
                };
                ad.OnLoad += onLoad;
                ad.Load();
            }

            return tcs.Task;
        }

        public override void DestroyRewardedVideoAd(string adUnitId = null)
        {
            if (_rewardedAd == null) return;
            if (!string.IsNullOrWhiteSpace(adUnitId) && !string.Equals(_rewardedAdUnitId, adUnitId, StringComparison.Ordinal))
                return;

            _rewardedAd.Destroy();
            _rewardedAd = null;
            _rewardedAdUnitId = null;
            _isRewardedLoaded = false;
        }

        public override void PreloadInterstitialAd(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId)) return;

            if (_preloadedInterstitialAd != null &&
                string.Equals(_preloadedInterstitialAdUnitId, adUnitId, StringComparison.Ordinal) &&
                _preloadedInterstitialAd.IsLoaded())
            {
                return;
            }

            DisposePreloadedInterstitialAd();

            var ad = TT.CreateInterstitialAd(new CreateInterstitialAdParam
            {
                InterstitialAdId = adUnitId
            });
            _preloadedInterstitialAd = ad;
            _preloadedInterstitialAdUnitId = adUnitId;

            AdLoadDelegate onLoad = null;
            AdErrorDelegate onError = null;

            onLoad = () =>
            {
                ad.OnLoad -= onLoad;
                ad.OnError -= onError;
                Debug.Log($"[SdkMrg][DY] 插屏广告预加载成功：{adUnitId}");
            };

            onError = (code, msg) =>
            {
                ad.OnLoad -= onLoad;
                ad.OnError -= onError;
                Debug.LogWarning($"[SdkMrg][DY] 插屏广告预加载失败：{adUnitId}, code={code}, msg={msg}");
                if (_preloadedInterstitialAd == ad)
                {
                    _preloadedInterstitialAd = null;
                    _preloadedInterstitialAdUnitId = null;
                }
            };

            ad.OnLoad += onLoad;
            ad.OnError += onError;
            ad.Load();
        }

        public override UniTask<SdkAdResult> ShowInterstitialAdAsync(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId))
                return UniTask.FromResult(SdkAdResult.Unsupported("抖音插屏广告位 ID 为空"));

            if (_isShowingInterstitialAd)
                return UniTask.FromResult(SdkAdResult.Fail(-1, "已有插屏广告正在展示中"));

            _isShowingInterstitialAd = true;
            var tcs = new UniTaskCompletionSource<SdkAdResult>();

            TTInterstitialAd ad;
            bool alreadyLoaded = false;
            if (_preloadedInterstitialAd != null &&
                string.Equals(_preloadedInterstitialAdUnitId, adUnitId, StringComparison.Ordinal) &&
                _preloadedInterstitialAd.IsLoaded())
            {
                ad = _preloadedInterstitialAd;
                _preloadedInterstitialAd = null;
                _preloadedInterstitialAdUnitId = null;
                alreadyLoaded = true;
            }
            else
            {
                DisposePreloadedInterstitialAd();
                ad = TT.CreateInterstitialAd(new CreateInterstitialAdParam
                {
                    InterstitialAdId = adUnitId
                });
            }

            AdLoadDelegate onLoad = null;
            AdCloseDelegate onClose = null;
            AdErrorDelegate onError = null;

            void Finish(SdkAdResult result)
            {
                if (onLoad != null) ad.OnLoad -= onLoad;
                if (onClose != null) ad.OnClose -= onClose;
                if (onError != null) ad.OnError -= onError;
                _isShowingInterstitialAd = false;
                tcs.TrySetResult(result);
            }

            onClose = () => Finish(SdkAdResult.Ok(1));
            onError = (code, msg) =>
            {
                Debug.LogWarning($"[SdkMrg][DY] 插屏广告错误：code={code}, msg={msg}");
                Finish(SdkAdResult.Fail(code, msg ?? "抖音插屏广告异常"));
            };

            ad.OnClose += onClose;
            ad.OnError += onError;

            if (alreadyLoaded)
            {
                ad.Show();
            }
            else
            {
                onLoad = () =>
                {
                    ad.OnLoad -= onLoad;
                    ad.Show();
                };
                ad.OnLoad += onLoad;
                ad.Load();
            }

            return tcs.Task;
        }

        public override SdkBannerAdHandle CreateBannerAd(
            string adUnitId,
            SdkScreenRect rect,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null)
        {
            if (string.IsNullOrWhiteSpace(adUnitId))
            {
                onError?.Invoke(-1, "抖音 Banner 广告位 ID 为空");
                return new SdkBannerAdHandle(null, null, null);
            }

            var param = new CreateBannerAdParam
            {
                BannerAdId = adUnitId,
                Style = new TTBannerStyle
                {
                    left = rect.Left,
                    top = rect.Top,
                    width = rect.Width
                }
            };
            if (adIntervals >= 30)
                param.AdIntervals = adIntervals;

            var banner = TT.CreateBannerAd(param);

            AdLoadDelegate loadCb = onLoad != null ? () => onLoad.Invoke() : null;
            AdErrorDelegate errorCb = (code, msg) =>
            {
                Debug.LogWarning($"[SdkMrg][DY] Banner 广告错误：code={code}, msg={msg}");
                onError?.Invoke(code, msg);
            };
            AdResizeDelegate resizeCb = onResize != null ? (w, h) => onResize.Invoke(w, h) : null;
            AdCloseDelegate closeCb = onClose != null ? () => onClose.Invoke() : null;

            if (loadCb != null) banner.OnLoad += loadCb;
            banner.OnError += errorCb;
            if (resizeCb != null) banner.OnResize += resizeCb;
            if (closeCb != null) banner.OnClose += closeCb;

            return new SdkBannerAdHandle(
                show: () => banner.Show(),
                hide: () => banner.Hide(),
                destroy: () =>
                {
                    if (loadCb != null) banner.OnLoad -= loadCb;
                    banner.OnError -= errorCb;
                    if (resizeCb != null) banner.OnResize -= resizeCb;
                    if (closeCb != null) banner.OnClose -= closeCb;
                    banner.Destroy();
                },
                resize: newRect =>
                {
                    banner.ReSize(new TTBannerStyle
                    {
                        left = newRect.Left,
                        top = newRect.Top,
                        width = newRect.Width
                    });
                });
        }

        private TTRewardedVideoAd GetOrCreateRewardedVideoAd(string adUnitId)
        {
            if (_rewardedAd != null && string.Equals(_rewardedAdUnitId, adUnitId, StringComparison.Ordinal))
                return _rewardedAd;

            if (_rewardedAd != null)
            {
                _rewardedAd.Destroy();
                _rewardedAd = null;
            }

            _rewardedAdUnitId = adUnitId;
            _isRewardedLoaded = false;
            _rewardedAd = TT.CreateRewardedVideoAd(new CreateRewardedVideoAdParam
            {
                AdUnitId = adUnitId
            });
            return _rewardedAd;
        }

        private void DisposePreloadedInterstitialAd()
        {
            if (_preloadedInterstitialAd != null)
            {
                _preloadedInterstitialAd.Destroy();
                _preloadedInterstitialAd = null;
                _preloadedInterstitialAdUnitId = null;
            }
        }
    }
}
#endif
