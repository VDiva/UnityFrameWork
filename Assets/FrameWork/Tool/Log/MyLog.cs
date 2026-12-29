using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FrameWork
{
    /// <summary>
    /// 编辑器、开发构建或显式启用 FRAMEWORK_LOG / Debug 时保留普通日志和警告，正式包仅保留错误与异常。
    /// </summary>
    public static class MyLog
    {
#if UNITY_EDITOR || FRAMEWORK_LOG || Debug || DEVELOPMENT_BUILD
        public static bool EnableLog = true;
        public static bool EnableWarning = true;
        public static bool EnableError = true;
#else
        public static bool EnableLog = false;
        public static bool EnableWarning = false;
        public static bool EnableError = true;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ApplyRuntimeLogPolicy();
        }

        public static void ApplyRuntimeLogPolicy()
        {
            Debug.unityLogger.logEnabled = true;
#if UNITY_EDITOR || FRAMEWORK_LOG || Debug || DEVELOPMENT_BUILD
            EnableLog = true;
            EnableWarning = true;
            EnableError = true;
            Debug.unityLogger.filterLogType = LogType.Log;
#else
            EnableLog = false;
            EnableWarning = false;
            EnableError = true;
            // LogType.Error 会过滤掉 Log/Warning/Assert，同时保留 Error 与 Exception 报错日志。
            Debug.unityLogger.filterLogType = LogType.Error;
#endif
        }

        [Conditional("UNITY_EDITOR"), Conditional("FRAMEWORK_LOG"), Conditional("Debug"), Conditional("DEVELOPMENT_BUILD")]
        public static void Log(string info)
        {
            if (!EnableLog) return;
            Debug.Log(info);
        }

        [Conditional("UNITY_EDITOR"), Conditional("FRAMEWORK_LOG"), Conditional("Debug"), Conditional("DEVELOPMENT_BUILD")]
        public static void LogWarning(string info)
        {
            if (!EnableWarning) return;
            Debug.LogWarning(info);
        }

        public static void LogError(string info)
        {
            if (!EnableError) return;
            Debug.LogError(info);
        }
    }
}
