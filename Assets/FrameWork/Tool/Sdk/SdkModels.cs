using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrameWork.Sdk
{
    /// <summary>SDK 运行平台类型。</summary>
    public enum SdkPlatformType
    {
        Editor,
        WeChatMiniGame,
        DouYinMiniGame,
        Android,
        IOS,
        WebGL,
        Standalone
    }

    /// <summary>屏幕逻辑像素区域（原点在左上角，适配小游戏原生按钮）。</summary>
    [Serializable]
    public struct SdkScreenRect
    {
        public int Left;
        public int Top;
        public int Width;
        public int Height;

        public SdkScreenRect(int left, int top, int width, int height)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
        }
    }

    /// <summary>平台用户信息。</summary>
    [Serializable]
    public sealed class SdkUserInfo
    {
        public string NickName;
        public string AvatarUrl;
        /// <summary>0 未知，1 男，2 女。</summary>
        public int Gender;
        public string Country;
        public string Province;
        public string City;
        public string Language;
        public string RawData;
        public string Signature;
        public string EncryptedData;
        public string Iv;
        public string CloudId;
    }

    /// <summary>游戏圈数据类型（对应微信 wx.getGameClubData 的 type）。</summary>
    public enum SdkGameClubDataType
    {
        /// <summary>加入该游戏圈时间（秒级 Unix 时间戳）。</summary>
        JoinTime = 1,
        /// <summary>用户禁言状态（0 正常，1 禁言）。</summary>
        MuteStatus = 3,
        /// <summary>当天（自然日）点赞帖子数。</summary>
        DailyLikeCount = 4,
        /// <summary>当天（自然日）评论帖子数。</summary>
        DailyCommentCount = 5,
        /// <summary>当天（自然日）发表帖子数。</summary>
        DailyPostCount = 6,
        /// <summary>当天（自然日）发表视频帖子数。</summary>
        DailyVideoPostCount = 7,
        /// <summary>当天（自然日）赞官方帖子数。</summary>
        DailyOfficialLikeCount = 8,
        /// <summary>当天（自然日）评论官方帖子数。</summary>
        DailyOfficialCommentCount = 9,
        /// <summary>当天（自然日）发表到本圈子话题的帖子数（需配合 SubKey 传话题 ID）。</summary>
        DailyTopicPostCount = 10,
        /// <summary>用户最近一次推荐游戏时间（秒级时间戳）。</summary>
        LastRecommendTime = 11
    }

    /// <summary>游戏圈查询条目。</summary>
    [Serializable]
    public struct SdkGameClubQueryItem
    {
        public SdkGameClubDataType Type;
        public string SubKey;

        public SdkGameClubQueryItem(SdkGameClubDataType type, string subKey = null)
        {
            Type = type;
            SubKey = subKey;
        }
    }

    /// <summary>游戏圈加密数据包（需提交给服务端解密）。</summary>
    [Serializable]
    public sealed class SdkGameClubDataResult
    {
        public string EncryptedData;
        public string Iv;
        public string Signature;
        public string CloudId;
        public string ErrMsg;
    }

    /// <summary>游戏圈官方图标风格。</summary>
    public enum SdkGameClubIcon
    {
        Green,
        White,
        Dark,
        Light
    }

    /// <summary>短震动强度。</summary>
    public enum SdkVibrateType
    {
        Heavy,
        Medium,
        Light
    }

    /// <summary>轻提示图标类型。</summary>
    public enum SdkToastIcon
    {
        None,
        Success,
        Error,
        Loading
    }

    /// <summary>模态弹窗结果。</summary>
    [Serializable]
    public sealed class SdkModalResult
    {
        public bool Confirm;
        public bool Cancel;
        public string Content;
    }

    /// <summary>窗口与安全区信息。</summary>
    [Serializable]
    public sealed class SdkWindowMetrics
    {
        public float WindowWidth;
        public float WindowHeight;
        public float ScreenWidth;
        public float ScreenHeight;
        public float PixelRatio;
        public float StatusBarHeight;
        public Rect SafeArea;
    }

    /// <summary>右上角胶囊按钮区域。</summary>
    [Serializable]
    public struct SdkMenuButtonRect
    {
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
        public float Width;
        public float Height;
    }

    /// <summary>应用冷启动参数。</summary>
    [Serializable]
    public sealed class SdkLaunchInfo
    {
        public int Scene;
        public Dictionary<string, string> Query;
        public string ShareTicket;
        public string ReferrerAppId;
    }

    /// <summary>宿主机与小游戏运行环境基础信息（用于埋点与排查基础库版本兼容问题）。</summary>
    [Serializable]
    public sealed class SdkRuntimeInfo
    {
        /// <summary>小游戏基础库版本（如微信 SDKVersion "3.18.3"）。</summary>
        public string SdkVersion = string.Empty;
        /// <summary>宿主客户端版本（如微信版本号 "8.0.50"）。</summary>
        public string HostVersion = string.Empty;
        /// <summary>宿主运行平台（如 ios / android / windows / mac / devtools）。</summary>
        public string OsPlatform = string.Empty;
        /// <summary>操作系统及版本（如 iOS 17.5 / Android 14）。</summary>
        public string System = string.Empty;
        /// <summary>设备品牌（如 Apple / HUAWEI / Xiaomi）。</summary>
        public string Brand = string.Empty;
        /// <summary>设备型号。</summary>
        public string Model = string.Empty;
    }

    /// <summary>广告播放结果状态。</summary>
    public enum SdkAdStatus
    {
        /// <summary>展示成功（激励视频已完整观看可发奖，插屏已正常展示并关闭）。</summary>
        Success,
        /// <summary>激励视频中途关闭，未达到发奖条件。</summary>
        ClosedEarly,
        /// <summary>广告加载或展示失败。</summary>
        Failed,
        /// <summary>当前平台不支持或参数无效。</summary>
        Unsupported,
        /// <summary>广告播放时长异常过短，疑似外挂跳过，不发放奖励。</summary>
        SuspectedCheat
    }

    /// <summary>激励视频 / 插屏广告调用结果。</summary>
    [Serializable]
    public sealed class SdkAdResult
    {
        public SdkAdStatus Status;
        /// <summary>是否完成（激励视频为 true 时发放奖励）。</summary>
        public bool IsCompleted => Status == SdkAdStatus.Success;
        /// <summary>本次激励视频有效观看次数（普通激励视频完播为 1，抖音再得广告可能大于 1）。</summary>
        public int RewardCount;
        public int ErrCode;
        public string ErrMsg;
        /// <summary>本次激励视频真实耗时（毫秒）。</summary>
        public long DurationMs;
        /// <summary>是否通过游戏内免广告券跳过。</summary>
        public bool UsedAdSkipTicket;
        /// <summary>是否通过微信官方畅玩卡免广告权益跳过。</summary>
        public bool UsedOfficialAdSkip;

        public static SdkAdResult Ok(int rewardCount = 1) => new SdkAdResult
        {
            Status = SdkAdStatus.Success,
            RewardCount = rewardCount
        };

        public static SdkAdResult ClosedEarly(int rewardCount = 0) => new SdkAdResult
        {
            Status = SdkAdStatus.ClosedEarly,
            RewardCount = rewardCount
        };

        public static SdkAdResult Fail(int errCode, string errMsg) => new SdkAdResult
        {
            Status = SdkAdStatus.Failed,
            ErrCode = errCode,
            ErrMsg = errMsg
        };

        public static SdkAdResult Unsupported(string reason = null) => new SdkAdResult
        {
            Status = SdkAdStatus.Unsupported,
            ErrMsg = reason
        };

        public static SdkAdResult Suspect(long durationMs, string reason = null) => new SdkAdResult
        {
            Status = SdkAdStatus.SuspectedCheat,
            ErrCode = -2,
            ErrMsg = reason ?? "ad_duration_too_short",
            DurationMs = durationMs
        };
    }

    /// <summary>畅玩权益（免广告卡）预加载结果。</summary>
    [Serializable]
    public sealed class SdkAdSkipCardLoadResult
    {
        public bool Success;
        public int ErrCode;
        public string ErrMsg;
        public string RawJson;
    }

    /// <summary>畅玩权益（免广告卡）购买弹窗结果。</summary>
    [Serializable]
    public sealed class SdkAdSkipCardShowResult
    {
        public bool Success;
        /// <summary>微信返回的关闭结果，例如 pay_success / pay_cancel。</summary>
        public string Result;
        public bool IsPaySuccess => string.Equals(Result, "pay_success", StringComparison.OrdinalIgnoreCase);
        public int ErrCode;
        public string ErrMsg;
        public string RawJson;
    }

    /// <summary>畅玩权益（免广告卡）当前生效状态。</summary>
    [Serializable]
    public sealed class SdkAdSkipCardBenefitInfo
    {
        public bool Success;
        public bool HasEquity;
        public string EndDate;
        public int ErrCode;
        public string ErrMsg;
        public string RawJson;
    }

    /// <summary>Banner 广告句柄（用于管理展示、隐藏、调整位置与销毁）。</summary>
    public sealed class SdkBannerAdHandle : IDisposable
    {
        private readonly Action _show;
        private readonly Action _hide;
        private readonly Action _destroy;
        private readonly Action<SdkScreenRect> _resize;
        private bool _disposed;

        internal SdkBannerAdHandle(
            Action show,
            Action hide,
            Action destroy,
            Action<SdkScreenRect> resize = null)
        {
            _show = show;
            _hide = hide;
            _destroy = destroy;
            _resize = resize;
        }

        public bool IsDisposed => _disposed;

        public void Show()
        {
            if (_disposed) return;
            _show?.Invoke();
        }

        public void Hide()
        {
            if (_disposed) return;
            _hide?.Invoke();
        }

        public void Resize(SdkScreenRect rect)
        {
            if (_disposed) return;
            _resize?.Invoke(rect);
        }

        public void Resize(RectTransform target, Camera uiCamera = null)
        {
            if (_disposed || target == null) return;
            _resize?.Invoke(SdkRectUtility.RectTransformToScreenRect(target, uiCamera));
        }

        public void Destroy()
        {
            if (_disposed) return;
            _disposed = true;
            _destroy?.Invoke();
        }

        public void Dispose()
        {
            Destroy();
        }
    }

    /// <summary>平台原生按钮句柄（用于管理授权按钮、游戏圈按钮等生命周期）。</summary>
    public sealed class SdkNativeButtonHandle : IDisposable
    {
        private readonly Action _show;
        private readonly Action _hide;
        private readonly Action _destroy;
        private readonly Action<SdkScreenRect> _updateRect;
        private bool _disposed;

        internal SdkNativeButtonHandle(
            Action show,
            Action hide,
            Action destroy,
            Action<SdkScreenRect> updateRect = null)
        {
            _show = show;
            _hide = hide;
            _destroy = destroy;
            _updateRect = updateRect;
        }

        public bool IsDisposed => _disposed;

        public void Show()
        {
            if (_disposed) return;
            _show?.Invoke();
        }

        public void Hide()
        {
            if (_disposed) return;
            _hide?.Invoke();
        }

        public void UpdateRect(RectTransform target, Camera uiCamera = null)
        {
            if (_disposed || _updateRect == null || target == null) return;
            _updateRect.Invoke(SdkRectUtility.RectTransformToScreenRect(target, uiCamera));
        }

        public void UpdateRect(SdkScreenRect rect)
        {
            if (_disposed || _updateRect == null) return;
            _updateRect.Invoke(rect);
        }

        public void Destroy()
        {
            if (_disposed) return;
            _disposed = true;
            _destroy?.Invoke();
        }

        public void Dispose()
        {
            Destroy();
        }
    }

    /// <summary>UGUI RectTransform 与平台逻辑像素坐标换算工具。</summary>
    public static class SdkRectUtility
    {
        private static readonly Vector3[] WorldCorners = new Vector3[4];

        /// <summary>将 UGUI RectTransform 转换为左上角原点的逻辑像素区域。</summary>
        public static SdkScreenRect RectTransformToScreenRect(RectTransform rectTransform, Camera uiCamera = null)
        {
            if (rectTransform == null)
                return new SdkScreenRect(0, 0, 0, 0);

            Camera cam = uiCamera;
            if (cam == null)
            {
                var canvas = rectTransform.GetComponentInParent<Canvas>();
                if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    cam = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            }

            rectTransform.GetWorldCorners(WorldCorners);
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < 4; i++)
            {
                Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(cam, WorldCorners[i]);
                if (screenPoint.x < minX) minX = screenPoint.x;
                if (screenPoint.x > maxX) maxX = screenPoint.x;
                if (screenPoint.y < minY) minY = screenPoint.y;
                if (screenPoint.y > maxY) maxY = screenPoint.y;
            }

            float screenWidth = Mathf.Max(1f, Screen.width);
            float screenHeight = Mathf.Max(1f, Screen.height);
            var metrics = SdkMrg.GetWindowMetrics();
            float scaleX = metrics.WindowWidth / screenWidth;
            float scaleY = metrics.WindowHeight / screenHeight;

            int left = Mathf.RoundToInt(minX * scaleX);
            int top = Mathf.RoundToInt((screenHeight - maxY) * scaleY);
            int width = Mathf.Max(1, Mathf.RoundToInt((maxX - minX) * scaleX));
            int height = Mathf.Max(1, Mathf.RoundToInt((maxY - minY) * scaleY));

            return new SdkScreenRect(left, top, width, height);
        }
    }
}
