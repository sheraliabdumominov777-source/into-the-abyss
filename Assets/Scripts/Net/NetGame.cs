using System.Collections;
using System.Collections.Generic;
using System.Linq;
using IntoTheAbyss.Characters;
using IntoTheAbyss.Monsters;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using IntoTheAbyss.UI;
using IntoTheAbyss.Weapons;
using UnityEngine;

namespace IntoTheAbyss.Net
{
    /// <summary>
    /// The match in the game scene, solo or networked. The host (or the solo player) runs the world: monsters,
    /// the submarine and its damage, the score and the ending. Every player moves their own diver and shoots with
    /// their own weapons; what they hit is reported to the host, which applies the damage.
    ///
    /// Goal: as a crew, hunt sea monsters until the contract's bounty is reached (victory). If the submarine's hull
    /// gives out, the expedition is lost (defeat). Then the results screen; the host can start again.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class NetGame : MonoBehaviour
    {
        public static NetGame I { get; private set; }

        public static void Create()
        {
            if (I) return;
            new GameObject("Net Game").AddComponent<NetGame>();
        }

        NetSession S => NetSession.I;
        bool Server => S == null || S.IsServer;
        bool Networked => S != null && S.Networked;

        // ---- scene references
        ThirdPersonDiverController local;
        DiverHealth localHealth;
        WeaponHolder localWeapons;
        SubmarineController sub;
        SubmarineDamage dmg;
        MonsterSpawner spawner;
        DockController dock;
        Seat[] seats;
        Openable[] openables;
        GameObject template;
        readonly Dictionary<byte, RemoteDiver> remotes = new Dictionary<byte, RemoteDiver>();

        // ---- monsters (host gives each one a number)
        readonly Dictionary<ushort, Monster> monsters = new Dictionary<ushort, Monster>();
        ushort nextMonsterId = 1;

        // ---- the match
        public float Elapsed => (Over ? overAt : Time.time) - startedAt;
        public bool Over { get; private set; }
        public bool Won { get; private set; }
        public string OverReason { get; private set; } = "";
        public int TeamKills => spawner ? spawner.Kills : 0;
        public float TeamBounty => spawner ? spawner.Bounty : 0f;
        public int Goal => S != null ? S.Goal : 1500;
        float startedAt, overAt;

        // ---- event feed (kills, deaths, joins)
        public struct FeedLine { public string text; public Color colour; public float time; }
        public readonly List<FeedLine> Feed = new List<FeedLine>();

        float nextState, nextSub, nextMonsters, nextDamage;
        string lastDamageKey = "";
        float lastDamageSent;
        bool applyingNet;
        const float StateRate = 1f / 20f, MonsterRate = 1f / 10f;

        // ================================================================== setup
        void Awake()
        {
            if (I && I != this) { Destroy(gameObject); return; }
            I = this;
        }

        IEnumerator Start()
        {
            local = FindFirstObjectByType<ThirdPersonDiverController>();
            localHealth = local ? local.GetComponent<DiverHealth>() : null;
            localWeapons = local ? local.GetComponent<WeaponHolder>() : null;
            sub = SubmarineController.Main ? SubmarineController.Main : FindFirstObjectByType<SubmarineController>();
            dmg = SubmarineDamage.Main ? SubmarineDamage.Main : FindFirstObjectByType<SubmarineDamage>();
            spawner = MonsterSpawner.Main ? MonsterSpawner.Main : FindFirstObjectByType<MonsterSpawner>();
            dock = DockController.Main ? DockController.Main : FindFirstObjectByType<DockController>();
            seats = SortByPath(FindObjectsByType<Seat>(FindObjectsInactive.Include));
            openables = SortByPath(FindObjectsByType<Openable>(FindObjectsInactive.Include));
            startedAt = Time.time;

            if (local) template = RemoteDiver.MakeTemplate(local.gameObject);

            // my diver: my colour, my place on the pier
            var me = S?.Local;
            if (local && me != null)
            {
                var look = local.GetComponentInChildren<DiverAppearance>();
                if (look) look.Variant = me.variant;
            }

            if (dmg) dmg.resetOnFail = false;          // the match decides what a lost boat means
            if (!Server)
            {
                if (sub) sub.puppet = true;
                if (dmg) dmg.puppet = true;
                if (spawner) spawner.puppet = true;
                foreach (var m in FindObjectsByType<Monster>(FindObjectsInactive.Exclude)) if (m.spawned) Destroy(m.gameObject);
            }

            Subscribe();
            gameObject.AddComponent<GameMenus>();

            yield return null;                         // let the diver settle on its spawn first
            if (local && local.respawnPoint && me != null && me.id > 0)
            {
                var rp = local.respawnPoint;
                Vector3 offset = rp.right * (1.3f * ((me.id + 1) / 2) * (me.id % 2 == 1 ? 1f : -1f));
                local.Teleport(rp.position + offset, rp.rotation);
            }
            if (S != null && S.IsClient) S.SendReady();
            if (Networked) AddFeed($"Crew aboard    {S.Players.Count}", new Color(.7f, .9f, 1f));
        }

        static T[] SortByPath<T>(T[] items) where T : Component
            => items.OrderBy(c => Path(c.transform)).ToArray();

        static string Path(Transform t)
        {
            var parts = new List<string>();
            for (; t; t = t.parent) parts.Add(t.name + "#" + t.GetSiblingIndex().ToString("D3"));
            parts.Reverse();
            return string.Join("/", parts);
        }

        void Subscribe()
        {
            if (S != null)
            {
                S.GameHandler = Handle;
                S.PlayerLeft += OnPlayerLeft;
                S.PlayerReady += OnPlayerReady;
                S.PlayersChanged += OnPlayersChanged;
            }
            Openable.Toggled += OnOpenableToggled;
            DockController.FloodStarted += OnDockFlood;
            DamagePoint.RepairedByPlayer += OnRepaired;
            WeaponHolder.Fired += OnFired;
            DiverHealth.Died += OnLocalDied;
            DiverHealth.RemoteHurt = OnRemoteHurt;
            SubmarineDamage.Failed += OnHullFailed;
            SubmarineDamage.Said += OnSubSaid;
            SubmarineDamage.PuppetImpact = OnPuppetImpact;
            Monster.PuppetHit = OnPuppetHit;
            Monster.PlayerOf = PlayerOf;
            MonsterSpawner.Scored += OnScored;
            MonsterSpawner.SummonRequest = OnSummonRequest;
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            if (S != null)
            {
                if (S.GameHandler == (System.Action<byte, NetReader>)Handle) S.GameHandler = null;
                S.PlayerLeft -= OnPlayerLeft;
                S.PlayerReady -= OnPlayerReady;
                S.PlayersChanged -= OnPlayersChanged;
            }
            Openable.Toggled -= OnOpenableToggled;
            DockController.FloodStarted -= OnDockFlood;
            DamagePoint.RepairedByPlayer -= OnRepaired;
            WeaponHolder.Fired -= OnFired;
            DiverHealth.Died -= OnLocalDied;
            DiverHealth.RemoteHurt = null;
            SubmarineDamage.Failed -= OnHullFailed;
            SubmarineDamage.Said -= OnSubSaid;
            SubmarineDamage.PuppetImpact = null;
            Monster.PuppetHit = null;
            Monster.PlayerOf = null;
            MonsterSpawner.Scored -= OnScored;
            MonsterSpawner.SummonRequest = null;
            InputGate.Blocked = false;
            Time.timeScale = 1f;
        }

        // ================================================================== every frame
        void Update()
        {
            float now = Time.unscaledTime;
            if (Networked)
            {
                if (now >= nextState) { nextState = now + StateRate; SendMyState(); }
                if (S.IsServer)
                {
                    if (now >= nextSub) { nextSub = now + StateRate; SendSub(); }
                    if (now >= nextMonsters) { nextMonsters = now + MonsterRate; SendMonsters(); }
                    if (now >= nextDamage) { nextDamage = now + 0.25f; SendDamage(false); }
                }
                else if (local && local.IsPilot && sub)
                {
                    // my hands are on the helm: the host's boat follows my input
                    if (now >= nextSub) { nextSub = now + StateRate; S.SendToHost(new NetWriter(Msg.SubInput).Put(sub.Steer)); }
                }
                // forget divers we have not heard from for a long time
                foreach (var kv in remotes.ToArray())
                    if (now - kv.Value.lastUpdate > 20f) RemoveRemote(kv.Key);
            }

            if (Server && sub)
            {
                // a remote pilot at the helm?
                bool remotePilot = false;
                foreach (var r in remotes.Values) if (r && r.Seat && r.Seat.pilot) remotePilot = true;
                sub.remotePilot = remotePilot && sub.Pilot == null;
                if (!sub.remotePilot) sub.remoteSteer = Vector3.zero;
            }

            if (Server && !Over && TeamBounty >= Goal) EndMatch(true, $"Contract complete: {TeamBounty:0} bounty hunted.");

            Feed.RemoveAll(f => Time.unscaledTime - f.time > 9f);
        }

        // ================================================================== divers
        DiverState MyState()
        {
            var s = new DiverState { id = S.LocalId, seat = -1, weapon = -1 };
            if (!local) return s;
            Vector3 chest = local.transform.position + Vector3.up * 0.9f;
            var seat = local.CurrentSeat;
            bool aboard = sub && (seat ? seat.submarine == sub : sub.IsDry(chest));
            if (aboard)
            {
                s.flags |= DiverState.Aboard;
                s.pos = sub.transform.InverseTransformPoint(local.transform.position);
                s.yaw = Mathf.DeltaAngle(sub.transform.eulerAngles.y, local.transform.eulerAngles.y);
            }
            else { s.pos = local.transform.position; s.yaw = local.transform.eulerAngles.y; }
            if (local.IsSwimming) s.flags |= DiverState.Swim;
            if (!localHealth || localHealth.Alive) s.flags |= DiverState.Alive;
            if (localHealth && localHealth.Exposed) s.flags |= DiverState.Exposed;
            if (local.LampOn) s.flags |= DiverState.Lamp;
            s.anim = local.AnimSpeed;
            if (seat) s.seat = (sbyte)System.Array.IndexOf(seats, seat);
            if (localWeapons && localWeapons.Held) s.weapon = (sbyte)localWeapons.Held.type;
            var cam = Camera.main;
            s.aim = cam ? cam.transform.forward : local.transform.forward;
            return s;
        }

        void SendMyState()
        {
            if (!local) return;
            var w = new NetWriter(Msg.PlayerState);
            MyState().Write(w);
            if (S.IsServer) S.Broadcast(w, 255, true); else S.SendToHost(w);
        }

        RemoteDiver Remote(byte id)
        {
            if (id == S.LocalId || !template) return null;
            if (remotes.TryGetValue(id, out var r) && r) return r;
            var p = S.Player(id);
            if (p == null) return null;
            r = RemoteDiver.Spawn(template, id, p.name, p.variant);
            remotes[id] = r;
            return r;
        }

        void RemoveRemote(byte id)
        {
            if (remotes.TryGetValue(id, out var r) && r) Destroy(r.gameObject);
            remotes.Remove(id);
        }

        void OnPlayersChanged()
        {
            // names / colours changed, or someone left
            foreach (var kv in remotes.ToArray())
            {
                var p = S.Player(kv.Key);
                if (p == null) { RemoveRemote(kv.Key); continue; }
                if (kv.Value) { kv.Value.playerName = p.name; if (kv.Value.variant != p.variant) kv.Value.SetVariant(p.variant); }
            }
        }

        void OnPlayerLeft(byte id)
        {
            string name = remotes.TryGetValue(id, out var r) && r ? r.playerName : "A diver";
            RemoveRemote(id);
            Announce($"{name} left the expedition.", new Color(1f, 0.75f, 0.4f));
        }

        /// <summary>Host: a player has loaded the game scene (start, restart, or joining a match in progress).</summary>
        void OnPlayerReady(byte id)
        {
            // the whole world as it is now
            SendSub();
            SendDamage(true, id);
            for (int i = 0; i < openables.Length; i++)
                if (openables[i] && openables[i].IsOpen) S.SendTo(id, new NetWriter(Msg.Openable).Put((short)i).Put(true));
            if (dock && (dock.Flooding || dock.Flooded)) S.SendTo(id, new NetWriter(Msg.DockFlood).Put(dock.Flooded));
            foreach (var kv in monsters) if (kv.Value) S.SendTo(id, SpawnMessage(kv.Key, kv.Value));
            S.SendTo(id, ScoreMessage(null));
            var p = S.Player(id);
            if (p != null && Time.time - startedAt > 5f) Announce($"{p.name} joined the expedition.", new Color(0.6f, 1f, 0.7f));
            if (Over) S.SendTo(id, new NetWriter(Msg.GameOver).Put(Won).Put(OverReason).Put(Elapsed));
        }

        // ================================================================== submarine
        void SendSub()
        {
            if (!sub) return;
            S.Broadcast(new NetWriter(Msg.SubState).Put(sub.transform.position).Put(sub.transform.eulerAngles.y)
                .Put(sub.Velocity).Put(sub.Docked).Put(sub.Steer), 255, true);
        }

        void SendDamage(bool force, byte only = 255)
        {
            if (!dmg || dmg.points == null) return;
            var key = new System.Text.StringBuilder(dmg.points.Length + 16);
            foreach (var p in dmg.points) key.Append(p && p.Broken ? '1' : '0');
            key.Append('|').Append(Mathf.RoundToInt(dmg.Structural)).Append('|').Append(Mathf.RoundToInt(dmg.Flood01 * 50f));
            string k = key.ToString();
            if (!force && k == lastDamageKey && Time.unscaledTime - lastDamageSent < 2f) return;
            if (only == 255) { lastDamageKey = k; lastDamageSent = Time.unscaledTime; }
            var w = new NetWriter(Msg.SubDamage).Put((short)dmg.points.Length);
            foreach (var p in dmg.points) w.Put(p && p.Broken);
            w.Put(dmg.Structural).Put(dmg.Flood01);
            if (only != 255) S.SendTo(only, w); else S.Broadcast(w, 255, true);
        }

        void OnRepaired(DamagePoint p)
        {
            if (!Networked || !dmg || dmg.points == null) return;
            int i = System.Array.IndexOf(dmg.points, p);
            if (i < 0) return;
            if (S.IsClient)
            {
                dmg.NoteLocalRepair(p);
                S.SendToHost(new NetWriter(Msg.Repair).Put((short)i));
            }
            else SendDamage(true);
        }

        void OnPuppetImpact(Vector3 at, float speed)
        {
            if (Networked && S.IsClient) S.SendToHost(new NetWriter(Msg.SubImpact).Put(at).Put(speed));
        }

        void OnSubSaid(string text, float seconds)
        {
            if (Networked && S.IsServer) S.Broadcast(new NetWriter(Msg.SubSay).Put(text).Put(seconds), 255, true);
        }

        void OnHullFailed()
        {
            if (Server && !Over) EndMatch(false, "The submarine's hull gave out. The crew was lost to the abyss.");
        }

        // ================================================================== world: doors, dock
        void OnOpenableToggled(Openable o)
        {
            if (applyingNet || !Networked) return;
            int i = System.Array.IndexOf(openables, o);
            if (i < 0) return;
            var w = new NetWriter(Msg.Openable).Put((short)i).Put(o.IsOpen);
            if (S.IsServer) S.Broadcast(w, 255, true); else S.SendToHost(w);
        }

        void OnDockFlood()
        {
            if (applyingNet || !Networked) return;
            var w = new NetWriter(Msg.DockFlood).Put(false);
            if (S.IsServer) S.Broadcast(w, 255, true); else S.SendToHost(w);
        }

        // ================================================================== weapons
        void OnFired(Weapon w, Vector3 muzzle, Vector3 dir, Vector3 end)
        {
            if (!Networked) return;
            var m = new NetWriter(Msg.Shot).Put(S.LocalId).Put((byte)w.type).Put(muzzle).Put(dir).Put(end);
            if (S.IsServer) S.Broadcast(m, 255, true); else S.SendToHost(m);
        }

        void OnPuppetHit(Monster m, HitInfo h)
        {
            if (!Networked || !S.IsClient) return;
            S.SendToHost(new NetWriter(Msg.MonHit).Put(m.netId).Put(h.damage).Put((byte)h.kind).Put(h.point).Put(h.direction).Put(h.stun));
        }

        byte PlayerOf(GameObject source)
        {
            if (!source) return 255;
            if (local && source == local.gameObject) return S != null ? S.LocalId : (byte)0;
            var rd = source.GetComponentInParent<RemoteDiver>();
            return rd ? rd.id : (byte)255;
        }

        // ================================================================== monsters (host)
        void SendMonsters()
        {
            // new ones get a number and are announced; gone ones are removed
            foreach (var m in Monster.All)
            {
                if (!m || m.netId != 0 || !m.spawned || m.Info == null) continue;
                m.netId = nextMonsterId++;
                if (nextMonsterId == 0) nextMonsterId = 1;
                monsters[m.netId] = m;
                S.Broadcast(SpawnMessage(m.netId, m), 255, true);
            }
            foreach (var kv in monsters.ToArray())
                if (!kv.Value || !kv.Value.gameObject.activeInHierarchy)
                {
                    monsters.Remove(kv.Key);
                    S.Broadcast(new NetWriter(Msg.MonGone).Put(kv.Key), 255, true);
                }
            if (monsters.Count == 0) return;
            var w = new NetWriter(Msg.MonStates).Put((short)monsters.Count);
            foreach (var kv in monsters)
            {
                var m = kv.Value; var t = m.transform;
                w.Put(kv.Key).Put(t.position).Put(t.rotation).Put(m.Health).Put(m.NetState).Put(m.NetJaw).Put(m.NetRise);
            }
            S.Broadcast(w, 255, true);
        }

        NetWriter SpawnMessage(ushort id, Monster m)
        {
            int zone = m.Info != null && m.Info.sheet == 1 && m.transform.lossyScale.x > 1.2f ? 2 : 1;
            if (m.Info != null && m.Info.sheet == 2) zone = 3;
            return new NetWriter(Msg.MonSpawn).Put(id).Put(m.species).Put((byte)zone).Put(m.transform.position).Put(m.transform.rotation).Put(m.MaxHealth);
        }

        void OnScored(Monster m, float worth)
        {
            if (!Server) return;
            var who = S?.Player(m.lastHitBy);
            if (who != null) { who.kills++; who.bounty += worth; }
            string text = who != null ? $"{who.name} hunted {m.Display}  +{worth:0}" : $"{m.Display} hunted  +{worth:0}";
            Announce(text, who != null ? ColourOf(who.id) : new Color(1f, 0.85f, 0.45f));
            if (Networked) S.Broadcast(ScoreMessage(m.Display), 255, true);
        }

        NetWriter ScoreMessage(string killName)
        {
            var w = new NetWriter(Msg.Score).Put(TeamKills).Put(TeamBounty).Put(killName ?? "").Put((byte)S.Players.Count);
            foreach (var p in S.Players) w.Put(p.id).Put(p.kills).Put(p.bounty).Put(p.deaths);
            return w;
        }

        void OnSummonRequest(Vector3 at)
        {
            if (Networked && S.IsClient) S.SendToHost(new NetWriter(Msg.Summon).Put(at));
        }

        // ================================================================== health
        void OnRemoteHurt(DiverHealth h, float damage, string by, Vector3 from)
        {
            if (!Networked || !S.IsServer) return;
            S.SendTo(h.netId, new NetWriter(Msg.HurtPlayer).Put(damage).Put(by ?? "").Put(from));
        }

        void OnLocalDied(DiverHealth h, string by)
        {
            if (h != localHealth) return;
            if (S == null) return;
            if (S.IsServer) PlayerDied(S.LocalId, by);
            else S.SendToHost(new NetWriter(Msg.Died).Put(by ?? ""));
        }

        void PlayerDied(byte id, string by)
        {
            var p = S.Player(id);
            if (p != null) p.deaths++;
            Announce($"{(p != null ? p.name : "A diver")} was killed by {(string.IsNullOrEmpty(by) ? "the abyss" : by)}", new Color(1f, 0.45f, 0.4f));
            if (Networked) S.Broadcast(ScoreMessage(null), 255, true);
        }

        // ================================================================== the ending
        void EndMatch(bool won, string reason)
        {
            if (Over) return;
            Over = true; Won = won; OverReason = reason; overAt = Time.time;
            if (Networked && S.IsServer)
            {
                S.Broadcast(ScoreMessage(null), 255, true);
                S.Broadcast(new NetWriter(Msg.GameOver).Put(won).Put(reason).Put(Elapsed), 255, true);
            }
        }

        // ================================================================== feed
        /// <summary>Host / solo: show a line to everyone.</summary>
        void Announce(string text, Color c)
        {
            AddFeed(text, c);
            if (Networked && S.IsServer) S.Broadcast(new NetWriter(Msg.Feed).Put(text).Put(c.r).Put(c.g).Put(c.b), 255, true);
        }

        public void AddFeed(string text, Color c)
        {
            Feed.Add(new FeedLine { text = text, colour = c, time = Time.unscaledTime });
            if (Feed.Count > 6) Feed.RemoveAt(0);
        }

        public static Color ColourOf(byte id)
        {
            var p = NetSession.I ? NetSession.I.Player(id) : null;
            int v = p != null ? p.variant : 0;
            return Color.Lerp(DiverAppearance.Palettes[Mathf.Clamp(v, 0, 5)].suit, Color.white, 0.35f);
        }

        // ================================================================== receiving
        void Handle(byte from, NetReader r)
        {
            bool host = S.IsServer;
            if (host)
            {
                var sender = S.Player(from);
                if (sender == null || !sender.inGame) return;      // still loading: ignore
            }
            switch (r.Type)
            {
                case Msg.PlayerState:
                {
                    var st = DiverState.Read(r);
                    if (host) st.id = from;                        // a client can only move its own diver
                    var rd = Remote(st.id);
                    if (rd) rd.Push(st, seats);
                    if (host) { var w = new NetWriter(Msg.PlayerState); st.Write(w); S.Broadcast(w, from, true); }
                    break;
                }
                case Msg.Shot:
                {
                    byte id = r.Byte(); var type = (WeaponType)r.Byte(); Vector3 m = r.Vec(), d = r.Vec(), e = r.Vec();
                    if (host) id = from;
                    if (host) S.Broadcast(new NetWriter(Msg.Shot).Put(id).Put((byte)type).Put(m).Put(d).Put(e), from, true);
                    var rd = Remote(id);
                    if (localWeapons) localWeapons.ShowRemoteShot(rd ? rd.gameObject : null, type, m, d, e);
                    break;
                }
                case Msg.Died:
                    if (host) PlayerDied(from, r.Str());
                    break;
                case Msg.HurtPlayer:
                {
                    float d = r.Float(); string by = r.Str(); Vector3 at = r.Vec();
                    if (!host && localHealth) localHealth.Hurt(d, by, at);
                    break;
                }
                case Msg.Feed:
                    AddFeed(r.Str(), new Color(r.Float(), r.Float(), r.Float()));
                    break;
                case Msg.SubSay:
                {
                    string t = r.Str(); float s = r.Float();
                    if (dmg) dmg.SayLocal(t, s);
                    break;
                }

                // ---- submarine
                case Msg.SubInput:
                    if (host && sub)
                    {
                        Vector3 steer = r.Vec();
                        // only from whoever really sits at the helm
                        if (remotes.TryGetValue(from, out var rd) && rd && rd.Seat && rd.Seat.pilot) sub.remoteSteer = Vector3.ClampMagnitude(steer, 1.8f);
                    }
                    break;
                case Msg.SubState:
                    if (!host && sub)
                    {
                        Vector3 p = r.Vec(); float yaw = r.Float(); Vector3 v = r.Vec(); bool docked = r.Bool(); Vector3 steer = r.Vec();
                        sub.PushNet(p, yaw, v, docked, steer);
                    }
                    break;
                case Msg.SubDamage:
                    if (!host && dmg)
                    {
                        int n = r.Short();
                        var broken = new bool[n];
                        for (int i = 0; i < n; i++) broken[i] = r.Bool();
                        dmg.ApplyNet(broken, r.Float(), r.Float());
                    }
                    break;
                case Msg.Repair:
                    if (host && dmg)
                    {
                        int i = r.Short();
                        if (i >= 0 && i < dmg.points.Length && dmg.points[i] && dmg.points[i].Broken) { dmg.points[i].Repair(); SendDamage(true); }
                    }
                    break;
                case Msg.SubImpact:
                    if (host && dmg) dmg.OnImpact(r.Vec(), r.Float());
                    break;
                case Msg.Openable:
                {
                    int i = r.Short(); bool open = r.Bool();
                    if (i >= 0 && i < openables.Length && openables[i])
                    {
                        applyingNet = true;
                        openables[i].SetOpenFromNet(open);
                        applyingNet = false;
                        // Echo the authoritative result to the requester too, in case it just dived.
                        if (host) S.Broadcast(new NetWriter(Msg.Openable).Put((short)i).Put(openables[i].IsOpen), 255, true);
                    }
                    break;
                }
                case Msg.DockFlood:
                {
                    bool done = r.Bool();
                    if (dock)
                    {
                        applyingNet = true;
                        if (done) dock.SetFloodedInstant(); else dock.Flood();
                        applyingNet = false;
                    }
                    if (host) S.Broadcast(new NetWriter(Msg.DockFlood).Put(done), from, true);
                    break;
                }

                // ---- monsters
                case Msg.MonSpawn:
                    if (!host) SpawnPuppet(r);
                    break;
                case Msg.MonStates:
                    if (!host)
                    {
                        int n = r.Short();
                        for (int i = 0; i < n; i++)
                        {
                            ushort id = r.UShort(); Vector3 p = r.Vec(); Quaternion q = r.Rot(); float hp = r.Float(); byte st = r.Byte(); float jaw = r.Float(), rise = r.Float();
                            if (monsters.TryGetValue(id, out var m) && m) m.PushNet(p, q, hp, st, jaw, rise);
                        }
                    }
                    break;
                case Msg.MonGone:
                    if (!host)
                    {
                        ushort id = r.UShort();
                        if (monsters.TryGetValue(id, out var m) && m) Destroy(m.gameObject);
                        monsters.Remove(id);
                    }
                    break;
                case Msg.MonHit:
                    if (host)
                    {
                        ushort id = r.UShort();
                        var h = new HitInfo { damage = r.Float(), kind = (DamageKind)r.Byte(), point = r.Vec(), direction = r.Vec(), stun = r.Float() };
                        remotes.TryGetValue(from, out var rd);
                        h.source = rd ? rd.gameObject : null;
                        if (monsters.TryGetValue(id, out var m) && m && m.Alive)
                        {
                            if (!rd) m.lastHitBy = from;
                            m.TakeHit(h);
                        }
                    }
                    break;
                case Msg.Summon:
                    if (host && spawner) spawner.SummonAt(r.Vec());
                    break;

                // ---- the match
                case Msg.Score:
                    if (!host)
                    {
                        int kills = r.Int(); float bounty = r.Float(); string killName = r.Str();
                        int n = r.Byte();
                        for (int i = 0; i < n; i++)
                        {
                            byte id = r.Byte(); int k = r.Int(); float b = r.Float(); int d = r.Int();
                            var p = S.Player(id);
                            if (p != null) { p.kills = k; p.bounty = b; p.deaths = d; }
                        }
                        if (spawner) spawner.SetScore(kills, bounty, killName);
                    }
                    break;
                case Msg.GameOver:
                    if (!host)
                    {
                        Won = r.Bool(); OverReason = r.Str(); float t = r.Float();
                        Over = true; overAt = Time.time; startedAt = overAt - t;
                    }
                    break;
            }
        }

        void SpawnPuppet(NetReader r)
        {
            ushort id = r.UShort(); string species = r.Str(); int zone = r.Byte(); Vector3 p = r.Vec(); Quaternion q = r.Rot(); r.Float();
            if (monsters.TryGetValue(id, out var old) && old) return;
            var prefab = spawner && spawner.prefabs != null ? spawner.prefabs.FirstOrDefault(x => x && x.species == species) : null;
            if (!prefab) { Debug.LogWarning($"[Net] unknown monster species {species}"); return; }
            var m = Instantiate(prefab, p, q);
            m.name = prefab.name;
            m.puppet = true;
            m.spawned = true;
            m.netId = id;
            m.Init(zone);
            m.PushNet(p, q, m.MaxHealth, 0, 0f, 0f);
            monsters[id] = m;
        }

        // ================================================================== menus ask
        /// <summary>Automatic test: end the round now.</summary>
        public void TestEnd(bool win) { if (Server) EndMatch(win, win ? "Contract complete (test)." : "Lost (test)."); }

        /// <summary>Results screen: the host starts a new match for everyone (solo: just again).</summary>
        public void PlayAgain()
        {
            if (S != null && S.IsServer) S.StartMatch();
        }
    }
}
