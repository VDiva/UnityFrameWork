using System.Net.WebSockets;
namespace WebSocketDemo;
// Compatibility adapter for existing account handlers; no socket or receive loop is opened.
public sealed class HttpSessionSocket : WebSocket
{
    public readonly List<string> Packets = new();
    public string[] Drain() { lock (Packets) { var result = Packets.ToArray(); Packets.Clear(); return result; } }
    public void Queue(byte[] data) { lock (Packets) Packets.Add(Convert.ToBase64String(data)); }
    public readonly SemaphoreSlim Gate = new(1, 1);
    private WebSocketState state = WebSocketState.Open;
    public override WebSocketState State => state;
    public override WebSocketCloseStatus? CloseStatus => null;
    public override string? CloseStatusDescription => null;
    public override string? SubProtocol => null;
    public override void Abort() => state = WebSocketState.Aborted;
    public override void Dispose() => state = WebSocketState.Closed;
    public override Task CloseAsync(WebSocketCloseStatus status, string? description, CancellationToken token) { state = WebSocketState.Closed; return Task.CompletedTask; }
    public override Task CloseOutputAsync(WebSocketCloseStatus status, string? description, CancellationToken token) => CloseAsync(status, description, token);
    public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken token) => throw new NotSupportedException();
    public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType type, bool end, CancellationToken token) { if (type == WebSocketMessageType.Binary) Queue(buffer.ToArray()); return Task.CompletedTask; }
}
