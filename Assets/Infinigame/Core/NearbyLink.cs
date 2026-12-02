using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Infinigame.Core
{
    // The order of TCP frames is also the order of snapshots and expedition events.
    public sealed class NearbyLink : IDisposable
    {
        public const int DefaultPort = 42371, Places = 4;
        const int MaxFrame = 2 * 1024 * 1024;
        sealed class Peer : IDisposable
        {
            public TcpClient client;
            public readonly byte[] header = new byte[4];
            public byte[] body;
            public int read, written, queued;
            public readonly Queue<byte[]> output = new Queue<byte[]>();
            public void Dispose() => client.Close();
        }

        readonly Peer[] peers = new Peer[Places];
        TcpListener listener;
        TcpClient connecting;
        Task connection;
        DateTime deadline;
        public int Seat { get; private set; } = -1;
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public int Count
        {
            get
            {
                int count = 0;
                foreach (var peer in peers) if (peer != null) count++;
                return count;
            }
        }
        public bool Hosting => listener != null;
        public bool Connected => Seat >= 0;
        public string Error { get; private set; }
        public event Action<int, string> Message;
        public event Action<int> Accepted, Left;
        public void Open(int port = DefaultPort)
        {
            Dispose();
            listener = new TcpListener(IPAddress.Any, port);
            try { listener.Start(8); Seat = 0; }
            catch { Dispose(); throw; }
        }
        public void Join(string address, int port = DefaultPort)
        {
            Dispose();
            connecting = new TcpClient(AddressFamily.InterNetwork);
            deadline = DateTime.UtcNow.AddSeconds(8);
            connection = connecting.ConnectAsync(address, port);
        }
        public void Send(int seat, string text)
        {
            var peer = peers[seat];
            if (peer == null) return;
            byte[] payload = Encoding.UTF8.GetBytes(text);
            if (payload.Length == 0 || payload.Length > MaxFrame || peer.queued + payload.Length > 2 * MaxFrame)
            { Drop(seat, "Connection is too slow"); return; }
            int length = payload.Length;
            var frame = new byte[length + 4];
            frame[0] = (byte)(length >> 24); frame[1] = (byte)(length >> 16);
            frame[2] = (byte)(length >> 8); frame[3] = (byte)length;
            Buffer.BlockCopy(payload, 0, frame, 4, length);
            peer.output.Enqueue(frame); peer.queued += frame.Length;
        }
        public void Poll()
        {
            if (connection != null && (connection.IsCompleted || DateTime.UtcNow > deadline))
            {
                if (!connection.IsCompleted || connection.IsFaulted || !connecting.Connected)
                {
                    _ = connection.Exception;
                    Dispose(); Error = "Could not reach host. Check the local address and network permission."; return;
                }
                peers[0] = Attach(connecting); connecting = null; connection = null;
            }
            for (int n = 0; listener != null && n < Places && listener.Pending(); n++)
            {
                var client = listener.AcceptTcpClient();
                int seat = Array.FindIndex(peers, 1, p => p == null);
                // The first byte is the seat assignment; zero means the lobby is full.
                try { client.GetStream().WriteByte((byte)Math.Max(0, seat)); }
                catch (IOException) { client.Close(); continue; }
                if (seat < 0) client.Close();
                else { peers[seat] = Attach(client); Accepted?.Invoke(seat); }
            }
            for (int i = 0; i < peers.Length; i++)
            {
                var peer = peers[i];
                if (peer == null) continue;
                var socket = peer.client.Client;
                try
                {
                    if (socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0)
                    { Drop(i, "Host disconnected"); continue; }
                    if (i == 0 && Seat < 0)
                    {
                        if (socket.Available == 0)
                        {
                            if (DateTime.UtcNow > deadline) Drop(i, "Host did not answer");
                            continue;
                        }
                        socket.Receive(peer.header, 1, SocketFlags.None);
                        if (peer.header[0] < 1 || peer.header[0] >= Places) { Drop(i, "Expedition is full"); continue; }
                        Seat = peer.header[0];
                    }
                    for (int n = 0; n < 64 && peers[i] == peer && socket.Available > 0; n++)
                    {
                        byte[] target = peer.body ?? peer.header;
                        peer.read += socket.Receive(target, peer.read, Math.Min(socket.Available, target.Length - peer.read), SocketFlags.None);
                        if (peer.read != target.Length) continue;
                        peer.read = 0;
                        if (peer.body == null)
                        {
                            int length = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(peer.header, 0));
                            if (length <= 0 || length > MaxFrame) { Drop(i, "Incompatible expedition message"); break; }
                            peer.body = new byte[length];
                        }
                        else
                        {
                            var message = Encoding.UTF8.GetString(peer.body);
                            peer.body = null;
                            Message?.Invoke(i, message);
                        }
                    }
                    for (int n = 0; n < 32 && peers[i] == peer && peer.output.Count > 0 && socket.Poll(0, SelectMode.SelectWrite); n++)
                    {
                        var frame = peer.output.Peek();
                        peer.written += socket.Send(frame, peer.written, Math.Min(16384, frame.Length - peer.written), SocketFlags.None);
                        if (peer.written < frame.Length) continue;
                        peer.written = 0; peer.queued -= frame.Length; peer.output.Dequeue();
                    }
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock) { }
                catch (SocketException) { Drop(i, "Connection lost"); }
                catch (ObjectDisposedException) { Drop(i, "Connection closed"); }
            }
        }
        static Peer Attach(TcpClient client)
        {
            client.NoDelay = true;
            client.Client.Blocking = false;
            return new Peer { client = client };
        }
        public void Drop(int i, string reason)
        {
            if (peers[i] == null) return;
            peers[i].Dispose(); peers[i] = null;
            if (i == 0) { Error = reason; Seat = -1; }
            Left?.Invoke(i);
        }
        public void Dispose()
        {
            connecting?.Close(); connecting = null; connection = null;
            listener?.Stop(); listener = null;
            for (int i = 0; i < peers.Length; i++) { peers[i]?.Dispose(); peers[i] = null; }
            Seat = -1; Error = null;
        }
    }
}
