using System.Collections.Concurrent;
using GameData;
using Google.Protobuf;

namespace WebSocketDemo;

/// <summary>保存和转发通用同步变量；变量内容对服务端保持不透明。</summary>
public sealed class NetworkSyncVarManager
{
    private const int MaxValueBytes = 64 * 1024;
    public const int MaxFieldsPerObject = 256;
    public const int MaxObjectBytes = 256 * 1024;
    private sealed class ObjectStates
    {
        public readonly object Gate = new();
        public readonly Dictionary<SyncKey, SyncState> Values = new();
        public int Bytes;
        public SyncState[] Snapshot() { lock (Gate) return Values.Values.ToArray(); }
    }
    private readonly ConcurrentDictionary<uint, ObjectStates> _statesByObject = new();
    public static NetworkSyncVarManager Instance { get; } = new();

    private readonly record struct SyncKey(uint BehaviourId, uint FieldId);
    private readonly record struct SyncState(uint RoomId, NetworkSyncVarData Data, int Bytes);

    public async Task RelayAsync(PlayerSession sender, NetworkSyncVarData? input)
    {
        if (input == null || input.ObjectId == 0 || input.Value.Length > MaxValueBytes || sender.NetworkRoomId == 0)
            return;

        uint roomId;
        if (input.ObjectId == sender.NetworkObjectId)
            roomId = sender.NetworkRoomId;
        else
        {
            if (!NetworkRoomObjectManager.Instance.CanSync(sender, input.ObjectId)) return;
            roomId = sender.NetworkRoomId;
        }

        var key = new SyncKey(input.BehaviourId, input.FieldId);
        ObjectStates objectStates = _statesByObject.GetOrAdd(input.ObjectId, _ => new ObjectStates());
        NetworkSyncVarData state;
        lock (objectStates.Gate)
        {
            bool exists = objectStates.Values.TryGetValue(key, out var current);
            if (exists && input.Sequence <= current.Data.Sequence) return;
            if (!exists && objectStates.Values.Count >= MaxFieldsPerObject) return;
            int bytes = input.CalculateSize();
            int nextBytes = objectStates.Bytes - (exists ? current.Bytes : 0) + bytes;
            if (nextBytes > MaxObjectBytes) return;
            state = input.Clone();
            objectStates.Values[key] = new SyncState(roomId, state, bytes);
            objectStates.Bytes = nextBytes;
        }
        if (!PlayerSessionManager.Instance.HasRoomObserver(roomId, sender.PlayerId)) return;
        await PlayerSessionManager.Instance.BroadcastBinaryAsync(new Msg
        {
            MsgType = ProtobufMsgType.Server,
            ServerMsgType = ServerMsgType.NetworkSyncVarUpdate,
            NetworkSyncVar = state
        }.ToByteArray(), sender.PlayerId, roomId);
    }

    public async Task RelayBatchAsync(PlayerSession sender, Google.Protobuf.Collections.RepeatedField<NetworkSyncVarData> inputs)
    {
        if (inputs == null || inputs.Count == 0 || inputs.Count > MaxFieldsPerObject || sender.NetworkRoomId == 0)
            return;

        uint roomId = sender.NetworkRoomId;
        List<NetworkSyncVarData>? accepted = null;
        uint checkedObjectId = 0;
        bool checkedObjectAllowed = false;

        for (int i = 0; i < inputs.Count; i++)
        {
            NetworkSyncVarData? input = inputs[i];
            if (input == null || input.ObjectId == 0 || input.Value.Length > MaxValueBytes)
                continue;

            if (input.ObjectId != sender.NetworkObjectId)
            {
                if (input.ObjectId != checkedObjectId)
                {
                    checkedObjectId = input.ObjectId;
                    checkedObjectAllowed = NetworkRoomObjectManager.Instance.CanSync(sender, input.ObjectId);
                }
                if (!checkedObjectAllowed)
                    continue;
            }

            var key = new SyncKey(input.BehaviourId, input.FieldId);
            ObjectStates objectStates = _statesByObject.GetOrAdd(input.ObjectId, _ => new ObjectStates());
            NetworkSyncVarData? storedState = null;
            lock (objectStates.Gate)
            {
                bool exists = objectStates.Values.TryGetValue(key, out var current);
                if ((!exists || input.Sequence > current.Data.Sequence) &&
                    (exists || objectStates.Values.Count < MaxFieldsPerObject))
                {
                    int bytes = input.CalculateSize();
                    int nextBytes = objectStates.Bytes - (exists ? current.Bytes : 0) + bytes;
                    if (nextBytes <= MaxObjectBytes)
                    {
                        storedState = input.Clone();
                        objectStates.Values[key] = new SyncState(roomId, storedState, bytes);
                        objectStates.Bytes = nextBytes;
                    }
                }
            }

            if (storedState != null)
            {
                accepted ??= new List<NetworkSyncVarData>(inputs.Count);
                accepted.Add(storedState);
            }
        }

        if (accepted == null || accepted.Count == 0 ||
            !PlayerSessionManager.Instance.HasRoomObserver(roomId, sender.PlayerId))
            return;

        var outbound = new Msg
        {
            MsgType = ProtobufMsgType.Server,
            ServerMsgType = ServerMsgType.NetworkSyncVarUpdate
        };
        if (accepted.Count == 1)
            outbound.NetworkSyncVar = accepted[0];
        else
            outbound.NetworkSyncVars.AddRange(accepted);

        await PlayerSessionManager.Instance.BroadcastBinaryAsync(
            outbound.ToByteArray(), sender.PlayerId, roomId);
    }

    public async Task SendObjectStateAsync(PlayerSession receiver, uint objectId)
    {
        if (!_statesByObject.TryGetValue(objectId, out var objectStates)) return;
        uint roomId = receiver.NetworkRoomId;
        uint epoch = NetworkRoomManager.Instance.GetSceneEpoch(roomId);
        var packet = NewStateBatch();
        int estimatedBytes = 8;
        async Task<bool> Flush()
        {
            await receiver.WaitForSnapshotSendCapacityAsync();
            if (!receiver.IsConnected || receiver.NetworkRoomId != roomId ||
                NetworkRoomManager.Instance.GetSceneEpoch(roomId) != epoch) return false;
            await receiver.SendBinaryAsync(packet.ToByteArray());
            return true;
        }
        foreach (SyncState state in objectStates.Snapshot())
        {
            if (state.RoomId != roomId) continue;
            int bytes = state.Bytes + 8;
            if (estimatedBytes + bytes > 48 * 1024 && packet.NetworkSyncVars.Count > 0)
            {
                if (!await Flush()) return;
                packet = NewStateBatch();
                estimatedBytes = 8;
            }
            // 缓存持有私有克隆，发送快照只读引用即可，不再复制每个字段。
            packet.NetworkSyncVars.Add(state.Data);
            estimatedBytes += bytes;
        }
        if (packet.NetworkSyncVars.Count > 0) await Flush();
    }

    private static Msg NewStateBatch() => new() { MsgType = ProtobufMsgType.Server,
        ServerMsgType = ServerMsgType.NetworkObjectStateBatch };

    public void AppendObjectStates(uint roomId, uint objectId, List<NetworkSyncVarData> destination)
    {
        if (!_statesByObject.TryGetValue(objectId, out var objectStates)) return;
        foreach (SyncState state in objectStates.Snapshot())
            if (state.RoomId == roomId)
                destination.Add(state.Data.Clone());
    }

    public void RemoveObject(uint objectId)
    {
        _statesByObject.TryRemove(objectId, out _);
    }
}
