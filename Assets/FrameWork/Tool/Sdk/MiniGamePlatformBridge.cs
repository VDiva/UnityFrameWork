using System;
using System.Runtime.CompilerServices;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;

[assembly: InternalsVisibleTo("HotUpdate.WeChat")]
[assembly: InternalsVisibleTo("HotUpdate.DouYin")]

namespace FrameWork.Sdk
{
    /// <summary>小游戏平台登录、会话、版本校验与前后台生命周期抽象接口。</summary>
    [Obfuz.ObfuzIgnore]
    public interface IMiniGamePlatformLifecycle
    {
        string VersionError { get; }
        UniTask<bool> CheckClientVersionAsync();
        UniTask ShowVersionRetryAsync();
        void ShowVersionError();
        void ClearLoginSession();
        void CacheSession(string openId, string token);
        bool TryGetSession(string openId, out string token);
        void RetryExpiredSession(string serverId);
        UniTask<string> GetLoginCodeAsync();
        void RefreshLoginAfterReconnect(string serverId);
    }

    /// <summary>小游戏平台原生语音采集接口，供 NetworkVoiceManager 运行时桥接。</summary>
    [Obfuz.ObfuzIgnore]
    public interface IPlatformVoiceRecorder : IDisposable
    {
        void Initialize(Action onStart, Action<byte[], int, bool> onFrameRecorded, Action onStop, Action onError);
        void Start(int durationMs, int sampleRate, int channels, int encodeBitRate, string format, int frameSizeKb);
        void Stop();
    }

    /// <summary>
    /// 平台热更新插件桥接注册表（由 HotUpdate.WeChat / HotUpdate.DouYin 在启动阶段注册）。
    /// 让主热更新程序集 HotUpdate 彻底不依赖具体小游戏 SDK（Wx / TTSDK）与平台编译宏，实现双端共用同一份 HotUpdate.dll。
    /// </summary>
    [Obfuz.ObfuzIgnore]
    public static class MiniGamePlatformBridge
    {
        public static bool IsWeChatMiniGame { get; private set; }
        public static bool IsDouYinMiniGame { get; private set; }
        public static bool IsMiniGameRuntime => IsWeChatMiniGame || IsDouYinMiniGame;
        public static string LoginProvider { get; private set; }

        public static IMiniGamePlatformLifecycle WebLifecycle { get; private set; }
        public static IMiniGamePlatformLifecycle NetLifecycle { get; private set; }
        public static Action<TMP_InputField> ClearKeyboardHandler { get; private set; }
        public static Func<string, string, string> StorageGetStringHandler { get; private set; }
        public static Action<string, string> StorageSetStringHandler { get; private set; }
        public static Func<string, int, int> StorageGetIntHandler { get; private set; }
        public static Action<string, int> StorageSetIntHandler { get; private set; }
        public static Func<string, bool> StorageHasKeyHandler { get; private set; }
        public static Action<string> StorageDeleteKeyHandler { get; private set; }
        public static Action StorageSaveHandler { get; private set; }
        public static Func<IPlatformVoiceRecorder> VoiceRecorderFactory { get; private set; }


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            IsWeChatMiniGame = false;
            IsDouYinMiniGame = false;
            LoginProvider = null;
            WebLifecycle = null;
            NetLifecycle = null;
            ClearKeyboardHandler = null;
            StorageGetStringHandler = null;
            StorageSetStringHandler = null;
            StorageGetIntHandler = null;
            StorageSetIntHandler = null;
            StorageHasKeyHandler = null;
            StorageDeleteKeyHandler = null;
            StorageSaveHandler = null;
            VoiceRecorderFactory = null;
        }

        public static void RegisterWeChat(
            ISdkPlatform sdkPlatform,
            IMiniGamePlatformLifecycle webLifecycle,
            IMiniGamePlatformLifecycle netLifecycle,
            Action<TMP_InputField> clearKeyboardHandler,
            Func<string, string, string> storageGetStringHandler,
            Action<string, string> storageSetStringHandler,
            Func<IPlatformVoiceRecorder> voiceRecorderFactory)
        {
            IsWeChatMiniGame = true;
            IsDouYinMiniGame = false;
            LoginProvider = "wechat";
            WebLifecycle = webLifecycle;
            NetLifecycle = netLifecycle;
            ClearKeyboardHandler = clearKeyboardHandler;
            RegisterStorageExtras();
            StorageGetStringHandler = storageGetStringHandler;
            StorageSetStringHandler = storageSetStringHandler;
            VoiceRecorderFactory = voiceRecorderFactory;
            if (sdkPlatform != null)
                SdkMrg.SetPlatform(sdkPlatform);
        }

        public static void RegisterDouYin(
            ISdkPlatform sdkPlatform,
            IMiniGamePlatformLifecycle webLifecycle = null,
            IMiniGamePlatformLifecycle netLifecycle = null,
            Action<TMP_InputField> clearKeyboardHandler = null,
            Func<string, string, string> storageGetStringHandler = null,
            Action<string, string> storageSetStringHandler = null,
            Func<IPlatformVoiceRecorder> voiceRecorderFactory = null,
            string loginProvider = null)
        {
            IsWeChatMiniGame = false;
            IsDouYinMiniGame = true;
            LoginProvider = loginProvider;
            WebLifecycle = webLifecycle;
            NetLifecycle = netLifecycle;
            ClearKeyboardHandler = clearKeyboardHandler;
            RegisterStorageExtras();
            StorageGetStringHandler = storageGetStringHandler;
            StorageSetStringHandler = storageSetStringHandler;
            VoiceRecorderFactory = voiceRecorderFactory;
            if (sdkPlatform != null)
                SdkMrg.SetPlatform(sdkPlatform);
        }

        public static void ClearKeyboardInput(TMP_InputField input, bool clearText = true)
        {
            if (input == null)
                return;

            if (ClearKeyboardHandler != null)
            {
                ClearKeyboardHandler(input);
                if (!clearText)
                    return;
                if (!string.IsNullOrEmpty(input.text))
                    input.text = string.Empty;
                return;
            }

            if (input.isActiveAndEnabled && input.isFocused)
                input.DeactivateInputField();
            if (clearText)
                input.text = string.Empty;
        }

        public static void RegisterStorageExtras(
            Func<string, bool> hasKeyHandler = null,
            Action<string> deleteKeyHandler = null,
            Func<string, int, int> getIntHandler = null,
            Action<string, int> setIntHandler = null,
            Action saveHandler = null)
        {
            StorageHasKeyHandler = hasKeyHandler;
            StorageDeleteKeyHandler = deleteKeyHandler;
            StorageGetIntHandler = getIntHandler;
            StorageSetIntHandler = setIntHandler;
            StorageSaveHandler = saveHandler;
        }

        // 未装平台插件时沿用 Unity 持久化存储，普通 WebGL 也可跨会话保存。
        public static string GetStorageString(string key, string defaultValue = "")
        {
            if (StorageGetStringHandler != null)
            {
                try
                {
                    string saved = StorageGetStringHandler(key, defaultValue);
                    return saved ?? defaultValue;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 读取平台本地存储失败({key}): {ex.Message}");
                    return defaultValue;
                }
            }
            return UnityEngine.PlayerPrefs.GetString(key, defaultValue);
        }

        public static void SetStorageString(string key, string value)
        {
            string val = value ?? string.Empty;
            if (StorageSetStringHandler != null)
            {
                try
                {
                    StorageSetStringHandler(key, val);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 保存平台本地存储失败({key}): {ex.Message}");
                }
                return;
            }
            UnityEngine.PlayerPrefs.SetString(key, val);
        }

        public static int GetStorageInt(string key, int defaultValue = 0)
        {
            if (StorageGetIntHandler != null)
            {
                try
                {
                    return StorageGetIntHandler(key, defaultValue);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 读取平台整型存储失败({key}): {ex.Message}");
                    return defaultValue;
                }
            }
            if (StorageGetStringHandler != null)
            {
                string raw = GetStorageString(key, string.Empty);
                return int.TryParse(raw, out int parsed) ? parsed : defaultValue;
            }
            return UnityEngine.PlayerPrefs.GetInt(key, defaultValue);
        }

        public static void SetStorageInt(string key, int value)
        {
            if (StorageSetIntHandler != null)
            {
                try
                {
                    StorageSetIntHandler(key, value);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 保存平台整型存储失败({key}): {ex.Message}");
                }
                return;
            }
            if (StorageSetStringHandler != null)
            {
                SetStorageString(key, value.ToString());
                return;
            }
            UnityEngine.PlayerPrefs.SetInt(key, value);
        }

        public static bool HasStorageKey(string key)
        {
            if (StorageHasKeyHandler != null)
            {
                try
                {
                    return StorageHasKeyHandler(key);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 检查平台存储键失败({key}): {ex.Message}");
                    return false;
                }
            }
            if (StorageGetStringHandler != null)
                return !string.IsNullOrEmpty(GetStorageString(key, string.Empty));
            return UnityEngine.PlayerPrefs.HasKey(key);
        }

        public static void DeleteStorageKey(string key)
        {
            if (StorageDeleteKeyHandler != null)
            {
                try
                {
                    StorageDeleteKeyHandler(key);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 删除平台存储键失败({key}): {ex.Message}");
                }
                return;
            }
            if (StorageSetStringHandler != null)
            {
                SetStorageString(key, string.Empty);
                return;
            }
            UnityEngine.PlayerPrefs.DeleteKey(key);
        }

        public static void SaveStorage()
        {
            if (StorageSaveHandler != null)
            {
                try
                {
                    StorageSaveHandler();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MiniGamePlatformBridge] 落盘平台存储失败: {ex.Message}");
                }
                return;
            }
            if (StorageSetStringHandler != null || StorageSetIntHandler != null)
                return;
            UnityEngine.PlayerPrefs.Save();
        }

        public static IPlatformVoiceRecorder CreateVoiceRecorder()
        {
            return VoiceRecorderFactory?.Invoke();
        }
    }
}
