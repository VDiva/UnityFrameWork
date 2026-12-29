using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace FrameWork.Sdk
{
    /// <summary>
    /// 多平台 SDK 统一管理器。
    /// 内部按编译宏自动选择当前平台实现（微信小游戏 / 抖音小游戏 / Android / iOS / WebGL / Editor），
    /// 业务层直接调用 SdkMrg 即可，无需在业务代码中写平台宏。
    /// </summary>
    [Obfuz.ObfuzIgnore]
    public static class SdkMrg
    {
        public const string ScopeUserInfo = "scope.userInfo";

        // ==================== 广告位 ID 配置（运行时按当前平台动态选择，避免主热更依赖平台宏） ====================
        public static string WeChatRewardedVideoAdUnitId = string.Empty;
        public static string WeChatInterstitialAdUnitId = string.Empty;
        public static string WeChatBannerAdUnitId = string.Empty;
        public static string DouYinRewardedVideoAdUnitId = string.Empty;
        public static string DouYinInterstitialAdUnitId = string.Empty;
        public static string DouYinBannerAdUnitId = string.Empty;

        public static string RewardedVideoAdUnitId => IsWeChatMiniGame
            ? WeChatRewardedVideoAdUnitId
            : (IsDouYinMiniGame ? DouYinRewardedVideoAdUnitId : "editor_rewarded_video");

        public static string InterstitialAdUnitId => IsWeChatMiniGame
            ? WeChatInterstitialAdUnitId
            : (IsDouYinMiniGame ? DouYinInterstitialAdUnitId : "editor_interstitial");

        public static string BannerAdUnitId => IsWeChatMiniGame
            ? WeChatBannerAdUnitId
            : (IsDouYinMiniGame ? DouYinBannerAdUnitId : "editor_banner");

        private static ISdkPlatform _platform;
        private static int _adPauseCount;
        private static float _timeScaleBeforeAd = 1f;

        /// <summary>激励视频开始请求展示时触发（参数：adUnitId）。</summary>
        public static event Action<string> OnRewardedVideoRequested;
        /// <summary>激励视频结束时触发（参数：adUnitId, result）。</summary>
        public static event Action<string, SdkAdResult> OnRewardedVideoCompleted;

        /// <summary>可选接入点。由业务层查询已缓存的官方权益、消耗免广告道具或处理平台核销。</summary>
        public static Func<bool> HasActiveOfficialAdSkip;
        public static Func<string, bool> TryUseAdSkipTicket;
        public static event Action<string> OnAdSkipCardUsed;
        public static event Action<SdkAdSkipCardShowResult> OnAdSkipCardPurchased;

        public static void NotifyAdSkipCardUsed(string rawJson) => OnAdSkipCardUsed?.Invoke(rawJson);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _platform = null;
            _adPauseCount = 0;
            _timeScaleBeforeAd = 1f;
            WeChatRewardedVideoAdUnitId = WeChatInterstitialAdUnitId = WeChatBannerAdUnitId = string.Empty;
            DouYinRewardedVideoAdUnitId = DouYinInterstitialAdUnitId = DouYinBannerAdUnitId = string.Empty;
            HasActiveOfficialAdSkip = null;
            TryUseAdSkipTicket = null;
            OnAdSkipCardUsed = null;
            OnAdSkipCardPurchased = null;
            OnRewardedVideoRequested = null;
            OnRewardedVideoCompleted = null;
        }

        /// <summary>当前生效的平台实现（首次访问时按宏自动创建）。</summary>
        public static ISdkPlatform Platform => _platform ?? (_platform = CreateDefaultPlatform());

        /// <summary>当前运行平台类型。</summary>
        public static SdkPlatformType CurrentPlatform => Platform.PlatformType;

        /// <summary>是否处于真实微信小游戏运行环境。</summary>
        public static bool IsWeChatMiniGame => CurrentPlatform == SdkPlatformType.WeChatMiniGame;

        /// <summary>是否处于真实抖音小游戏运行环境。</summary>
        public static bool IsDouYinMiniGame => CurrentPlatform == SdkPlatformType.DouYinMiniGame;

        /// <summary>允许外部在启动阶段或测试场景注入自定义平台实现。</summary>
        public static void SetPlatform(ISdkPlatform customPlatform)
        {
            _platform = customPlatform ?? throw new ArgumentNullException(nameof(customPlatform));
        }

        private static ISdkPlatform CreateDefaultPlatform()
        {
            // 微信/抖音实现由独立热更插件 HotUpdate.WeChat / HotUpdate.DouYin 在启动时通过 SetPlatform 注册。
#if UNITY_ANDROID && !UNITY_EDITOR
            return new DefaultSdkPlatform(SdkPlatformType.Android);
#elif UNITY_IOS && !UNITY_EDITOR
            return new DefaultSdkPlatform(SdkPlatformType.IOS);
#elif UNITY_WEBGL && !UNITY_EDITOR
            return new DefaultSdkPlatform(SdkPlatformType.WebGL);
#elif !UNITY_EDITOR
            return new DefaultSdkPlatform(SdkPlatformType.Standalone);
#else
            return new DefaultSdkPlatform(SdkPlatformType.Editor);
#endif
        }

        // ==================== 窗口与启动信息 ====================

        public static SdkWindowMetrics GetWindowMetrics() => Platform.GetWindowMetrics();
        public static SdkMenuButtonRect GetMenuButtonRect() => Platform.GetMenuButtonRect();
        public static SdkLaunchInfo GetLaunchInfo() => Platform.GetLaunchInfo();
        public static SdkRuntimeInfo GetRuntimeInfo() => Platform.GetRuntimeInfo();

        // ==================== 用户信息与授权 ====================

        public static UniTask<Dictionary<string, bool>> GetAuthSettingAsync(bool withSubscriptions = false)
            => Platform.GetAuthSettingAsync(withSubscriptions);

        public static async UniTask<bool> HasUserInfoAuthAsync()
        {
            var settings = await Platform.GetAuthSettingAsync();
            return settings != null && settings.TryGetValue(ScopeUserInfo, out bool authorized) && authorized;
        }

        public static UniTask<bool> AuthorizeAsync(string scope)
            => string.IsNullOrWhiteSpace(scope) ? UniTask.FromResult(false) : Platform.AuthorizeAsync(scope);

        public static UniTask<Dictionary<string, bool>> OpenSettingAsync(bool withSubscriptions = false)
            => Platform.OpenSettingAsync(withSubscriptions);

        public static UniTask<SdkUserInfo> GetUserInfoAsync(string lang = "zh_CN", bool withCredentials = true)
            => Platform.GetUserInfoAsync(lang, withCredentials);

        /// <summary>在指定 UGUI 按钮上覆盖透明用户信息授权按钮。</summary>
        public static SdkNativeButtonHandle CreateUserInfoButton(
            RectTransform target,
            Action<SdkUserInfo> onResult,
            Camera uiCamera = null,
            string lang = "zh_CN",
            bool withCredentials = true)
        {
            var rect = SdkRectUtility.RectTransformToScreenRect(target, uiCamera);
            return Platform.CreateUserInfoButton(rect, onResult, lang, withCredentials);
        }

        public static SdkNativeButtonHandle CreateUserInfoButton(
            SdkScreenRect rect,
            Action<SdkUserInfo> onResult,
            string lang = "zh_CN",
            bool withCredentials = true)
            => Platform.CreateUserInfoButton(rect, onResult, lang, withCredentials);

        // ==================== 游戏圈 ====================

        /// <summary>创建进入游戏圈按钮并绑定到 UGUI RectTransform。</summary>
        public static SdkNativeButtonHandle CreateGameClubButton(
            RectTransform target,
            Action onTap = null,
            Camera uiCamera = null,
            bool useTransparentOverlay = true,
            SdkGameClubIcon icon = SdkGameClubIcon.Green,
            bool hasRedDot = false,
            string openlink = null)
        {
            var rect = SdkRectUtility.RectTransformToScreenRect(target, uiCamera);
            return Platform.CreateGameClubButton(rect, onTap, useTransparentOverlay, icon, hasRedDot, openlink);
        }

        public static SdkNativeButtonHandle CreateGameClubButton(
            SdkScreenRect rect,
            Action onTap = null,
            bool useTransparentOverlay = true,
            SdkGameClubIcon icon = SdkGameClubIcon.Green,
            bool hasRedDot = false,
            string openlink = null)
            => Platform.CreateGameClubButton(rect, onTap, useTransparentOverlay, icon, hasRedDot, openlink);

        /// <summary>获取用户游戏圈加密数据（需提交给服务端解密）。</summary>
        public static UniTask<SdkGameClubDataResult> GetGameClubDataAsync(params SdkGameClubDataType[] types)
        {
            if (types == null || types.Length == 0)
                return GetCommonGameClubDataAsync();

            var items = new SdkGameClubQueryItem[types.Length];
            for (int i = 0; i < types.Length; i++)
                items[i] = new SdkGameClubQueryItem(types[i]);
            return Platform.GetGameClubDataAsync(items);
        }

        public static UniTask<SdkGameClubDataResult> GetGameClubDataAsync(IList<SdkGameClubQueryItem> items)
        {
            if (items == null || items.Count == 0)
                throw new ArgumentException("至少需要指定一个游戏圈查询类型。", nameof(items));
            return Platform.GetGameClubDataAsync(items);
        }

        /// <summary>快捷拉取游戏圈常用任务数据（入圈时间、禁言状态、当天点赞/评论/发帖数）。</summary>
        public static UniTask<SdkGameClubDataResult> GetCommonGameClubDataAsync()
        {
            return GetGameClubDataAsync(
                SdkGameClubDataType.JoinTime,
                SdkGameClubDataType.MuteStatus,
                SdkGameClubDataType.DailyLikeCount,
                SdkGameClubDataType.DailyCommentCount,
                SdkGameClubDataType.DailyPostCount);
        }

        // ==================== 复制与剪贴板 ====================

        public static UniTask<bool> SetClipboardDataAsync(string text)
            => Platform.SetClipboardDataAsync(text);

        public static UniTask<string> GetClipboardDataAsync()
            => Platform.GetClipboardDataAsync();

        /// <summary>复制文本到剪贴板；支持自定义提示文案或隐藏微信默认“内容已复制”弹窗。</summary>
        public static async UniTask<bool> CopyTextAsync(
            string text,
            bool showDefaultToast = true,
            string customToast = null)
        {
            bool ok = await Platform.SetClipboardDataAsync(text);
            if (!ok) return false;

            if (!string.IsNullOrEmpty(customToast))
                ShowToast(customToast, SdkToastIcon.Success);
            else if (!showDefaultToast)
                HideToast();

            return true;
        }

        /// <summary>复制文本到剪贴板（非 async 快捷版，适合按钮点击事件直接调用）。</summary>
        public static void CopyText(
            string text,
            Action<bool> onComplete = null,
            bool showDefaultToast = true,
            string customToast = null)
        {
            CopyTextInternalAsync(text, onComplete, showDefaultToast, customToast).Forget();
        }

        private static async UniTaskVoid CopyTextInternalAsync(
            string text,
            Action<bool> onComplete,
            bool showDefaultToast,
            string customToast)
        {
            bool ok = await CopyTextAsync(text, showDefaultToast, customToast);
            onComplete?.Invoke(ok);
        }

        // ==================== 分享、客服与订阅 ====================

        public static UniTask<bool> EnableShareMenuAsync(bool withShareTicket = true, bool includeTimeline = true)
            => Platform.EnableShareMenuAsync(withShareTicket, includeTimeline);

        public static void ShareAppMessage(string title, string imageUrl = null, string query = null, string imageUrlId = null)
            => Platform.ShareAppMessage(title, imageUrl, query, imageUrlId);

        public static void RegisterPassiveShare(
            string defaultTitle,
            string defaultImageUrl = null,
            string defaultQuery = null,
            Func<(string title, string imageUrl, string query)> dynamicProvider = null)
            => Platform.RegisterPassiveShare(defaultTitle, defaultImageUrl, defaultQuery, dynamicProvider);

        public static UniTask<bool> OpenCustomerServiceAsync(
            string sessionFrom = null,
            bool showMessageCard = false,
            string sendMessageTitle = null,
            string sendMessagePath = null,
            string sendMessageImg = null)
            => Platform.OpenCustomerServiceAsync(sessionFrom, showMessageCard, sendMessageTitle, sendMessagePath, sendMessageImg);

        public static UniTask<Dictionary<string, string>> RequestSubscribeMessageAsync(params string[] templateIds)
        {
            if (templateIds == null || templateIds.Length == 0)
                return UniTask.FromResult(new Dictionary<string, string>());
            return Platform.RequestSubscribeMessageAsync(templateIds);
        }

        // ==================== 震动、提示与弹窗 ====================

        public static void VibrateShort(SdkVibrateType type = SdkVibrateType.Medium) => Platform.VibrateShort(type);
        public static void VibrateLong() => Platform.VibrateLong();

        public static void ShowToast(string title, SdkToastIcon icon = SdkToastIcon.None, int durationMs = 1500, bool mask = false)
            => Platform.ShowToast(title, icon, durationMs, mask);

        public static void HideToast() => Platform.HideToast();
        public static void ShowLoading(string title = "加载中...", bool mask = true) => Platform.ShowLoading(title, mask);
        public static void HideLoading() => Platform.HideLoading();

        public static UniTask<SdkModalResult> ShowModalAsync(
            string title,
            string content,
            bool showCancel = true,
            string confirmText = "确定",
            string cancelText = "取消")
            => Platform.ShowModalAsync(title, content, showCancel, confirmText, cancelText);

        // ==================== 跳转与生命周期 ====================

        public static UniTask<bool> NavigateToMiniProgramAsync(
            string appId,
            string path = null,
            Dictionary<string, string> extraData = null,
            string envVersion = "release")
            => string.IsNullOrWhiteSpace(appId)
                ? UniTask.FromResult(false)
                : Platform.NavigateToMiniProgramAsync(appId, path, extraData, envVersion);

        public static UniTask<bool> SetKeepScreenOnAsync(bool keepScreenOn) => Platform.SetKeepScreenOnAsync(keepScreenOn);
        public static void RestartApp(string path = null) => Platform.RestartApp(path);
        public static void ExitApp() => Platform.ExitApp();

        // ==================== 广告（激励视频 / 插屏 / Banner） ====================

        /// <summary>按当前运行平台自动选择微信或抖音广告位 ID。</summary>
        public static string SelectPlatformAdUnitId(string wxAdUnitId, string dyAdUnitId)
        {
            if (IsWeChatMiniGame)
                return wxAdUnitId;
            if (IsDouYinMiniGame)
                return dyAdUnitId;
            return !string.IsNullOrWhiteSpace(wxAdUnitId) ? wxAdUnitId : dyAdUnitId;
        }

        /// <summary>预加载激励视频广告（使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static void PreloadRewardedVideoAd()
            => Platform.PreloadRewardedVideoAd(RewardedVideoAdUnitId);

        /// <summary>预加载激励视频广告（指定广告位 ID）。</summary>
        public static void PreloadRewardedVideoAd(string adUnitId)
            => Platform.PreloadRewardedVideoAd(adUnitId);

        public static async UniTask<SdkAdResult> ShowRewardedVideoAdAsyncCom()
        {
            SdkAdResult adResult;
            try
            {
                adResult = await ShowRewardedVideoAdAsync();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                adResult = SdkAdResult.Fail(-1, ex.Message);
            }
            if (adResult == null || !adResult.IsCompleted)
            {
                string tip = adResult != null && adResult.Status == SdkAdStatus.ClosedEarly
                    ? "需要完整观看广告才能领取奖励"
                    : adResult != null && adResult.Status == SdkAdStatus.SuspectedCheat
                        ? "广告观看时长异常，未能发放奖励"
                        : "广告加载失败，请稍后重试";
                if (UiManager.TipsHandler != null) UiManager.ShowTips(tip).Forget(Debug.LogException);
                else ShowToast(tip);
            }
            return adResult;
        }

        /// <summary>真实小游戏环境下，无免广告权益时激励视频最小有效耗时（毫秒），低于该值判定为异常跳过。</summary>
        public const long MinRewardedAdDurationMs = 3000L;

        /// <summary>展示激励视频广告（使用 SdkMrg 内置配置的当前平台广告位 ID，result.IsCompleted 为 true 时可发奖）。</summary>
        public static UniTask<SdkAdResult> ShowRewardedVideoAdAsync()
            => ShowRewardedVideoAdAsync(RewardedVideoAdUnitId);

        /// <summary>展示激励视频广告（指定广告位 ID，展示期间自动暂停游戏 Time.timeScale = 0，结束后恢复）。</summary>
        public static async UniTask<SdkAdResult> ShowRewardedVideoAdAsync(string adUnitId)
        {
            OnRewardedVideoRequested?.Invoke(adUnitId ?? "");

            // 官方权益仍需走平台组件；业务道具仅由接入项目决定是否消耗。
            bool hasOfficialAdSkip = HasActiveOfficialAdSkip?.Invoke() == true;
            if (!hasOfficialAdSkip && TryUseAdSkipTicket?.Invoke(adUnitId) == true)
            {
                var ticketResult = SdkAdResult.Ok();
                ticketResult.UsedAdSkipTicket = true;
                OnRewardedVideoCompleted?.Invoke(adUnitId ?? string.Empty, ticketResult);
                return ticketResult;
            }

            PauseGameForAd();
            double start = Time.realtimeSinceStartupAsDouble;
            SdkAdResult result = null;
            try
            {
                result = await Platform.ShowRewardedVideoAdAsync(adUnitId);
                if (result == null) return null;
                long durationMs = Math.Max(0L, (long)((Time.realtimeSinceStartupAsDouble - start) * 1000.0));
                result.DurationMs = durationMs;
                result.UsedOfficialAdSkip |= hasOfficialAdSkip;
                if (result.IsCompleted && !result.UsedOfficialAdSkip && (IsWeChatMiniGame || IsDouYinMiniGame)
                    && durationMs < MinRewardedAdDurationMs)
                {
                    // 播放期间可能收到平台的权益核销通知，先复查缓存，再向平台查询。
                    result.UsedOfficialAdSkip = HasActiveOfficialAdSkip?.Invoke() == true;
                    if (!result.UsedOfficialAdSkip && IsWeChatMiniGame && IsAdSkipCardSupported())
                    {
                        var benefit = await GetAdSkipCardBenefitInfoAsync();
                        if (benefit == null || !benefit.Success)
                        {
                            Debug.LogWarning("[SdkMrg] 无法核实畅玩权益，保留平台返回的广告结果。");
                            return result;
                        }
                        result.UsedOfficialAdSkip = benefit.HasEquity;
                    }

                    if (!result.UsedOfficialAdSkip)
                        result = SdkAdResult.Suspect(durationMs, $"duration_too_short:{durationMs}ms");
                }
                return result;
            }
            catch (Exception ex)
            {
                result = SdkAdResult.Fail(-1, ex.Message);
                result.DurationMs = Math.Max(0L, (long)((Time.realtimeSinceStartupAsDouble - start) * 1000.0));
                throw;
            }
            finally
            {
                ResumeGameAfterAd();
                // 业务埋点、发奖及异常上报由调用方订阅本事件处理。
                OnRewardedVideoCompleted?.Invoke(adUnitId ?? string.Empty, result);
            }
        }

        /// <summary>展示激励视频广告（回调快捷版，使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static void ShowRewardedVideoAd(Action<SdkAdResult> onComplete)
        {
            ShowRewardedVideoAdInternalAsync(RewardedVideoAdUnitId, onComplete).Forget();
        }

        /// <summary>展示激励视频广告（回调快捷版，指定广告位 ID）。</summary>
        public static void ShowRewardedVideoAd(string adUnitId, Action<SdkAdResult> onComplete)
        {
            ShowRewardedVideoAdInternalAsync(adUnitId, onComplete).Forget();
        }

        private static async UniTaskVoid ShowRewardedVideoAdInternalAsync(string adUnitId, Action<SdkAdResult> onComplete)
        {
            var result = await ShowRewardedVideoAdAsync(adUnitId);
            onComplete?.Invoke(result);
        }

        /// <summary>销毁已缓存的激励视频广告实例（传 null 则销毁全部）。</summary>
        public static void DestroyRewardedVideoAd(string adUnitId = null)
            => Platform.DestroyRewardedVideoAd(adUnitId);

        /// <summary>预加载插屏广告（使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static void PreloadInterstitialAd()
            => Platform.PreloadInterstitialAd(InterstitialAdUnitId);

        /// <summary>预加载插屏广告（指定广告位 ID）。</summary>
        public static void PreloadInterstitialAd(string adUnitId)
            => Platform.PreloadInterstitialAd(adUnitId);

        /// <summary>展示插屏广告（使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static UniTask<SdkAdResult> ShowInterstitialAdAsync()
            => ShowInterstitialAdAsync(InterstitialAdUnitId);

        /// <summary>展示插屏广告（指定广告位 ID，展示期间自动暂停游戏 Time.timeScale = 0，结束后恢复）。</summary>
        public static async UniTask<SdkAdResult> ShowInterstitialAdAsync(string adUnitId)
        {
            PauseGameForAd();
            try
            {
                return await Platform.ShowInterstitialAdAsync(adUnitId);
            }
            finally
            {
                ResumeGameAfterAd();
            }
        }

        private static void PauseGameForAd()
        {
            if (_adPauseCount == 0)
            {
                _timeScaleBeforeAd = Time.timeScale;
                Time.timeScale = 0f;
            }
            _adPauseCount++;
        }

        private static void ResumeGameAfterAd()
        {
            if (_adPauseCount <= 0) return;
            _adPauseCount--;
            if (_adPauseCount == 0)
            {
                Time.timeScale = _timeScaleBeforeAd;
            }
        }

        /// <summary>展示插屏广告（回调快捷版，使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static void ShowInterstitialAd(Action<SdkAdResult> onComplete = null)
        {
            ShowInterstitialAdInternalAsync(InterstitialAdUnitId, onComplete).Forget();
        }

        /// <summary>展示插屏广告（回调快捷版，指定广告位 ID）。</summary>
        public static void ShowInterstitialAd(string adUnitId, Action<SdkAdResult> onComplete = null)
        {
            ShowInterstitialAdInternalAsync(adUnitId, onComplete).Forget();
        }

        private static async UniTaskVoid ShowInterstitialAdInternalAsync(string adUnitId, Action<SdkAdResult> onComplete)
        {
            var result = await ShowInterstitialAdAsync(adUnitId);
            onComplete?.Invoke(result);
        }

        /// <summary>创建 Banner 广告（使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static SdkBannerAdHandle CreateBannerAd(
            SdkScreenRect rect,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null)
            => Platform.CreateBannerAd(BannerAdUnitId, rect, adIntervals, onLoad, onError, onResize, onClose);

        /// <summary>创建 Banner 广告并绑定 UGUI RectTransform（使用 SdkMrg 内置配置的当前平台广告位 ID）。</summary>
        public static SdkBannerAdHandle CreateBannerAd(
            RectTransform target,
            Camera uiCamera = null,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null)
        {
            var rect = SdkRectUtility.RectTransformToScreenRect(target, uiCamera);
            return Platform.CreateBannerAd(BannerAdUnitId, rect, adIntervals, onLoad, onError, onResize, onClose);
        }

        /// <summary>创建 Banner 广告（指定广告位 ID）。</summary>
        public static SdkBannerAdHandle CreateBannerAd(
            string adUnitId,
            SdkScreenRect rect,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null)
            => Platform.CreateBannerAd(adUnitId, rect, adIntervals, onLoad, onError, onResize, onClose);

        /// <summary>创建 Banner 广告并按 UGUI RectTransform 换算逻辑像素区域（指定广告位 ID）。</summary>
        public static SdkBannerAdHandle CreateBannerAd(
            string adUnitId,
            RectTransform target,
            Camera uiCamera = null,
            int adIntervals = 30,
            Action onLoad = null,
            Action<int, string> onError = null,
            Action<int, int> onResize = null,
            Action onClose = null)
        {
            var rect = SdkRectUtility.RectTransformToScreenRect(target, uiCamera);
            return Platform.CreateBannerAd(adUnitId, rect, adIntervals, onLoad, onError, onResize, onClose);
        }

        // ==================== 畅玩权益（微信官方免广告卡 AdSkipCard） ====================

        /// <summary>当前运行环境是否支持微信畅玩权益（要求微信基础库 >= 3.17.2）。</summary>
        public static bool IsAdSkipCardSupported() => Platform.IsAdSkipCardSupported();

        /// <summary>预加载畅玩权益数据（可用于探测当前小游戏是否已开通畅玩权益）。</summary>
        public static UniTask<SdkAdSkipCardLoadResult> LoadAdSkipCardAsync()
            => Platform.LoadAdSkipCardAsync();

        /// <summary>打开微信官方畅玩权益（免广告卡）半屏购买弹窗。</summary>
        public static async UniTask<SdkAdSkipCardShowResult> ShowAdSkipCardAsync()
        {
            var res = await Platform.ShowAdSkipCardAsync();
            if (res != null && res.IsPaySuccess)
            {
                OnAdSkipCardPurchased?.Invoke(res);
            }
            return res;
        }

        /// <summary>查询当前玩家是否拥有生效中的畅玩权益及到期时间（要求微信基础库 >= 3.18.3）。</summary>
        public static UniTask<SdkAdSkipCardBenefitInfo> GetAdSkipCardBenefitInfoAsync()
            => Platform.GetAdSkipCardBenefitInfoAsync();

        /// <summary>
        /// 真机一键自测入口：依次检测 API 支持、预加载、查询权益，并可选拉起官方购买半屏弹窗，同时用弹窗展示诊断结果。
        /// </summary>
        public static async UniTask TestAdSkipCardAsync(bool openBuyPopup = true)
        {
            bool supported = IsAdSkipCardSupported();
            Debug.Log($"[SdkMrg][AdSkipCardTest] 1. IsSupported={supported}");
            if (!supported)
            {
                await ShowModalAsync("畅玩卡测试", "当前环境不支持 wx.createAdSkipCard（需微信真机且基础库 >= 3.17.2）", false, "知道了");
                return;
            }

            var loadRes = await LoadAdSkipCardAsync();
            Debug.Log($"[SdkMrg][AdSkipCardTest] 2. Load ok={loadRes.Success}, code={loadRes.ErrCode}, msg={loadRes.ErrMsg}");
            if (!loadRes.Success)
            {
                await ShowModalAsync("畅玩卡测试 - 预加载失败", $"code={loadRes.ErrCode}\nmsg={loadRes.ErrMsg}", false, "知道了");
                return;
            }

            var benefit = await GetAdSkipCardBenefitInfoAsync();
            Debug.Log($"[SdkMrg][AdSkipCardTest] 3. Benefit ok={benefit.Success}, hasEquity={benefit.HasEquity}, endDate={benefit.EndDate}, msg={benefit.ErrMsg}");

            string benefitText = benefit.Success
                ? $"已开通权益: {benefit.HasEquity}\n到期日期: {(string.IsNullOrEmpty(benefit.EndDate) ? "无" : benefit.EndDate)}"
                : $"查询失败(基础库需>=3.18.3): {benefit.ErrMsg}";

            if (!openBuyPopup)
            {
                await ShowModalAsync("畅玩卡测试 - 预加载成功", benefitText, false, "知道了");
                return;
            }

            var showRes = await ShowAdSkipCardAsync();
            Debug.Log($"[SdkMrg][AdSkipCardTest] 4. Show ok={showRes.Success}, result={showRes.Result}, code={showRes.ErrCode}, msg={showRes.ErrMsg}");
            string showText = showRes.Success
                ? $"弹窗结果: {(string.IsNullOrEmpty(showRes.Result) ? "已关闭" : showRes.Result)}"
                : $"拉起失败: code={showRes.ErrCode}, msg={showRes.ErrMsg}";

            await ShowModalAsync("畅玩卡测试结果", $"预加载: 成功\n{benefitText}\n{showText}", false, "知道了");
        }
    }
}
