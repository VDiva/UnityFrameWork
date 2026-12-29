using System.Collections.Concurrent;
using GameData;
using Google.Protobuf;

namespace WebSocketDemo;

/// <summary>服务端权威的房间共享整数。客户端只能提交增量，最终值由服务端原子计算并广播。</summary>
public sealed class RoomSharedValueManager
{
    private const int MaxKeyLength = 64;
    private const int MaxKeysPerRoom = 128;
    private const long MaxDelta = 1_000_000_000;
    private const long MaxStoredValue = 1_000_000_000_000_000;
    private readonly ConcurrentDictionary<RoomKey, ConcurrentDictionary<string, State>> _rooms = new();

    public static RoomSharedValueManager Instance { get; } = new();

    private readonly record struct RoomKey(string ServerId, uint RoomId);
    private readonly record struct State(long Value, ulong Version);

    private static bool CanInsertKey(ConcurrentDictionary<string, State> roomStates, string key)
    {
        return roomStates.ContainsKey(key) || roomStates.Count < MaxKeysPerRoom;
    }

    private static long AddSaturated(long current, long delta)
    {
        try { return Math.Clamp(checked(current + delta), -MaxStoredValue, MaxStoredValue); }
        catch (OverflowException) { return delta > 0 ? MaxStoredValue : -MaxStoredValue; }
    }

    public async Task AddAsync(PlayerSession sender, RoomSharedValueData? request)
    {
        if (request == null || sender.NetworkRoomId == 0 || string.IsNullOrWhiteSpace(sender.UserId))
            return;

        string key = request.Key.Trim();
        if (key.Length == 0 || key.Length > MaxKeyLength || request.Delta == 0 ||
            request.Delta < -MaxDelta || request.Delta > MaxDelta)
            return;

        if (IsBattleTimer(key) && !NetworkRoomManager.Instance.IsHost(sender)) return;

        string serverId = ServerScope.Normalize(sender.ServerId);
        uint roomId = sender.NetworkRoomId;
        var roomStates = _rooms.GetOrAdd(new RoomKey(serverId, roomId), _ => new ConcurrentDictionary<string, State>(StringComparer.Ordinal));
        if (!CanInsertKey(roomStates, key)) return;
        State updated = roomStates.AddOrUpdate(
            key,
            _ => new State(BoundTimer(key, request.Delta), 1),
            (_, old) => new State(BoundTimer(key, AddSaturated(old.Value, request.Delta)), unchecked(old.Version + 1)));

        await BroadcastAsync(serverId, roomId, key, updated);
    }

    public async Task SetAsync(PlayerSession sender, RoomSharedValueData? request)
    {
        if (request == null || sender.NetworkRoomId == 0 || string.IsNullOrWhiteSpace(sender.UserId))
            return;

        string key = request.Key.Trim();
        if (key.Length == 0 || key.Length > MaxKeyLength ||
            request.Value < -MaxDelta || request.Value > MaxDelta)
            return;

        if (IsBattleTimer(key) && (!NetworkRoomManager.Instance.IsHost(sender) ||
            request.Value < 0)) return;

        string serverId = ServerScope.Normalize(sender.ServerId);
        uint roomId = sender.NetworkRoomId;
        var roomStates = _rooms.GetOrAdd(new RoomKey(serverId, roomId), _ => new ConcurrentDictionary<string, State>(StringComparer.Ordinal));
        if (!CanInsertKey(roomStates, key)) return;
        State updated = roomStates.AddOrUpdate(
            key,
            _ => new State(request.Value, 1),
            (_, old) => new State(request.Value, unchecked(old.Version + 1)));

        await BroadcastAsync(serverId, roomId, key, updated);
    }

    public async Task SendSnapshotAsync(PlayerSession receiver)
    {
        if (receiver.NetworkRoomId == 0) return;
        string serverId = ServerScope.Normalize(receiver.ServerId);
        uint roomId = receiver.NetworkRoomId;

        if (!_rooms.TryGetValue(new RoomKey(serverId, roomId), out var roomStates))
            return;

        foreach ((string key, State state) in roomStates)
        {
            await receiver.SendBinaryAsync(CreateUpdate(key, state).ToByteArray());
        }
    }

    /// <summary>房间成员可以把当前房间已经存在的全部共享值重置为零。</summary>
    public async Task ResetAllAsync(PlayerSession sender)
    {
        if (sender.NetworkRoomId == 0 || string.IsNullOrWhiteSpace(sender.UserId))
            return;

        string serverId = ServerScope.Normalize(sender.ServerId);
        uint roomId = sender.NetworkRoomId;
        var updates = new List<(string Key, State State)>();

        if (_rooms.TryGetValue(new RoomKey(serverId, roomId), out var roomStates))
        {
            foreach (var entry in roomStates)
            {
                if (roomStates.TryRemove(entry.Key, out State old))
                    updates.Add((entry.Key, new State(0, checked(old.Version + 1))));
            }
        }

        foreach ((string key, State state) in updates)
            await BroadcastAsync(serverId, roomId, key, state);

        await PlayerSessionManager.Instance.BroadcastBinaryAsync(new Msg
        {
            MsgType = ProtobufMsgType.Server,
            ServerMsgType = ServerMsgType.RoomSharedValuesReset
        }.ToByteArray(), null, roomId, serverId);
    }

    public void RemoveRoom(string? serverId, uint roomId)
    {
        string normalizedServerId = ServerScope.Normalize(serverId);
        _rooms.TryRemove(new RoomKey(normalizedServerId, roomId), out _);
    }

    private static bool IsBattleTimer(string key) => key is "LevelTime" or "BattleElapsedTime";
    private static long BoundTimer(string key, long value) => IsBattleTimer(key)
        ? Math.Max(value, 0) : value;

    private static Task BroadcastAsync(string serverId, uint roomId, string key, State state)
    {
        return PlayerSessionManager.Instance.BroadcastBinaryAsync(
            CreateUpdate(key, state).ToByteArray(), null, roomId, serverId);
    }

    private static Msg CreateUpdate(string key, State state)
    {
        return new Msg
        {
            MsgType = ProtobufMsgType.Server,
            ServerMsgType = ServerMsgType.RoomSharedValueUpdate,
            RoomSharedValue = new RoomSharedValueData
            {
                Key = key,
                Value = state.Value,
                Version = state.Version
            }
        };
    }
}
