#if Dy_MINIGAME_BUILD && !UNITY_EDITOR
using FrameWork.Sdk;
using TTSDK;
using UnityEngine;

namespace FrameWork.Platform.DouYin
{
    /// <summary>
    /// 抖音热更新插件入口：在 HotUpdate.GameEntry.Start() 执行前，
    /// 将抖音 SDK、登录生命周期与本地存储注册到主热更桥接表。
    /// </summary>
    [UnityEngine.Scripting.Preserve]
    public static class DouYinPlatformBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            DouYinMiniGameKeyboard.EnsureInstance();
            MiniGamePlatformBridge.RegisterDouYin(
                sdkPlatform: new DouYinSdkPlatform(),
                webLifecycle: null,
                netLifecycle: FrameWork.Net.DouYinPlatformMrg.Instance,
                clearKeyboardHandler: DouYinMiniGameKeyboard.ClearInput,
                storageGetStringHandler: (key, defaultValue) => TTStorage.GetStringSync(key, defaultValue),
                storageSetStringHandler: (key, value) => TTStorage.SetStringSync(key, value),
                loginProvider: "douyin");
            MiniGamePlatformBridge.RegisterStorageExtras(
                hasKeyHandler: TTStorage.HasKeySync,
                deleteKeyHandler: TTStorage.DeleteKeySync,
                getIntHandler: TTStorage.GetIntSync,
                setIntHandler: TTStorage.SetIntSync);
        }
    }
}
#endif
