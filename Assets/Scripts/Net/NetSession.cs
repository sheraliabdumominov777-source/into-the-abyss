using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IntoTheAbyss.Net
{
    public enum NetMode { Offline, Solo, Host, Client }

    /// <summary>One diver in the session (the host keeps the real list and sends it to everyone).</summary>
    public class NetPlayer
    {
        public byte id;
        public string name;
        public byte variant;          // diver colour (DiverAppearance palette)
        public bool ready;
        public bool isHost;
        public NetConnection conn;    // host side only (null for the host itself)
        public bool inGame;           // host side: the client has loaded the game scene
        // match stats (host is the authority, sent with Score)
        public int kills, deaths;
        public float bounty;
    }

    /// <summary>
    /// The network session. Lives across scenes (main menu, game). Hosting opens TCP port 7777 for up to 3 friends
    /// and answers LAN searches on UDP 7778; joining connects to a host by address. The host is the authority:
    /// it keeps the player list, starts the match, runs the monsters and the submarine (see <see cref="NetGame"/>).
    /// Solo play uses the same code with no network at all.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class NetSession : MonoBehaviour
    {
        public const int Port = 7777, DiscoveryPort = 7778, MaxPlayers = 4;
        public const string Version = "1.1";
        public const string MenuScene = "MainMenu", GameScene = "SubmarineTest";
        /// <summary>Contract lengths: the team bounty to collect.</summary>
        public static readonly int[] Goals = { 600, 1500, 3000 };
        public static readonly string[] GoalNames = { "Short", "Standard", "Long" };

        public static NetSession I { get; private set; }

        public NetMode Mode { get; private set; } = NetMode.Offline;
        public bool IsServer => Mode != NetMode.Client;          // solo, host (and offline editor play) run the world
        public bool IsClient => Mode == NetMode.Client;
        public bool Networked => Mode == NetMode.Host || Mode == NetMode.Client;
        public bool InGame { get; private set; }
        public bool Connecting { get; private set; }
        public byte LocalId { get; private set; }
        public int GoalIndex { get; private set; } = 1;
        public int Goal => Goals[Mathf.Clamp(GoalIndex, 0, Goals.Length - 1)];
        public readonly List<NetPlayer> Players = new List<NetPlayer>();
        public NetPlayer Local => Players.FirstOrDefault(p => p.id == LocalId);
        public string HostAddress { get; private set; } = "";
        /// <summary>Round trip to the host in ms (clients) / worst client (host).</summary>
        public float PingMs { get; private set; }

        /// <summary>Raised on the main thread when the player list or lobby options change.</summary>
        public event Action PlayersChanged;
        /// <summary>A problem the menu should show (connection failed, host left, kicked...).</summary>
        public static string PendingError;
        /// <summary>Game messages go to the game scene's <see cref="NetGame"/>: (sender id, reader).</summary>
        public Action<byte, NetReader> GameHandler;
        /// <summary>Host: a player left (id).</summary>
        public event Action<byte> PlayerLeft;
        /// <summary>Host: a client finished loading the game scene (id).</summary>
        public event Action<byte> PlayerReady;

        readonly ConcurrentQueue<NetEvent> inbox = new ConcurrentQueue<NetEvent>();
        NetListener listener;
        RoomRelay relay;
        public bool Online => relay != null;
        public string RoomCode => relay?.Room;
        NetConnection hostConn;                 // client side
        readonly List<NetConnection> pending = new List<NetConnection>();   // host: connected, not yet said hello
        LanDiscovery responder;
        float nextPing, nextInfo;

        /// <summary>Test / headless hooks (command line): bind to loopback only so no firewall prompt appears.</summary>
        public static bool LoopbackOnly;

        public static NetSession Ensure()
        {
            if (I) return I;
            var go = new GameObject("Net Session");
            DontDestroyOnLoad(go);
            I = go.AddComponent<NetSession>();
            return I;
        }

        void Awake()
        {
            if (I && I != this) { Destroy(gameObject); return; }
            I = this;
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;      // a host in the background must keep running the world
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Shutdown(null);
            if (I == this) I = null;
        }

        void OnApplicationQuit() => Shutdown("quit");

        /// <summary>Playing the game scene straight from the editor: become a solo session.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SceneManager.GetActiveScene().name == GameScene && !I)
            {
                var s = Ensure();
                s.Mode = NetMode.Solo;
                s.Players.Clear();
                s.Players.Add(new NetPlayer { id = 0, name = GameSettings.PlayerName, variant = (byte)GameSettings.Variant, isHost = true });
                s.LocalId = 0;
                s.InGame = true;
                NetGame.Create();
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            InGame = scene.name == GameScene && Mode != NetMode.Offline;
            if (InGame) NetGame.Create();
        }

        // ================================================================== starting / stopping
        public void StartSolo(int goalIndex)
        {
            Shutdown(null);
            Mode = NetMode.Solo;
            GoalIndex = goalIndex;
            LocalId = 0;
            Players.Add(new NetPlayer { id = 0, name = GameSettings.PlayerName, variant = (byte)GameSettings.Variant, isHost = true, ready = true });
            SceneManager.LoadScene(GameScene);
        }

        /// <summary>Open a lobby others can join. Returns false (with <see cref="PendingError"/>) if the port is taken.</summary>
        public bool Host()
        {
            Shutdown(null);
            try
            {
                listener = new NetListener(LoopbackOnly ? IPAddress.Loopback : IPAddress.Any, Port, inbox);
            }
            catch (Exception e)
            {
                PendingError = $"Could not host a game: port {Port} is in use ({e.Message}). Is another copy of the game already hosting?";
                return false;
            }
            responder = new LanDiscovery();
            responder.StartResponder(DiscoveryPort);
            Mode = NetMode.Host;
            LocalId = 0;
            Players.Add(new NetPlayer { id = 0, name = GameSettings.PlayerName, variant = (byte)GameSettings.Variant, isHost = true, ready = true });
            UpdateDiscoveryInfo();
            PlayersChanged?.Invoke();
            return true;
        }

        public void Join(string address)
        {
            Shutdown(null);
            address = (address ?? "").Trim();
            if (address.Length == 0) address = "127.0.0.1";
            Mode = NetMode.Client;
            Connecting = true;
            HostAddress = address;
            NetConnector.Connect(address, Port, 5000, inbox);
        }

        public bool OnlineRoom(string address, string code = null)
        {
            Shutdown(null);
            if (code != null)
            {
                code = code.Trim().ToUpperInvariant();
                if (code.Length != 10 || !code.All(Uri.IsHexDigit))
                {
                    PendingError = "Enter the 10-character code from the host.";
                    return false;
                }
            }
            try { relay = new RoomRelay(address, inbox); }
            catch (ArgumentException e) { PendingError = e.Message; return false; }
            HostAddress = address.Trim();
            Mode = code == null ? NetMode.Host : NetMode.Client;
            LocalId = 0;
            if (code == null)
                Players.Add(new NetPlayer { id=0, name=GameSettings.PlayerName, variant=(byte)GameSettings.Variant, isHost=true, ready=true });
            Connecting = true;
            relay.Start(code);
            return true;
        }

        /// <summary>Leave the session (back to the main menu).</summary>
        public void Leave(string error = null)
        {
            if (error != null) PendingError = error;
            Shutdown("left");
            if (SceneManager.GetActiveScene().name != MenuScene) SceneManager.LoadScene(MenuScene);
        }

        void Shutdown(string why)
        {
            if (Mode == NetMode.Host)
                Broadcast(new NetWriter(Msg.Bye).Put(why == "quit" ? "The host closed the game." : "The host left the game."));
            if (Mode == NetMode.Client && hostConn != null && !hostConn.Closed)
                hostConn.Send(new NetWriter(Msg.Bye).Put("left").Framed());
            relay?.Dispose(); relay = null;
            listener?.Stop(); listener = null;
            responder?.Stop(); responder = null;
            foreach (var p in Players) p.conn?.Close(null);
            foreach (var c in pending) c.Close(null);
            pending.Clear();
            hostConn?.Close(null); hostConn = null;
            Players.Clear();
            Mode = NetMode.Offline;
            Connecting = false;
            InGame = false;
            GameHandler = null;
            while (inbox.TryDequeue(out var e)) e.conn?.Close(null);
        }

        // ================================================================== lobby actions
        /// <summary>Change my name / colour / ready flag (sent to the host, or applied directly on the host).</summary>
        public void SetProfile(string name, int variant, bool ready)
        {
            name = Clean(name);
            if (Mode == NetMode.Client)
            {
                hostConn?.Send(new NetWriter(Msg.Profile).Put(name).Put((byte)variant).Put(ready).Framed());
                return;
            }
            var me = Local;
            if (me == null) return;
            me.name = name; me.variant = (byte)variant; me.ready = ready;
            if (Mode == NetMode.Host) SendPlayers();
            PlayersChanged?.Invoke();
        }

        public void SetGoal(int index)
        {
            if (!IsServer) return;
            GoalIndex = Mathf.Clamp(index, 0, Goals.Length - 1);
            if (Mode == NetMode.Host) Broadcast(new NetWriter(Msg.Settings).Put((byte)GoalIndex));
            PlayersChanged?.Invoke();
        }

        public bool EveryoneReady => Players.All(p => p.isHost || p.ready);

        /// <summary>Host: start the match (or restart it from the results screen). Everyone loads the game scene.</summary>
        public void StartMatch()
        {
            if (!IsServer || Connecting) return;
            foreach (var p in Players) { p.inGame = p.isHost; p.kills = p.deaths = 0; p.bounty = 0; }
            if (Mode == NetMode.Host) Broadcast(new NetWriter(Msg.LoadGame).Put((byte)GoalIndex));
            SceneManager.LoadScene(GameScene);
        }

        // ================================================================== sending
        public void SendToHost(NetWriter w)
        {
            if (Mode == NetMode.Client) hostConn?.Send(w.Framed());
        }

        /// <summary>Host: send to every client (optionally not to one of them).</summary>
        public void Broadcast(NetWriter w, byte except = 255, bool inGameOnly = false)
        {
            if (Mode != NetMode.Host) return;
            byte[] data = null;
            foreach (var p in Players)
            {
                if (p.conn == null || p.id == except || (inGameOnly && !p.inGame)) continue;
                data ??= w.Framed();
                p.conn.Send(data);
            }
        }

        public void SendTo(byte playerId, NetWriter w)
        {
            if (Mode != NetMode.Host) return;
            var p = Players.FirstOrDefault(x => x.id == playerId);
            p?.conn?.Send(w.Framed());
        }

        public NetPlayer Player(byte id) => Players.FirstOrDefault(p => p.id == id);
        public string NameOf(byte id) => Player(id)?.name ?? "Someone";

        void SendPlayers()
        {
            var w = new NetWriter(Msg.Players).Put((byte)GoalIndex).Put((byte)Players.Count);
            foreach (var p in Players) w.Put(p.id).Put(p.name).Put(p.variant).Put(p.ready).Put(p.isHost);
            Broadcast(w);
            UpdateDiscoveryInfo();
        }

        void UpdateDiscoveryInfo()
        {
            if (responder == null) return;
            var host = Players.FirstOrDefault(p => p.isHost);
            responder.hostInfo = $"{(host != null ? host.name : "Host").Replace("|", "/")}|{Players.Count}|{MaxPlayers}|{Port}|{Version}";
        }

        // ================================================================== receiving (main thread)
        void Update()
        {
            if (relay != null)
            {
                var problem = relay.Error;
                if (problem != null) { Leave(problem); return; }
                if (Mode == NetMode.Host && relay.Room != null) Connecting = false;
            }
            int budget = 2000;
            while (budget-- > 0 && inbox.TryDequeue(out var e))
            {
                switch (e.kind)
                {
                    case NetEvent.Kind.Connected: OnConnected(e.conn); break;
                    case NetEvent.Kind.ConnectFailed: OnConnectFailed(e.reason); break;
                    case NetEvent.Kind.Disconnected: OnDisconnected(e.conn, e.reason); break;
                    case NetEvent.Kind.Data:
                        if (e.conn.Closed) break;
                        e.conn.LastHeard = Time.realtimeSinceStartup;
                        try { Handle(e.conn, new NetReader(e.data)); }
                        catch (Exception ex) { Debug.LogWarning($"[Net] bad message from {e.conn.Address}: {ex.Message}"); }
                        break;
                }
            }
            Heartbeat();
        }

        void Heartbeat()
        {
            if (!Networked) return;
            float now = Time.realtimeSinceStartup;
            if (now >= nextPing)
            {
                nextPing = now + 1f;
                var ping = new NetWriter(Msg.Ping).Put(now);
                if (Mode == NetMode.Host) Broadcast(ping); else SendToHost(ping);
                float worst = 0f;
                if (Mode == NetMode.Host)
                {
                    foreach (var p in Players) if (p.conn != null) worst = Mathf.Max(worst, p.conn.Rtt);
                }
                else if (hostConn != null) worst = hostConn.Rtt;
                PingMs = worst * 1000f;
            }
            // nothing heard for a long time (loading a scene can stall a machine for a few seconds)
            const float timeout = 30f;
            for (int i = pending.Count-1; i>=0; --i)
                if (now - pending[i].LastHeard > 12f) pending[i].Close("handshake timed out");
            if (Mode == NetMode.Host)
            {
                foreach (var p in Players.ToArray())
                    if (p.conn != null && p.conn.LastHeard > 0 && now - p.conn.LastHeard > timeout) p.conn.Close("timed out");
            }
            else if (hostConn != null && hostConn.LastHeard > 0 && now - hostConn.LastHeard > timeout) hostConn.Close("timed out");
        }

        void OnConnected(NetConnection c)
        {
            c.LastHeard = Time.realtimeSinceStartup;
            if (Mode == NetMode.Host) { pending.Add(c); return; }
            if (Mode == NetMode.Client && Connecting)
            {
                hostConn = c;
                c.Send(new NetWriter(Msg.Hello).Put(Clean(GameSettings.PlayerName)).Put((byte)GameSettings.Variant).Put(Version).Framed());
                return;
            }
            c.Close(null);
        }

        void OnConnectFailed(string why)
        {
            if (Mode != NetMode.Client) return;
            Leave($"Could not connect to {HostAddress} ({why}). Check the address, that the host is in the lobby, and that both PCs are on the same network.");
        }

        void OnDisconnected(NetConnection c, string reason)
        {
            pending.Remove(c);
            if (Mode == NetMode.Host)
            {
                var p = Players.FirstOrDefault(x => x.conn == c);
                if (p == null) return;
                Players.Remove(p);
                Debug.Log($"[Net] {p.name} left ({reason ?? "bye"})");
                SendPlayers();
                PlayersChanged?.Invoke();
                PlayerLeft?.Invoke(p.id);
            }
            else if (Mode == NetMode.Client && c == hostConn)
            {
                if (reason == null) return;      // we closed it ourselves
                Leave(Connecting ? "The host closed the connection." : "Lost the connection to the host.");
            }
        }

        void Handle(NetConnection c, NetReader r)
        {
            switch (r.Type)
            {
                case Msg.Ping:
                    c.Send(new NetWriter(Msg.Pong).Put(r.Float()).Framed());
                    return;
                case Msg.Pong:
                    c.Rtt = Mathf.Lerp(c.Rtt <= 0 ? 0.05f : c.Rtt, Time.realtimeSinceStartup - r.Float(), 0.3f);
                    return;
            }
            if (Mode == NetMode.Host) HostHandle(c, r); else ClientHandle(r);
        }

        // ---------------------------------------------------------------- host
        void HostHandle(NetConnection c, NetReader r)
        {
            var from = Players.FirstOrDefault(p => p.conn == c);
            switch (r.Type)
            {
                case Msg.Hello:
                {
                    if (from != null) return;
                    string name = Clean(r.Str()); byte variant = (byte)Mathf.Clamp((int)r.Byte(),0,5); string version = r.Str();
                    string refuse = version != Version ? $"Different game version (host {Version}, you {version})."
                                  : Players.Count >= MaxPlayers ? $"The game is full ({MaxPlayers} players)."
                                  : null;
                    if (refuse != null)
                    {
                        c.Send(new NetWriter(Msg.Reject).Put(refuse).Framed());
                        pending.Remove(c);
                        c.Close(null);
                        return;
                    }
                    byte id = 1;
                    while (Players.Any(p => p.id == id)) id++;
                    // keep names unique so the scoreboard reads well
                    string baseName = name; int n = 2;
                    while (Players.Any(p => p.name == name)) name = $"{baseName} {n++}";
                    // a colour nobody else has, if theirs is taken
                    if (Players.Any(p => p.variant == variant))
                        for (byte v = 0; v < 6; v++) if (!Players.Any(p => p.variant == v)) { variant = v; break; }
                    var np = new NetPlayer { id = id, name = name, variant = variant, conn = c };
                    c.PlayerId = id;
                    pending.Remove(c);
                    Players.Add(np);
                    c.Send(new NetWriter(Msg.Welcome).Put(id).Put(InGame).Put((byte)GoalIndex).Framed());
                    SendPlayers();
                    PlayersChanged?.Invoke();
                    Debug.Log($"[Net] {name} joined as player {id} from {c.Address}");
                    return;
                }
                case Msg.Profile:
                    if (from == null) return;
                    from.name = Clean(r.Str());
                    byte want = (byte)Mathf.Clamp((int)r.Byte(),0,5);
                    if (!Players.Any(p => p != from && p.variant == want)) from.variant = want;
                    from.ready = r.Bool();
                    SendPlayers();
                    PlayersChanged?.Invoke();
                    return;
                case Msg.Ready:
                    if (from == null) return;
                    from.inGame = true;
                    PlayerReady?.Invoke(from.id);
                    return;
                case Msg.Bye:
                    c.Close(null);
                    OnDisconnected(c, "left");
                    return;
            }
            if (from != null && GameHandler != null) GameHandler(from.id, r);
        }

        // ---------------------------------------------------------------- client
        void ClientHandle(NetReader r)
        {
            switch (r.Type)
            {
                case Msg.Welcome:
                {
                    LocalId = r.Byte();
                    bool running = r.Bool();
                    GoalIndex = r.Byte();
                    Connecting = false;
                    Debug.Log($"[Net] joined {HostAddress} as player {LocalId}{(running ? " (match in progress)" : "")}");
                    if (running) SceneManager.LoadScene(GameScene);
                    PlayersChanged?.Invoke();
                    return;
                }
                case Msg.Reject:
                    Leave("The host refused: " + r.Str());
                    return;
                case Msg.Players:
                {
                    GoalIndex = r.Byte();
                    int n = r.Byte();
                    var keep = Players.ToDictionary(p => p.id);
                    Players.Clear();
                    for (int i = 0; i < n; i++)
                    {
                        var p = new NetPlayer { id = r.Byte(), name = r.Str(), variant = r.Byte(), ready = r.Bool(), isHost = r.Bool() };
                        if (keep.TryGetValue(p.id, out var old)) { p.kills = old.kills; p.deaths = old.deaths; p.bounty = old.bounty; }
                        Players.Add(p);
                    }
                    PlayersChanged?.Invoke();
                    return;
                }
                case Msg.Settings:
                    GoalIndex = r.Byte();
                    PlayersChanged?.Invoke();
                    return;
                case Msg.LoadGame:
                    GoalIndex = r.Byte();
                    foreach (var p in Players) { p.kills = p.deaths = 0; p.bounty = 0; }
                    SceneManager.LoadScene(GameScene);
                    return;
                case Msg.Bye:
                    Leave(r.Str());
                    return;
            }
            GameHandler?.Invoke(0, r);
        }

        /// <summary>Client: tell the host the game scene is ready.</summary>
        public void SendReady() => SendToHost(new NetWriter(Msg.Ready));

        static string Clean(string s)
        {
            s = (s ?? "").Replace("|", "").Replace("<","").Replace(">","").Trim();
            if (s.Length == 0) s = "Diver";
            return s.Length > 16 ? s.Substring(0, 16) : s;
        }

        /// <summary>LAN browser for the join screen.</summary>
        LanDiscovery browser;
        public List<LanDiscovery.Found> SearchLan()
        {
            if (browser == null) { browser = new LanDiscovery(); browser.StartBrowser(); }
            if (Time.realtimeSinceStartup > nextInfo) { nextInfo = Time.realtimeSinceStartup + 1f; browser.Search(DiscoveryPort); }
            return browser.Games();
        }

        public void StopLanSearch() { browser?.Stop(); browser = null; }
    }
}
