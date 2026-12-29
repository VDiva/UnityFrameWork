using System;
using System.Text;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
#if WX_MINIGAME_BUILD && !UNITY_EDITOR
using WeChatWASM;
#elif Dy_MINIGAME_BUILD && !UNITY_EDITOR
using TTSDK;
#endif

namespace FrameWork
{
    // Runs before hot-update DLLs and resource manifests are loaded.
    public static class PlayerAccessBootstrap
    {
#if FRAMEWORK_TEST
        private const bool DefaultTrial = true;
#else
        private const bool DefaultTrial = false;
#endif
        public static bool IsTrialServer { get; private set; } = DefaultTrial;
        public static bool IsWhitelisted { get; private set; }
        public static bool IsBlacklisted { get; private set; }
        [Serializable, UnityEngine.Scripting.Preserve] private sealed class Request { public string credential; public bool development; public string provider; }
        [Serializable, UnityEngine.Scripting.Preserve] private sealed class Response { public bool isWhitelisted; public bool isTrialServer; public bool isBlacklisted; }
#if Dy_MINIGAME_BUILD && !UNITY_EDITOR
        private static bool _douYinSdkInitialized;

        public static async UniTask EnsureDouYinSdkInitializedAsync()
        {
            if (_douYinSdkInitialized) return;
            var initTcs = new UniTaskCompletionSource<bool>();
            try
            {
                TT.InitSDK((initCode, _) =>
                {
                    _douYinSdkInitialized = true;
                    initTcs.TrySetResult(initCode == 0);
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DouYin] TT.InitSDK 异常，继续尝试登录：{ex.Message}");
                _douYinSdkInitialized = true;
                return;
            }
            try
            {
                await initTcs.Task.Timeout(TimeSpan.FromSeconds(5));
            }
            catch (TimeoutException)
            {
                // 部分容器已提前完成初始化，回调可能不再重复触发，超时后直接放行。
                _douYinSdkInitialized = true;
            }
        }
#endif

        public static string DevelopmentUserId
        {
            get
            {
                return UnityEngine.SystemInfo.deviceUniqueIdentifier;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            IsTrialServer = DefaultTrial;
            IsWhitelisted = false;
            IsBlacklisted = false;
        }

        public static async UniTask InitializeAsync()
        {
            Reset();
            var settings = Resources.Load<YooResourceSettings>("YooResourceSettings");
            if (settings == null) throw new InvalidOperationException("缺少 YooResourceSettings");
            if (settings.playerMode != YooPlayerMode.Host || string.IsNullOrWhiteSpace(settings.playerAccessServerUrl)) return;
#if UNITY_EDITOR
            if (settings.editorSimulate) return;
#endif
            if (!Uri.TryCreate(settings.playerAccessServerUrl, UriKind.Absolute, out var endpoint) ||
                (endpoint.Scheme != "http" && endpoint.Scheme != "https"))
                throw new InvalidOperationException("玩家资源渠道查询地址必须是 HTTP(S) 根地址。");
            const int maxAttempts = 3;
            Exception lastError = null;
            string url = settings.playerAccessServerUrl.TrimEnd('/') + "/api/bootstrap/access";
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    var data = new Request();
#if WX_MINIGAME_BUILD && !UNITY_EDITOR
                    var login = new UniTaskCompletionSource<string>();
                    WX.Login(new LoginOption {
                        success = result => {
                            if (string.IsNullOrWhiteSpace(result.code)) login.TrySetException(new InvalidOperationException("微信登录未返回 code"));
                            else login.TrySetResult(result.code);
                        },
                        fail = _ => login.TrySetException(new InvalidOperationException("资源渠道查询：微信登录失败"))
                    });
                    data.credential = await login.Task.Timeout(TimeSpan.FromSeconds(15));
                    data.provider = "wechat";
#elif Dy_MINIGAME_BUILD && !UNITY_EDITOR
                    await EnsureDouYinSdkInitializedAsync();
                    var login = new UniTaskCompletionSource<string>();
                    TT.Login(
                        (code, anonymousCode, isLogin) =>
                        {
                            if (string.IsNullOrWhiteSpace(code))
                                login.TrySetException(new InvalidOperationException("抖音登录未返回有效 code"));
                            else
                                login.TrySetResult(code);
                        },
                        errMsg => login.TrySetException(new InvalidOperationException($"资源渠道查询：抖音登录失败({errMsg})")),
                        true);
                    data.credential = await login.Task.Timeout(TimeSpan.FromSeconds(15));
                    data.provider = "douyin";
#else
                    data.credential = DevelopmentUserId;
                    data.development = true;
#endif
                    using var request = new UnityWebRequest(url, "POST");
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.timeout = 12;
                    await request.SendWebRequest().ToUniTask().Timeout(TimeSpan.FromSeconds(15));
                    if (request.result != UnityWebRequest.Result.Success)
                        throw new InvalidOperationException("玩家资源渠道查询失败：" + request.responseCode);
                    var access = JsonUtility.FromJson<Response>(request.downloadHandler.text);
                    if (access == null) throw new InvalidOperationException("玩家资源渠道查询返回空数据");
                    IsTrialServer = access.isTrialServer;
                    IsWhitelisted = access.isWhitelisted;
                    IsBlacklisted = access.isBlacklisted;
                    return;
                }
                catch (Exception ex) when (attempt < maxAttempts)
                {
                    lastError = ex;
                    Debug.LogWarning($"[Startup] 渠道查询失败，准备第 {attempt}/{maxAttempts - 1} 次重试：{ex.Message}");
                    await UniTask.Delay(TimeSpan.FromSeconds(0.6 * attempt), ignoreTimeScale: true);
                }
            }
            throw lastError ?? new InvalidOperationException("玩家资源渠道查询失败");
        }
    }
}
