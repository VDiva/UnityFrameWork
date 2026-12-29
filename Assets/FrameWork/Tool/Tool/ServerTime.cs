using System;
using System.Globalization;
using UnityEngine;

namespace FrameWork
{
    /// <summary>
    /// 基于服务端时间戳 + 本地单调时钟（Time.realtimeSinceStartupAsDouble）的游戏时钟。
    /// 同步后不受本机系统时钟变化影响；未同步时回退到本机 UTC 时间。
    /// 统一使用固定游戏时区（UTC+8，北京时间）计算自然日、周、月。
    /// </summary>
    public static class ServerTime
    {
        /// <summary>游戏统一结算时区（UTC+8，北京时间）。</summary>
        public static readonly TimeSpan GameTimeZoneOffset = TimeSpan.FromHours(8);

        // 合理时间戳下限（2024-01-01 00:00:00 UTC），防止异常 0 或脏值覆盖锚点。
        private const long MinValidUtcMs = 1704067200000L;

        // 为网络延迟补偿及游戏时区转换预留空间，拒绝单位错误（例如 ticks）的时间戳。
        private static readonly long MaxValidUtcMs = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds() - 86400000L;

        private static bool _isSynced;
        private static long _anchorServerUtcMs;
        private static double _anchorRealtimeSeconds;
        private static bool _warnedUnsynced;

        /// <summary>是否已完成至少一次服务端时间同步。</summary>
        public static bool IsSynced => _isSynced;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            _isSynced = false;
            _anchorServerUtcMs = 0;
            _anchorRealtimeSeconds = 0;
            _warnedUnsynced = false;
        }

        /// <summary>
        /// 使用服务端返回的 UTC 毫秒时间戳刷新时钟锚点。
        /// </summary>
        /// <param name="serverUtcMs">服务端 UTC 毫秒时间戳。</param>
        /// <param name="rttSeconds">可选的本次请求往返耗时（秒），用于补偿半程网络延迟。</param>
        public static void SyncFromServerUtcMs(long serverUtcMs, double rttSeconds = 0.0)
        {
            if (serverUtcMs < MinValidUtcMs || serverUtcMs > MaxValidUtcMs)
                return;

            double halfRttMs = 0.0;
            if (rttSeconds > 0.0 && rttSeconds < 10.0)
                halfRttMs = rttSeconds * 500.0;

            _anchorServerUtcMs = serverUtcMs + (long)Math.Round(halfRttMs);
            _anchorRealtimeSeconds = Time.realtimeSinceStartupAsDouble;
            _isSynced = true;
            _warnedUnsynced = false;
        }

        /// <summary>
        /// 从标准 HTTP Date 响应头（RFC 1123，如 "Sun, 20 Dec 2026 02:45:53 GMT"）同步服务端时间。
        /// 用于兼容尚未返回 JSON serverTimeMs 字段的旧版服务端。
        /// </summary>
        public static bool TrySyncFromHttpDateHeader(string dateHeader, double rttSeconds = 0.0)
        {
            if (string.IsNullOrWhiteSpace(dateHeader))
                return false;

            if (!DateTimeOffset.TryParse(
                    dateHeader,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTimeOffset parsed))
            {
                return false;
            }

            long utcMs = parsed.ToUnixTimeMilliseconds();
            if (utcMs < MinValidUtcMs || utcMs > MaxValidUtcMs)
                return false;

            SyncFromServerUtcMs(utcMs, rttSeconds);
            return true;
        }

        /// <summary>当前可信 UTC 毫秒时间戳。</summary>
        public static long UtcNowUnixMilliseconds
        {
            get
            {
                if (_isSynced)
                {
                    double elapsedSec = Time.realtimeSinceStartupAsDouble - _anchorRealtimeSeconds;
                    if (elapsedSec < 0.0)
                        elapsedSec = 0.0;
                    return _anchorServerUtcMs + (long)Math.Round(elapsedSec * 1000.0);
                }

                if (!_warnedUnsynced)
                {
                    _warnedUnsynced = true;
                    Debug.LogWarning("[ServerTime] 尚未完成服务端时间同步，临时回退到本地时钟。");
                }

                return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
        }

        /// <summary>当前可信 UTC 秒级 Unix 时间戳。</summary>
        public static long UtcNowUnixSeconds => UtcNowUnixMilliseconds / 1000L;

        /// <summary>当前可信 UTC DateTimeOffset。</summary>
        public static DateTimeOffset UtcNowOffset => DateTimeOffset.FromUnixTimeMilliseconds(UtcNowUnixMilliseconds);

        /// <summary>当前游戏统一时区（UTC+8）DateTimeOffset。</summary>
        public static DateTimeOffset GameNowOffset => UtcNowOffset.ToOffset(GameTimeZoneOffset);

        /// <summary>
        /// 当前游戏统一时区（UTC+8）时间，不受玩家手机系统时间与时区修改影响。
        /// </summary>
        public static DateTime GameNow => GameNowOffset.DateTime;

        /// <summary>当前游戏统一时区（UTC+8）的零点日期。</summary>
        public static DateTime GameToday => GameNow.Date;
    }
}
