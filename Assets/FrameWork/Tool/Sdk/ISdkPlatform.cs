using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace FrameWork.Sdk
{
    /// <summary>多平台 SDK 能力统一接口，各渠道（微信、抖音、Android、iOS、默认编辑器等）分别实现。</summary>
    public interface ISdkPlatform
    {
        SdkPlatformType PlatformType { get; }

        SdkWindowMetrics GetWindowMetrics();
        SdkMenuButtonRect GetMenuButtonRect();
        SdkLaunchInfo GetLaunchInfo();
        SdkRuntimeInfo GetRuntimeInfo();

        // 用户信息与授权
        UniTask<Dictionary<string, bool>> GetAuthSettingAsync(bool withSubscriptions = false);
        UniTask<bool> AuthorizeAsync(string scope);
        UniTask<Dictionary<string, bool>> OpenSettingAsync(bool withSubscriptions = false);
        UniTask<SdkUserInfo> GetUserInfoAsync(string lang = "zh_CN", bool withCredentials = true);
        SdkNativeButtonHandle CreateUserInfoButton(
            SdkScreenRect rect,
            Action<SdkUserInfo> onResult,
            string lang = "zh_CN",
            bool withCredentials = true);

        // 游戏圈
        SdkNativeButtonHandle CreateGameClubButton(
            SdkScreenRect rect,
            Action onTap = null,
            bool useTransparentOverlay = true,
            SdkGameClubIcon icon = SdkGameClubIcon.Green,
            bool hasRedDot = false,
            string openlink = null);
        UniTask<SdkGameClubDataResult> GetGameClubDataAsync(IList<SdkGameClubQueryItem> items);

        // 分享、客服、订阅消息
        UniTask<bool> EnableShareMenuAsync(bool withShareTicket = true, bool includeTimeline = true);
        void ShareAppMessage(string title, string imageUrl = null, string query = null, string imageUrlId = null);
        void RegisterPassiveShare(
            string defaultTitle,
            string defaultImageUrl = null,
            string defaultQuery = null,
            Func<(string title, string imageUrl, string query)> dynamicProvider = null);
        UniTask<bool> OpenCustomerServiceAsync(
            string sessionFrom = null,
            bool showMessageCard = false,
            string sendMessageTitle = null,
            string sendMessagePath = null,
            string sendMessageImg = null);
        UniTask<Dictionary<string, string>> RequestSubscribeMessageAsync(string[] templateIds);

        // 剪贴板（复制/读取）
        UniTask<bool> SetClipboardDataAsync(string text);
        UniTask<string> GetClipboardDataAsync();

        // 震动、提示与弹窗
        void VibrateShort(SdkVibrateType type = SdkVibrateType.Medium);
        void VibrateLong();
        void ShowToast(string title, SdkToastIcon icon = SdkToastIcon.None, int durationMs = 1500, bool mask = false);
        void HideToast();
        void ShowLoading(string title = "加载中...", bool mask = true);
        void HideLoading();
        UniTask<SdkModalResult> ShowModalAsync(
            string title,
            string content,
            bool showCancel = true,
            string confirmText = "确定",
            string cancelText = "取消");

        // 跳转与生命周期
        UniTask<bool> NavigateToMiniProgramAsync(
            string appId,
            string path = null,
            Dictionary<string, string> extraData = null,
            string envVersion = "release");
        UniTask<bool> SetKeepScreenOnAsync(bool keepScreenOn);
        void RestartApp(string path = null);
        void ExitApp();

        // 广告（激励视频 / 插屏 / Banner）
        void PreloadRewardedVideoAd(string adUnitId);
        UniTask<SdkAdResult> ShowRewardedVideoAdAsync(string adUnitId);
        void DestroyRewardedVideoAd(string adUnitId = null);

        void PreloadInterstitialAd(string adUnitId);
        UniTask<SdkAdResult> ShowInterstitialAdAsync(string adUnitId);

        SdkBannerAdHandle CreateBannerAd(
            string adUnitId,
            SdkScreenRect rect,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null);

        // 畅玩权益（微信官方免广告卡 AdSkipCard）
        bool IsAdSkipCardSupported();
        UniTask<SdkAdSkipCardLoadResult> LoadAdSkipCardAsync();
        UniTask<SdkAdSkipCardShowResult> ShowAdSkipCardAsync();
        UniTask<SdkAdSkipCardBenefitInfo> GetAdSkipCardBenefitInfoAsync();
    }
}
