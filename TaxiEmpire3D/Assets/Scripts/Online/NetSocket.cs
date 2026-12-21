using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TaxiEmpire.Online
{
    /// <summary>A text WebSocket that is read from the main thread: the browser's own one in WebGL, .NET's elsewhere.</summary>
    public sealed class NetSocket : IDisposable
    {
        public enum Status { Connecting, Open, Closed }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int TaxiNetOpen(string url);
        [DllImport("__Internal")] private static extern int TaxiNetState(int id);
        [DllImport("__Internal")] private static extern void TaxiNetSend(int id, string text);
        [DllImport("__Internal")] private static extern string TaxiNetReceive(int id);
        [DllImport("__Internal")] private static extern void TaxiNetClose(int id);

        private readonly int id;

        public NetSocket(string url) => id = TaxiNetOpen(url);

        public Status State => TaxiNetState(id) switch { 0 => Status.Connecting, 1 => Status.Open, _ => Status.Closed };

        public void Send(string text) => TaxiNetSend(id, text);

        public bool TryReceive(out string text)
        {
            text = TaxiNetReceive(id);
            return text != null;
        }

        public void Dispose() => TaxiNetClose(id);
#else
        private readonly ClientWebSocket socket = new();
        private readonly CancellationTokenSource stop = new();
        private readonly ConcurrentQueue<string> inbox = new();
        private readonly BlockingCollection<string> outbox = new();
        private volatile Status state = Status.Connecting;

        public NetSocket(string url)
        {
            Task.Run(() => Run(new Uri(url)));
        }

        public Status State => state;

        public void Send(string text)
        {
            if (state == Status.Open) outbox.Add(text);
        }

        public bool TryReceive(out string text) => inbox.TryDequeue(out text);

        private async Task Run(Uri url)
        {
            try
            {
                await socket.ConnectAsync(url, stop.Token);
                state = Status.Open;
                _ = Task.Run(Pump);
                var buffer = new byte[16384];
                // bytes first: a letter of a Cyrillic name may be split between two parts
                var message = new System.IO.MemoryStream();
                while (!stop.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    WebSocketReceiveResult part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), stop.Token);
                    if (part.MessageType == WebSocketMessageType.Close) break;
                    message.Write(buffer, 0, part.Count);
                    if (!part.EndOfMessage) continue;
                    inbox.Enqueue(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length));
                    message.SetLength(0);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
            finally
            {
                state = Status.Closed;
            }
        }

        private async Task Pump()
        {
            try
            {
                foreach (string text in outbox.GetConsumingEnumerable(stop.Token))
                    await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, stop.Token);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
                state = Status.Closed;
            }
        }

        public void Dispose()
        {
            state = Status.Closed;
            stop.Cancel();
            try
            {
                if (socket.State == WebSocketState.Open)
                    socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
            }
            catch (Exception e) when (e is WebSocketException or ObjectDisposedException or InvalidOperationException) { }
        }
#endif
    }
}
