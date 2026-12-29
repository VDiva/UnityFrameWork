using UnityEngine;

namespace YooAsset
{
    /// <summary>
    /// WebGL 平台加载加密 AssetBundle 操作
    /// </summary>
    internal sealed class LoadWebEncryptedAssetBundleOperation : BCLoadBundleOperation
    {
        private enum ESteps
        {
            None,
            Prepare,
            DataRequest,
            CheckRequest,
            VerifyData,
            LoadBundle,
            CheckResult,
            TryAgain,
            Done,
        }

        private const int DefaultRequestTimeoutSeconds = 45;
        private const int DefaultMaxRetryCount = 5;

        private readonly LoadWebEncryptedAssetBundleOptions _options;
        private readonly DownloadRetryController _downloadRetryController;
        private IDownloadBytesRequest _downloadBytesRequest;
        private IBundleMemoryDecryptor _decryptor;
        private AssetBundleCreateRequest _createRequest;
        private ESteps _steps = ESteps.None;

        public LoadWebEncryptedAssetBundleOperation(LoadWebEncryptedAssetBundleOptions options)
        {
            _options = options;

            // 网络抖动时按策略退避重试；超过上限后返回失败并由 ResourceManager 清理，确保后续请求可重新发起下载。
            _downloadRetryController = new DownloadRetryController(DefaultMaxRetryCount, options.DownloadRetryPolicy);
        }
        protected override void InternalStart()
        {
            _steps = ESteps.Prepare;
        }
        protected override void InternalUpdate()
        {
            if (_steps == ESteps.None || _steps == ESteps.Done)
                return;

            if (_steps == ESteps.Prepare)
            {
                var decryptor = _options.AssetBundleDecryptor;
                if (decryptor == null)
                {
                    _steps = ESteps.Done;
                    SetError($"{_options.CacheName} asset bundle decryptor is null.");
                    return;
                }

                if (decryptor is IBundleMemoryDecryptor)
                {
                    _decryptor = decryptor as IBundleMemoryDecryptor;
                    _steps = ESteps.DataRequest;
                }
                else
                {
                    _steps = ESteps.Done;
                    SetError($"{_options.CacheName} does not support '{decryptor.GetType().Name}' for ArchiveBundle.");
                    return;
                }
            }

            if (_steps == ESteps.DataRequest)
            {
                string url = _options.DownloadUrlPolicy.SelectUrl(_options.CandidateUrls);
                var args = new DownloadDataRequestArgs(
                    url: url,
                    timeout: DefaultRequestTimeoutSeconds,
                    watchdogTimeout: _options.WatchdogTimeout);
                _downloadBytesRequest = _options.DownloadBackend.CreateBytesRequest(args);
                _downloadBytesRequest.SendRequest();
                _steps = ESteps.CheckRequest;
            }

            if (_steps == ESteps.CheckRequest)
            {
                Progress = _downloadBytesRequest.DownloadProgress;
                if (_downloadBytesRequest.IsDone == false)
                    return;

                if (_downloadBytesRequest.Status == EDownloadRequestStatus.Succeeded)
                {
                    _options.DownloadUrlPolicy.OnRequestSucceeded(_downloadBytesRequest.Url);
                    _steps = ESteps.VerifyData;
                }
                else
                {
                    string url = _downloadBytesRequest.Url;
                    long httpCode = _downloadBytesRequest.HttpCode;
                    string httpError = _downloadBytesRequest.HttpError;
                    _options.DownloadUrlPolicy.OnRequestFailed(url, httpCode, httpError);
                    if (IsWaitForCompletion == false && _downloadRetryController.CanRetryRequest(url, httpCode, httpError))
                    {
                        _downloadRetryController.StartRetryDelay();
                        _steps = ESteps.TryAgain;
                    }
                    else
                    {
                        _steps = ESteps.Done;
                        SetError(_downloadBytesRequest.Error);
                        YooLogger.LogError(Error);
                    }
                }
            }

            if (_steps == ESteps.VerifyData)
            {
                // 注意：网络/代理/服务器异常导致内容不完整但请求仍成功
                EFileVerifyResult verifyResult;
                if (_options.DownloadVerifyLevel == EFileVerifyLevel.Low || _options.DownloadVerifyLevel == EFileVerifyLevel.Middle)
                    verifyResult = FileVerifyHelper.VerifyFile(_downloadBytesRequest.Result, _options.Bundle.FileSize, 0);
                else if (_options.DownloadVerifyLevel == EFileVerifyLevel.High)
                    verifyResult = FileVerifyHelper.VerifyFile(_downloadBytesRequest.Result, _options.Bundle.FileSize, _options.Bundle.FileCrc);
                else
                    throw new YooInternalException($"Unexpected verify level: {_options.DownloadVerifyLevel}.");

                if (verifyResult == EFileVerifyResult.Succeed)
                {
                    _steps = ESteps.LoadBundle;
                }
                else
                {
                    string error = $"Verify failed. Url: '{_downloadBytesRequest.Url}' Level: {_options.DownloadVerifyLevel} Result: {verifyResult}.";
                    YooLogger.LogWarning(error);

                    if (IsWaitForCompletion == false && _downloadRetryController.HasRetriesRemaining())
                    {
                        _downloadRetryController.StartRetryDelay();
                        _steps = ESteps.TryAgain;
                    }
                    else
                    {
                        _steps = ESteps.Done;
                        SetError(error);
                    }
                }
            }

            if (_steps == ESteps.LoadBundle)
            {
                LoadResult result = LoadFromMemory(_decryptor, _downloadBytesRequest.Result);
                if (result.Succeeded == false)
                {
                    _steps = ESteps.Done;
                    SetError(result.Error);
                    return;
                }

                _steps = ESteps.CheckResult;
            }

            if (_steps == ESteps.CheckResult)
            {
                if (_createRequest.isDone == false)
                    return;

                var assetBundle = _createRequest.assetBundle;
                if (assetBundle == null)
                {
                    if (IsWaitForCompletion == false && _downloadRetryController.HasRetriesRemaining())
                    {
                        YooLogger.LogWarning($"Unity engine load encrypted asset bundle returned null, retrying. Bundle: '{_options.Bundle.BundleName}'.");
                        _createRequest = null;
                        _downloadRetryController.StartRetryDelay();
                        _steps = ESteps.TryAgain;
                    }
                    else
                    {
                        _steps = ESteps.Done;
                        SetError("Unity engine load asset bundle failed.");
                    }
                }
                else
                {
                    _steps = ESteps.Done;
                    SetResult();
                    BundleHandle = new AssetBundleHandle(_options.Bundle, assetBundle, null);
                }
            }

            if (_steps == ESteps.TryAgain)
            {
                // 注意：失败后释放网络请求
                if (_downloadBytesRequest != null)
                {
                    _downloadBytesRequest.Dispose();
                    _downloadBytesRequest = null;
                }

                if (_downloadRetryController.TickRetryDelay())
                {
                    Progress = 0f;
                    _steps = ESteps.DataRequest;
                }
            }
        }
        protected override void InternalDispose()
        {
            if (_downloadBytesRequest != null)
            {
                _downloadBytesRequest.Dispose();
                _downloadBytesRequest = null;
            }
        }

        private LoadResult LoadFromMemory(IBundleMemoryDecryptor decryptor, byte[] fileData)
        {
            var args = new BundleDecryptArgs(_options.Bundle, fileData, null);
            var binaryData = decryptor.GetDecryptedData(args);
            if (binaryData == null)
                return LoadResult.Failure($"{_options.CacheName} decryptor returned null data.");

            _createRequest = AssetBundle.LoadFromMemoryAsync(binaryData);
            return LoadResult.Default();
        }
    }
}
