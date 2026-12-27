using System;
using System.Linq;
using IntoTheAbyss.Monsters;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using IntoTheAbyss.UI;
using IntoTheAbyss.Weapons;
using IntoTheAbyss.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IntoTheAbyss.Net
{
    /// <summary>
    /// Automatic network test, started from the command line (several copies of the game on one PC):
    ///   host:   -autohost -autoname Alpha -autostart 3 -autoquit 90 -netLoopback
    ///   client: -autojoin 127.0.0.1 -autoname Bravo -autorole 1 -autoquit 90
    /// It hosts / joins, readies up, starts, then plays a short script (sail out, monsters, hits, repairs, doors,
    /// victory, play again, someone leaving) and writes "[AutoTest]" lines to the log. Does nothing without these arguments.
    /// </summary>
    public class AutoTest : MonoBehaviour
    {
        static AutoTest I;
        string[] args;
        bool host;
        string joinAddress;
        int startWith = 2, role, round;
        float quitAt = -1f, sceneStart;
        bool[] done = new bool[64];

        static string Arg(string[] a, string name)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Begin(MainMenu menu)
        {
            if (I) return;
            var a = Environment.GetCommandLineArgs();
            if (!a.Contains("-autohost") && !a.Contains("-autojoin") && !a.Contains("-autosolo")) return;
            var go = new GameObject("AutoTest");
            DontDestroyOnLoad(go);
            I = go.AddComponent<AutoTest>();
            I.args = a;
            I.Setup(menu);
        }

        static void Log(string s) => Debug.Log("[AutoTest] " + s);

        void Setup(MainMenu menu)
        {
            NetSession.LoopbackOnly = args.Contains("-netLoopback");
            string name = Arg(args, "-autoname");
            if (name != null) GameSettings.PlayerName = name;
            if (int.TryParse(Arg(args, "-autovariant"), out int v)) GameSettings.Variant = v;
            if (int.TryParse(Arg(args, "-autostart"), out int n)) startWith = n;
            if (int.TryParse(Arg(args, "-autorole"), out int r)) role = r;
            if (float.TryParse(Arg(args, "-autoquit"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float q)) quitAt = q;
            host = args.Contains("-autohost");
            joinAddress = Arg(args, "-autojoin");
            SceneManager.sceneLoaded += (s, m) => { sceneStart = Time.unscaledTime; Array.Clear(done, 0, done.Length); if (s.name == NetSession.GameScene) round++; Log($"scene {s.name} loaded (round {round})"); };
            sceneStart = Time.unscaledTime;

            if (args.Contains("-autosolo")) { NetSession.I.StartSolo(0); return; }
            if (host)
            {
                string relay = Arg(args, "-autorelay");
                bool ok = relay == null ? NetSession.I.Host() : NetSession.I.OnlineRoom(relay);
                Log(ok ? $"hosting as {GameSettings.PlayerName}" : "host failed: " + NetSession.PendingError);
                menu.OpenLobby();
            }
            else
            {
                Log($"joining {joinAddress} as {GameSettings.PlayerName}");
                var relay = Arg(args, "-autorelay");
                if (relay == null) NetSession.I.Join(joinAddress);
                else NetSession.I.OnlineRoom(relay,joinAddress);
                menu.OpenLobby();
            }
        }

        bool Once(int i) { if (done[i]) return false; done[i] = true; return true; }

        void Update()
        {
            var S = NetSession.I;
            float t = Time.unscaledTime - sceneStart;
            if (quitAt > 0 && Time.realtimeSinceStartup > quitAt)
            {
                Log($"quitting after {quitAt:0}s. errors so far: {errors}");
                quitAt = -1f;
                Application.Quit();
                return;
            }
            if (!S) return;
            string scene = SceneManager.GetActiveScene().name;

            if (scene == NetSession.MenuScene)
            {
                if (host && S.Online && S.RoomCode != null && Once(48)) Log("Test room " + S.RoomCode);
                if (S.Mode == NetMode.Client && !S.Connecting && t > 1f && Once(0)) { Log($"in lobby as player {S.LocalId}, players: {string.Join(", ", S.Players.Select(p => p.name))}"); S.SetProfile(GameSettings.PlayerName, GameSettings.Variant, true); }
                if (S.Mode == NetMode.Host && S.Players.Count >= startWith && S.EveryoneReady && t > 2f && Once(1))
                {
                    Log($"everyone here ({S.Players.Count}) and ready: starting");
                    S.SetGoal(0);
                    S.StartMatch();
                }
                if (S.Mode == NetMode.Offline && t > 1f && Once(2)) Log("back in the main menu, offline");
                return;
            }

            if (scene != NetSession.GameScene) return;
            var game = NetGame.I;
            if (!game) return;
            var local = FindFirstObjectByType<ThirdPersonDiverController>();
            int remotes = FindObjectsByType<RemoteDiver>(FindObjectsInactive.Exclude).Length;
            int monsters = Monster.All.Count(m => m && m.gameObject.activeInHierarchy);

            if (t > 6f && Once(10)) Log($"round {round}: mode {S.Mode}, me {S.LocalId}, players {S.Players.Count}, remote divers {remotes}, monsters {monsters}, ping {S.PingMs:0} ms");

            if (round == 1)
            {
                if (S.IsServer)
                {
                    // sail out so the sea comes alive
                    if (t > 7f && Once(11) && DepthZones.Main && DepthZones.Main.subSpots != null && DepthZones.Main.subSpots.Length > 0)
                    {
                        DepthZones.Main.JumpSub(DepthZones.Main.subSpots[0]);
                        Log("host took the submarine out to zone 1");
                    }
                    if (t > 9f && Once(12) && MonsterSpawner.Main) { for (int i = 0; i < 3; i++) MonsterSpawner.Main.SummonAt(SubmarineController.Main.transform.position); Log("host summoned monsters"); }
                    if (t > 16f && Once(13) && SubmarineDamage.Main) { SubmarineDamage.Main.points[0].Break(); Log($"host broke damage point 0 ({SubmarineDamage.Main.points[0].name})"); }
                    if (t > 26f && Once(14))
                    {
                        var d = SubmarineDamage.Main;
                        Log($"host check: point 0 broken = {d.points[0].Broken} (a client should have repaired it), monsters {monsters}, team kills {game.TeamKills}, bounty {game.TeamBounty:0}");
                        foreach (var p in S.Players) Log($"   {p.name}: kills {p.kills}, bounty {p.bounty:0}, deaths {p.deaths}");
                        var o = FindObjectsByType<Openable>(FindObjectsInactive.Include).OrderBy(x => x.name).Count(x => x.IsOpen);
                        Log($"host: {o} doors/hatches open");
                        Log($"host: remote divers {string.Join(", ", FindObjectsByType<RemoteDiver>(FindObjectsInactive.Exclude).Select(r => $"{r.playerName} at {r.transform.position:F1} alive {r.state.Has(DiverState.Alive)} seat {r.state.seat}"))}");
                    }
                    if (t > 30f && Once(15)) { Log("host ends the round (test)"); game.TestEnd(true); }
                    if (t > 36f && Once(16)) { Log($"results: won {game.Won}, '{game.OverReason}'. host presses PLAY AGAIN"); game.PlayAgain(); }
                }
                else
                {
                    if (t > 12f && Once(20))
                    {
                        Log($"client sees submarine at {SubmarineController.Main.transform.position:F1} (docked {SubmarineController.Main.Docked}), monsters {monsters}, remote divers {remotes}");
                        if (role == 1)
                        {
                            var m = Monster.All.Where(x => x && x.Alive && x.puppet).OrderBy(x => (x.transform.position - SubmarineController.Main.transform.position).sqrMagnitude).FirstOrDefault();
                            if (m)
                            {
                                Log($"client {S.LocalId} harpoons {m.Display} (#{m.netId})");
                                m.TakeHit(new HitInfo { damage = 100000f, kind = DamageKind.Pierce, point = m.transform.position, direction = Vector3.forward, source = local ? local.gameObject : null });
                            }
                            else Log("client found no monster to hit");
                        }
                    }
                    if (t > 20f && Once(21) && role == 1)
                    {
                        var d = SubmarineDamage.Main;
                        Log($"client sees point 0 broken = {d.points[0].Broken}, team kills {game.TeamKills}, bounty {game.TeamBounty:0}; repairing it");
                        for (int i = 0; i < 200 && d.points[0].Broken; i++) d.points[0].Work(0.25f);
                    }
                    if (t > 22f && Once(22) && role == 2)
                    {
                        var o = FindObjectsByType<Openable>(FindObjectsInactive.Include).OrderBy(x => x.name).FirstOrDefault();
                        if (o) { o.Interact(local ? local.gameObject : null); Log($"client {S.LocalId} opened {o.name}: {o.IsOpen}"); }
                    }
                    if (t > 33f && Once(23)) Log($"client: match over {game.Over}, won {game.Won}, my kills {S.Local?.kills}, feed: {string.Join(" | ", game.Feed.Select(f => f.text))}");
                }
            }
            else if (round == 2)
            {
                if (t > 8f && Once(30)) Log($"round 2 running: players {S.Players.Count}, remote divers {remotes}, over {game.Over}");
                if (!S.IsServer && role == 2 && t > 12f && Once(31)) { Log("client 2 leaves the game"); S.Leave(); }
                if (S.IsServer && t > 18f && Once(32)) Log($"host after a leave: players {S.Players.Count} ({string.Join(", ", S.Players.Select(p => p.name))}), remote divers {remotes}, feed: {string.Join(" | ", game.Feed.Select(f => f.text))}");
                if (S.IsServer && t > 22f && Once(33)) { Log("host closes the game"); S.Leave(); }
            }
        }

        int errors;
        void OnEnable() => Application.logMessageReceived += Count;
        void OnDisable() => Application.logMessageReceived -= Count;
        void Count(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) errors++; }
    }
}
