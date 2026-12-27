using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace IntoTheAbyss.Net
{
    /// <summary>Outbound relay sockets. The server pairs each guest with one new host socket.
    /// After the short setup exchange, each pair carries the same frames as a LAN game.</summary>
    internal sealed class RoomRelay : IDisposable
    {
        readonly string host;
        readonly int port;
        readonly ConcurrentQueue<NetEvent> events;
        readonly object gate = new object();
        volatile bool stopped;
        TcpClient control;
        public volatile string Room;
        public volatile string Error;

        public RoomRelay(string address, ConcurrentQueue<NetEvent> queue)
        {
            if (!Uri.TryCreate("tcp://" + address.Trim(), UriKind.Absolute, out var uri)
                || uri.Host.Length == 0 || uri.UserInfo.Length > 0 || uri.AbsolutePath != "/"
                || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.Port == 0)
                throw new ArgumentException("Enter a relay hostname and optional port.");
            host = uri.DnsSafeHost;
            port = uri.Port < 0 ? 7780 : uri.Port;
            events = queue;
        }

        public void Start(string code)
        {
            new Thread(() => {
                try
                {
                    if (code == null) Listen();
                    else Pair("JOIN " + code);
                }
                catch (Exception e) { if (!stopped) Error = "Relay connection failed. " + e.Message; }
            }) { IsBackground = true, Name = "Room relay" }.Start();
        }

        Stream Connect(TcpClient client)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = client.SendTimeout = 16000;
            var ar = client.BeginConnect(host, port, null, null);
            using (var wait = ar.AsyncWaitHandle)
            {
                if (!wait.WaitOne(8000)) throw new TimeoutException("Server did not answer.");
                client.EndConnect(ar);
            }
            if (stopped) throw new OperationCanceledException();
            var raw = client.GetStream();
            // An IP address means a relay without a certificate (plain mode); a hostname means TLS.
            if (IPAddress.TryParse(host, out _)) return raw;
            var tls = new SslStream(raw, false);
            tls.AuthenticateAsClient(host);
            return tls;
        }

        static void Send(Stream stream, string message)
        {
            var bytes = Encoding.ASCII.GetBytes(message + "\n");
            stream.Write(bytes, 0, bytes.Length);
        }

        static string Read(Stream stream)
        {
            var sb = new StringBuilder();
            while (sb.Length < 96)
            {
                int c = stream.ReadByte();
                if (c == 10) return sb.ToString();
                if (c < 32 || c > 126) break;
                sb.Append((char)c);
            }
            throw new IOException("Relay closed the connection.");
        }

        void Listen()
        {
            using (var tcp = new TcpClient())
            {
                lock (gate) { if (stopped) return; control = tcp; }
                using var stream = Connect(tcp);
                Send(stream, "HOST");
                string reply = Read(stream);
                if (!reply.StartsWith("ROOM ") || reply.Length != 15) throw new IOException("Could not create room.");
                Room = reply.Substring(5);
                using var ping = new Timer(_ => {
                    try { Send(stream, "PING"); } catch { tcp.Close(); }
                }, null, 5000, 5000);
                while (!stopped)
                {
                    var line = Read(stream);
                    if (line == "PONG") continue;
                    if (line.Length != 45 || !line.StartsWith("LINK ")) throw new IOException("Invalid room response.");
                    ThreadPool.QueueUserWorkItem(_ => {
                        try { Pair(line); }
                        catch (Exception) { /* A guest left before pairing. The next invitation remains usable. */ }
                    });
                }
            }
        }

        void Pair(string request)
        {
            var tcp = new TcpClient();
            try
            {
                var stream = Connect(tcp);
                Send(stream, request);
                var result = Read(stream);
                if (result != "OK")
                    throw new IOException(result == "Room full" ? "Room full." : "Check the room code and relay address.");
                stream.ReadTimeout = 65000;
                lock (gate)
                {
                    if (stopped) { tcp.Close(); return; }
                    new NetConnection(tcp,events,stream);
                }
            }
            catch { tcp.Close(); throw; }
        }

        public void Dispose()
        {
            lock (gate) { stopped = true; control?.Close(); }
        }
    }
}
