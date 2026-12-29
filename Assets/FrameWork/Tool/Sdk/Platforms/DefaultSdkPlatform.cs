using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace FrameWork.Sdk
{
    /// <summary>默认通用平台实现（Editor / Standalone / 普通 WebGL 及尚未单独接入的平台兜底）。</summary>
    public class DefaultSdkPlatform : ISdkPlatform
    {
        public SdkPlatformType PlatformType { get; }

        public DefaultSdkPlatform(SdkPlatformType platformType = SdkPlatformType.Editor)
        {
            PlatformType = platformType;
        }

        public virtual SdkWindowMetrics GetWindowMetrics()
        {
            return new SdkWindowMetrics
            {
                WindowWidth = Screen.width,
                WindowHeight = Screen.height,
                ScreenWidth = Screen.width,
                ScreenHeight = Screen.height,
                PixelRatio = 1f,
                StatusBarHeight = 0f,
                SafeArea = Screen.safeArea
            };
        }

        public virtual SdkMenuButtonRect GetMenuButtonRect() => default;

        public virtual SdkLaunchInfo GetLaunchInfo()
        {
            return new SdkLaunchInfo
            {
                Scene = 0,
                Query = new Dictionary<string, string>()
            };
        }

        public virtual SdkRuntimeInfo GetRuntimeInfo()
        {
            return new SdkRuntimeInfo
            {
                SdkVersion = string.Empty,
                HostVersion = string.Empty,
                OsPlatform = Application.platform.ToString(),
                System = SystemInfo.operatingSystem ?? string.Empty,
                Brand = string.Empty,
                Model = SystemInfo.deviceModel ?? string.Empty
            };
        }

        public virtual UniTask<Dictionary<string, bool>> GetAuthSettingAsync(bool withSubscriptions = false)
        {
            return UniTask.FromResult(new Dictionary<string, bool> { { SdkMrg.ScopeUserInfo, true } });
        }

        public virtual UniTask<bool> AuthorizeAsync(string scope)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] Authorize({scope}) -> true");
            return UniTask.FromResult(true);
        }

        public virtual UniTask<Dictionary<string, bool>> OpenSettingAsync(bool withSubscriptions = false)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] OpenSettingAsync");
            return UniTask.FromResult(new Dictionary<string, bool> { { SdkMrg.ScopeUserInfo, true } });
        }

        public virtual UniTask<SdkUserInfo> GetUserInfoAsync(string lang = "zh_CN", bool withCredentials = true)
        {
            return UniTask.FromResult(new SdkUserInfo
            {
                NickName = "LocalPlayer",
                AvatarUrl = string.Empty,
                Gender = 0,
                Language = lang
            });
        }

        public virtual SdkNativeButtonHandle CreateUserInfoButton(
            SdkScreenRect rect,
            Action<SdkUserInfo> onResult,
            string lang = "zh_CN",
            bool withCredentials = true)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] CreateUserInfoButton rect=({rect.Left},{rect.Top},{rect.Width},{rect.Height})");
            return new SdkNativeButtonHandle(null, null, null);
        }

        public virtual SdkNativeButtonHandle CreateGameClubButton(
            SdkScreenRect rect,
            Action onTap = null,
            bool useTransparentOverlay = true,
            SdkGameClubIcon icon = SdkGameClubIcon.Green,
            bool hasRedDot = false,
            string openlink = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] CreateGameClubButton rect=({rect.Left},{rect.Top},{rect.Width},{rect.Height}), transparent={useTransparentOverlay}");
            return new SdkNativeButtonHandle(null, null, null, _ => { });
        }

        public virtual UniTask<SdkGameClubDataResult> GetGameClubDataAsync(IList<SdkGameClubQueryItem> items)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] GetGameClubDataAsync count={items?.Count ?? 0}");
            return UniTask.FromResult(new SdkGameClubDataResult
            {
                EncryptedData = string.Empty,
                Iv = string.Empty,
                Signature = string.Empty,
                CloudId = string.Empty,
                ErrMsg = "default mock"
            });
        }

        public virtual UniTask<bool> EnableShareMenuAsync(bool withShareTicket = true, bool includeTimeline = true)
        {
            return UniTask.FromResult(true);
        }

        public virtual void ShareAppMessage(string title, string imageUrl = null, string query = null, string imageUrlId = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] ShareAppMessage title={title}, query={query}");
        }

        public virtual void RegisterPassiveShare(
            string defaultTitle,
            string defaultImageUrl = null,
            string defaultQuery = null,
            Func<(string title, string imageUrl, string query)> dynamicProvider = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] RegisterPassiveShare title={defaultTitle}");
        }

        public virtual UniTask<bool> OpenCustomerServiceAsync(
            string sessionFrom = null,
            bool showMessageCard = false,
            string sendMessageTitle = null,
            string sendMessagePath = null,
            string sendMessageImg = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] OpenCustomerServiceAsync sessionFrom={sessionFrom}");
            return UniTask.FromResult(true);
        }

        public virtual UniTask<Dictionary<string, string>> RequestSubscribeMessageAsync(string[] templateIds)
        {
            var result = new Dictionary<string, string>();
            if (templateIds != null)
            {
                foreach (string id in templateIds)
                {
                    if (!string.IsNullOrEmpty(id))
                        result[id] = "accept";
                }
            }
            return UniTask.FromResult(result);
        }

        public virtual UniTask<bool> SetClipboardDataAsync(string text)
        {
            GUIUtility.systemCopyBuffer = text ?? string.Empty;
            return UniTask.FromResult(true);
        }

        public virtual UniTask<string> GetClipboardDataAsync()
        {
            return UniTask.FromResult(GUIUtility.systemCopyBuffer ?? string.Empty);
        }

        public virtual void VibrateShort(SdkVibrateType type = SdkVibrateType.Medium)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        public virtual void VibrateLong()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        public virtual void ShowToast(string title, SdkToastIcon icon = SdkToastIcon.None, int durationMs = 1500, bool mask = false)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] Toast: {title}");
        }

        public virtual void HideToast() { }

        public virtual void ShowLoading(string title = "加载中...", bool mask = true)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] ShowLoading: {title}");
        }

        public virtual void HideLoading() { }

        public virtual UniTask<SdkModalResult> ShowModalAsync(
            string title,
            string content,
            bool showCancel = true,
            string confirmText = "确定",
            string cancelText = "取消")
        {
            Debug.Log($"[SdkMrg][{PlatformType}] ShowModal title={title}, content={content}");
            return UniTask.FromResult(new SdkModalResult { Confirm = true, Cancel = false });
        }

        public virtual UniTask<bool> NavigateToMiniProgramAsync(
            string appId,
            string path = null,
            Dictionary<string, string> extraData = null,
            string envVersion = "release")
        {
            Debug.Log($"[SdkMrg][{PlatformType}] NavigateToMiniProgram appId={appId}, path={path}");
            return UniTask.FromResult(true);
        }

        public virtual UniTask<bool> SetKeepScreenOnAsync(bool keepScreenOn)
        {
            Screen.sleepTimeout = keepScreenOn ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
            return UniTask.FromResult(true);
        }

        public virtual void RestartApp(string path = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] RestartApp path={path}");
        }

        public virtual void ExitApp()
        {
#if UNITY_EDITOR
            Debug.Log($"[SdkMrg][{PlatformType}] ExitApp");
#else
            Application.Quit();
#endif
        }

        public virtual void PreloadRewardedVideoAd(string adUnitId)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] PreloadRewardedVideoAd adUnitId={adUnitId}");
        }

        public virtual UniTask<SdkAdResult> ShowRewardedVideoAdAsync(string adUnitId)
        {
            if (PlatformType != SdkPlatformType.Editor)
                return UniTask.FromResult(SdkAdResult.Unsupported("当前平台尚未接入广告 SDK"));
            Debug.Log($"[SdkMrg][{PlatformType}] ShowRewardedVideoAdAsync adUnitId={adUnitId} -> mock success");
            return UniTask.FromResult(SdkAdResult.Ok());
        }

        public virtual void DestroyRewardedVideoAd(string adUnitId = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] DestroyRewardedVideoAd adUnitId={adUnitId}");
        }

        public virtual void PreloadInterstitialAd(string adUnitId)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] PreloadInterstitialAd adUnitId={adUnitId}");
        }

        public virtual UniTask<SdkAdResult> ShowInterstitialAdAsync(string adUnitId)
        {
            if (PlatformType != SdkPlatformType.Editor)
                return UniTask.FromResult(SdkAdResult.Unsupported("当前平台尚未接入广告 SDK"));
            Debug.Log($"[SdkMrg][{PlatformType}] ShowInterstitialAdAsync adUnitId={adUnitId} -> mock success");
            return UniTask.FromResult(SdkAdResult.Ok());
        }

        public virtual SdkBannerAdHandle CreateBannerAd(
            string adUnitId,
            SdkScreenRect rect,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null)
        {
            Debug.Log($"[SdkMrg][{PlatformType}] CreateBannerAd adUnitId={adUnitId}, rect=({rect.Left},{rect.Top},{rect.Width},{rect.Height}), intervals={adIntervals}");
            onLoad?.Invoke();
            return new SdkBannerAdHandle(
                show: () => Debug.Log($"[SdkMrg][{PlatformType}] BannerAd Show: {adUnitId}"),
                hide: () => Debug.Log($"[SdkMrg][{PlatformType}] BannerAd Hide: {adUnitId}"),
                destroy: () => Debug.Log($"[SdkMrg][{PlatformType}] BannerAd Destroy: {adUnitId}"),
                resize: r =>
                {
                    Debug.Log($"[SdkMrg][{PlatformType}] BannerAd Resize: ({r.Left},{r.Top},{r.Width},{r.Height})");
                    onResize?.Invoke(r.Width, r.Height);
                });
        }

        public virtual bool IsAdSkipCardSupported() => false;

        public virtual UniTask<SdkAdSkipCardLoadResult> LoadAdSkipCardAsync()
        {
            Debug.Log($"[SdkMrg][{PlatformType}] LoadAdSkipCardAsync -> unsupported");
            return UniTask.FromResult(new SdkAdSkipCardLoadResult
            {
                Success = false,
                ErrCode = -9000,
                ErrMsg = $"当前平台({PlatformType})不支持微信畅玩权益"
            });
        }

        public virtual UniTask<SdkAdSkipCardShowResult> ShowAdSkipCardAsync()
        {
            Debug.Log($"[SdkMrg][{PlatformType}] ShowAdSkipCardAsync -> unsupported");
            return UniTask.FromResult(new SdkAdSkipCardShowResult
            {
                Success = false,
                ErrCode = -9000,
                ErrMsg = $"当前平台({PlatformType})不支持微信畅玩权益"
            });
        }

        public virtual UniTask<SdkAdSkipCardBenefitInfo> GetAdSkipCardBenefitInfoAsync()
        {
            Debug.Log($"[SdkMrg][{PlatformType}] GetAdSkipCardBenefitInfoAsync -> unsupported");
            return UniTask.FromResult(new SdkAdSkipCardBenefitInfo
            {
                Success = false,
                HasEquity = false,
                EndDate = string.Empty,
                ErrCode = -9000,
                ErrMsg = $"当前平台({PlatformType})不支持微信畅玩权益"
            });
        }
    }
}
