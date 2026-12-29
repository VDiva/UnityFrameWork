#if WX_MINIGAME_BUILD && !UNITY_EDITOR
using FrameWork.Sdk;
using UnityEngine;
using WeChatWASM;

namespace FrameWork.Platform.WeChat
{
    /// <summary>
    /// 微信热更新插件入口：在 HotUpdate.GameEntry.Start() 执行前，
    /// 将微信 SDK、生命周期、虚拟键盘、本地存储与语音采集注册到主热更桥接表。
    /// </summary>
    [UnityEngine.Scripting.Preserve]
    public static class WeChatPlatformBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            MiniGamePlatformBridge.RegisterWeChat(
                sdkPlatform: new WeChatSdkPlatform(),
                webLifecycle: null,
                netLifecycle: FrameWork.Net.WeChatPlatformMrg.Instance,
                clearKeyboardHandler: WeChatMiniGameKeyboard.ClearInput,
                storageGetStringHandler: (key, defaultValue) => WX.StorageGetStringSync(key, defaultValue),
                storageSetStringHandler: (key, value) => WX.StorageSetStringSync(key, value),
                voiceRecorderFactory: () => new WeChatVoiceRecorder());
            MiniGamePlatformBridge.RegisterStorageExtras(
                hasKeyHandler: WX.StorageHasKeySync,
                deleteKeyHandler: WX.StorageDeleteKeySync,
                getIntHandler: WX.StorageGetIntSync,
                setIntHandler: WX.StorageSetIntSync);
        }
    }
}
#endif
