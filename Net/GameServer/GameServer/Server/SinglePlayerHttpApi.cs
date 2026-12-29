using Google.Protobuf;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using GameData;
namespace WebSocketDemo;
public static class SinglePlayerHttpApi
{
    public sealed record BootstrapAccessRequest(string Credential, bool Development, string? Provider = null);

    internal static async Task<IResult> BootstrapAccessAsync(BootstrapAccessRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Credential) || request.Credential.Length > 256)
            return Results.BadRequest();
        string userId;
        if (request.Development)
        {
            if (!WeChatLoginService.AllowInsecureDevelopmentLogin) return Results.Unauthorized();
            userId = request.Credential;
        }
        else
        {
            bool isDouYin = string.Equals(request.Provider, "douyin", StringComparison.OrdinalIgnoreCase);
            if (!isDouYin && !string.IsNullOrEmpty(request.Provider) &&
                !string.Equals(request.Provider, "wechat", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest();
            var login = isDouYin ? await DouYinLoginService.ExchangeCodeAsync(request.Credential)
                                 : await WeChatLoginService.ExchangeCodeAsync(request.Credential);
            if (!login.Success) return Results.Unauthorized();
            userId = login.OpenId;
        }
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > 128) return Results.BadRequest();
        var access = await PlayerAccess.FindAsync(userId);
        return access.HasValue ? Results.Ok(access.Value) : Results.StatusCode(503);
    }

    private const string RequestSequenceHeader = "X-Game-Request-Sequence";
    private sealed record Session(PlayerSession Player, HttpSessionSocket Socket)
    {
        public long LastSequence { get; set; }
        public PathString LastRequestPath { get; set; }
        public byte[]? LastRequestHash { get; set; }
        public IResult? LastResponse { get; set; }
    }
    private static readonly ConcurrentDictionary<string, Session> Sessions = new();
    private static readonly HashSet<GameMsgType> Allowed = new() {
        GameMsgType.AddFriend, GameMsgType.DeleteFriend, GameMsgType.GetFriendList, GameMsgType.SendFriendMessage, GameMsgType.SendChannelChatMessage,
        GameMsgType.Login, GameMsgType.Logout, GameMsgType.GetServerList, GameMsgType.GetGongGao,
        GameMsgType.GetEmail, GameMsgType.AddItem, GameMsgType.AddEquip, GameMsgType.DelEquip,
        GameMsgType.GetRank, GameMsgType.UpdateRank, GameMsgType.SetRoleType, GameMsgType.AddUserDataDic,
        GameMsgType.SetAvatar, GameMsgType.GetAllEmailReward, GameMsgType.DeleteAllGetRewardEmail, GameMsgType.GetEmailReward
    };
    public static void Map(WebApplication app)
    {
        app.MapPost("/api/bootstrap/access", BootstrapAccessAsync);
        app.Map("/api/push", async (HttpContext context) => {
            var token = context.Request.Query["token"].ToString();
            if (!context.WebSockets.IsWebSocketRequest || !Sessions.TryGetValue(token, out var session) || !session.Player.IsConnected) {
                context.Response.StatusCode = 401; return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var receive = new byte[128];
            var closed = socket.ReceiveAsync(new ArraySegment<byte>(receive), context.RequestAborted);
            try {
                while (!closed.IsCompleted && session.Player.IsConnected && socket.State == System.Net.WebSockets.WebSocketState.Open) {
                    session.Player.MarkActive();
                    await session.Socket.Gate.WaitAsync(context.RequestAborted);
                    string[] packets;
                    try { packets = session.Socket.Drain(); } finally { session.Socket.Gate.Release(); }
                    foreach (var packet in packets)
                        await socket.SendAsync(new ArraySegment<byte>(Convert.FromBase64String(packet)), System.Net.WebSockets.WebSocketMessageType.Binary, true, context.RequestAborted);
                    await Task.Delay(100, context.RequestAborted);
                }
            } catch (OperationCanceledException) { } catch (System.Net.WebSockets.WebSocketException) { }
            finally { socket.Abort(); try { await closed; } catch { } }
        });
        app.MapPost("/api/session", () => {
            foreach (var entry in Sessions)
                if (!entry.Value.Player.IsConnected) Sessions.TryRemove(entry.Key, out _);
            if (!PlayerSessionManager.Instance.CanAcceptSession) return Results.StatusCode(503);
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var socket = new HttpSessionSocket();
            var player = new PlayerSession(Guid.NewGuid().ToString("N"), socket);
            if (!PlayerSessionManager.Instance.TryAddSession(player.PlayerId, player)) { player.Dispose(); return Results.StatusCode(503); }
            Sessions[token] = new Session(player, socket);
            return Results.Ok(new { token, postReplay = true, serverTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        });
        app.MapPost("/api/messages", async (HttpContext context) => {
            var token = context.Request.Headers["X-Game-Session"].ToString();
            if (!Sessions.TryGetValue(token, out var session) || !session.Player.IsConnected) return Results.Unauthorized();
            if (context.Request.ContentLength is null or > 1048576) return Results.BadRequest();
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            body.Position = 0;
            var requests = new List<Msg>();
            try {
                while (body.Position < body.Length) {
                    var request = Msg.Parser.ParseDelimitedFrom(body);
                    if (requests.Count >= 64 || request.MsgType != ProtobufMsgType.Game ||
                        request.GameMsgType is not (GameMsgType.AddItem or GameMsgType.AddEquip or GameMsgType.DelEquip or GameMsgType.UpdateRank or GameMsgType.AddUserDataDic)) return Results.BadRequest();
                    requests.Add(request);
                }
            } catch { return Results.BadRequest(); }
            return await ProcessMessagesAsync(context, session, body, requests, requiresLogin: true);
        });
        app.MapPost("/api/message", async (HttpContext context) => {
            var token = context.Request.Headers["X-Game-Session"].ToString();
            if (!Sessions.TryGetValue(token, out var session) || !session.Player.IsConnected) return Results.Unauthorized();
            if (context.Request.ContentLength is null or > 1048576) return Results.BadRequest();
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            Msg request;
            try { request = Msg.Parser.ParseFrom(body.GetBuffer(), 0, (int)body.Length); } catch { return Results.BadRequest(); }
            if (request.MsgType != ProtobufMsgType.Game || !Allowed.Contains(request.GameMsgType)) return Results.BadRequest();
            var requiresLogin = request.GameMsgType is not (GameMsgType.Login or GameMsgType.GetServerList or GameMsgType.GetGongGao);
            return await ProcessMessagesAsync(context, session, body, [request], requiresLogin);
        });
    }

    private static async Task<IResult> ProcessMessagesAsync(
        HttpContext context, Session session, MemoryStream body, List<Msg> requests, bool requiresLogin)
    {
        long sequence = 0;
        byte[]? requestHash = null;
        if (context.Request.Headers.TryGetValue(RequestSequenceHeader, out var header))
        {
            if (header.Count != 1 || !long.TryParse(header[0], out sequence) || sequence <= 0)
                return Results.BadRequest();
            requestHash = SHA256.HashData(body.GetBuffer().AsSpan(0, (int)body.Length));
        }

        await session.Socket.Gate.WaitAsync(context.RequestAborted);
        try
        {
            if (!session.Player.IsConnected) return Results.Unauthorized();
            if (sequence > 0 && sequence <= session.LastSequence)
            {
                if (sequence == session.LastSequence && session.LastRequestPath == context.Request.Path &&
                    session.LastRequestHash!.AsSpan().SequenceEqual(requestHash))
                    return session.LastResponse!;
                return Results.Conflict();
            }
            if (requiresLogin && string.IsNullOrEmpty(session.Player.UserId)) return Results.Unauthorized();

            if (sequence > 0)
            {
                // A handler can write before throwing. Reserve the sequence before executing it.
                session.LastSequence = sequence;
                session.LastRequestPath = context.Request.Path;
                session.LastRequestHash = requestHash;
                session.LastResponse = Results.StatusCode(500);
            }
            session.Player.MarkActive();
            foreach (var request in requests)
                await MsgMrg.Received(request, session.Player);
            var response = Results.Ok(new { packets = session.Socket.Drain(), serverTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
            if (sequence > 0) session.LastResponse = response;
            return response;
        }
        finally { session.Socket.Gate.Release(); }
    }
}
