using System;
using GameData;
using Google.Protobuf;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;


using LitJson;
using UnityEngine;
using UnityWebSocket;
using FrameWork.Net.Transport;

namespace FrameWork.Net
{
    public static class GameNet
    {
        public static event Action<object,OpenEventArgs>  OnOpen;
        public static event Action<object,CloseEventArgs>  OnClose;
        public static event Action<object,MessageEventArgs>  OnMessage;
        private static Action<object, MessageEventArgs> _cachedOnMessageSource;
        private static Delegate[] _cachedOnMessageHandlers;
        public static event Action<Msg> OnParsedMessage;
        public static event Action<object,ErrorEventArgs>  OnError;
        public static event Action  OnServerClose;
        public static event Action  OnClientClose;
        public static event Action<int, float> OnReconnectScheduled;
        public static event Action OnReconnected;
        public static event Action<string> OnLoginFailed;
        /// <summary>第一个等待响应的请求开始时触发，用于打开全屏 Loading。</summary>
        public static event Action OnRequestLoadingOpen;
        /// <summary>所有等待响应的请求结束时触发，用于关闭全屏 Loading。</summary>
        public static event Action OnRequestLoadingClose;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ReleaseSocket();
            OnOpen = null;
            OnClose = null;
            OnMessage = null;
            _cachedOnMessageSource = null;
            _cachedOnMessageHandlers = null;
            OnParsedMessage = null;
            OnError = null;
            OnServerClose = null;
            OnClientClose = null;
            OnReconnectScheduled = null;
            OnReconnected = null;
            OnLoginFailed = null;
            OnRequestLoadingOpen = null;
            OnRequestLoadingClose = null;
            PendingRequests.Clear();
            PendingLatencyRequests.Clear();
            _pendingLoginUserId = null;
            _pendingLoginServerId = null;
            _address = null;
            _kcpAddress = null;
            _reconnectVersion = 0;
            _manualDisconnect = false;
            _reconnectScheduled = false;
            _hasConnectedBefore = false;
            _reconnectAttempt = 0;
            _connectionWatchVersion = 0;
            _loginWatchVersion = 0;
            _loginAwaitingConfirmation = false;
            _requestLoadingCount = 0;
            CurrentUserId = null;
        }
        private static INetTransport _transport;
        private static string _pendingLoginUserId;
        private static string _pendingLoginServerId;
        private static string _address;
        private static string _kcpAddress;
        private static int _reconnectVersion;
        private static bool _manualDisconnect;
        private static bool _reconnectScheduled;
        private static bool _hasConnectedBefore;
        private static int _reconnectAttempt;
        private static int _connectionWatchVersion;
        private static int _loginWatchVersion;
        private static bool _loginAwaitingConfirmation;
        private const string ResponseErrorCodeKey = "__web_response_error_code";

        private static async UniTaskVoid WatchConnectionAsync(INetTransport transport, int version)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(15), ignoreTimeScale: true);
            if (!_manualDisconnect && version == _connectionWatchVersion && ReferenceEquals(transport, _transport))
                RetryConnection("连接超时");
        }

        private static async UniTaskVoid WatchLoginAsync(INetTransport transport, int version)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(30), ignoreTimeScale: true);
            if (!_manualDisconnect && version == _loginWatchVersion && ReferenceEquals(transport, _transport))
                RetryConnection("登录确认超时");
        }

        private static void RetryConnection(string reason)
        {
            if (_manualDisconnect) return;
            Debug.LogWarning($"[GameNet] {reason}，安排重试");
            ReleaseSocket();
            FailPendingRequests(new InvalidOperationException(reason));
            ScheduleReconnect();
        }

        private static void ReleaseSocket()
        {
            ++_connectionWatchVersion;
            ++_loginWatchVersion;
            var oldTransport = _transport;
            DetachSocketEvents();
            _transport = null;
            try { oldTransport?.CloseAsync(); }
            catch (Exception exception) { Debug.LogWarning(exception.Message); }
        }
        private const string RequestIdKey = "__web_request_id";
        private const string ResponseKey = "__web_response";
        private const string ResponseErrorKey = "__web_response_error";
        private const string ServerVersionQueryKey = "__server_version_query";
        private const string LatencyProbeKey = "__latency_probe";
        private const string ShowRewardPanelKey = "__show_reward_panel";
        private static readonly Dictionary<string, UniTaskCompletionSource<Msg>> PendingRequests = new();
        private static readonly Dictionary<string, UniTaskCompletionSource<Msg>> PendingLatencyRequests = new();
        public readonly struct ServerLatencySample
        {
            public readonly float RttMs;
            public readonly int ServerQueuePackets;
            public readonly int ServerQueueBytes;
            public readonly int ServerQueueWaitMs;
            public readonly int ServerWriteMs;
            public readonly long ExpiredRealtimePackets;
            public readonly long ServerTimeMs;

            public ServerLatencySample(float rttMs, Msg response)
            {
                RttMs = rttMs;
                ServerQueuePackets = ReadInt(response, "__server_queue_packets");
                ServerQueueBytes = ReadInt(response, "__server_queue_bytes");
                ServerQueueWaitMs = ReadInt(response, "__server_queue_wait_ms");
                ServerWriteMs = ReadInt(response, "__server_write_ms");
                ExpiredRealtimePackets = response.DataDic.TryGetValue("__server_expired_realtime", out string value) &&
                    long.TryParse(value, out long count) ? count : 0;
                ServerTimeMs = response.DataDic.TryGetValue("__server_time_ms", out string timeStr) &&
                    long.TryParse(timeStr, out long serverMs) ? serverMs : 0;
            }

            static int ReadInt(Msg response, string key) =>
                response.DataDic.TryGetValue(key, out string value) && int.TryParse(value, out int result)
                    ? result : 0;
        }
        private static int _requestLoadingCount;
        public static string CurrentUserId { get; private set; }
        public static bool IsConnected => _transport != null && _transport.ReadyState == WebSocketState.Open;
        public static int PendingSendCount => _transport?.PendingSendCount ?? 0;
        public static int BufferedSendBytes => _transport?.BufferedSendBytes ?? 0;
        public static string ActiveTransportName => _transport?.TransportName ?? "None";
        public static bool IsRealtimeKcpActive => _transport?.IsRealtimeChannelActive ?? false;
        public static int ConnectionGeneration => _connectionWatchVersion;
        public static string ServerAddress => _address;
        public static string KcpServerAddress => _kcpAddress;
        public static bool IsReconnecting => _reconnectScheduled;
        public static bool IsRequestLoading => _requestLoadingCount > 0;

        /// <summary>
        /// 注册请求 Loading 界面的打开和关闭方法。重复调用会替换之前注册的方法。
        /// </summary>
        public static void SetRequestLoadingHandlers(Action openLoading, Action closeLoading)
        {
            OnRequestLoadingOpen = openLoading;
            OnRequestLoadingClose = closeLoading;
        }

        /// <summary>
        /// 增加一个 Loading 占用。业务代码手动调用时，必须与 CloseRequestLoading 成对使用。
        /// </summary>
        public static void OpenRequestLoading()
        {
            _requestLoadingCount++;
            if (_requestLoadingCount == 1)
                InvokeLoadingHandler(OnRequestLoadingOpen);
        }

        /// <summary>释放一个 Loading 占用；仅当全部请求都结束后才真正关闭界面。</summary>
        public static void CloseRequestLoading()
        {
            if (_requestLoadingCount <= 0)
            {
                _requestLoadingCount = 0;
                return;
            }

            _requestLoadingCount--;
            if (_requestLoadingCount == 0)
                InvokeLoadingHandler(OnRequestLoadingClose);
        }

        private static void InvokeLoadingHandler(Action handler)
        {
            if (handler == null)
                return;
            try
            {
                handler.Invoke();
            }
            catch (Exception exception)
            {
                // Loading 属于表现层，不能因为界面异常阻断网络请求或清理流程。
                Debug.LogException(exception);
            }
        }
        
        
       // private static string _address="ws://159.75.220.92:5100";
       
        public static void Connect()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
#if Debug
            Connect(Config.DebugIp);
#else
            Connect(Config.ServerIp);
#endif
#else
#if Debug
            string wsAddress = Config.DebugIp;
            string tcpAddress = Config.DebugTcpIp;
            string kcpAddress = Config.DebugKcpIp;
#else
            string wsAddress = Config.ServerIp;
            string tcpAddress = Config.TcpServerIp;
            string kcpAddress = Config.KcpServerIp;
#endif
            switch (Config.NativeTransport)
            {
                case NativeTransportMode.TcpAndKcp:
                    ConnectTcpAndKcp(tcpAddress, kcpAddress);
                    break;
                case NativeTransportMode.Tcp:
                    Connect(tcpAddress);
                    break;
                case NativeTransportMode.Kcp:
                    Connect(kcpAddress);
                    break;
                case NativeTransportMode.Steam:
                    ConnectSteam(Config.SteamServerAddress);
                    break;
                default:
                    Connect(wsAddress);
                    break;
            }
#endif
        }

        public static void Connect(string address)
        {
            Debug.Log($"链接到服务器:{address}");
            if (string.IsNullOrWhiteSpace(address))
            {
                Debug.LogError("服务器地址不能为空。");
                return;
            }

            if (IsConnected || (_transport != null && _transport.ReadyState == WebSocketState.Connecting))
                return;

            _address = address.Trim();
            _kcpAddress = null;
            _manualDisconnect = false;
            CancelReconnect();
            CreateSocketAndConnect();
        }

        /// <summary>
        /// 原生平台以 TCP + KCP 双通道连接服务器（WebGL / 微信小游戏自动回退为 WebSocket）。
        /// </summary>
        public static void ConnectTcpAndKcp(string tcpAddress, string kcpAddress)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Debug.LogWarning("[GameNet] WebGL 平台不支持原始 TCP/KCP，已自动切换为 WebSocket。");
#if Debug
            Connect(Config.DebugIp);
#else
            Connect(Config.ServerIp);
#endif
#else
            Debug.Log($"链接到服务器 (TCP+KCP): tcp={tcpAddress}, kcp={kcpAddress}");
            if (string.IsNullOrWhiteSpace(tcpAddress))
            {
                Debug.LogError("TCP 服务器地址不能为空。");
                return;
            }

            if (IsConnected || (_transport != null && _transport.ReadyState == WebSocketState.Connecting))
                return;

            _address = tcpAddress.Trim();
            _kcpAddress = string.IsNullOrWhiteSpace(kcpAddress) ? null : kcpAddress.Trim();
            _manualDisconnect = false;
            CancelReconnect();
            CreateSocketAndConnect();
#endif
        }

        /// <summary>
        /// 预留入口：通过 Steam 网络服务连接到指定房主/中继目标（steam://&lt;hostSteamId&gt;）。
        /// </summary>
        public static void ConnectSteam(ulong hostSteamId)
        {
            if (hostSteamId == 0)
            {
                Debug.LogError("[GameNet] Steam 目标 ID 无效。");
                return;
            }
            ConnectSteam($"steam://{hostSteamId}");
        }

        /// <summary>
        /// 预留入口：通过 Steam 网络服务连接到指定地址（例如 steam://&lt;HostSteamId&gt;）。
        /// </summary>
        public static void ConnectSteam(string steamAddress)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Debug.LogError("[GameNet] WebGL 平台不支持 Steam 网络服务。");
#else
            if (string.IsNullOrWhiteSpace(steamAddress))
            {
                Debug.LogError("[GameNet] Steam 连接地址不能为空，请先通过 Steam 大厅获取房主 SteamId。");
                return;
            }
            string addr = steamAddress.Trim();
            if (!addr.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
                addr = "steam://" + addr;
            Connect(addr);
#endif
        }

        /// <summary>连接单机 HTTP 会话。实时房间仍使用既有联机传输。</summary>
        public static void ConnectHttp(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new ArgumentException("单机 HTTP 地址需要使用 http 或 https。", nameof(address));
            Connect(uri.GetLeftPart(UriPartial.Authority));
        }

        private static INetTransport CreateTransport(string address, string kcpAddress)
        {
            if (address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return new HttpGameTransport(address);
#if UNITY_WEBGL && !UNITY_EDITOR
            if (address.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase) ||
                address.StartsWith("kcp://", StringComparison.OrdinalIgnoreCase) ||
                address.StartsWith("tcp+kcp://", StringComparison.OrdinalIgnoreCase) ||
                address.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
            {
                throw new NotSupportedException($"WebGL 平台仅支持 WebSocket，不支持地址：{address}");
            }
            return new WebSocketTransport(address);
#else
            if (NetTransportRegistry.TryCreate(address, out INetTransport customTransport))
                return customTransport;

            if (address.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
                return new SteamNetTransport(address);

            if (!string.IsNullOrWhiteSpace(kcpAddress))
            {
                string tcpAddr = address.StartsWith("tcp+kcp://", StringComparison.OrdinalIgnoreCase)
                    ? "tcp://" + address.Substring("tcp+kcp://".Length)
                    : address;
                return new HybridTcpKcpTransport(tcpAddr, kcpAddress);
            }

            if (address.StartsWith("tcp+kcp://", StringComparison.OrdinalIgnoreCase))
            {
                string tcpAddr = "tcp://" + address.Substring("tcp+kcp://".Length);
                string derivedKcp = Config.ResolveTransportAddress(null, tcpAddr, "kcp", 5102);
                return new HybridTcpKcpTransport(tcpAddr, derivedKcp);
            }

            if (address.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase))
                return new TcpTransport(address);

            if (address.StartsWith("kcp://", StringComparison.OrdinalIgnoreCase))
                return new KcpTransport(address);

            return new WebSocketTransport(address);
#endif
        }

        private static void CreateSocketAndConnect()
        {
            ReleaseSocket();
            try
            {
                _transport = CreateTransport(_address, _kcpAddress);
                _transport.OnOpen += OnOpenCall;
                _transport.OnClose += OnCloseCall;
                _transport.OnMessage += OnMessageCall;
                _transport.OnError += OnErrorCall;
                WatchConnectionAsync(_transport, ++_connectionWatchVersion).Forget();
                _transport.ConnectAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                RetryConnection("创建连接失败");
            }
        }
        
        public static void Disconnect()
        {
            _manualDisconnect = true;
            ++_connectionWatchVersion;
            ++_loginWatchVersion;
            _loginAwaitingConfirmation = false;
            FrameWork.Net.Network.NetworkQualityMonitor.Reset();
            CancelReconnect();
            FailPendingRequests(new InvalidOperationException("已主动断开网络连接。"));
            _transport?.CloseAsync();
        }

        private static void OnErrorCall(object sender, ErrorEventArgs e)
        {
            if (!ReferenceEquals(sender, _transport)) return;
            try { OnError?.Invoke(sender, e); }
            finally
            {
                if (!_manualDisconnect) ScheduleReconnect();
            }
        }

        private static void OnMessageCall(object sender, MessageEventArgs e)
        {
            if (!ReferenceEquals(sender, _transport))
            {
                e?.ReleasePooledBuffer();
                return;
            }
            try
            {
            Msg msg = null;
            if (!e.IsText)
            {
                try
                {
                    msg = e.HasPooledSegment
                        ? Msg.Parser.ParseFrom(new ReadOnlySpan<byte>(e.PooledBuffer, 0, e.PooledLength))
                        : Msg.Parser.ParseFrom(e.RawData);
                }
                catch (InvalidProtocolBufferException exception) { Debug.LogException(exception); return; }
                if (msg.MsgType == ProtobufMsgType.Server && msg.DataDic.ContainsKey(ServerVersionQueryKey))
                {
                    // 版本响应只唤醒对应查询，不作为 Tips/登录/房间事件广播。
                    CompleteLatencyResponse(msg);
                    CompleteResponse(msg);
                    return;
                }
            }
            var messageDelegate = OnMessage;
            if (messageDelegate != null)
            {
                if (!ReferenceEquals(messageDelegate, _cachedOnMessageSource))
                {
                    _cachedOnMessageSource = messageDelegate;
                    _cachedOnMessageHandlers = messageDelegate.GetInvocationList();
                }
                var handlers = _cachedOnMessageHandlers;
                if (handlers != null)
                {
                    for (int i = 0; i < handlers.Length; i++)
                    {
                        try { ((Action<object, MessageEventArgs>)handlers[i])(sender, e); }
                        catch (Exception exception) { Debug.LogException(exception); }
                    }
                }
            }
            if (msg != null)
                try { OnParsedMessage?.Invoke(msg); }
                catch (Exception exception) { Debug.LogException(exception); }
            // 高频 Protobuf 二进制同步包不逐条输出，避免字符串转换和 Console 开销。
            if (e.IsText)
                Debug.Log(e.Data);

            if (e.IsText) return;
            try
            {
            var netPlatform = FrameWork.Sdk.MiniGamePlatformBridge.NetLifecycle;
            if (netPlatform != null && msg.MsgType == ProtobufMsgType.Server && msg.ServerMsgType == ServerMsgType.Tips &&
                msg.DataDic.ContainsKey("__wechat_session_invalid"))
            {
                netPlatform.RetryExpiredSession(_pendingLoginServerId);
                return;
            }
            if (msg.MsgType != ProtobufMsgType.Game)
            {
                if (msg.ServerMsgType == ServerMsgType.Tips && _loginAwaitingConfirmation &&
                    msg.DataDic.TryGetValue(ResponseErrorCodeKey, out string loginErrorCode) &&
                    (loginErrorCode.Contains("LOGIN", StringComparison.OrdinalIgnoreCase) ||
                     loginErrorCode.Contains("AUTH", StringComparison.OrdinalIgnoreCase) ||
                     loginErrorCode.Contains("WECHAT", StringComparison.OrdinalIgnoreCase) ||
                     loginErrorCode.Contains("DOUYIN", StringComparison.OrdinalIgnoreCase) ||
                     loginErrorCode == "ACCOUNT_BANNED" || loginErrorCode == "INVALID_PLAYER_ID" ||
                     loginErrorCode == "DATABASE_UNAVAILABLE"))
                {
                    _loginAwaitingConfirmation = false;
                    ++_loginWatchVersion;
                    OnLoginFailed?.Invoke(string.IsNullOrWhiteSpace(msg.TipsSrt) ? loginErrorCode : msg.TipsSrt);
                }
                switch (msg.ServerMsgType)
                {
                    case ServerMsgType.LoginSuc:
                        _loginAwaitingConfirmation = false;
                        ++_loginWatchVersion;
                        _reconnectAttempt = 0;
                        Debug.Log("[GameNet] 服务器登录确认成功");
                        if (netPlatform != null)
                        {
                            msg.DataDic.TryGetValue("__wechat_session", out string sessionToken);
                            netPlatform.CacheSession(msg.UserData?.UserId, sessionToken);
                        }
                        // 小游戏登录发送的是临时 code，玩家 ID 以服务端返回值为准。
                        if (!string.IsNullOrWhiteSpace(msg.UserData?.UserId))
                            CurrentUserId = msg.UserData.UserId;
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.UserData);
                        break;
                    case ServerMsgType.GetServerListSuc:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.ServerData);
                        break;
                    case ServerMsgType.GetGongGaoSuc:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.GongGaoData);
                        break;
                    case ServerMsgType.UpdateEmail:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.EmailList);
                        if (!string.IsNullOrWhiteSpace(msg.TipsSrt) && UiManager.TipsHandler != null)
                            UiManager.ShowTips(msg.TipsSrt).Forget();
                        break;
                    case ServerMsgType.UpdateUserData:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.UserData);
                        break;
                    case ServerMsgType.UpdateFriendList:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.FriendList);
                        break;
                    case ServerMsgType.FriendMessageReceived:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.FriendMessage);
                        break;
                    // 仅作为 SendFriendMessageAsync 的请求确认，不再派发聊天 UI 回调。
                    case ServerMsgType.FriendMessageSent:
                        break;
                    case ServerMsgType.ChannelChatMessageReceived:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.ChannelChatMessage);
                        break;
                    // 仅作为 SendChannelChatMessageAsync 的请求确认，不再派发聊天 UI 回调。
                    case ServerMsgType.ChannelChatMessageSent:
                        break;
                    case ServerMsgType.GetRankSuc:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg.RankData);
                        break;
                    default:
                        EventMrg.Trigger((int)msg.MsgType, (int)msg.ServerMsgType, msg);
                        break;
                }
            }

            }
            catch (Exception exception) { Debug.LogException(exception); }

            // 先分发服务器事件，再唤醒请求调用方，避免同步 continuation 抛错阻断事件回调。
            CompleteResponse(msg);
            }
            finally
            {
                e?.ReleasePooledBuffer();
            }
        }

        private static void CompleteResponse(Msg msg)
        {
            if (msg.DataDic.TryGetValue(ResponseKey, out string responseId) &&
                !string.IsNullOrWhiteSpace(responseId) &&
                PendingRequests.TryGetValue(responseId, out UniTaskCompletionSource<Msg> completion))
            {
                if (msg.DataDic.TryGetValue(ResponseErrorKey, out string error) &&
                    !string.IsNullOrWhiteSpace(error))
                {
                    if (msg.DataDic.TryGetValue(ResponseErrorCodeKey, out string errorCode) &&
                        !string.IsNullOrWhiteSpace(errorCode))
                        completion.TrySetException(new NetRequestException(errorCode, error, msg));
                    else
                        completion.TrySetException(new InvalidOperationException(error));
                }
                else
                {
                    completion.TrySetResult(msg);
                }
            }
        }

        private static void CompleteLatencyResponse(Msg msg)
        {
            if (msg.DataDic.TryGetValue(ResponseKey, out string responseId) &&
                PendingLatencyRequests.TryGetValue(responseId, out var completion))
                completion.TrySetResult(msg);
        }

        private static void OnCloseCall(object sender, CloseEventArgs e)
        {
            if (!ReferenceEquals(sender, _transport))
                return;

            ++_connectionWatchVersion;
            ++_loginWatchVersion;
            _loginAwaitingConfirmation = false;
            FrameWork.Net.Network.NetworkQualityMonitor.Reset();

            // 明确的账号替换不是弱网断线，不自动抢回账号。
            if (e.Code == 4001 || (int)e.StatusCode == 4001) { _manualDisconnect = true; CancelReconnect(); }
            try
            {
            if (OnClose != null)
                foreach (Action<object, CloseEventArgs> handler in OnClose.GetInvocationList())
                    try { handler(sender, e); } catch (Exception exception) { Debug.LogException(exception); }
            FailPendingRequests(new InvalidOperationException("网络连接已断开，请求未完成。"));

            switch (e.StatusCode)
            {
                case CloseStatusCode.ServerError:
                    OnServerCloseCall();
                    break;
                default:
                    OnClientCloseCall();
                    break;
            }

            }
            finally
            {
                if (!_manualDisconnect) ScheduleReconnect();
            }
        }

        private static async void ScheduleReconnect()
        {
            if (_reconnectScheduled || _manualDisconnect || string.IsNullOrWhiteSpace(_address))
                return;

            _reconnectScheduled = true;
            int version = ++_reconnectVersion;
            int attempt = ++_reconnectAttempt;
            float delaySeconds = Mathf.Min(30f, Mathf.Pow(2f, Mathf.Min(attempt - 1, 5)));
            try { OnReconnectScheduled?.Invoke(attempt, delaySeconds); }
            catch (Exception exception) { Debug.LogException(exception); }
            Debug.Log($"网络断开，{delaySeconds:0} 秒后进行第 {attempt} 次重连。");

            try
            {
                await UniTask.Delay(TimeSpan.FromSeconds(delaySeconds), ignoreTimeScale: true);
                if (version == _reconnectVersion && !_manualDisconnect)
                {
                    // 释放本次调度占位，新连接即使立即失败也能安排下一次重试。
                    CancelReconnect();
                    CreateSocketAndConnect();
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                // 旧任务结束时不能清掉新任务的调度状态。
                if (version == _reconnectVersion)
                    CancelReconnect();
            }
        }

        private static void CancelReconnect()
        {
            // 微信 IL2CPP 日志确认 CTS.Dispose 会触发 function signature mismatch。
            // 旧等待自然结束后检查代次，不再取消/释放计时器。
            ++_reconnectVersion;
            _reconnectScheduled = false;
        }

        private static void DetachSocketEvents()
        {
            if (_transport == null) return;
            _transport.OnOpen -= OnOpenCall;
            _transport.OnClose -= OnCloseCall;
            _transport.OnMessage -= OnMessageCall;
            _transport.OnError -= OnErrorCall;
        }

        private static void OnServerCloseCall()
        {
            OnServerClose?.Invoke();
            Debug.Log("服务器关闭断开链接。。。");
        }
        
        private static void OnClientCloseCall()
        {
            OnClientClose?.Invoke();
            Debug.Log("客户端断开链接。。。");
        }

        private static void OnOpenCall(object sender, OpenEventArgs e)
        {
            if (!ReferenceEquals(sender, _transport)) return;
            bool reconnected = _hasConnectedBefore;
            _hasConnectedBefore = true;
            ++_connectionWatchVersion;
            CancelReconnect();
            try { OnOpen?.Invoke(sender, e); }
            catch (Exception exception) { Debug.LogException(exception); }
            Debug.Log($"链接成功 ({ActiveTransportName})");
            if (reconnected && (!string.IsNullOrWhiteSpace(_pendingLoginUserId) ||
                                !string.IsNullOrWhiteSpace(CurrentUserId)))
            {
                // 只恢复连接，不恢复登录。旧会话和异步登录不能带入新连接。
                ++_loginWatchVersion;
                _loginAwaitingConfirmation = false;
                _pendingLoginUserId = null;
                _pendingLoginServerId = null;
                CurrentUserId = null;
                FrameWork.Sdk.MiniGamePlatformBridge.NetLifecycle?.ClearLoginSession();
                if (FrameWork.Net.Network.NetworkRoomManager.Instance != null)
                    FrameWork.Net.Network.NetworkRoomManager.Instance.ReturnToStartScene();
                else if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != FrameWork.Net.Network.NetworkIntegration.LoginSceneName)
                    ABMrg.LoadSceneAsync(FrameWork.Net.Network.NetworkIntegration.LoginSceneName);
                OnLoginFailed?.Invoke("连接已恢复，请重新登录。");
            }

            if (reconnected)
            {
                GetServerList();
                OnReconnected?.Invoke();
            }
        }

        /// <summary>前台恢复时废弃可能已失效的连接，不改变用户主动断开的状态。</summary>
        public static void ReconnectAfterResume()
        {
            if (_manualDisconnect || string.IsNullOrWhiteSpace(_address))
            {
                Debug.Log($"[GameNet] 跳过前台重连：主动断开={_manualDisconnect}，已配置地址={!string.IsNullOrWhiteSpace(_address)}");
                return;
            }
            Debug.Log("[GameNet] 前台恢复：清理旧连接并开始重连");
            CancelReconnect();
            ReleaseSocket();
            FailPendingRequests(new InvalidOperationException("正在恢复网络连接，请重试。"));
            CreateSocketAndConnect();
        }


        /// <summary>向已连接的单机 HTTP 会话上传一批存档操作。</summary>
        public static void SendHttpBatch(IReadOnlyList<Msg> messages)
        {
            if (_transport is not HttpGameTransport http || !IsConnected)
                throw new InvalidOperationException("请先建立单机 HTTP 会话。");
            http.SendBatch(messages);
        }

        public static void Send(byte[] data)
        {
            if (IsConnected && data != null)
                _transport.SendAsync(data);
        }
        
        public static void Send(IMessage data)
        {
            if (IsConnected && data != null)
                _transport.SendAsync(data.ToByteArray());
        }

        /// <summary>
        /// 低延迟非覆写实时消息（如语音 Opus 帧）：原生 TCP+KCP 下优先走 KCP，WebGL 走 WebSocket。
        /// </summary>
        public static void SendRealtime(byte[] data)
        {
            if (IsConnected && data != null)
                _transport.SendRealtimeAsync(data);
        }

        /// <summary>
        /// 低延迟非覆写实时消息（如语音 Opus 帧）：原生 TCP+KCP 下优先走 KCP，WebGL 走 WebSocket。
        /// </summary>
        public static void SendRealtime(IMessage data)
        {
            if (IsConnected && data != null)
                _transport.SendRealtimeAsync(data.ToByteArray());
        }

        private sealed class DeferredProtoPayload : IDeferredNetPayload
        {
            private readonly IMessage _message;
            private readonly int _estimatedBytes;

            public DeferredProtoPayload(IMessage message, int estimatedBytes = 64)
            {
                _message = message;
                _estimatedBytes = estimatedBytes;
            }

            public int EstimatedBytes => _estimatedBytes;
            public byte[] Encode() => _message.ToByteArray();
            public IDeferredNetPayload MergeFrom(IDeferredNetPayload older) => this;
        }

        /// <summary>可丢帧的实时状态只保留同一对象尚未发出的最新一帧（TCP+KCP 模式下优先走 KCP，延迟到实际出队前才编码）。</summary>
        public static void SendLatest(IMessage data, ulong key,
            Func<byte[], byte[], byte[]> merge = null, int maxAgeMs = 0)
        {
            if (!IsConnected || data == null) return;
            if (merge == null)
                _transport.SendLatestDeferredAsync(new DeferredProtoPayload(data), key, maxAgeMs);
            else
                _transport.SendLatestAsync(data.ToByteArray(), key, merge, maxAgeMs);
        }

        public static void SendLatestDeferred(IDeferredNetPayload payload, ulong key, int maxAgeMs = 0)
        {
            if (IsConnected && payload != null)
                _transport.SendLatestDeferredAsync(payload, key, maxAgeMs);
        }
        public static void FlushRealtime() => _transport?.FlushLatest();
        private sealed class RealtimeTimeoutState
        {
            public bool Completed;
        }

        /// <summary>
        /// 使用真实时间（不受 Time.timeScale 影响）且不创建/释放 CancellationTokenSource，
        /// 避免微信小游戏 IL2CPP 下 CTS.Dispose 签名异常及暂停时请求永久挂起。
        /// </summary>
        internal static async UniTask<T> AwaitWithTimeoutAsync<T>(
            UniTaskCompletionSource<T> completion, float timeoutSeconds)
        {
            float clamped = Mathf.Max(0.1f, timeoutSeconds);
            var state = new RealtimeTimeoutState();
            RunRealtimeTimeoutAsync(completion, clamped, state).Forget();
            try
            {
                return await completion.Task;
            }
            finally
            {
                state.Completed = true;
            }
        }

        private static async UniTaskVoid RunRealtimeTimeoutAsync<T>(
            UniTaskCompletionSource<T> completion, float timeoutSeconds, RealtimeTimeoutState state)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + timeoutSeconds;
            while (!state.Completed)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    if (!state.Completed)
                        completion.TrySetException(new TimeoutException($"请求超时（{timeoutSeconds:0.#} 秒）。"));
                    return;
                }
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
        }

        /// <summary>
        /// 发送一次请求并等待服务端使用 ReplyAsync/ReplyErrorAsync 返回对应结果。
        /// 不适用于 Transform、动画、RPC 等持续广播消息。
        /// </summary>
        public static async UniTask<Msg> RequestAsync(Msg request, float timeoutSeconds = 10f)
        {
            if (!IsConnected)
                throw new InvalidOperationException("尚未连接到服务器。");
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            string requestId = Guid.NewGuid().ToString("N");
            request.MsgType = ProtobufMsgType.Game;
            request.DataDic[RequestIdKey] = requestId;
            var completion = new UniTaskCompletionSource<Msg>();
            PendingRequests.Add(requestId, completion);
            OpenRequestLoading();
            try
            {
                if (_transport is HttpGameTransport http)
                    http.SendAsync(request.ToByteArray(), timeoutSeconds, error => completion.TrySetException(error));
                else
                    Send(request);
                return await AwaitWithTimeoutAsync(completion, timeoutSeconds);
            }
            finally
            {
                PendingRequests.Remove(requestId);
                CloseRequestLoading();
            }
        }

        public static async UniTask<T> RequestAsync<T>(
            Msg request, Func<Msg, T> resultSelector, float timeoutSeconds = 10f)
        {
            if (resultSelector == null)
                throw new ArgumentNullException(nameof(resultSelector));
            try
            {
                Msg response = await RequestAsync(request, timeoutSeconds);
                return resultSelector(response);
            }
            catch (NetRequestException exception)
            {
                await FrameWork.Net.Network.NetworkIntegration.ShowErrorAsync($"错误码：{exception.ErrorCode}--{exception.Message}");
                // 完整的服务器响应
                // Msg response = exception.Response;
            }
            catch (TimeoutException)
            {
                await FrameWork.Net.Network.NetworkIntegration.ShowErrorAsync($"请求超时，服务器没有及时响应");
            }
            catch (InvalidOperationException exception)
            {
                await FrameWork.Net.Network.NetworkIntegration.ShowErrorAsync($"连接异常：{exception.Message}");
            }
            return default;
        }

        public static async UniTask<UserData> LoginAsync(
            string userId, string serverId, float timeoutSeconds = 10f)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(serverId))
                throw new ArgumentException("userId 和 serverId 不能为空。");
            CurrentUserId = userId;
            _pendingLoginUserId = userId;
            _pendingLoginServerId = serverId;
            var request = new Msg
            {
                GameMsgType = GameMsgType.Login,
                Id = userId,
                ServerId = serverId
            };
            if (!string.IsNullOrEmpty(FrameWork.Sdk.MiniGamePlatformBridge.LoginProvider))
                request.DataDic["__login_provider"] = FrameWork.Sdk.MiniGamePlatformBridge.LoginProvider;
            Msg response = await RequestAsync(request, timeoutSeconds);
            if (!string.IsNullOrWhiteSpace(response.UserData?.UserId))
                CurrentUserId = response.UserData.UserId;
            return response.UserData;
        }

        public static async UniTask<ServerDataList> GetServerListAsync(float timeoutSeconds = 10f)
        {
            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.GetServerList
            }, timeoutSeconds);
            return response.ServerData;
        }

        public static async UniTask<GongGaoData> GetGongGaoAsync(float timeoutSeconds = 10f)
        {
            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.GetGongGao
            }, timeoutSeconds);
            return response.GongGaoData;
        }

        /// <summary>更新当前登录玩家的头像链接；传空字符串可清除头像。</summary>
        /// <param name="avatarUrl">HTTP/HTTPS 头像链接，或用于清除头像的空字符串。</param>
        /// <param name="timeoutSeconds">等待服务端响应的超时时间（秒）。</param>
        /// <returns>服务端保存后的完整玩家数据。</returns>
        public static async UniTask<UserData> SetAvatarAsync(
            string avatarUrl, float timeoutSeconds = 10f)
        {
            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.SetAvatar,
                UserData = new UserData { Avatar = avatarUrl?.Trim() ?? string.Empty }
            }, timeoutSeconds);
            return response.UserData;
        }

        /// <summary>新增或修改当前登录玩家 DataDic 中的一项数据。</summary>
        /// <param name="key">字典键，不能为空。</param>
        /// <param name="value">字典值；传入 null 时按空字符串保存。</param>
        /// <param name="timeoutSeconds">等待服务端响应的超时时间（秒）。</param>
        /// <returns>服务端保存后的完整玩家数据。</returns>
        public static UniTask<UserData> SetUserDataDicAsync(
            string key, string value, float timeoutSeconds = 10f)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("DataDic 的 key 不能为空。", nameof(key));

            return SetUserDataDicAsync(new Dictionary<string, string>
            {
                [key.Trim()] = value ?? string.Empty
            }, timeoutSeconds);
        }

        /// <summary>批量新增或修改当前登录玩家 DataDic；已存在的键会被覆盖。</summary>
        /// <param name="values">需要保存的键值对。</param>
        /// <param name="timeoutSeconds">等待服务端响应的超时时间（秒）。</param>
        /// <returns>服务端保存后的完整玩家数据。</returns>
        public static async UniTask<UserData> SetUserDataDicAsync(
            IReadOnlyDictionary<string, string> values, float timeoutSeconds = 10f)
        {
            if (values == null)
                throw new ArgumentNullException(nameof(values));
            if (values.Count == 0)
                throw new ArgumentException("DataDic 数据不能为空。", nameof(values));

            var request = new Msg { GameMsgType = GameMsgType.AddUserDataDic };
            foreach (var pair in values)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                    throw new ArgumentException("DataDic 的 key 不能为空。", nameof(values));
                request.DataDic[pair.Key.Trim()] = pair.Value ?? string.Empty;
            }

            Msg response = await RequestAsync(request, timeoutSeconds);
            return response.UserData;
        }

        /// <summary>在当前区服直接建立双向好友关系。</summary>
        /// <param name="friendUserId">目标玩家 ID。</param>
        /// <param name="timeoutSeconds">等待服务端响应的超时时间（秒）。</param>
        /// <returns>添加成功后的最新好友列表。</returns>
        public static async UniTask<FriendListData> AddFriendAsync(
            string friendUserId, float timeoutSeconds = 10f)
        {
            if (string.IsNullOrWhiteSpace(friendUserId))
                throw new ArgumentException("好友玩家 ID 不能为空。", nameof(friendUserId));
            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.AddFriend,
                Id = friendUserId.Trim()
            }, timeoutSeconds);
            return response.FriendList;
        }

        /// <summary>解除当前玩家与目标玩家之间的双向好友关系。</summary>
        /// <param name="friendUserId">需要删除的好友玩家 ID。</param>
        /// <param name="timeoutSeconds">等待服务端响应的超时时间（秒）。</param>
        /// <returns>删除成功后的最新好友列表。</returns>
        public static async UniTask<FriendListData> DeleteFriendAsync(
            string friendUserId, float timeoutSeconds = 10f)
        {
            if (string.IsNullOrWhiteSpace(friendUserId))
                throw new ArgumentException("好友玩家 ID 不能为空。", nameof(friendUserId));
            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.DeleteFriend,
                Id = friendUserId.Trim()
            }, timeoutSeconds);
            return response.FriendList;
        }

        /// <summary>获取当前玩家的好友列表；服务端会标记在线状态并将在线好友排在前面。</summary>
        /// <param name="timeoutSeconds">等待服务端响应的超时时间（秒）。</param>
        /// <returns>包含好友公开资料和在线状态的列表。</returns>
        public static async UniTask<FriendListData> GetFriendListAsync(float timeoutSeconds = 10f)
        {
            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.GetFriendList
            }, timeoutSeconds);
            return response.FriendList;
        }

        /// <summary>向一名在线好友发送实时私聊消息。</summary>
        /// <param name="receiverUserId">接收消息的好友玩家 ID。</param>
        /// <param name="content">消息正文；服务端限制为 1 到 500 个字符。</param>
        /// <param name="timeoutSeconds">等待送达确认的超时时间（秒）。</param>
        /// <returns>包含服务端消息 ID 和发送时间的送达确认。</returns>
        public static async UniTask<FriendMessageData> SendFriendMessageAsync(
            string receiverUserId, string content, float timeoutSeconds = 10f)
        {
            if (string.IsNullOrWhiteSpace(receiverUserId))
                throw new ArgumentException("消息接收者不能为空。", nameof(receiverUserId));
            if (string.IsNullOrWhiteSpace(content))
                throw new ArgumentException("消息内容不能为空。", nameof(content));

            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.SendFriendMessage,
                FriendMessage = new FriendMessageData
                {
                    ReceiverUserId = receiverUserId.Trim(),
                    Content = content.Trim()
                }
            }, timeoutSeconds);
            return response.FriendMessage;
        }

        /// <summary>向当前逻辑区服内的所有在线玩家发送聊天消息。</summary>
        public static UniTask<ChannelChatMessageData> SendServerChatMessageAsync(
            string content, float timeoutSeconds = 10f)
        {
            return SendChannelChatMessageAsync(ChatChannelType.Server, content, timeoutSeconds);
        }

        /// <summary>向当前游戏房间内的玩家发送聊天消息；大厅不属于游戏房间。</summary>
        public static UniTask<ChannelChatMessageData> SendRoomChatMessageAsync(
            string content, float timeoutSeconds = 10f)
        {
            return SendChannelChatMessageAsync(ChatChannelType.Room, content, timeoutSeconds);
        }

        private static async UniTask<ChannelChatMessageData> SendChannelChatMessageAsync(
            ChatChannelType channel, string content, float timeoutSeconds)
        {
            if (string.IsNullOrWhiteSpace(content))
                throw new ArgumentException("聊天内容不能为空。", nameof(content));
            if (content.Trim().Length > 200)
                throw new ArgumentException("聊天内容不能超过 200 个字符。", nameof(content));

            Msg response = await RequestAsync(new Msg
            {
                GameMsgType = GameMsgType.SendChannelChatMessage,
                ChannelChatMessage = new ChannelChatMessageData
                {
                    Channel = channel,
                    Content = content.Trim()
                }
            }, timeoutSeconds);
            return response.ChannelChatMessage;
        }

        private static void FailPendingRequests(Exception exception)
        {
            // TrySetException 可同步恢复 RequestAsync，其 finally 会删除字典元素。
            // 先复制并清空，再完成请求，避免枚举失效使前台重连在创建 socket 前中断。
            var completions = new List<UniTaskCompletionSource<Msg>>(PendingRequests.Values);
            PendingRequests.Clear();
            foreach (UniTaskCompletionSource<Msg> completion in completions)
                completion.TrySetException(exception);
            var latencyCompletions = new List<UniTaskCompletionSource<Msg>>(PendingLatencyRequests.Values);
            PendingLatencyRequests.Clear();
            foreach (UniTaskCompletionSource<Msg> completion in latencyCompletions)
                completion.TrySetException(exception);
        }

        /// <summary>通过当前游戏 WebSocket 做轻量请求往返测试，不显示请求 Loading。</summary>
        public static async UniTask<float> MeasureServerRttAsync(float timeoutSeconds = 3f)
        {
            return (await MeasureServerLatencyAsync(timeoutSeconds)).RttMs;
        }

        /// <summary>往返时间与服务端最近一次发送队列状态；队列数据来自上一条已发送消息。</summary>
        public static async UniTask<ServerLatencySample> MeasureServerLatencyAsync(float timeoutSeconds = 3f)
        {
            if (!IsConnected)
                throw new InvalidOperationException("网络连接未建立。");
            var transport = _transport;
            int generation = ConnectionGeneration;
            string requestId = Guid.NewGuid().ToString("N");
            var completion = new UniTaskCompletionSource<Msg>();
            PendingLatencyRequests.Add(requestId, completion);
            var request = new Msg { MsgType = ProtobufMsgType.Game, GameMsgType = GameMsgType.GetServerList };
            request.DataDic[ServerVersionQueryKey] = "1";
            request.DataDic[LatencyProbeKey] = "1";
            request.DataDic[RequestIdKey] = requestId;
            double startedAt = Time.realtimeSinceStartupAsDouble;
            try
            {
                Send(request);
                Msg response = await AwaitWithTimeoutAsync(completion, timeoutSeconds);
                if (!IsConnected || !ReferenceEquals(transport, _transport) || generation != ConnectionGeneration)
                    throw new InvalidOperationException("测量期间连接已变化。");
                var sample = new ServerLatencySample(
                    (float)((Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0), response);
                if (sample.ServerTimeMs > 0)
                    ServerTime.SyncFromServerUtcMs(sample.ServerTimeMs, sample.RttMs * 0.001);
                FrameWork.Net.Network.NetworkQualityMonitor.RecordLatencySample(sample, Time.unscaledTimeAsDouble);
                return sample;
            }
            finally
            {
                PendingLatencyRequests.Remove(requestId);
            }
        }

        public static async UniTask<string> GetServerVersionAsync()
        {
            if (!IsConnected || _manualDisconnect)
                throw new InvalidOperationException("网络未连接，无法校验服务器版本。");
            var transport = _transport;
            int generation = ConnectionGeneration;
            var request = new Msg { GameMsgType = GameMsgType.GetServerList };
            request.DataDic[ServerVersionQueryKey] = "1";
            double startedAt = Time.realtimeSinceStartupAsDouble;
            var response = await RequestAsync(request, 10f);
            if (!IsConnected || _manualDisconnect || !ReferenceEquals(transport, _transport) || generation != ConnectionGeneration)
                throw new InvalidOperationException("版本校验期间连接已变化，请重新检测。");
            if (!response.DataDic.ContainsKey(ServerVersionQueryKey) ||
                !response.DataDic.TryGetValue("__server_version", out string version) || string.IsNullOrWhiteSpace(version))
                throw new InvalidOperationException("服务器未返回版本，请部署支持版本校验的服务端。");
            if (response.DataDic.TryGetValue("__server_time_ms", out var rawTime) && long.TryParse(rawTime, out long utcMs))
                ServerTime.SyncFromServerUtcMs(utcMs, Time.realtimeSinceStartupAsDouble - startedAt);
            return version.Trim();
        }

        public static void Send(string data)
        {
            if (IsConnected && data != null)
                _transport.SendAsync(data);
        }

        public static void Login(string userId,string serverId)
        {
            if (string.IsNullOrWhiteSpace(userId)|| string.IsNullOrWhiteSpace(serverId))
                return;
            CurrentUserId = userId;
            _pendingLoginUserId = userId;
            _pendingLoginServerId = serverId;
            if (IsConnected)
                SendLogin(userId,serverId);
        }

        public static void RequestEmail()
        {
            Send(new Msg
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.GetEmail
            });
        }

        /// <summary>请求服务器给当前玩家增加一种道具。</summary>
        public static void AddItem(string itemKey, long count, bool showRewardPanel = false)
        {
            if (!IsConnected || string.IsNullOrWhiteSpace(itemKey) || count == 0)
                return;

            string path = itemKey.StartsWith("Item.", StringComparison.Ordinal)
                ? itemKey
                : $"Item.{itemKey}";
            var msg = new Msg
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.AddItem
            };
            msg.AddItemData[path] = count;
            msg.DataDic[ShowRewardPanelKey] = showRewardPanel.ToString();
            Send(msg);
        }

        /// <summary>请求服务器批量增加道具，字典 Key 不需要 Item. 前缀。</summary>
        public static void AddItems(
            IReadOnlyDictionary<string, long> items, bool showRewardPanel = false)
        {
            if (!IsConnected || items == null || items.Count == 0)
                return;

            var msg = new Msg
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.AddItem
            };
            foreach (KeyValuePair<string, long> item in items)
            {
                if (string.IsNullOrWhiteSpace(item.Key) || item.Value == 0)
                    continue;
                string path = item.Key.StartsWith("Item.", StringComparison.Ordinal)
                    ? item.Key
                    : $"Item.{item.Key}";
                msg.AddItemData[path] = item.Value;
            }
            if (msg.AddItemData.Count > 0)
            {
                msg.DataDic[ShowRewardPanelKey] = showRewardPanel.ToString();
                Send(msg);
            }
        }

        private static readonly Dictionary<Type, (System.Reflection.FieldInfo EquipKey, System.Reflection.FieldInfo Id)> EquipFieldCache =
            new Dictionary<Type, (System.Reflection.FieldInfo, System.Reflection.FieldInfo)>();

        /// <summary>请求服务器把装备加入背包，装备 ID 由服务器生成。</summary>
        public static void AddEquip(object equip, bool showRewardPanel = false)
        {
            if (!IsConnected || equip == null)
                return;

            Type equipType = equip.GetType();
            if (!EquipFieldCache.TryGetValue(equipType, out var fields))
            {
                fields = (equipType.GetField("equipKey"), equipType.GetField("id"));
                EquipFieldCache[equipType] = fields;
            }
            if (string.IsNullOrWhiteSpace(fields.EquipKey?.GetValue(equip) as string))
                return;

            var msg = new Msg
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.AddEquip
            };
            msg.RewardEquip.Add(new EquipData
            {
                Data = ByteString.CopyFromUtf8(JsonMapper.ToJson(equip)),
                Id = fields.Id?.GetValue(equip) as string ?? string.Empty
            });
            msg.DataDic[ShowRewardPanelKey] = showRewardPanel.ToString();
            Send(msg);
        }

        /// <summary>按服务端存储 ID 批量删除未穿戴装备，等待保存后的玩家数据。</summary>
        public static async UniTask<UserData> DeleteEquipsAsync(IEnumerable<string> equipIds)
        {
            if (equipIds == null)
                throw new ArgumentNullException(nameof(equipIds));
            var request = new Msg { GameMsgType = GameMsgType.DelEquip };
            request.EquipIds.AddRange(new HashSet<string>(equipIds, StringComparer.Ordinal));
            Msg response = await RequestAsync(request);
            return response.UserData;
        }

        private static void SendLogin(string userId,string serverId)
        {
            if (FrameWork.Sdk.MiniGamePlatformBridge.NetLifecycle != null)
            {
                SendVersionCheckedLoginAsync(userId, serverId).Forget(exception =>
                {
                    Debug.LogException(exception);
                    OnLoginFailed?.Invoke("版本检测失败，请重试。");
                });
            }
            else
            {
                SendLoginCore(userId, serverId);
            }
        }

        private static async UniTask SendVersionCheckedLoginAsync(string userId, string serverId)
        {
            var transport = _transport;
            int attempt = ++_loginWatchVersion;
            var platform = FrameWork.Sdk.MiniGamePlatformBridge.NetLifecycle;
            if (platform == null)
            {
                SendLoginCore(userId, serverId);
                return;
            }
            bool passed = await platform.CheckClientVersionAsync();
            if (!passed)
            {
                platform.ShowVersionError();
                OnLoginFailed?.Invoke(platform.VersionError);
                return;
            }
            if (attempt != _loginWatchVersion || !ReferenceEquals(transport, _transport) || !IsConnected || _manualDisconnect) return;
            SendLoginCore(userId, serverId);
        }

        private static void SendLoginCore(string userId,string serverId)
        {
            _loginAwaitingConfirmation = true;
            WatchLoginAsync(_transport, ++_loginWatchVersion).Forget();
            var msg = new Msg();
            msg.MsgType = ProtobufMsgType.Game;
            msg.GameMsgType = GameMsgType.Login;
            msg.Id=userId;
            msg.ServerId = serverId;
            if (!string.IsNullOrEmpty(FrameWork.Sdk.MiniGamePlatformBridge.LoginProvider))
            {
                msg.DataDic["__login_provider"] = FrameWork.Sdk.MiniGamePlatformBridge.LoginProvider;
                var platform = FrameWork.Sdk.MiniGamePlatformBridge.NetLifecycle;
                if (platform != null && platform.TryGetSession(userId, out string sessionToken))
                    msg.DataDic["__wechat_session"] = sessionToken;
            }
            Send(msg);
        }

        public static void GetGongGao()
        {
            Send(new Msg()
            {
                MsgType =  ProtobufMsgType.Game,
                GameMsgType = GameMsgType.GetGongGao
            });
        }
        
        public static void GetServerList()
        {
            if (!IsConnected)return;
            var msg = new Msg()
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.GetServerList
            };
            Send(msg);
        }

        /// <summary>
        /// 获取邮件奖励
        /// </summary>
        /// <param name="ids"></param>
        public static void GetEmailsReward(string[] ids)
        {
            var msg=new Msg()
            {
                EmailIds = { ids },
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.GetEmailReward
            };
            Send(msg.ToByteArray());
        }


        public static void GetRank(RankType rankType=RankType.Nor)
        {
            var msg=new Msg()
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.GetRank,
                RankName = rankType.ToString()
            };
            Send(msg.ToByteArray());
        }

        public static void UpdateRank(RankData rankData, RankType rankType = RankType.Nor)
        {
            if (PlayerAccessBootstrap.IsWhitelisted)
            {
                Debug.LogWarning($"[Rank] 当前账号处于白名单，跳过上传排行榜：level={rankData?.Level}, time={rankData?.LevelTime}");
                return;
            }
            var msg=new Msg()
            {
                MsgType = ProtobufMsgType.Game,
                GameMsgType = GameMsgType.UpdateRank,
                RankName = rankType.ToString(),
                UpdateRankData = rankData
            };
            Debug.Log($"更新排行榜:{msg}");
            Send(msg.ToByteArray());
        }
    }
}
