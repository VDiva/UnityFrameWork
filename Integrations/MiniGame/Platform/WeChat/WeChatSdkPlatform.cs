#if WX_MINIGAME_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WeChatWASM;

namespace FrameWork.Sdk
{
    /// <summary>微信小游戏平台 SDK 实现。</summary>
    public sealed class WeChatSdkPlatform : ISdkPlatform
    {
        private readonly Dictionary<string, WXRewardedVideoAd> _rewardedAds = new Dictionary<string, WXRewardedVideoAd>();
        private readonly Dictionary<string, WXInterstitialAd> _interstitialAds = new Dictionary<string, WXInterstitialAd>();
        private SdkRuntimeInfo _cachedRuntimeInfo;
        private bool _isShowingRewardedAd;
        private bool _isShowingInterstitialAd;

        public WeChatSdkPlatform()
        {
            WXAdSkipCardBridge.OnCardUsed -= HandleAdSkipCardUsed;
            WXAdSkipCardBridge.OnCardUsed += HandleAdSkipCardUsed;
        }

        private static void HandleAdSkipCardUsed(string rawJson)
        {
            SdkMrg.NotifyAdSkipCardUsed(rawJson);
        }

        public SdkPlatformType PlatformType => SdkPlatformType.WeChatMiniGame;

        public SdkWindowMetrics GetWindowMetrics()
        {
            WindowInfo info = null;
            try
            {
                info = WX.GetWindowInfo();
            }
            catch (Exception)
            {
                info = null;
            }

            if (info != null && info.windowHeight > 0)
            {
                var safe = info.safeArea;
                return new SdkWindowMetrics
                {
                    WindowWidth = (float)info.windowWidth,
                    WindowHeight = (float)info.windowHeight,
                    ScreenWidth = (float)info.screenWidth,
                    ScreenHeight = (float)info.screenHeight,
                    PixelRatio = (float)info.pixelRatio,
                    StatusBarHeight = (float)info.statusBarHeight,
                    SafeArea = safe != null
                        ? new Rect((float)safe.left, (float)safe.top, (float)safe.width, (float)safe.height)
                        : new Rect(0f, 0f, (float)info.windowWidth, (float)info.windowHeight)
                };
            }

            var sys = WX.GetSystemInfoSync();
            var sysSafe = sys?.safeArea;
            return new SdkWindowMetrics
            {
                WindowWidth = sys != null && sys.windowWidth > 0 ? (float)sys.windowWidth : Screen.width,
                WindowHeight = sys != null && sys.windowHeight > 0 ? (float)sys.windowHeight : Screen.height,
                ScreenWidth = sys != null && sys.screenWidth > 0 ? (float)sys.screenWidth : Screen.width,
                ScreenHeight = sys != null && sys.screenHeight > 0 ? (float)sys.screenHeight : Screen.height,
                PixelRatio = sys != null && sys.pixelRatio > 0 ? (float)sys.pixelRatio : 1f,
                StatusBarHeight = sys != null ? (float)sys.statusBarHeight : 0f,
                SafeArea = sysSafe != null
                    ? new Rect((float)sysSafe.left, (float)sysSafe.top, (float)sysSafe.width, (float)sysSafe.height)
                    : new Rect(0f, 0f, Screen.width, Screen.height)
            };
        }

        public SdkMenuButtonRect GetMenuButtonRect()
        {
            var rect = WX.GetMenuButtonBoundingClientRect();
            if (rect == null) return default;
            return new SdkMenuButtonRect
            {
                Left = (float)rect.left,
                Top = (float)rect.top,
                Right = (float)rect.right,
                Bottom = (float)rect.bottom,
                Width = (float)rect.width,
                Height = (float)rect.height
            };
        }

        public SdkLaunchInfo GetLaunchInfo()
        {
            var opt = WX.GetLaunchOptionsSync();
            var query = new Dictionary<string, string>();
            if (opt?.query != null)
            {
                foreach (var kv in opt.query)
                    query[kv.Key] = kv.Value;
            }
            return new SdkLaunchInfo
            {
                Scene = opt != null ? (int)opt.scene : 0,
                Query = query,
                ShareTicket = opt?.shareTicket,
                ReferrerAppId = opt?.referrerInfo?.appId
            };
        }

        public SdkRuntimeInfo GetRuntimeInfo()
        {
            if (_cachedRuntimeInfo != null && !string.IsNullOrEmpty(_cachedRuntimeInfo.SdkVersion))
                return _cachedRuntimeInfo;

            var info = new SdkRuntimeInfo();
            try
            {
                var appBase = WX.GetAppBaseInfo();
                if (appBase != null)
                {
                    info.SdkVersion = appBase.SDKVersion ?? string.Empty;
                    info.HostVersion = appBase.version ?? string.Empty;
                }
            }
            catch (Exception)
            {
            }

            try
            {
                var dev = WX.GetDeviceInfo();
                if (dev != null)
                {
                    info.OsPlatform = dev.platform ?? string.Empty;
                    info.System = dev.system ?? string.Empty;
                    info.Brand = dev.brand ?? string.Empty;
                    info.Model = dev.model ?? string.Empty;
                }
            }
            catch (Exception)
            {
            }

            if (string.IsNullOrEmpty(info.SdkVersion) || string.IsNullOrEmpty(info.OsPlatform))
            {
                try
                {
                    var sys = WX.GetSystemInfoSync();
                    if (sys != null)
                    {
                        if (string.IsNullOrEmpty(info.SdkVersion)) info.SdkVersion = sys.SDKVersion ?? string.Empty;
                        if (string.IsNullOrEmpty(info.HostVersion)) info.HostVersion = sys.version ?? string.Empty;
                        if (string.IsNullOrEmpty(info.OsPlatform)) info.OsPlatform = sys.platform ?? string.Empty;
                        if (string.IsNullOrEmpty(info.System)) info.System = sys.system ?? string.Empty;
                        if (string.IsNullOrEmpty(info.Brand)) info.Brand = sys.brand ?? string.Empty;
                        if (string.IsNullOrEmpty(info.Model)) info.Model = sys.model ?? string.Empty;
                    }
                }
                catch (Exception)
                {
                }
            }

            if (!string.IsNullOrEmpty(info.SdkVersion) || !string.IsNullOrEmpty(info.OsPlatform))
                _cachedRuntimeInfo = info;

            return info;
        }

        public UniTask<Dictionary<string, bool>> GetAuthSettingAsync(bool withSubscriptions = false)
        {
            var tcs = new UniTaskCompletionSource<Dictionary<string, bool>>();
            WX.GetSetting(new GetSettingOption
            {
                withSubscriptions = withSubscriptions,
                success = res =>
                {
                    var dict = new Dictionary<string, bool>();
                    if (res?.authSetting != null)
                    {
                        foreach (var kv in res.authSetting)
                            dict[kv.Key] = kv.Value;
                    }
                    tcs.TrySetResult(dict);
                },
                fail = err => tcs.TrySetException(new InvalidOperationException($"获取微信授权设置失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        public UniTask<bool> AuthorizeAsync(string scope)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            WX.Authorize(new AuthorizeOption
            {
                scope = scope,
                success = _ => tcs.TrySetResult(true),
                fail = err =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] Authorize({scope}) 失败：{err?.errMsg}");
                    tcs.TrySetResult(false);
                }
            });
            return tcs.Task;
        }

        public UniTask<Dictionary<string, bool>> OpenSettingAsync(bool withSubscriptions = false)
        {
            var tcs = new UniTaskCompletionSource<Dictionary<string, bool>>();
            WX.OpenSetting(new OpenSettingOption
            {
                withSubscriptions = withSubscriptions,
                success = res =>
                {
                    var dict = new Dictionary<string, bool>();
                    if (res?.authSetting != null)
                    {
                        foreach (var kv in res.authSetting)
                            dict[kv.Key] = kv.Value;
                    }
                    tcs.TrySetResult(dict);
                },
                fail = err => tcs.TrySetException(new InvalidOperationException($"打开微信设置页失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        public UniTask<SdkUserInfo> GetUserInfoAsync(string lang = "zh_CN", bool withCredentials = true)
        {
            var tcs = new UniTaskCompletionSource<SdkUserInfo>();
            WX.GetUserInfo(new GetUserInfoOption
            {
                lang = lang,
                withCredentials = withCredentials,
                success = res =>
                {
                    var u = res?.userInfo;
                    tcs.TrySetResult(new SdkUserInfo
                    {
                        NickName = u?.nickName,
                        AvatarUrl = u?.avatarUrl,
                        Gender = u != null ? (int)u.gender : 0,
                        Country = u?.country,
                        Province = u?.province,
                        City = u?.city,
                        Language = u?.language,
                        RawData = res?.rawData,
                        Signature = res?.signature,
                        EncryptedData = res?.encryptedData,
                        Iv = res?.iv,
                        CloudId = res?.cloudID
                    });
                },
                fail = err => tcs.TrySetException(new InvalidOperationException($"获取微信用户信息失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        public SdkNativeButtonHandle CreateUserInfoButton(
            SdkScreenRect rect,
            Action<SdkUserInfo> onResult,
            string lang = "zh_CN",
            bool withCredentials = true)
        {
            // 注意：WX-WASM-SDK-V2 的 userinfo.js 内部会将 x/y/width/height 再除以 window.devicePixelRatio，
            // 因此此处需要将逻辑像素 rect 乘回 pixelRatio，确保热区与 UGUI 按钮精准重合。
            var metrics = GetWindowMetrics();
            float dpr = metrics.PixelRatio > 0f ? metrics.PixelRatio : 1f;
            int x = Mathf.RoundToInt(rect.Left * dpr);
            int y = Mathf.RoundToInt(rect.Top * dpr);
            int width = Mathf.Max(1, Mathf.RoundToInt(rect.Width * dpr));
            int height = Mathf.Max(1, Mathf.RoundToInt(rect.Height * dpr));
            Debug.Log($"[SdkMrg][WX] CreateUserInfoButton logical=({rect.Left},{rect.Top},{rect.Width},{rect.Height}), dpr={dpr}, physical=({x},{y},{width},{height})");

            var button = WX.CreateUserInfoButton(x, y, width, height, lang, withCredentials);
            button.OnTap(res =>
            {
                if (res == null || res.errCode != 0)
                {
                    Debug.LogWarning($"[SdkMrg][WX] 用户信息授权未通过：errCode={res?.errCode}, errMsg={res?.errMsg}");
                    onResult?.Invoke(null);
                    return;
                }

                var u = res.userInfo;
                onResult?.Invoke(new SdkUserInfo
                {
                    NickName = u.nickName,
                    AvatarUrl = u.avatarUrl,
                    Gender = u.gender,
                    Country = u.country,
                    Province = u.province,
                    City = u.city,
                    Language = u.language,
                    RawData = res.userInfoRaw,
                    Signature = res.signature,
                    EncryptedData = res.encryptedData,
                    Iv = res.iv,
                    CloudId = res.cloudID
                });
            });
            button.Show();

            return new SdkNativeButtonHandle(
                show: () => button.Show(),
                hide: () => button.Hide(),
                destroy: () =>
                {
                    button.OffTap();
                    button.Destroy();
                });
        }

        public SdkNativeButtonHandle CreateGameClubButton(
            SdkScreenRect rect,
            Action onTap = null,
            bool useTransparentOverlay = true,
            SdkGameClubIcon icon = SdkGameClubIcon.Green,
            bool hasRedDot = false,
            string openlink = null)
        {
            var param = new WXCreateGameClubButtonParam
            {
                type = useTransparentOverlay ? GameClubButtonType.text : GameClubButtonType.image,
                text = string.Empty,
                icon = ConvertGameClubIcon(icon),
                hasRedDot = hasRedDot,
                openlink = string.IsNullOrEmpty(openlink) ? null : openlink,
                style = new GameClubButtonStyle
                {
                    left = rect.Left,
                    top = rect.Top,
                    width = rect.Width,
                    height = rect.Height,
                    backgroundColor = "#00000000",
                    borderColor = "#00000000",
                    borderWidth = 0,
                    borderRadius = 0
                }
            };

            var button = WX.CreateGameClubButton(param);
            Action tapCallback = onTap != null ? () => onTap.Invoke() : null;
            if (tapCallback != null)
                button.OnTap(tapCallback);
            button.Show();

            return new SdkNativeButtonHandle(
                show: () => button.Show(),
                hide: () => button.Hide(),
                destroy: () =>
                {
                    if (tapCallback != null)
                        button.OffTap(tapCallback);
                    button.Destroy();
                },
                updateRect: newRect =>
                {
                    if (button.style == null) return;
                    button.style.left = newRect.Left;
                    button.style.top = newRect.Top;
                    button.style.width = newRect.Width;
                    button.style.height = newRect.Height;
                });
        }

        public UniTask<SdkGameClubDataResult> GetGameClubDataAsync(IList<SdkGameClubQueryItem> items)
        {
            var dataTypeList = new DataType[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var dt = new DataType { type = (double)item.Type };
                if (!string.IsNullOrEmpty(item.SubKey))
                    dt.subKey = item.SubKey;
                dataTypeList[i] = dt;
            }

            var tcs = new UniTaskCompletionSource<SdkGameClubDataResult>();
            WX.GetGameClubData(new GetGameClubDataOption
            {
                dataTypeList = dataTypeList,
                success = res => tcs.TrySetResult(new SdkGameClubDataResult
                {
                    EncryptedData = res?.encryptedData,
                    Iv = res?.iv,
                    Signature = res?.signature,
                    CloudId = res?.cloudID,
                    ErrMsg = res?.errMsg
                }),
                fail = err => tcs.TrySetException(new InvalidOperationException($"获取游戏圈数据失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        public UniTask<bool> EnableShareMenuAsync(bool withShareTicket = true, bool includeTimeline = true)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            WX.ShowShareMenu(new ShowShareMenuOption
            {
                withShareTicket = withShareTicket,
                menus = includeTimeline
                    ? new[] { "shareAppMessage", "shareTimeline" }
                    : new[] { "shareAppMessage" },
                success = _ => tcs.TrySetResult(true),
                fail = err =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] ShowShareMenu 失败：{err?.errMsg}");
                    tcs.TrySetResult(false);
                }
            });
            return tcs.Task;
        }

        public void ShareAppMessage(string title, string imageUrl = null, string query = null, string imageUrlId = null)
        {
            WX.ShareAppMessage(new ShareAppMessageOption
            {
                title = title,
                imageUrl = imageUrl,
                query = query,
                imageUrlId = imageUrlId
            });
        }

        public void RegisterPassiveShare(
            string defaultTitle,
            string defaultImageUrl = null,
            string defaultQuery = null,
            Func<(string title, string imageUrl, string query)> dynamicProvider = null)
        {
            var defaultParam = new WXShareAppMessageParam
            {
                title = defaultTitle,
                imageUrl = defaultImageUrl,
                query = defaultQuery
            };

            if (dynamicProvider == null)
            {
                WX.OnShareAppMessage(defaultParam);
                return;
            }

            WX.OnShareAppMessage(defaultParam, callback =>
            {
                var data = dynamicProvider.Invoke();
                callback?.Invoke(new WXShareAppMessageParam
                {
                    title = string.IsNullOrEmpty(data.title) ? defaultTitle : data.title,
                    imageUrl = string.IsNullOrEmpty(data.imageUrl) ? defaultImageUrl : data.imageUrl,
                    query = data.query ?? defaultQuery
                });
            });
        }

        public UniTask<bool> OpenCustomerServiceAsync(
            string sessionFrom = null,
            bool showMessageCard = false,
            string sendMessageTitle = null,
            string sendMessagePath = null,
            string sendMessageImg = null)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            WX.OpenCustomerServiceConversation(new OpenCustomerServiceConversationOption
            {
                sessionFrom = sessionFrom,
                showMessageCard = showMessageCard,
                sendMessageTitle = sendMessageTitle,
                sendMessagePath = sendMessagePath,
                sendMessageImg = sendMessageImg,
                success = _ => tcs.TrySetResult(true),
                fail = err =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] 打开客服会话失败：{err?.errMsg}");
                    tcs.TrySetResult(false);
                }
            });
            return tcs.Task;
        }

        public UniTask<Dictionary<string, string>> RequestSubscribeMessageAsync(string[] templateIds)
        {
            var tcs = new UniTaskCompletionSource<Dictionary<string, string>>();
            WX.RequestSubscribeMessage(new RequestSubscribeMessageOption
            {
                tmplIds = templateIds,
                success = res =>
                {
                    var result = new Dictionary<string, string>();
                    if (res != null)
                    {
                        foreach (var kv in res)
                            result[kv.Key] = kv.Value?.ToString();
                    }
                    tcs.TrySetResult(result);
                },
                fail = err => tcs.TrySetException(new InvalidOperationException($"订阅消息请求失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        public UniTask<bool> SetClipboardDataAsync(string text)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            WX.SetClipboardData(new SetClipboardDataOption
            {
                data = text ?? string.Empty,
                success = _ => tcs.TrySetResult(true),
                fail = err =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] 写入剪贴板失败：{err?.errMsg}");
                    tcs.TrySetResult(false);
                }
            });
            return tcs.Task;
        }

        public UniTask<string> GetClipboardDataAsync()
        {
            var tcs = new UniTaskCompletionSource<string>();
            WX.GetClipboardData(new GetClipboardDataOption
            {
                success = res => tcs.TrySetResult(res?.data ?? string.Empty),
                fail = err =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] 读取剪贴板失败：{err?.errMsg}");
                    tcs.TrySetResult(string.Empty);
                }
            });
            return tcs.Task;
        }

        public void VibrateShort(SdkVibrateType type = SdkVibrateType.Medium)
        {
            string vibrateType = type == SdkVibrateType.Heavy ? "heavy"
                : type == SdkVibrateType.Light ? "light"
                : "medium";
            WX.VibrateShort(new VibrateShortOption { type = vibrateType });
        }

        public void VibrateLong() => WX.VibrateLong(new VibrateLongOption());

        public void ShowToast(string title, SdkToastIcon icon = SdkToastIcon.None, int durationMs = 1500, bool mask = false)
        {
            string iconName = icon == SdkToastIcon.Success ? "success"
                : icon == SdkToastIcon.Error ? "error"
                : icon == SdkToastIcon.Loading ? "loading"
                : "none";
            WX.ShowToast(new ShowToastOption
            {
                title = title ?? string.Empty,
                icon = iconName,
                duration = durationMs,
                mask = mask
            });
        }

        public void HideToast() => WX.HideToast(new HideToastOption());

        public void ShowLoading(string title = "加载中...", bool mask = true)
        {
            WX.ShowLoading(new ShowLoadingOption { title = title ?? string.Empty, mask = mask });
        }

        public void HideLoading() => WX.HideLoading(new HideLoadingOption());

        public UniTask<SdkModalResult> ShowModalAsync(
            string title,
            string content,
            bool showCancel = true,
            string confirmText = "确定",
            string cancelText = "取消")
        {
            var tcs = new UniTaskCompletionSource<SdkModalResult>();
            WX.ShowModal(new ShowModalOption
            {
                title = title ?? string.Empty,
                content = content ?? string.Empty,
                showCancel = showCancel,
                confirmText = confirmText,
                cancelText = cancelText,
                success = res => tcs.TrySetResult(new SdkModalResult
                {
                    Confirm = res != null && res.confirm,
                    Cancel = res != null && res.cancel,
                    Content = res?.content
                }),
                fail = err => tcs.TrySetException(new InvalidOperationException($"显示微信弹窗失败：{err?.errMsg}"))
            });
            return tcs.Task;
        }

        public UniTask<bool> NavigateToMiniProgramAsync(
            string appId,
            string path = null,
            Dictionary<string, string> extraData = null,
            string envVersion = "release")
        {
            var tcs = new UniTaskCompletionSource<bool>();
            WX.NavigateToMiniProgram(new NavigateToMiniProgramOption
            {
                appId = appId,
                path = path,
                extraData = extraData,
                envVersion = envVersion,
                success = _ => tcs.TrySetResult(true),
                fail = err =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] 跳转小程序失败：{err?.errMsg}");
                    tcs.TrySetResult(false);
                }
            });
            return tcs.Task;
        }

        public UniTask<bool> SetKeepScreenOnAsync(bool keepScreenOn)
        {
            var tcs = new UniTaskCompletionSource<bool>();
            WX.SetKeepScreenOn(new SetKeepScreenOnOption
            {
                keepScreenOn = keepScreenOn,
                success = _ => tcs.TrySetResult(true),
                fail = _ => tcs.TrySetResult(false)
            });
            return tcs.Task;
        }

        public void RestartApp(string path = null) => WX.RestartMiniProgram(new RestartMiniProgramOption { path = path });
        public void ExitApp() => WX.ExitMiniProgram(new ExitMiniProgramOption());

        // ==================== 广告（激励视频 / 插屏 / Banner） ====================

        public void PreloadRewardedVideoAd(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId)) return;
            var ad = GetOrCreateRewardedVideoAd(adUnitId);
            ad.Load(
                success: _ => Debug.Log($"[SdkMrg][WX] 激励视频预加载成功：{adUnitId}"),
                failed: err => Debug.LogWarning($"[SdkMrg][WX] 激励视频预加载失败：{adUnitId}, code={err?.errCode}, msg={err?.errMsg}"));
        }

        public UniTask<SdkAdResult> ShowRewardedVideoAdAsync(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId))
                return UniTask.FromResult(SdkAdResult.Unsupported("微信激励视频广告位 ID 为空"));

            if (_isShowingRewardedAd)
                return UniTask.FromResult(SdkAdResult.Fail(-1, "已有激励视频正在展示中"));

            _isShowingRewardedAd = true;
            var ad = GetOrCreateRewardedVideoAd(adUnitId);
            var tcs = new UniTaskCompletionSource<SdkAdResult>();

            Action<WXRewardedVideoAdOnCloseResponse> onClose = null;
            Action<WXADErrorResponse> onError = null;

            void Finish(SdkAdResult result)
            {
                if (onClose != null) ad.OffClose(onClose);
                if (onError != null) ad.OffError(onError);
                _isShowingRewardedAd = false;
                tcs.TrySetResult(result);
            }

            onClose = res =>
            {
                bool ended = res == null || res.isEnded;
                Finish(ended ? SdkAdResult.Ok(1) : SdkAdResult.ClosedEarly(0));
            };

            onError = err =>
            {
                Debug.LogWarning($"[SdkMrg][WX] 激励视频错误：code={err?.errCode}, msg={err?.errMsg}");
                Finish(SdkAdResult.Fail(err?.errCode ?? -1, err?.errMsg ?? "微信激励视频异常"));
            };

            ad.OnClose(onClose);
            ad.OnError(onError);

            ad.Show(
                success: null,
                failed: firstErr =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] 激励视频直接展示失败，尝试重新加载：code={firstErr?.errCode}, msg={firstErr?.errMsg}");
                    ad.Load(
                        success: _ =>
                        {
                            ad.Show(
                                success: null,
                                failed: secondErr =>
                                {
                                    Debug.LogWarning($"[SdkMrg][WX] 激励视频重载后展示失败：code={secondErr?.errCode}, msg={secondErr?.errMsg}");
                                    Finish(SdkAdResult.Fail(secondErr?.errCode ?? -1, secondErr?.errMsg ?? "激励视频展示失败"));
                                });
                        },
                        failed: loadErr =>
                        {
                            Debug.LogWarning($"[SdkMrg][WX] 激励视频加载失败：code={loadErr?.errCode}, msg={loadErr?.errMsg}");
                            Finish(SdkAdResult.Fail(loadErr?.errCode ?? -1, loadErr?.errMsg ?? "激励视频加载失败"));
                        });
                });

            return tcs.Task;
        }

        public void DestroyRewardedVideoAd(string adUnitId = null)
        {
            if (string.IsNullOrWhiteSpace(adUnitId))
            {
                foreach (var kv in _rewardedAds)
                    kv.Value?.Destroy();
                _rewardedAds.Clear();
                return;
            }

            if (_rewardedAds.TryGetValue(adUnitId, out var ad))
            {
                ad?.Destroy();
                _rewardedAds.Remove(adUnitId);
            }
        }

        public void PreloadInterstitialAd(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId)) return;
            var ad = GetOrCreateInterstitialAd(adUnitId);
            ad.Load(
                success: _ => Debug.Log($"[SdkMrg][WX] 插屏广告预加载成功：{adUnitId}"),
                failed: err => Debug.LogWarning($"[SdkMrg][WX] 插屏广告预加载失败：{adUnitId}, code={err?.errCode}, msg={err?.errMsg}"));
        }

        public UniTask<SdkAdResult> ShowInterstitialAdAsync(string adUnitId)
        {
            if (string.IsNullOrWhiteSpace(adUnitId))
                return UniTask.FromResult(SdkAdResult.Unsupported("微信插屏广告位 ID 为空"));

            if (_isShowingInterstitialAd)
                return UniTask.FromResult(SdkAdResult.Fail(-1, "已有插屏广告正在展示中"));

            _isShowingInterstitialAd = true;
            var ad = GetOrCreateInterstitialAd(adUnitId);
            var tcs = new UniTaskCompletionSource<SdkAdResult>();

            Action onClose = null;
            Action<WXADErrorResponse> onError = null;

            void Finish(SdkAdResult result)
            {
                if (onClose != null) ad.OffClose(onClose);
                if (onError != null) ad.OffError(onError);
                _isShowingInterstitialAd = false;
                tcs.TrySetResult(result);
            }

            onClose = () => Finish(SdkAdResult.Ok(1));
            onError = err =>
            {
                Debug.LogWarning($"[SdkMrg][WX] 插屏广告错误：code={err?.errCode}, msg={err?.errMsg}");
                Finish(SdkAdResult.Fail(err?.errCode ?? -1, err?.errMsg ?? "微信插屏广告异常"));
            };

            ad.OnClose(onClose);
            ad.OnError(onError);

            ad.Show(
                success: null,
                failed: firstErr =>
                {
                    Debug.LogWarning($"[SdkMrg][WX] 插屏广告直接展示失败，尝试重新加载：code={firstErr?.errCode}, msg={firstErr?.errMsg}");
                    ad.Load(
                        success: _ =>
                        {
                            ad.Show(
                                success: null,
                                failed: secondErr => Finish(SdkAdResult.Fail(secondErr?.errCode ?? -1, secondErr?.errMsg ?? "插屏广告展示失败")));
                        },
                        failed: loadErr => Finish(SdkAdResult.Fail(loadErr?.errCode ?? -1, loadErr?.errMsg ?? "插屏广告加载失败")));
                });

            return tcs.Task;
        }

        public SdkBannerAdHandle CreateBannerAd(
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
                onError?.Invoke(-1, "微信 Banner 广告位 ID 为空");
                return new SdkBannerAdHandle(null, null, null);
            }

            var param = new WXCreateBannerAdParam
            {
                adUnitId = adUnitId,
                adIntervals = adIntervals >= 30 ? adIntervals : 0,
                style = new Style
                {
                    left = rect.Left,
                    top = rect.Top,
                    width = rect.Width,
                    height = rect.Height
                }
            };

            var banner = WX.CreateBannerAd(param);

            Action<WXADLoadResponse> loadCb = onLoad != null ? _ => onLoad.Invoke() : null;
            Action<WXADErrorResponse> errorCb = err =>
            {
                Debug.LogWarning($"[SdkMrg][WX] Banner 广告错误：code={err?.errCode}, msg={err?.errMsg}");
                onError?.Invoke(err?.errCode ?? -1, err?.errMsg);
            };
            Action<WXADResizeResponse> resizeCb = onResize != null
                ? res => onResize.Invoke(Mathf.RoundToInt((float)res.width), Mathf.RoundToInt((float)res.height))
                : null;

            if (loadCb != null) banner.OnLoad(loadCb);
            banner.OnError(errorCb);
            if (resizeCb != null) banner.OnResize(resizeCb);

            return new SdkBannerAdHandle(
                show: () => banner.Show(null, err => onError?.Invoke(err?.errCode ?? -1, err?.errMsg)),
                hide: () => banner.Hide(),
                destroy: () =>
                {
                    if (loadCb != null) banner.OffLoad(loadCb);
                    banner.OffError(errorCb);
                    if (resizeCb != null) banner.OffResize(resizeCb);
                    banner.Destroy();
                },
                resize: newRect =>
                {
                    if (banner.style == null) return;
                    banner.style.left = newRect.Left;
                    banner.style.top = newRect.Top;
                    banner.style.width = newRect.Width;
                    banner.style.height = newRect.Height;
                });
        }

        private WXRewardedVideoAd GetOrCreateRewardedVideoAd(string adUnitId)
        {
            if (!_rewardedAds.TryGetValue(adUnitId, out var ad) || ad == null)
            {
                ad = WX.CreateRewardedVideoAd(new WXCreateRewardedVideoAdParam
                {
                    adUnitId = adUnitId
                });
                _rewardedAds[adUnitId] = ad;
            }
            return ad;
        }

        private WXInterstitialAd GetOrCreateInterstitialAd(string adUnitId)
        {
            if (!_interstitialAds.TryGetValue(adUnitId, out var ad) || ad == null)
            {
                ad = WX.CreateInterstitialAd(new WXCreateInterstitialAdParam
                {
                    adUnitId = adUnitId
                });
                _interstitialAds[adUnitId] = ad;
            }
            return ad;
        }

        private static GameClubButtonIcon ConvertGameClubIcon(SdkGameClubIcon icon)
        {
            switch (icon)
            {
                case SdkGameClubIcon.White: return GameClubButtonIcon.white;
                case SdkGameClubIcon.Dark: return GameClubButtonIcon.dark;
                case SdkGameClubIcon.Light: return GameClubButtonIcon.light;
                default: return GameClubButtonIcon.green;
            }
        }

        // ==================== 畅玩权益（免广告卡 AdSkipCard） ====================

        public bool IsAdSkipCardSupported()
        {
            return WXAdSkipCardBridge.IsSupported();
        }

        public UniTask<SdkAdSkipCardLoadResult> LoadAdSkipCardAsync()
        {
            var tcs = new UniTaskCompletionSource<SdkAdSkipCardLoadResult>();
            WXAdSkipCardBridge.Load(res =>
            {
                Debug.Log($"[SdkMrg][WX] AdSkipCard.Load ok={res.Success}, code={res.ErrCode}, msg={res.ErrMsg}");
                tcs.TrySetResult(new SdkAdSkipCardLoadResult
                {
                    Success = res.Success,
                    ErrCode = res.ErrCode,
                    ErrMsg = res.ErrMsg,
                    RawJson = res.RawJson
                });
            });
            return tcs.Task;
        }

        public UniTask<SdkAdSkipCardShowResult> ShowAdSkipCardAsync()
        {
            var tcs = new UniTaskCompletionSource<SdkAdSkipCardShowResult>();
            WXAdSkipCardBridge.Show(res =>
            {
                Debug.Log($"[SdkMrg][WX] AdSkipCard.Show ok={res.Success}, result={res.Result}, code={res.ErrCode}, msg={res.ErrMsg}");
                tcs.TrySetResult(new SdkAdSkipCardShowResult
                {
                    Success = res.Success,
                    Result = res.Result,
                    ErrCode = res.ErrCode,
                    ErrMsg = res.ErrMsg,
                    RawJson = res.RawJson
                });
            });
            return tcs.Task;
        }

        public UniTask<SdkAdSkipCardBenefitInfo> GetAdSkipCardBenefitInfoAsync()
        {
            var tcs = new UniTaskCompletionSource<SdkAdSkipCardBenefitInfo>();
            WXAdSkipCardBridge.GetBenefitInfo(res =>
            {
                Debug.Log($"[SdkMrg][WX] AdSkipCard.GetBenefitInfo ok={res.Success}, hasEquity={res.HasEquity}, endDate={res.EndDate}, code={res.ErrCode}, msg={res.ErrMsg}");
                tcs.TrySetResult(new SdkAdSkipCardBenefitInfo
                {
                    Success = res.Success,
                    HasEquity = res.HasEquity,
                    EndDate = res.EndDate,
                    ErrCode = res.ErrCode,
                    ErrMsg = res.ErrMsg,
                    RawJson = res.RawJson
                });
            });
            return tcs.Task;
        }
    }
}
#endif
