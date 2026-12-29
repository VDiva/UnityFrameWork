#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine.Networking;

namespace YooAsset
{
    /// <summary>Main-thread FIFO shared by all YooAsset WebGL HTTP requests.</summary>
    public static class WebGLRequestQueue
    {
        public static int MaxConcurrency = 4;
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int Framework_IsWeChatRuntime();
        private static bool? _isWeChat;
        private static bool IsWeChat => (_isWeChat ?? (_isWeChat = Framework_IsWeChatRuntime() != 0)).Value;
        private static readonly LinkedList<Ticket> Pending = new LinkedList<Ticket>();
        private static int _active;

        internal sealed class Ticket : IDisposable
        {
            private readonly UnityWebRequest _request;
            private LinkedListNode<Ticket> _node;
            private bool _activeSlot;
            private bool _disposed;
            private Exception _startException;
            internal UnityEngine.Networking.UnityWebRequestAsyncOperation Operation { get; private set; }
            internal double StartTime { get; private set; }
            internal Ticket(UnityWebRequest request)
            {
                _request = request;
                _node = Pending.AddLast(this);
            }
            internal bool TryStart()
            {
                if (_disposed) return false;
                if (_startException != null)
                {
                    var ex = _startException;
                    _startException = null;
                    throw ex;
                }
                if (Operation != null) return true;
                PumpPending();
                if (_startException != null)
                {
                    var ex = _startException;
                    _startException = null;
                    throw ex;
                }
                return Operation != null;
            }
            private void StartImmediate()
            {
                if (_disposed || Operation != null) return;
                if (_node != null)
                {
                    Pending.Remove(_node);
                    _node = null;
                }
                _active++;
                _activeSlot = true;
                StartTime = TimeUtility.RealtimeSinceStartup;
                try
                {
                    Operation = _request.SendWebRequest();
                    Operation.completed += _ => ReleaseSlot();
                    if (Operation.isDone) ReleaseSlot();
                }
                catch (Exception ex)
                {
                    _startException = ex;
                    ReleaseSlot();
                }
            }
            private static void PumpPending()
            {
                int limit = Math.Max(1, MaxConcurrency);
                while (Pending.First != null)
                {
                    if (IsWeChat && _active >= limit)
                        break;
                    var next = Pending.First.Value;
                    Pending.RemoveFirst();
                    next._node = null;
                    if (next._disposed)
                        continue;
                    next.StartImmediate();
                }
            }
            private void ReleaseSlot()
            {
                if (!_activeSlot) return;
                _activeSlot = false;
                if (_active > 0) _active--;
                PumpPending();
            }
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_node != null) { Pending.Remove(_node); _node = null; }
                // The owner disposes the UnityWebRequest before releasing an active ticket.
                ReleaseSlot();
                PumpPending();
            }
        }
        internal static Ticket Enqueue(UnityWebRequest request) => new Ticket(request);
    }
}
#endif
