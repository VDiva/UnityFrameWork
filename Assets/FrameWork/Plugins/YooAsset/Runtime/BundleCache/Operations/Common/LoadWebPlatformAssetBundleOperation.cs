namespace YooAsset
{
    /// <summary>
    /// WebGL 平台加载非加密 AssetBundle 操作
    /// </summary>
    internal sealed class LoadWebPlatformAssetBundleOperation : BCLoadBundleOperation
    {
        private enum ESteps
        {
            None,
            BundleRequest,
            CheckRequest,
            TryAgain,
            Done,
        }

        private const int DefaultRequestTimeoutSeconds = 45;
        private const int DefaultMaxRetryCount = 5;

        private readonly LoadWebPlatformAssetBundleOptions _options;
        private readonly DownloadRetryController _downloadRetryController;
        private IDownloadAssetBundleRequest _downloadAssetBundleRequest;
        private bool _forceDisableCacheOnRetry;
        private ESteps _steps = ESteps.None;

        internal LoadWebPlatformAssetBundleOperation(LoadWebPlatformAssetBundleOptions options)
        {
            _options = options;

            // 网络抖动或坏缓存时按策略退避重试；超过上限后返回失败并由 ResourceManager 清理，确保后续请求可重新发起下载。
            _downloadRetryController = new DownloadRetryController(DefaultMaxRetryCount, options.DownloadRetryPolicy);
        }
        protected override void InternalStart()
        {
            _steps = ESteps.BundleRequest;
        }
        protected override void InternalUpdate()
        {
            if (_steps == ESteps.None || _steps == ESteps.Done)
                return;

            if (_steps == ESteps.BundleRequest)
            {
                string url = _options.DownloadUrlPolicy.SelectUrl(_options.CandidateUrls);
                var args = new DownloadAssetBundleRequestArgs(
                    url: url,
                    timeout: DefaultRequestTimeoutSeconds,
                    watchdogTimeout: _options.WatchdogTimeout,
                    disableUnityWebCache: _options.DisableUnityWebCache || _forceDisableCacheOnRetry,
                    fileHash: _options.Bundle.FileHash,
                    unityCrc: _options.Bundle.UnityCrc,
                    platformStrategy: _options.PlatformStrategy);
                _downloadAssetBundleRequest = _options.DownloadBackend.CreateAssetBundleRequest(args);
                _downloadAssetBundleRequest.SendRequest();
                _steps = ESteps.CheckRequest;
            }

            if (_steps == ESteps.CheckRequest)
            {
                //TODO 部分小游戏平台的 downloadProgress 始终返回 0，导致进度条无法正确显示。
                Progress = _downloadAssetBundleRequest.DownloadProgress;
                if (_downloadAssetBundleRequest.IsDone == false)
                    return;

                if (_downloadAssetBundleRequest.Status == EDownloadRequestStatus.Succeeded)
                {
                    var assetBundle = _downloadAssetBundleRequest.Result;
                    if (assetBundle == null)
                    {
                        string url = _downloadAssetBundleRequest.Url;
                        _options.DownloadUrlPolicy.OnRequestFailed(url, _downloadAssetBundleRequest.HttpCode, "Downloaded asset bundle is null.");
                        // 微信小游戏弱网截断或本地坏缓存会导致 Status=Succeeded 但 assetBundle=null；重试时禁用 WebCache 绕过坏缓存。
                        _forceDisableCacheOnRetry = true;
                        if (IsWaitForCompletion == false && _downloadRetryController.HasRetriesRemaining())
                        {
                            YooLogger.LogWarning($"Downloaded asset bundle is null, retrying without cache. URL: '{url}'.");
                            _downloadRetryController.StartRetryDelay();
                            _steps = ESteps.TryAgain;
                        }
                        else
                        {
                            _steps = ESteps.Done;
                            SetError($"Downloaded asset bundle is null. URL: {url}");
                            YooLogger.LogError(Error);
                        }
                    }
                    else
                    {
                        _options.DownloadUrlPolicy.OnRequestSucceeded(_downloadAssetBundleRequest.Url);
                        _steps = ESteps.Done;
                        SetResult();
                        BundleHandle = new WebAssetBundleHandle(_options.Bundle, assetBundle, _options.PlatformStrategy);
                    }
                }
                else
                {
                    string url = _downloadAssetBundleRequest.Url;
                    long httpCode = _downloadAssetBundleRequest.HttpCode;
                    string httpError = _downloadAssetBundleRequest.HttpError;
                    _options.DownloadUrlPolicy.OnRequestFailed(url, httpCode, httpError);

                    if (IsWaitForCompletion == false && _downloadRetryController.CanRetryRequest(url, httpCode, httpError))
                    {
                        _downloadRetryController.StartRetryDelay();
                        _steps = ESteps.TryAgain;
                    }
                    else
                    {
                        _steps = ESteps.Done;
                        SetError(_downloadAssetBundleRequest.Error);
                        YooLogger.LogError(Error);
                    }
                }
            }

            if (_steps == ESteps.TryAgain)
            {
                // 注意：失败后释放网络请求
                if (_downloadAssetBundleRequest != null)
                {
                    _downloadAssetBundleRequest.Dispose();
                    _downloadAssetBundleRequest = null;
                }

                if (_downloadRetryController.TickRetryDelay())
                {
                    Progress = 0f;
                    _steps = ESteps.BundleRequest;
                }
            }
        }
        protected override void InternalDispose()
        {
            if (_downloadAssetBundleRequest != null)
            {
                _downloadAssetBundleRequest.Dispose();
                _downloadAssetBundleRequest = null;
            }
        }
    }
}
