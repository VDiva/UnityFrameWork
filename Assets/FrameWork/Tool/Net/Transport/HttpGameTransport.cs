using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cysharp.Threading.Tasks;
using GameData;
using Google.Protobuf;
using LitJson;
using UnityEngine;
using UnityEngine.Networking;
using UnityWebSocket;
using MemoryStream = System.IO.MemoryStream;

namespace FrameWork.Net.Transport
{
    /// <summary>Single-player commands over HTTP with unsolicited messages delivered by WebSocket.</summary>
    internal sealed class HttpGameTransport : INetTransport
    {
        private const int MaxAttempts = 3;
        private const int MaxUploadBytes = 1048576;
        private const string MessagePath = "/api/message";
        private const string BatchPath = "/api/messages";

        private readonly Queue<Upload> uploads = new Queue<Upload>();
        private string token;
        private bool replaySupported;
        private bool useIndividualPosts;
        private bool sending;
        private long sequence;
        private UnityWebRequest activeRequest;
        private UnityWebSocket.WebSocket push;

        public string Address { get; }
        public string TransportName => "HTTP";
        public bool IsRealtimeChannelActive => false;
        public WebSocketState ReadyState { get; private set; } = WebSocketState.Closed;
        public int PendingSendCount => uploads.Count;
        public int BufferedSendBytes { get; private set; }

        public event EventHandler<OpenEventArgs> OnOpen;
        public event EventHandler<CloseEventArgs> OnClose;
        public event EventHandler<ErrorEventArgs> OnError;
        public event EventHandler<MessageEventArgs> OnMessage;

        public HttpGameTransport(string address) => Address = address.TrimEnd('/');

        public void ConnectAsync()
        {
            if (ReadyState != WebSocketState.Closed) return;
            ReadyState = WebSocketState.Connecting;
            OpenSessionAsync().Forget();
        }

        private async UniTaskVoid OpenSessionAsync()
        {
            try
            {
                using var request = CreatePost("/api/session", Encoding.UTF8.GetBytes("{}"), "application/json", null);
                double startedAt = Time.realtimeSinceStartupAsDouble;
                await SendRequestAsync(request, 15);
                if (ReadyState != WebSocketState.Connecting) return;

                var response = JsonMapper.ToObject(request.downloadHandler.text);
                token = (string)response["token"];
                if (string.IsNullOrWhiteSpace(token))
                    throw new InvalidOperationException("服务器返回了空的 HTTP 会话。");
                SyncServerTime(request, response, startedAt);
                replaySupported = ((IDictionary)response).Contains("postReplay") &&
                    response["postReplay"].IsBoolean && (bool)response["postReplay"];
                sequence = 0;
                useIndividualPosts = false;
                ReadyState = WebSocketState.Open;
                OnOpen?.Invoke(this, new OpenEventArgs());
                if (ReadyState == WebSocketState.Open) ConnectPush();
            }
            catch (Exception error)
            {
                if (ReadyState == WebSocketState.Closed) return;
                OnError?.Invoke(this, new ErrorEventArgs(error.Message, error));
                CloseAsync();
            }
        }

        private void ConnectPush()
        {
            var uri = new UriBuilder(Address)
            {
                Scheme = Address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws",
                Path = "/api/push",
                Query = "token=" + Uri.EscapeDataString(token)
            };
            var socket = new UnityWebSocket.WebSocket(uri.Uri.ToString());
            push = socket;
            socket.OnMessage += (_, message) =>
            {
                if (ReferenceEquals(push, socket) && !message.IsText) OnMessage?.Invoke(this, message);
                else message.ReleasePooledBuffer();
            };
            socket.OnClose += (_, _) => ReconnectPushAsync(socket).Forget();
            socket.ConnectAsync();
        }

        private async UniTaskVoid ReconnectPushAsync(UnityWebSocket.WebSocket previous)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(3), ignoreTimeScale: true);
            if (ReadyState == WebSocketState.Open && ReferenceEquals(previous, push)) ConnectPush();
        }

        public void CloseAsync()
        {
            if (ReadyState == WebSocketState.Closed) return;
            ReadyState = WebSocketState.Closed;
            token = null;
            activeRequest?.Abort();
            var socket = push;
            push = null;
            socket?.CloseAsync();
            uploads.Clear();
            BufferedSendBytes = 0;
            OnClose?.Invoke(this, new CloseEventArgs(1000, "HTTP session closed"));
        }

        public void SendAsync(byte[] data) => SendAsync(data, 30, null);

        internal void SendAsync(byte[] data, float timeoutSeconds, Action<Exception> onFailure)
        {
            if (ReadyState != WebSocketState.Open || data == null) return;
            if (data.Length > MaxUploadBytes) throw new ArgumentException("HTTP 上传内容超过 1 MB。", nameof(data));
            Enqueue(new Upload((byte[])data.Clone(), null, Time.realtimeSinceStartupAsDouble + Math.Max(0.1f, timeoutSeconds), onFailure));
        }

        internal void SendBatch(IReadOnlyList<Msg> messages)
        {
            if (messages == null) throw new ArgumentNullException(nameof(messages));
            if (messages.Count is < 1 or > 64) throw new ArgumentException("每批只能上传 1 至 64 条操作。", nameof(messages));

            using var stream = new MemoryStream();
            var individual = new byte[messages.Count][];
            for (int i = 0; i < messages.Count; i++)
            {
                var message = messages[i];
                if (message == null || message.MsgType != ProtobufMsgType.Game ||
                    message.GameMsgType is not (GameMsgType.AddItem or GameMsgType.AddEquip or GameMsgType.DelEquip or
                    GameMsgType.UpdateRank or GameMsgType.AddUserDataDic))
                    throw new ArgumentException("批量上传只接受存档和排行榜写入操作。", nameof(messages));
                message.WriteDelimitedTo(stream);
                if (stream.Length > MaxUploadBytes) throw new ArgumentException("批量上传内容超过 1 MB。", nameof(messages));
                individual[i] = message.ToByteArray();
            }
            Enqueue(new Upload(stream.ToArray(), individual, Time.realtimeSinceStartupAsDouble + 30, null));
        }

        private void Enqueue(Upload upload)
        {
            uploads.Enqueue(upload);
            BufferedSendBytes += upload.Body.Length;
            if (!sending) SendQueueAsync().Forget();
        }

        private async UniTaskVoid SendQueueAsync()
        {
            sending = true;
            try
            {
                while (ReadyState == WebSocketState.Open && uploads.Count > 0)
                {
                    var upload = uploads.Dequeue();
                    BufferedSendBytes -= upload.Body.Length;
                    try
                    {
                        if (upload.IndividualBodies == null)
                        {
                            await PostAsync(MessagePath, upload.Body, upload.Deadline);
                            continue;
                        }

                        if (!useIndividualPosts)
                        {
                            try
                            {
                                await PostAsync(BatchPath, upload.Body, upload.Deadline);
                                continue;
                            }
                            catch (BatchEndpointUnavailableException) { useIndividualPosts = true; }
                        }
                        foreach (byte[] body in upload.IndividualBodies)
                            await PostAsync(MessagePath, body, upload.Deadline);
                    }
                    catch (Exception error)
                    {
                        if (ReadyState != WebSocketState.Open) break;
                        if (upload.OnFailure != null) upload.OnFailure(error);
                        else Debug.LogException(error);
                    }
                }
            }
            finally { sending = false; }
        }

        private async UniTask PostAsync(string path, byte[] body, double deadline)
        {
            int attempts = replaySupported ? MaxAttempts : 1;
            string requestId = replaySupported ? (++sequence).ToString(CultureInfo.InvariantCulture) : null;
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                double remaining = deadline - Time.realtimeSinceStartupAsDouble;
                if (ReadyState != WebSocketState.Open) throw new InvalidOperationException("HTTP 会话已关闭。");
                if (remaining <= 0) throw new TimeoutException("HTTP 上传已超时。");

                byte[][] packets;
                bool parsingResponse = false;
                using var request = CreatePost(path, body, "application/x-protobuf", requestId);
                try
                {
                    double startedAt = Time.realtimeSinceStartupAsDouble;
                    await SendRequestAsync(request, remaining / (attempts - attempt + 1));
                    if (ReadyState != WebSocketState.Open) return;
                    parsingResponse = true;
                    var json = JsonMapper.ToObject(request.downloadHandler.text);
                    var response = json["packets"];
                    SyncServerTime(request, json, startedAt);
                    packets = new byte[response.Count][];
                    for (int i = 0; i < packets.Length; i++)
                        packets[i] = Convert.FromBase64String((string)response[i]);
                }
                catch (InvalidOperationException) when (attempt == 1 && path == BatchPath && request.responseCode == 404)
                {
                    throw new BatchEndpointUnavailableException();
                }
                catch (Exception error) when (attempt < attempts && (parsingResponse || IsRetryable(request, error)))
                {
                    double delay = attempt * 0.4;
                    if (deadline - Time.realtimeSinceStartupAsDouble <= delay) throw;
                    await UniTask.Delay(TimeSpan.FromSeconds(delay), ignoreTimeScale: true);
                    continue;
                }

                foreach (byte[] packet in packets)
                {
                    if (ReadyState != WebSocketState.Open) break;
                    OnMessage?.Invoke(this, MessageEventArgs.CreateBinary(packet));
                }
                return;
            }
        }

        private static void SyncServerTime(UnityWebRequest request, JsonData json, double startedAt)
        {
            double rtt = Time.realtimeSinceStartupAsDouble - startedAt;
            if (json != null && json.IsObject && ((IDictionary)json).Contains("serverTimeMs") &&
                long.TryParse(json["serverTimeMs"]?.ToString(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out long utcMs))
            {
                ServerTime.SyncFromServerUtcMs(utcMs, rtt);
            }
            // 旧服务端只返回秒级 HTTP 日期，避免覆盖精度更高的版本/延迟测量。
            else if (!ServerTime.IsSynced)
            {
                ServerTime.TrySyncFromHttpDateHeader(request.GetResponseHeader("Date"), rtt);
            }
        }

        private UnityWebRequest CreatePost(string path, byte[] body, string contentType, string requestId)
        {
            var request = new UnityWebRequest(Address + path, "POST")
            {
                uploadHandler = new UploadHandlerRaw(body),
                downloadHandler = new DownloadHandlerBuffer()
            };
            request.SetRequestHeader("Content-Type", contentType);
            if (token != null) request.SetRequestHeader("X-Game-Session", token);
            if (requestId != null) request.SetRequestHeader("X-Game-Request-Sequence", requestId);
            return request;
        }

        private async UniTask SendRequestAsync(UnityWebRequest request, double timeout)
        {
            activeRequest = request;
            try
            {
                var operation = request.SendWebRequest();
                double deadline = Time.realtimeSinceStartupAsDouble + timeout;
                while (!operation.isDone)
                {
                    if (Time.realtimeSinceStartupAsDouble >= deadline)
                    {
                        request.Abort();
                        throw new TimeoutException("HTTP 请求超时。");
                    }
                    await UniTask.Yield();
                }
                if (request.result != UnityWebRequest.Result.Success)
                    throw new InvalidOperationException($"HTTP {request.responseCode}: {request.error}");
            }
            finally { activeRequest = null; }
        }

        private static bool IsRetryable(UnityWebRequest request, Exception error) =>
            error is TimeoutException ||
            request.result is UnityWebRequest.Result.ConnectionError or UnityWebRequest.Result.DataProcessingError ||
            request.responseCode is 408 or 429 or 500 or 502 or 503 or 504;

        public void SendAsync(string text) { }
        public void SendRealtimeAsync(byte[] data) { }
        public void SendLatestAsync(byte[] data, ulong key, Func<byte[], byte[], byte[]> merge = null, int maxAgeMs = 0) { }
        public void SendLatestDeferredAsync(IDeferredNetPayload payload, ulong key, int maxAgeMs = 0) { }
        public void FlushLatest() { }

        private sealed class BatchEndpointUnavailableException : Exception { }

        private sealed class Upload
        {
            public readonly byte[] Body;
            public readonly byte[][] IndividualBodies;
            public readonly double Deadline;
            public readonly Action<Exception> OnFailure;

            public Upload(byte[] body, byte[][] individualBodies, double deadline, Action<Exception> onFailure)
            {
                Body = body;
                IndividualBodies = individualBodies;
                Deadline = deadline;
                OnFailure = onFailure;
            }
        }
    }
}
