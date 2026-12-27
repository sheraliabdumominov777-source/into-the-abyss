using System;
using System.Collections.Generic;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using IntoTheAbyss.Weapons;
using IntoTheAbyss.World;
using UnityEngine;
using Random = UnityEngine.Random;

namespace IntoTheAbyss.Monsters
{
    /// <summary>One animated joint of a monster (a body part with its pivot at the joint).</summary>
    [Serializable]
    public class MonsterJoint
    {
        public Transform t;
        public string anim;       // body, tail, seg, jaw, fin, tent, bell, leg, lure, halo, static
        public int i, side, k;
        public float amp = 1f;
        public Vector3 restPos;
        public Quaternion restRot = Quaternion.identity;
        public Vector3 restScale = Vector3.one;
    }

    /// <summary>
    /// A sea monster: senses divers in the water and the submarine, roams, chases, bites, can be shot, stunned and killed.
    /// Moves itself (no physics forces) and animates its joints procedurally. Stats come from <see cref="SpeciesInfo"/>.
    /// </summary>
    public class Monster : MonoBehaviour, IDamageable
    {
        public static readonly List<Monster> All = new List<Monster>();
        public static event Action<Monster> Killed;
        public const int Layer = 29;

        public string species;
        public MonsterJoint[] joints;
        public Transform mouth;
        public Light[] glows;
        [Tooltip("Rough body radius in metres at scale 1.")] public float radius = 0.5f;
        [Tooltip("Body length in metres at scale 1.")] public float length = 1f;
        [Tooltip("Walkers: how far below the origin the feet are (metres at scale 1).")] public float footDepth;
        public bool upright;
        public Renderer[] renderers;

        [NonSerialized] public bool spawned;
        [NonSerialized] public int homeZone = 1;
        [NonSerialized] public Vector3 home;
        [NonSerialized] public Monster leader;      // schoolers follow the first of their group
        [NonSerialized] public float speedMul = 1f, damageMul = 1f;

        // ---- network: the host runs every monster; the other players see puppets that follow the host's updates
        /// <summary>A copy driven by the network (no thinking, no moving by itself; hits are sent to the host).</summary>
        [NonSerialized] public bool puppet;
        [NonSerialized] public ushort netId;
        /// <summary>Host: the player whose hit came last (gets the bounty).</summary>
        [NonSerialized] public byte lastHitBy = 255;
        /// <summary>Client: a puppet was hit by the local player -> tell the host.</summary>
        public static Action<Monster, HitInfo> PuppetHit;
        /// <summary>Host: which player a hit came from (null = not a player).</summary>
        public static Func<GameObject, byte> PlayerOf;
        readonly IntoTheAbyss.Net.NetInterp interp = new IntoTheAbyss.Net.NetInterp();
        float netJaw, netRise;
        public byte NetState => (byte)state;
        public float NetJaw => jaw;
        public float NetRise => rise;

        public SpeciesInfo Info { get; private set; }
        public float Health { get; private set; }
        public float MaxHealth { get; private set; }
        public bool Alive => Health > 0f;
        public string Display => Info != null ? (big ? "Elder " + Info.display : Info.display) : species;
        public float Size => transform.lossyScale.x;
        public float Radius => radius * Size;
        public int CurrentZone { get; private set; } = 1;

        enum State { Roam, Hunt, Retreat, Flee, Stunned, Dead }
        /// <summary>For debugging / the test probe: what it is doing and to whom.</summary>
        [NonSerialized] public string LastAvoid;
        public string StateName => state + (targetDiver ? " diver" : targetSub ? " sub" : "");
        State state = State.Roam;
        bool big;                          // a zone 2 (bigger, faster) copy of a first-sheet species
        float speed, nextThink, nextBite, stateUntil, provokedUntil, flashUntil, deathTime;
        float jaw, jawTarget, rise, animPhase, turnBend, veilPhase;
        Vector3 wander, retreatDir, lastPos, vel;
        float wanderUntil;
        DiverHealth targetDiver;
        bool targetSub;
        DiverHealth provoker;
        Vector3 hold;                     // ambushers wait here
        bool initialised;
        MaterialPropertyBlock mpb;
        float[] glowIntensity;
        float nextFloorCheck, floorY = float.NegativeInfinity;
        float nextSound;
        int seed;

        static float lastSubHit = -100f;
        static int envMask = ~((1 << 2) | (1 << Layer));

        // ------------------------------------------------------------------ setup
        /// <summary>Called by the spawner (or on enable for hand-placed ones). zone 2 makes first-sheet species bigger and faster.</summary>
        public void Init(int zone)
        {
            Info = SpeciesInfo.Get(species);
            if (Info == null) { Debug.LogWarning("Unknown monster species " + species); enabled = false; return; }
            homeZone = zone;
            big = Info.sheet == 1 && zone >= 2;
            float hp = Info.health * (big ? SpeciesInfo.Zone2Health : 1f);
            if (big)
            {
                transform.localScale *= SpeciesInfo.Zone2Scale;
                speedMul *= SpeciesInfo.Zone2Speed;
                damageMul *= SpeciesInfo.Zone2Damage;
            }
            MaxHealth = Health = hp;
            home = hold = transform.position;
            wander = transform.position;
            lastPos = transform.position;
            if (glows != null) { glowIntensity = new float[glows.Length]; for (int i = 0; i < glows.Length; i++) glowIntensity[i] = glows[i] ? glows[i].intensity : 0f; }
            var tg = GetComponent<Targetable>();
            if (tg) tg.label = Display;
            initialised = true;
            animPhase = Random.value * 10f;
            seed = Random.Range(0, 1000);
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            if (!initialised) Init(DepthZones.Main ? DepthZones.ZoneAt(transform.position) : 1);
        }

        // ------------------------------------------------------------------ damage
        public void TakeHit(HitInfo h)
        {
            if (!Alive) return;
            if (puppet)
            {
                // the host decides the damage; show the hit right away
                flashUntil = Time.time + 0.1f;
                PuppetHit?.Invoke(this, h);
                if (Time.time > nextSound) { nextSound = Time.time + 1.5f; MonsterAudio.Play(Info.sheet == 2 ? MonsterAudio.Call : MonsterAudio.Growl, transform.position, Size * length * 0.5f, 0.7f); }
                return;
            }
            if (PlayerOf != null && h.source) { byte who = PlayerOf(h.source); if (who != 255) lastHitBy = who; }
            float mul = (h.kind == DamageKind.Pierce || h.kind == DamageKind.Pulse || h.kind == DamageKind.Blade) ? Info.armour : 1f;
            Health -= h.damage * mul;
            flashUntil = Time.time + 0.1f;
            provokedUntil = Time.time + 25f;
            var src = h.source ? h.source.GetComponentInParent<DiverHealth>() : null;
            provoker = src ? src : NearestDiver(Info.sense * 3f);
            if (h.stun > 0f && Health > 0f)
            {
                state = State.Stunned;
                stateUntil = Time.time + h.stun * (Info.sheet == 2 ? 0.5f : 1f);
            }
            if (Health <= 0f) { Die(); return; }
            if (Info.flees && Health < MaxHealth * 0.35f && state != State.Stunned)
            {
                state = State.Flee; stateUntil = Time.time + 7f;
                retreatDir = AwayFrom(provoker ? provoker.transform.position : transform.position - transform.forward);
            }
            else if (state == State.Roam) state = State.Hunt;
            if (Time.time > nextSound) { nextSound = Time.time + 1.5f; MonsterAudio.Play(Info.sheet == 2 ? MonsterAudio.Call : MonsterAudio.Growl, transform.position, Size * length * 0.5f, 0.7f); }
        }

        void Die()
        {
            Health = 0f;
            state = State.Dead;
            deathTime = Time.time;
            jawTarget = 0.8f;
            var tg = GetComponent<Targetable>();
            if (tg) tg.enabled = false;
            Killed?.Invoke(this);
            MonsterAudio.Play(Info.sheet == 2 ? MonsterAudio.Call : MonsterAudio.Growl, transform.position, Size * length * 0.5f, 1f);
        }

        // ------------------------------------------------------------------ think
        void Update()
        {
            if (!initialised || Info == null) return;
            float dt = Time.deltaTime;
            if (puppet) { PuppetUpdate(dt); return; }
            if (state == State.Dead) { DeadUpdate(dt); Animate(dt); return; }
            CurrentZone = DepthZones.Main ? DepthZones.ZoneAt(transform.position) : homeZone;

            if (Time.time >= nextThink) { nextThink = Time.time + 0.35f + Random.value * 0.15f; Think(); }

            Vector3 dir = transform.forward; float want = 0f;
            switch (state)
            {
                case State.Stunned:
                    want = 0f; dir = transform.forward + Vector3.down * 0.2f;
                    if (Time.time > stateUntil) state = State.Hunt;
                    break;
                case State.Flee:
                    dir = retreatDir; want = Info.chase;
                    if (Time.time > stateUntil) state = State.Roam;
                    break;
                case State.Retreat:
                    dir = retreatDir; want = Mathf.Lerp(Info.cruise, Info.chase, 0.7f);
                    if (Time.time > stateUntil) state = HasTarget ? State.Hunt : State.Roam;
                    break;
                case State.Hunt:
                    if (!HasTarget) { state = State.Roam; break; }
                    HuntStep(ref dir, ref want);
                    break;
                default:
                    RoamStep(ref dir, ref want);
                    break;
            }
            jaw = Mathf.MoveTowards(jaw, jawTarget, dt * 3.5f);
            Move(dir, want * speedMul, dt);
            Animate(dt);
        }

        bool HasTarget => (targetDiver && targetDiver.Exposed) || (targetSub && SubTargetable);

        static bool SubTargetable
        {
            get { var s = SubmarineController.Main; return s && !s.Docked && s.Depth > 2.5f; }
        }

        float ZoneSense
        {
            get
            {
                float z = Info.sheet == 2 ? 1f : CurrentZone <= 1 ? 0.55f : 1.1f;
                if (Time.time < provokedUntil) z = Mathf.Max(z, 2.5f);
                return Info.sense * z * Mathf.Sqrt(Mathf.Max(Size, 0.5f));
            }
        }

        void Think()
        {
            if (state == State.Flee || state == State.Stunned) return;
            float sense = ZoneSense;
            if (Info.behaviour == Behaviour.Schooler && Time.time >= provokedUntil) sense = Mathf.Min(sense, 6f);
            // the nearest diver in the water, or the submarine
            targetDiver = null; targetSub = false;
            float best = sense;
            if (Time.time < provokedUntil && provoker && provoker.Exposed)
            {
                targetDiver = provoker; best = 0f;
            }
            else
            {
                foreach (var d in DiverHealth.All)
                {
                    if (!d.Exposed) continue;
                    float dd = Vector3.Distance(d.Chest, transform.position);
                    if (Info.behaviour == Behaviour.Walker && Mathf.Abs(d.Chest.y - transform.position.y) > 6f + Radius * 2f) continue;
                    if (dd < best) { best = dd; targetDiver = d; }
                }
            }
            if (Info.subBite > 0 && SubTargetable && targetDiver == null)
            {
                float ds = SubDistance(out _);
                // the big ones are drawn to the boat's lights from further away
                float subSense = sense * (Info.sheet == 2 ? 1.5f : 1f);
                if (ds < subSense && (Info.behaviour != Behaviour.Walker || ds < Radius * 3f + 6f)) targetSub = true;
            }
            // the first-sheet species keep to zones 1-2, the giants to zone 3 (they give up the chase at the border)
            if (HasTarget && Time.time >= provokedUntil)
            {
                int tz = DepthZones.Main ? DepthZones.ZoneAt(TargetPoint) : homeZone;
                if (Info.sheet == 2 && tz < 3) { targetDiver = null; targetSub = false; }
            }
            if (state == State.Roam && HasTarget) state = State.Hunt;
            if (state == State.Hunt && !HasTarget) state = State.Roam;
        }

        Vector3 TargetPoint
        {
            get
            {
                if (targetDiver) return targetDiver.Chest;
                SubDistance(out var p);
                return p;
            }
        }

        /// <summary>Distance from the mouth to the submarine hull (a capsule along the boat).</summary>
        float SubDistance(out Vector3 hullPoint)
        {
            var s = SubmarineController.Main;
            hullPoint = s ? s.transform.position : transform.position;
            if (!s) return float.MaxValue;
            Vector3 m = MouthPoint;
            Vector3 a = s.transform.TransformPoint(new Vector3(0, 2.2f, -10f)), b = s.transform.TransformPoint(new Vector3(0, 2.2f, 10f));
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(m - a, ab) / ab.sqrMagnitude);
            Vector3 c = a + ab * t;
            Vector3 toM = m - c;
            float d = toM.magnitude;
            hullPoint = c + (d > 0.01f ? toM / d : Vector3.up) * 2.6f;
            return Mathf.Max(0f, d - 2.6f);
        }

        public Vector3 MouthPoint => mouth ? mouth.position : transform.position + transform.forward * length * 0.5f * Size;

        DiverHealth NearestDiver(float within)
        {
            DiverHealth best = null; float bd = within;
            foreach (var d in DiverHealth.All)
            {
                if (!d.Alive) continue;
                float dd = Vector3.Distance(d.transform.position, transform.position);
                if (dd < bd) { bd = dd; best = d; }
            }
            return best;
        }

        Vector3 AwayFrom(Vector3 p)
        {
            Vector3 a = transform.position - p;
            a.y *= 0.3f;
            if (a.sqrMagnitude < 0.01f) a = -transform.forward;
            return (a.normalized + Random.insideUnitSphere * 0.4f + Vector3.up * 0.15f).normalized;
        }

        // ------------------------------------------------------------------ behaviour steps
        void RoamStep(ref Vector3 dir, ref float want)
        {
            jawTarget = 0.05f;
            switch (Info.behaviour)
            {
                case Behaviour.Lurker:
                    want = 0f; dir = transform.forward;
                    rise = Mathf.MoveTowards(rise, 0f, Time.deltaTime * 0.6f);
                    return;
                case Behaviour.Ambusher:
                    // hover near the hold point, the lure dangling
                    dir = (hold - transform.position);
                    want = dir.magnitude > 3f ? Info.cruise * 1.5f : 0.15f;
                    if (dir.magnitude < 3f) dir = transform.forward + new Vector3(Mathf.Sin(Time.time * 0.3f), 0, Mathf.Cos(Time.time * 0.23f)) * 0.3f;
                    return;
            }
            if (leader && leader.Alive && leader != this && leader.state == State.Roam)
            {
                // follow the group: stay a few metres from the leader
                Vector3 to = leader.transform.position + leader.transform.right * (seed % 3 - 1) * 2f - leader.transform.forward * 1.5f - transform.position;
                dir = to.sqrMagnitude > 1f ? to : leader.transform.forward;
                want = Mathf.Clamp(to.magnitude * 0.8f, Info.cruise * 0.6f, Info.chase * 0.7f);
                return;
            }
            if (Time.time > wanderUntil || (wander - transform.position).sqrMagnitude < 16f) PickWander();
            dir = wander - transform.position;
            want = Info.cruise;
        }

        void PickWander()
        {
            wanderUntil = Time.time + Random.Range(10f, 22f);
            float r = Info.sheet == 2 ? 90f : 35f;
            // curiosity: now and then drift over towards the divers / the boat, so the hunt comes to you
            float curious = Info.sheet == 2 ? 0.55f : CurrentZone >= 2 ? 0.4f : 0.2f;
            if (Random.value < curious && Info.behaviour != Behaviour.Ambusher)
            {
                Vector3? near = null;
                foreach (var d in DiverHealth.All) if (d.Exposed) { near = d.transform.position; break; }
                var sb = SubmarineController.Main;
                if (near == null && SubTargetable) near = sb.transform.position;
                if (near.HasValue && Vector3.Distance(near.Value, transform.position) < 160f)
                {
                    Vector3 p = near.Value + Random.insideUnitSphere * 12f;
                    int z = DepthZones.Main ? DepthZones.ZoneAt(p) : homeZone;
                    if ((Info.sheet == 2) == (z >= 3)) { wander = p; return; }
                }
            }
            for (int k = 0; k < 8; k++)
            {
                Vector3 p = home + new Vector3(Random.Range(-r, r), Random.Range(-r, r) * 0.25f, Random.Range(-r, r));
                if (Info.behaviour == Behaviour.Walker) p.y = transform.position.y;
                if (DepthZones.Main)
                {
                    int z = DepthZones.ZoneAt(p);
                    if (Info.sheet == 2 ? z < 3 : z > 2) continue;
                    if (p.y > DepthZones.Main.surfaceY - 3f - Radius) continue;
                }
                if (Physics.CheckSphere(p, Radius, envMask, QueryTriggerInteraction.Ignore)) continue;
                wander = p;
                return;
            }
            wander = home;
        }

        void HuntStep(ref Vector3 dir, ref float want)
        {
            Vector3 tp = TargetPoint;
            float dist = targetDiver ? Vector3.Distance(MouthPoint, tp) : SubDistance(out tp);
            Vector3 to = tp - transform.position;
            float reach = Info.reach * Mathf.Max(Size, 0.6f) * (big ? 0.85f : 1f);
            switch (Info.behaviour)
            {
                case Behaviour.Lurker:
                {
                    // strike upwards when prey is over the opening
                    Vector3 flat = Vector3.ProjectOnPlane(to, Vector3.up);
                    bool over = flat.magnitude < Radius * 1.4f && to.y > -2f && to.y < 40f;
                    rise = Mathf.MoveTowards(rise, over ? 1f : 0f, Time.deltaTime * (over ? 1.4f : 0.5f));
                    jawTarget = over ? 1f : 0.2f;
                    want = 0f; dir = transform.forward;
                    if (over && rise > 0.8f && dist < reach + rise * 8f) TryBite(tp);
                    return;
                }
                case Behaviour.Ambusher:
                    if (dist > ZoneSense * 0.8f && Time.time > provokedUntil) { dir = hold - transform.position; want = Info.cruise; jawTarget = 0.3f; return; }
                    break;
                case Behaviour.Drifter:
                    dir = to; want = Mathf.Lerp(Info.cruise, Info.chase, dist < reach * 4f ? 1f : 0.3f);
                    jawTarget = dist < reach * 3f ? 1f : 0.3f;
                    if (dist < reach) TryBite(tp);
                    return;
            }
            dir = to;
            // close in fast, open the jaws for the last few metres
            want = dist > reach * 6f ? Mathf.Lerp(Info.cruise, Info.chase, 0.7f) : Info.chase;
            jawTarget = dist < reach * 4f ? 1f : 0.15f;
            if (dist < reach) TryBite(tp);
        }

        void TryBite(Vector3 at)
        {
            if (Time.time < nextBite) return;
            nextBite = Time.time + Info.attackCooldown * Random.Range(0.85f, 1.15f);
            jaw = 1f; jawTarget = 0f;
            MonsterAudio.Play(MonsterAudio.Chomp, MouthPoint, Size * length * 0.4f, 1f);
            if (Info.behaviour == Behaviour.Drifter && Info.sheet == 1) MonsterAudio.Play(MonsterAudio.Sting, at, 1f, 0.8f);
            float dmg = Info.bite * damageMul;
            if (targetDiver)
            {
                targetDiver.Hurt(dmg, Display, MouthPoint);
            }
            else if (targetSub && SubmarineDamage.Main && Time.time - lastSubHit > (Info.sheet == 2 ? 10f : 10f))
            {
                // one hull hit every few seconds at most, whoever is attacking, so the crew has time to repair
                lastSubHit = Time.time;
                var sd = SubmarineDamage.Main;
                if (Info.subBite >= 3) sd.CreatureHit();
                else sd.MonsterBite(at, Info.subBite, Display);
            }
            // hunters swim off after a bite and come back; drifters and lurkers stay
            if (Info.behaviour == Behaviour.Hunter || Info.behaviour == Behaviour.Schooler || Info.behaviour == Behaviour.Ambusher || Info.behaviour == Behaviour.Walker)
            {
                state = State.Retreat;
                stateUntil = Time.time + Random.Range(1.4f, 3f) * (Info.sheet == 2 ? 1.6f : 1f);
                retreatDir = AwayFrom(at);
                if (Info.behaviour == Behaviour.Walker) retreatDir.y = 0f;
            }
            if (Info.sheet == 2 && Time.time > nextSound)
            {
                nextSound = Time.time + 6f;
                MonsterAudio.Play(Info.id == "HollowWarden" || Info.id == "ThornLamprey" ? MonsterAudio.Screech : MonsterAudio.Call, transform.position, Size * length * 0.5f, 1f);
            }
        }

        // ------------------------------------------------------------------ movement
        void Move(Vector3 dir, float want, float dt)
        {
            if (Info.behaviour == Behaviour.Lurker) return;
            Vector3 pos = transform.position;
            if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
            dir.Normalize();
            float r = Radius;
            bool walker = Info.behaviour == Behaviour.Walker;
            if (!walker && DepthZones.Main)
            {
                float top = DepthZones.Main.surfaceY - 2f - r;
                if (pos.y > top) dir += Vector3.down * Mathf.Clamp01((pos.y - top) * 0.3f) * 2f;
                // keep off the bottom
                if (Time.time > nextFloorCheck)
                {
                    nextFloorCheck = Time.time + 0.25f;
                    floorY = Physics.Raycast(pos, Vector3.down, out var fh, r * 3f + 6f, envMask, QueryTriggerInteraction.Ignore) ? fh.point.y : float.NegativeInfinity;
                }
                // keep clear of the bottom, but a hunter may dip low to get at prey near the floor
                bool lowPrey = state == State.Hunt && HasTarget && TargetPoint.y - floorY < r * 1.3f + 2f;
                float clearance = lowPrey ? r * 0.5f + 0.3f : r * 1.3f + 1.5f;
                if (pos.y - floorY < clearance) dir += Vector3.up * 1.2f;
                // the world edge
                var dz = DepthZones.Main;
                Vector2 c = dz.ToIsland(pos);
                if (c.x < dz.boundsMin.x + 40f || c.x > dz.boundsMax.x - 40f || c.y < dz.boundsMin.y + 40f || c.y > dz.boundsMax.y - 40f)
                    dir += (home - pos).normalized * 1.5f;
            }
            // feel ahead for rock
            float look = r + Mathf.Max(speed, 1f) * 1.2f + 1f;
            if (Physics.SphereCast(pos, r * 0.55f, walker ? Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized : transform.forward, out var hit, look, envMask, QueryTriggerInteraction.Ignore))
            {
                bool isSub = targetSub && SubmarineController.Owning(hit.collider.transform);
                // thin things (kelp, cables) are pushed through, not steered around
                bool thin = hit.collider.name.Contains("Kelp") || hit.collider.bounds.size.x + hit.collider.bounds.size.z < r * 2f;
                LastAvoid = hit.collider.name;
                if (!isSub && !thin)
                {
                    Vector3 slide = Vector3.ProjectOnPlane(dir, hit.normal);
                    dir = (slide.normalized + hit.normal * (1.2f - hit.distance / look)).normalized;
                    if (walker) dir.y = 0f;
                }
            }
            dir.Normalize();
            speed = Mathf.MoveTowards(speed, want, dt * (Info.chase * 0.8f + 0.5f));

            Vector3 oldFwd = transform.forward;
            float turn = Info.turn * (speed > Info.cruise * 1.2f ? 1.2f : 1f) * dt;
            if (upright || walker)
            {
                Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
                if (flat.sqrMagnitude > 1e-4f)
                {
                    var targetRot = Quaternion.LookRotation(flat.normalized, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turn);
                }
                Vector3 step = (walker ? transform.forward : dir) * speed * dt;
                pos += step;
            }
            else
            {
                // fish: yaw and pitch separately (pitch limited) so a turn-around never flips through the vertical
                Vector3 cf = transform.forward;
                Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
                float curYaw = Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg;
                float tgtYaw = flatDir.sqrMagnitude > 1e-4f ? Mathf.Atan2(flatDir.x, flatDir.z) * Mathf.Rad2Deg : curYaw;
                float maxPitch = Info.sheet == 2 ? 30f : 50f;
                float curPitch = Mathf.Asin(Mathf.Clamp(cf.y, -1f, 1f)) * Mathf.Rad2Deg;
                float tgtPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg, -maxPitch, maxPitch);
                // while turning hard, level out first
                float yawErr = Mathf.Abs(Mathf.DeltaAngle(curYaw, tgtYaw));
                if (yawErr > 60f) tgtPitch *= 0.3f;
                float yaw = Mathf.MoveTowardsAngle(curYaw, tgtYaw, turn);
                float pitch = Mathf.MoveTowards(curPitch, tgtPitch, turn * 0.6f);
                transform.rotation = Quaternion.Euler(-pitch, yaw, 0f);
                pos += transform.forward * speed * dt;
            }
            if (walker)
            {
                if (Time.time > nextFloorCheck)
                {
                    nextFloorCheck = Time.time + 0.1f;
                    if (Physics.Raycast(pos + Vector3.up * (r * 2f + 4f), Vector3.down, out var fh, r * 4f + 30f, envMask, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
                }
                if (!float.IsNegativeInfinity(floorY))
                {
                    float targetY = floorY + footDepth * Size;
                    pos.y = Mathf.MoveTowards(pos.y, targetY, dt * Mathf.Max(3f, Mathf.Abs(targetY - pos.y) * 4f));
                }
                else pos.y -= dt * 2f;
            }
            float yawRate = Vector3.SignedAngle(Vector3.ProjectOnPlane(oldFwd, Vector3.up), Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up) / Mathf.Max(dt, 1e-4f);
            turnBend = Mathf.Lerp(turnBend, Mathf.Clamp(yawRate / Mathf.Max(Info.turn, 1f), -1f, 1f), dt * 4f);
            transform.position = pos;
            vel = (pos - lastPos) / Mathf.Max(dt, 1e-4f);
            lastPos = pos;
        }

        // ------------------------------------------------------------------ network puppet
        /// <summary>Client: the host's latest state for this monster.</summary>
        public void PushNet(Vector3 p, Quaternion r, float health, byte st, float jawV, float riseV)
        {
            interp.Push(p, r);
            Health = health;
            netJaw = jawV; netRise = riseV;
            var s = (State)st;
            if (s == State.Dead) { if (state != State.Dead) PuppetDie(); }
            else state = s;
        }

        void PuppetDie()
        {
            Health = 0f;
            state = State.Dead;
            deathTime = Time.time;
            var tg = GetComponent<Targetable>();
            if (tg) tg.enabled = false;
            MonsterAudio.Play(Info.sheet == 2 ? MonsterAudio.Call : MonsterAudio.Growl, transform.position, Size * length * 0.5f, 1f);
        }

        void PuppetUpdate(float dt)
        {
            if (interp.Sample(out var p, out var r))
            {
                Vector3 old = transform.position, oldF = transform.forward;
                transform.SetPositionAndRotation(p, r);
                float sp = (p - old).magnitude / Mathf.Max(dt, 1e-4f);
                speed = Mathf.Lerp(speed, Mathf.Min(sp, Info.chase * 2f + 1f), 1f - Mathf.Exp(-6f * dt));
                float yawRate = Vector3.SignedAngle(Vector3.ProjectOnPlane(oldF, Vector3.up), Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up) / Mathf.Max(dt, 1e-4f);
                turnBend = Mathf.Lerp(turnBend, Mathf.Clamp(yawRate / Mathf.Max(Info.turn, 1f), -1f, 1f), dt * 4f);
            }
            jaw = Mathf.MoveTowards(jaw, netJaw, dt * 3.5f);
            rise = Mathf.MoveTowards(rise, netRise, dt * 1.5f);
            if (state == State.Dead && glows != null && glowIntensity != null)
            {
                float t = Time.time - deathTime;
                for (int i = 0; i < glows.Length; i++)
                    if (glows[i]) glows[i].intensity = Mathf.Lerp(glowIntensity[i], 0f, t / 4f);
            }
            Animate(dt);
        }

        void DeadUpdate(float dt)
        {
            float t = Time.time - deathTime;
            speed = Mathf.MoveTowards(speed, 0f, dt * 2f);
            // roll belly up and drift: small ones float up, the giants sink into the dark
            if (!upright && Info.behaviour != Behaviour.Walker && Info.behaviour != Behaviour.Lurker)
            {
                var belly = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized + Vector3.down * 0.15f, Vector3.down);
                transform.rotation = Quaternion.Slerp(transform.rotation, belly, dt * 0.6f);
            }
            if (Info.behaviour != Behaviour.Lurker)
            {
                float vy = Info.sheet == 2 ? -0.6f : 0.35f;
                Vector3 p = transform.position + (transform.forward * speed + Vector3.up * vy) * dt;
                if (DepthZones.Main && p.y > DepthZones.Main.surfaceY - 0.6f) p.y = DepthZones.Main.surfaceY - 0.6f;
                if (Physics.Raycast(transform.position, Vector3.down, out var fh, Radius + 0.5f, envMask, QueryTriggerInteraction.Ignore) && vy < 0) p.y = transform.position.y;
                transform.position = p;
            }
            rise = Mathf.MoveTowards(rise, 0f, dt * 0.3f);
            jaw = Mathf.MoveTowards(jaw, jawTarget, dt);
            if (glows != null)
                for (int i = 0; i < glows.Length; i++)
                    if (glows[i]) glows[i].intensity = Mathf.Lerp(glowIntensity[i], 0f, t / 4f);
            if (t > 45f)
            {
                if (spawned) Destroy(gameObject);
                else gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ animation
        void LateUpdate()
        {
            if (renderers == null) return;
            bool flash = Time.time < flashUntil;
            if (flash || mpb != null)
            {
                mpb ??= new MaterialPropertyBlock();
                foreach (var r in renderers)
                {
                    if (!r) continue;
                    if (flash) { mpb.SetColor("_BaseColor", new Color(1f, 0.35f, 0.3f)); r.SetPropertyBlock(mpb); }
                    else r.SetPropertyBlock(null);
                }
                if (!flash) mpb = null;
            }
        }

        void Animate(float dt)
        {
            if (joints == null) return;
            bool dead = state == State.Dead;
            float sp01 = Mathf.Clamp01(speed / Mathf.Max(Info.chase, 0.5f));
            float life = dead ? Mathf.Clamp01(1f - (Time.time - deathTime) / 3f) : state == State.Stunned ? 0.25f : 1f;
            float freq = (Info.sheet == 2 ? 0.55f : 1.1f) + 2.2f * sp01 / Mathf.Sqrt(Mathf.Max(Size * length / 3f, 0.4f));
            if (species == "Rimejaw") freq = .19f + .24f * sp01;
            animPhase += dt * freq * Mathf.PI * 2f * Mathf.Max(life, 0.05f);
            veilPhase += dt * (1.04f + .32f * sp01) * life;
            float tm = Time.time + seed * 0.37f;
            foreach (var j in joints)
            {
                if (!j.t) continue;
                Quaternion off = Quaternion.identity;
                float a = j.amp * life;
                switch (j.anim)
                {
                    case "tail":
                        off = Quaternion.Euler(0f, a * ((14f + 10f * j.i) * Mathf.Sin(animPhase - j.i * 1.1f) - turnBend * 20f), 0f);
                        break;
                    case "seg" when species == "Rimejaw":
                        float beat = animPhase - j.i * .64f;
                        off = Quaternion.Euler(a * 1.6f * Mathf.Sin(beat * .5f),
                            a * ((3.6f + j.i * .86f + 2f * sp01) * Mathf.Sin(beat) - turnBend * 4f), 0);
                        break;
                    case "fin" when species == "Rimejaw":
                        off = Quaternion.Euler(0, 0, a * (j.side * 8f * Mathf.Sin(animPhase * .5f) + turnBend * 12f));
                        break;
                    case "tent" when species == "Veilreaper":
                        float ripple = veilPhase + seed * .37f - j.i * .67f + j.k * 1.43f;
                        float curl = jaw * Mathf.Clamp01(1f - j.i / 6f);
                        off = Quaternion.Euler(a * (6f * Mathf.Sin(ripple) - 15f * curl + 3f * sp01),
                            a * 2f * Mathf.Sin(ripple * .5f),
                            a * (5f * Mathf.Cos(tm * .91f + j.k * 2.12f - j.i * .7f) + (j.k < 5 ? 1 : -1) * (3 - j.i) * curl));
                        break;
                    case "halo" when species == "Veilreaper":
                        j.t.localScale = j.restScale * (1 + a * (.027f * Mathf.Sin(tm * 1.6f) + .09f * jaw));
                        off = Quaternion.Euler(0, 0, tm * 5f);
                        break;
                    case "seg":
                        off = Quaternion.Euler(a * 2.5f * Mathf.Sin(animPhase * 0.5f - j.i * 0.4f),
                                               a * (7f + j.i * 0.4f) * Mathf.Sin(animPhase - j.i * 0.55f) - turnBend * 6f * life, 0f);
                        break;
                    case "jaw":
                        off = Quaternion.Euler(Mathf.Lerp(3f + 2f * Mathf.Sin(tm * 1.3f), 34f, jaw), 0f, 0f);
                        break;
                    case "fin":
                        off = Quaternion.Euler(0f, 0f, j.side * a * (8f + 14f * (1f - sp01)) * Mathf.Sin(animPhase * 0.6f + j.side));
                        break;
                    case "tent":
                        float wave = Mathf.Sin(tm * (1.4f + sp01) + j.k * 0.9f - j.i * 0.8f);
                        float wave2 = Mathf.Sin(tm * 1.1f + j.k * 1.7f - j.i * 0.6f);
                        float grab = state == State.Hunt ? jaw * 6f : 0f;
                        off = Quaternion.Euler(a * (9f + grab) * wave, 0f, a * 9f * wave2);
                        break;
                    case "bell":
                        float s = Mathf.Sin(tm * (1.8f + sp01 * 1.5f)) * life;
                        j.t.localScale = Vector3.Scale(j.restScale, new Vector3(1f + 0.07f * s, 1f + 0.07f * s, 1f - 0.06f * s));
                        if (Info.behaviour == Behaviour.Lurker)
                        {
                            j.t.localPosition = j.restPos + Vector3.up * rise * 7f;
                            j.t.localScale = Vector3.Scale(j.restScale, Vector3.one * (1f + 0.05f * s + rise * 0.1f + jaw * 0.08f));
                        }
                        continue;
                    case "leg":
                        float ph = animPhase * 0.8f + (j.k % 2 == 0 ? 0f : Mathf.PI) + (j.side > 0 ? Mathf.PI : 0f);
                        float moving = Mathf.Clamp01(speed / 0.5f);
                        if (j.i == 0) off = Quaternion.Euler(0f, a * moving * 16f * Mathf.Cos(ph), j.side * a * moving * 12f * Mathf.Max(0f, Mathf.Sin(ph)));
                        else off = Quaternion.Euler(0f, 0f, j.side * a * (moving * 8f * Mathf.Max(0f, Mathf.Sin(ph)) - (dead ? 30f : 0f)));
                        break;
                    case "lure":
                        off = Quaternion.Euler(a * 7f * Mathf.Sin(tm * 1.3f + j.i), 0f, a * 6f * Mathf.Sin(tm * 0.9f + j.i * 0.7f));
                        break;
                    case "halo":
                        off = Quaternion.Euler(0f, 0f, tm * 25f);
                        break;
                    default:
                        continue;
                }
                j.t.localRotation = j.restRot * off;
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, Radius);
            Gizmos.DrawWireSphere(MouthPoint, 0.2f * Mathf.Max(Size, 1f));
        }
    }
}
