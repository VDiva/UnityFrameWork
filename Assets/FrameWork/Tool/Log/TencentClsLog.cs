using System;
using System.Collections.Generic;
using System.Text;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace FrameWork.WebSocket
{
    /// <summary>CLS anonymous HTTP upload. No credentials are stored in the client.</summary>
    public static class TencentClsLog
    {
        private const string SettingsAssetPath = "Assets/FrameWork/Asset/Base/TencentClsSettings.json";
        [Serializable] private sealed class Settings { public string region; public string topicId; }
        [Serializable] private sealed class Entry { public Dictionary<string, string> contents; public long time; }
        [Serializable] private sealed class Payload { public Entry[] logs; public string source = "unity"; }
        private static readonly Queue<Entry> Queue = new();
        private static UniTaskCompletionSource initialization;
        private static string endpoint;
        private static bool initialized, sending;
        private static float nextUpload;
        public static bool IsInitialized => initialized;
        public static string LastUploadError { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Application.quitting -= Flush;
            Application.focusChanged -= OnFocusChanged;
            initialized = sending = false;
            initialization = null;
            endpoint = LastUploadError = null;
            nextUpload = 0;
            Queue.Clear();
        }

        private static void OnFocusChanged(bool focused)
        {
            if (!focused) Flush();
        }

        public static UniTask InitializeAsync()
        {
            if (initialized) return UniTask.CompletedTask;
            if (initialization != null) return initialization.Task;

            var completion = initialization = new UniTaskCompletionSource();
            LoadSettingsAsync(completion).Forget();
            return completion.Task;
        }

        private static async UniTask LoadSettingsAsync(UniTaskCompletionSource completion)
        {
            try
            {
                await ABMrg.Init();
                if (!ABMrg.HasAsset<TextAsset>(SettingsAssetPath))
                {
                    var legacyAsset = Resources.Load<TextAsset>("TencentClsSettings");
                    if (legacyAsset == null) Diagnostic("缺少 CLS 日志配置：" + SettingsAssetPath);
                    else ApplySettings(legacyAsset.text);
                    return;
                }

                var asset = await ABMrg.LoadAsync<TextAsset>(SettingsAssetPath);
                try { ApplySettings(asset.text); }
                finally { ABMrg.ReleaseAsset<TextAsset>(SettingsAssetPath); }
            }
            catch (Exception error) { Diagnostic("读取 CLS 日志配置失败：" + error.Message); }
            finally
            {
                initialization = null;
                completion.TrySetResult();
            }
        }

        private static void ApplySettings(string json)
        {
            Settings settings;
            try { settings = JsonUtility.FromJson<Settings>(json); }
            catch (Exception error) { Diagnostic("日志配置 JSON 无效：" + error.Message); return; }
            if (settings == null) { Diagnostic("日志配置为空"); return; }
            settings.region = settings.region?.Trim();
            settings.topicId = settings.topicId?.Trim();
            if (settings.topicId != null && settings.topicId.StartsWith("topic_id=", StringComparison.OrdinalIgnoreCase))
                settings.topicId = settings.topicId.Substring("topic_id=".Length).Trim();
            if (!Guid.TryParse(settings.topicId, out _)) { Diagnostic("topicId 必须是日志主题 ID（UUID）"); return; }
            if (string.IsNullOrEmpty(settings.region) || !System.Text.RegularExpressions.Regex.IsMatch(settings.region, "^[a-z]+-[a-z]+[0-9]*$"))
            { Diagnostic("region 格式无效，例如 ap-guangzhou"); return; }
            endpoint = "https://" + settings.region + ".cls.tencentcs.com/tracklog?topic_id=" + Uri.EscapeDataString(settings.topicId);
            initialized = true;
            LastUploadError = null;
            Application.quitting += Flush;
            Application.focusChanged += OnFocusChanged;
            Pump().Forget();
        }
        public static void Report(string level, string message, string stack = "")
        {
            Report(new Dictionary<string, string> {
                ["level"] = Trim(level, 32), ["message"] = Trim(message, 2048),
                ["stack"] = Trim(stack, 4096), ["version"] = Application.version,
                ["platform"] = Application.platform.ToString()
            });
        }
        /// <summary>Each dictionary entry becomes a CLS contents field. Copies the dictionary at enqueue time.</summary>
        public static void Report(IDictionary<string, string> contents)
        {
            if (contents == null) throw new ArgumentNullException(nameof(contents));
            if (contents.Count == 0) return;
            var snapshot = new Dictionary<string, string>(contents.Count);
            foreach (var pair in contents)
            {
                if (string.IsNullOrEmpty(pair.Key)) throw new ArgumentException("日志字段名不能为空。", nameof(contents));
                snapshot.Add(pair.Key, pair.Value ?? "");
            }
            if (Queue.Count >= 200) Queue.Dequeue();
            Queue.Enqueue(new Entry { time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), contents = snapshot });
            if (!initialized && ABMrg.IsInitialized) InitializeAsync().Forget();
        }
        private static string Trim(string value, int limit) => string.IsNullOrEmpty(value) ? "" : value.Substring(0, Math.Min(value.Length, limit));
        private static async UniTaskVoid Pump()
        {
            while (initialized) {
                await UniTask.Delay(TimeSpan.FromSeconds(5), ignoreTimeScale: true);
                if (Time.realtimeSinceStartup >= nextUpload) Flush();
            }
        }
        public static void Flush() { if (initialized && !sending && Queue.Count > 0) Upload().Forget(); }
        private static async UniTaskVoid Upload()
        {
            sending = true;
            var entries = new List<Entry>();
            while (Queue.Count > 0 && entries.Count < 20) entries.Add(Queue.Dequeue());
            try {
                using var request = new UnityWebRequest(endpoint, "POST");
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(LitJson.JsonMapper.ToJson(new Payload { logs = entries.ToArray() })));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = 10;
                var operation = request.SendWebRequest();
                var start = Time.realtimeSinceStartup;
                while (!operation.isDone) {
                    if (Time.realtimeSinceStartup - start > 10) { request.Abort(); throw new TimeoutException("CLS upload timed out"); }
                    await UniTask.Yield();
                }
                if (request.result != UnityWebRequest.Result.Success) throw new InvalidOperationException(
                    "CLS HTTP " + request.responseCode + ": " + request.error + " " + Trim(request.downloadHandler.text, 1024));
                LastUploadError = null;
            } catch (Exception error) {
                // 避免上传失败的日志再次触发上报。
                LastUploadError = error.Message;
                foreach (var entry in entries) { if (Queue.Count < 200) Queue.Enqueue(entry); }
                nextUpload = Time.realtimeSinceStartup + 30;
            } finally { sending = false; }
        }
        private static void Diagnostic(string message)
        {
            LastUploadError = message;
            Debug.LogWarning("[CLS] " + message);
        }
    }
}
