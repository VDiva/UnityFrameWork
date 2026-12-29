#if WX_MINIGAME_BUILD && !UNITY_EDITOR
using System;
using FrameWork.Sdk;
using WeChatWASM;

namespace FrameWork.Platform.WeChat
{
    /// <summary>微信小游戏原生录音适配器，由 HotUpdate.WeChat 热更新插件提供给 NetworkVoiceManager。</summary>
    internal sealed class WeChatVoiceRecorder : IPlatformVoiceRecorder
    {
        private WXRecorderManager _recorder;
        private Action _onStart, _onStop, _onError;
        private Action<byte[], int, bool> _onFrameRecorded;

        public void Initialize(Action onStart, Action<byte[], int, bool> onFrameRecorded, Action onStop, Action onError)
        {
            _onStart = onStart;
            _onFrameRecorded = onFrameRecorded;
            _onStop = onStop;
            _onError = onError;
            _recorder = WX.GetRecorderManager();
            _recorder.OnStart(() => _onStart?.Invoke());
            _recorder.OnFrameRecorded(result =>
            {
                if (result?.frameBuffer != null && result.frameBuffer.Length > 0)
                    _onFrameRecorded?.Invoke(result.frameBuffer, result.frameBuffer.Length, result.isLastFrame);
            });
            _recorder.OnStop(_ => _onStop?.Invoke());
            _recorder.OnError(() => _onError?.Invoke());
        }

        public void Start(int durationMs, int sampleRate, int channels, int encodeBitRate, string format, int frameSizeKb)
        {
            _recorder?.Start(new RecorderManagerStartOption
            {
                duration = durationMs,
                sampleRate = sampleRate,
                numberOfChannels = channels,
                format = format,
                frameSize = frameSizeKb,
                audioSource = "auto"
            });
        }

        public void Stop()
        {
            _recorder?.Stop();
        }

        public void Dispose()
        {
            // 微信录音对象没有 Off 接口，释放被回调引用的语音管理器。
            _onStart = _onStop = _onError = null;
            _onFrameRecorded = null;
            _recorder = null;
        }
    }
}
#endif
