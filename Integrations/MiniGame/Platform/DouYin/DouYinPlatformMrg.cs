#if Dy_MINIGAME_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TTSDK;
using UnityEngine;

namespace FrameWork.Net
{
    /// <summary>抖音小游戏联机网络登录与前后台生命周期入口。</summary>
    public sealed class DouYinPlatformMrg : MonoBehaviour, FrameWork.Sdk.IMiniGamePlatformLifecycle
    {
        private static DouYinPlatformMrg _instance;
        private bool _hidden;
        private string _openId;
        private string _sessionToken;
        private int _loginAttempt;
        private TTUpdateManager _updateManager;
        private TTAppLifeCycle _lifeCycle;
        private bool _updateReady;
        private bool _updateFailed;
        private bool _updateRequired;
        private bool _applyingUpdate;
        private bool _versionCheckRunning;
        private bool _versionCheckPassed;
        public string VersionError { get; private set; }

        private void ApplyRequiredUpdate()
        {
            if (!_updateRequired || !_updateReady || _applyingUpdate || _updateManager == null) return;
            _applyingUpdate = true;
            GameNet.Disconnect();
            try
            {
                _updateManager.ApplyUpdate(new ApplyUpdateParams());
            }
            catch (Exception exception)
            {
                _applyingUpdate = false;
                Debug.LogException(exception);
            }
        }

        public async UniTask<bool> CheckClientVersionAsync()
        {
            if (_versionCheckRunning)
            {
                await UniTask.WaitUntil(() => !_versionCheckRunning);
                return _versionCheckPassed;
            }
            _versionCheckRunning = true;
            _versionCheckPassed = false;
            try
            {
                string serverVersion = await GameNet.GetServerVersionAsync();
                if (string.IsNullOrWhiteSpace(Config.ServerVersion))
                    throw new InvalidOperationException("客户端未配置兼容的服务器版本。");
                _updateRequired = ServerVersionPolicy.RequiresUpdate(Config.ServerVersion, serverVersion);
                if (!_updateRequired)
                {
                    VersionError = null;
                    _versionCheckPassed = true;
                    return true;
                }
                GameNet.Disconnect();
                ApplyRequiredUpdate();
                VersionError = _updateFailed
                    ? "新版本下载失败，请检查网络后关闭并重新打开小游戏。"
                    : $"客户端服务器兼容版本 {Config.ServerVersion} 低于服务端要求 {serverVersion}，需要更新小游戏。新包下载完成后将自动重启；若长时间未更新，请关闭并重新打开小游戏。";
                return false;
            }
            catch (Exception exception)
            {
                VersionError = exception is TimeoutException
                    ? "版本检测超时，请检查连接并确认服务端已更新。"
                    : "版本检测失败：" + exception.Message;
                Debug.LogWarning("[DouYinNetPlatform] " + VersionError + " " + exception.Message);
                return false;
            }
            finally { _versionCheckRunning = false; }
        }

        public UniTask ShowVersionRetryAsync()
        {
            var completion = new UniTaskCompletionSource();
            TT.ShowModal(new TTShowModalParam
            {
                title = "版本检测",
                content = VersionError ?? "请重新检查客户端版本。",
                showCancel = false,
                confirmText = "重新检测",
                success = _ => completion.TrySetResult(),
                fail = _ => completion.TrySetException(new InvalidOperationException("无法显示版本提示，请重新打开小游戏。"))
            });
            return completion.Task;
        }

        public void ShowVersionError()
        {
            TT.ShowModal(new TTShowModalParam
            {
                title = "版本检测",
                content = VersionError ?? "请关闭并重新打开小游戏。",
                showCancel = false,
                confirmText = "知道了"
            });
        }

        public void ClearLoginSession()
        {
            ++_loginAttempt;
            _openId = null;
            _sessionToken = null;
        }

        public void CacheSession(string openId, string token)
        {
            _openId = openId;
            _sessionToken = token;
        }

        public bool TryGetSession(string openId, out string token)
        {
            token = _sessionToken;
            return !string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(_openId) && _openId == openId;
        }

        public void RetryExpiredSession(string serverId)
        {
            if (string.IsNullOrEmpty(_sessionToken)) return;
            _sessionToken = null;
            Debug.Log("[DouYinNetPlatform] 缓存会话失效，重新获取抖音登录凭证");
            RefreshLoginAfterReconnect(serverId);
        }

        public static DouYinPlatformMrg Instance
        {
            get
            {
                if (_instance == null)
                    new GameObject(nameof(DouYinPlatformMrg)).AddComponent<DouYinPlatformMrg>();
                return _instance;
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            try
            {
                _updateManager = TT.GetUpdateManager();
                if (_updateManager != null)
                {
                    _updateManager.OnUpdateReady(() =>
                    {
                        _updateReady = true;
                        _updateFailed = false;
                        ApplyRequiredUpdate();
                    });
                    _updateManager.OnUpdateFailed(_ => _updateFailed = true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DouYinNetPlatform] 初始化 UpdateManager 失败：{ex.Message}");
            }

            try
            {
                _lifeCycle = TT.GetAppLifeCycle();
                if (_lifeCycle != null)
                {
                    _lifeCycle.OnHide += OnHide;
                    _lifeCycle.OnShow += OnShow;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DouYinNetPlatform] 注册前后台监听失败：{ex.Message}");
            }

            Debug.Log("[DouYinNetPlatform] 管理器已创建，前后台监听已注册");
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            if (_lifeCycle != null)
            {
                _lifeCycle.OnHide -= OnHide;
                _lifeCycle.OnShow -= OnShow;
            }
            _instance = null;
        }

        private void OnHide()
        {
            _hidden = true;
            Debug.Log("[DouYinNetPlatform] OnHide：进入后台");
        }

        private void OnShow(Dictionary<string, object> param)
        {
            Debug.Log($"[DouYinNetPlatform] OnShow：返回前台，已收到后台事件={_hidden}");
            if (!_hidden) return;
            _hidden = false;
            GameNet.ReconnectAfterResume();
        }

        public async UniTask<string> GetLoginCodeAsync()
        {
            await PlayerAccessBootstrap.EnsureDouYinSdkInitializedAsync();
            var completion = new UniTaskCompletionSource<string>();
            TT.Login(
                (code, anonymousCode, isLogin) =>
                {
                    if (string.IsNullOrWhiteSpace(code))
                        completion.TrySetException(new InvalidOperationException("抖音登录未返回有效 code，请授权登录后重试。"));
                    else
                        completion.TrySetResult(code);
                },
                errMsg => completion.TrySetException(
                    new InvalidOperationException($"抖音登录失败：{errMsg}")),
                true);
            return await GameNet.AwaitWithTimeoutAsync(completion, 15f);
        }

        public void RefreshLoginAfterReconnect(string serverId)
        {
            RefreshLoginAsync(serverId).Forget(exception => Debug.LogException(exception));
        }

        private async UniTask RefreshLoginAsync(string serverId)
        {
            int attempt = ++_loginAttempt;
            int connection = GameNet.ConnectionGeneration;
            if (TryGetSession(_openId, out _))
            {
                Debug.Log("[DouYinNetPlatform] 连接恢复，复用缓存会话登录");
                GameNet.Login(_openId, serverId);
                return;
            }
            Debug.Log("[DouYinNetPlatform] 连接恢复，开始刷新抖音登录凭证");
            string code = await GetLoginCodeAsync();
            if (attempt != _loginAttempt || connection != GameNet.ConnectionGeneration || !GameNet.IsConnected) return;
            Debug.Log("[DouYinNetPlatform] 抖音凭证获取成功，提交服务器登录");
            GameNet.Login(code, serverId);
        }
    }
}
#endif
