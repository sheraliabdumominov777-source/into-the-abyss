using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace IntoTheAbyss.Net
{
    /// <summary>Something that happened on a network thread, handed to the main thread through a queue.</summary>
    public struct NetEvent
    {
        public enum Kind { Data, Connected, Disconnected, ConnectFailed }
        public Kind kind;
        public NetConnection conn;
        public byte[] data;
        public string reason;
    }

    /// <summary>
    /// One TCP connection (host side: one per client; client side: the one to the host).
    /// A reader thread splits the stream into messages, a writer thread sends the outbox, so the game never
    /// waits on the network. Plain System.Net, no packages, like the course's Sharp Shooter multiplayer.
    /// </summary>
    public sealed class NetConnection
    {
        public byte PlayerId = 255;
        public readonly string Address;
        readonly TcpClient tcp;
        readonly System.IO.Stream stream;
        readonly BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>(), 512);
        readonly ConcurrentQueue<NetEvent> inbox;
        int closed;
        public bool Closed => closed != 0;
        /// <summary>Main-thread time of the last message from the other side (for the timeout).</summary>
        public float LastHeard;
        public float Rtt;

        public NetConnection(TcpClient client, ConcurrentQueue<NetEvent> inbox, System.IO.Stream channel = null)
        {
            tcp = client;
            tcp.NoDelay = true;
            stream = channel ?? tcp.GetStream();
            this.inbox = inbox;
            try { Address = ((IPEndPoint)tcp.Client.RemoteEndPoint).Address.ToString(); } catch { Address = "?"; }
            // Deliver connection state before the first handshake frame, even on loopback.
            inbox.Enqueue(new NetEvent { kind = NetEvent.Kind.Connected, conn = this });
            new Thread(ReadLoop) { IsBackground = true, Name = "Net read " + Address }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "Net write " + Address }.Start();
        }

        public void Send(byte[] framed)
        {
            if (Closed) return;
            try { if (!outbox.TryAdd(framed)) Close("connection too slow"); } catch (InvalidOperationException) { }
        }

        void ReadLoop()
        {
            var head = new byte[4];
            try
            {
                while (!Closed)
                {
                    ReadExact(head, 4);
                    int len = head[0] | head[1] << 8 | head[2] << 16 | head[3] << 24;
                    if (len <= 0 || len > (1 << 22)) throw new Exception("bad message length " + len);
                    var buf = new byte[len];
                    ReadExact(buf, len);
                    inbox.Enqueue(new NetEvent { kind = NetEvent.Kind.Data, conn = this, data = buf });
                }
            }
            catch (Exception e) { Close(Closed ? null : "connection lost (" + e.GetType().Name + ")"); }
        }

        void ReadExact(byte[] buf, int n)
        {
            int got = 0;
            while (got < n)
            {
                int r = stream.Read(buf, got, n - got);
                if (r <= 0) throw new Exception("closed by the other side");
                got += r;
            }
        }

        void WriteLoop()
        {
            try
            {
                foreach (var b in outbox.GetConsumingEnumerable())
                    stream.Write(b, 0, b.Length);
            }
            catch (Exception e) { Close("send failed (" + e.GetType().Name + ")"); }
        }

        /// <summary>Close the connection. A Disconnected event is queued once (reason null = we closed it ourselves on purpose).</summary>
        public void Close(string reason)
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            try { outbox.CompleteAdding(); } catch { }
            // let the writer flush a last message (Bye) before the socket goes
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(150);
                try { tcp.Close(); } catch { }
            });
            inbox.Enqueue(new NetEvent { kind = NetEvent.Kind.Disconnected, conn = this, reason = reason });
        }
    }

    /// <summary>Accepts TCP clients on the host.</summary>
    public sealed class NetListener
    {
        readonly TcpListener listener;
        readonly ConcurrentQueue<NetEvent> inbox;
        volatile bool running = true;

        public NetListener(IPAddress bind, int port, ConcurrentQueue<NetEvent> inbox)
        {
            this.inbox = inbox;
            listener = new TcpListener(bind, port);
            listener.Start();
            new Thread(AcceptLoop) { IsBackground = true, Name = "Net accept" }.Start();
        }

        void AcceptLoop()
        {
            while (running)
            {
                try
                {
                    var c = listener.AcceptTcpClient();
                    if (!running) { c.Close(); break; }
                    new NetConnection(c, inbox);
                }
                catch (Exception) { if (!running) break; Thread.Sleep(50); }
            }
        }

        public void Stop()
        {
            running = false;
            try { listener.Stop(); } catch { }
        }
    }

    /// <summary>Client side: connect to a host in the background (with a timeout).</summary>
    public static class NetConnector
    {
        public static void Connect(string host, int port, int timeoutMs, ConcurrentQueue<NetEvent> inbox)
        {
            new Thread(() =>
            {
                var c = new TcpClient();
                try
                {
                    var ar = c.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) throw new TimeoutException("no answer");
                    c.EndConnect(ar);
                    new NetConnection(c, inbox);
                }
                catch (Exception e)
                {
                    try { c.Close(); } catch { }
                    string why = e is TimeoutException ? "no answer" : e is SocketException se ? se.SocketErrorCode.ToString() : e.Message;
                    inbox.Enqueue(new NetEvent { kind = NetEvent.Kind.ConnectFailed, reason = why });
                }
            }) { IsBackground = true, Name = "Net connect" }.Start();
        }
    }

    /// <summary>
    /// LAN game search over UDP broadcast. The host answers "ITA_FIND" with "ITA_HOST|name|players|max|port|version";
    /// clients broadcast the question every second and list who answers.
    /// </summary>
    public sealed class LanDiscovery
    {
        const string Ask = "ITA_FIND", Answer = "ITA_HOST";
        UdpClient udp;
        volatile bool running;
        /// <summary>Host: the text after "ITA_HOST|" (set from the main thread).</summary>
        public volatile string hostInfo = "";

        public struct Found { public string address, name; public int players, max, port; public string version; public DateTime seen; }
        readonly ConcurrentDictionary<string, Found> found = new ConcurrentDictionary<string, Found>();

        // -------------------------------------------------------------- host
        public bool StartResponder(int port)
        {
            try
            {
                udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                running = true;
                new Thread(() =>
                {
                    while (running)
                    {
                        try
                        {
                            var ep = new IPEndPoint(IPAddress.Any, 0);
                            var data = udp.Receive(ref ep);
                            if (Encoding.UTF8.GetString(data) == Ask)
                            {
                                var reply = Encoding.UTF8.GetBytes(Answer + "|" + hostInfo);
                                udp.Send(reply, reply.Length, ep);
                            }
                        }
                        catch (Exception) { if (!running) break; }
                    }
                }) { IsBackground = true, Name = "LAN responder" }.Start();
                return true;
            }
            catch (Exception) { Stop(); return false; }
        }

        // -------------------------------------------------------------- client
        public void StartBrowser()
        {
            try
            {
                udp = new UdpClient(0) { EnableBroadcast = true };
                running = true;
                new Thread(() =>
                {
                    while (running)
                    {
                        try
                        {
                            var ep = new IPEndPoint(IPAddress.Any, 0);
                            var data = udp.Receive(ref ep);
                            var parts = Encoding.UTF8.GetString(data).Split('|');
                            if (parts.Length < 6 || parts[0] != Answer) continue;
                            string addr = ep.Address.ToString();
                            found[addr] = new Found
                            {
                                address = addr, name = parts[1], players = int.Parse(parts[2]), max = int.Parse(parts[3]),
                                port = int.Parse(parts[4]), version = parts[5], seen = DateTime.UtcNow
                            };
                        }
                        catch (Exception) { if (!running) break; }
                    }
                }) { IsBackground = true, Name = "LAN browser" }.Start();
            }
            catch (Exception) { Stop(); }
        }

        /// <summary>Ask the LAN (and this PC) who is hosting.</summary>
        public void Search(int port)
        {
            if (udp == null) return;
            var q = Encoding.UTF8.GetBytes(Ask);
            try { udp.Send(q, q.Length, new IPEndPoint(IPAddress.Broadcast, port)); } catch { }
            try { udp.Send(q, q.Length, new IPEndPoint(IPAddress.Loopback, port)); } catch { }
        }

        public List<Found> Games()
        {
            var list = new List<Found>();
            foreach (var kv in found)
                if ((DateTime.UtcNow - kv.Value.seen).TotalSeconds < 4) list.Add(kv.Value);
            list.Sort((a, b) => string.CompareOrdinal(a.address, b.address));
            // the same PC answers on loopback and on its LAN address: show it once
            if (list.Count > 1)
            {
                var local = NetUtil.LocalAddresses();
                bool hasLan = list.Exists(g => local.Contains(g.address));
                if (hasLan) list.RemoveAll(g => g.address == "127.0.0.1");
            }
            return list;
        }

        public void Stop()
        {
            running = false;
            try { udp?.Close(); } catch { }
            udp = null;
            found.Clear();
        }
    }

    public static class NetUtil
    {
        /// <summary>This PC's IPv4 addresses on the local network (shown in the lobby so friends can join by IP).</summary>
        public static List<string> LocalAddresses()
        {
            var list = new List<string>();
            try
            {
                foreach (var ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip)) list.Add(ip.ToString());
            }
            catch { }
            return list;
        }
    }
}
