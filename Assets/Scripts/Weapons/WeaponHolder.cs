using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Weapons
{
    /// <summary>
    /// Carries one weapon. The diver turns with the camera while holding a gun; the right hand grips it and the
    /// left hand holds the foregrip of the long guns (IK through <see cref="DiverPose"/>).
    /// Left mouse fires (or stabs / throws), R reloads, G drops. Holding a weapon and a repair tool at the same time
    /// is not possible: picking up one puts the other down.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class WeaponHolder : MonoBehaviour
    {
        public SubFXLibrary fx;
        [Tooltip("Size of the weapons in the hand (the cartoon diver has big gloves).")]
        public float aimRange = 150f;

        /// <summary>The weapon in the hands (null = hands free).</summary>
        public Weapon Held { get; private set; }
        /// <summary>Everything the diver carries. The ones not in hand are stowed on the belt (hidden).</summary>
        public readonly List<Weapon> Carried = new List<Weapon>();
        public static int Slot(WeaponType t) => (int)t + 1;      // keys 1..9 in the order of the weapon sheet
        public bool Reloading => reloadUntil > Time.time;
        /// <summary>The local diver fired (weapon, muzzle, direction, end of a hitscan shot): the network shows it to the others.</summary>
        public static event System.Action<Weapon, Vector3, Vector3, Vector3> Fired;
        Vector3 lastEnd;

        ThirdPersonDiverController player;
        DiverPose pose;
        ToolHolder tools;
        float nextShot, reloadUntil, kick, stab, hitMarkerUntil;
        bool killMarker, leftArmOurs;
        Vector3 aimPoint, aimDir;
        string message; float messageUntil;
        static Texture2D white;

        void Awake()
        {
            player = GetComponent<ThirdPersonDiverController>();
            pose = GetComponent<DiverPose>();
            tools = GetComponent<ToolHolder>();
            pose.AfterPose += PlaceWeapon;
            Damage.OnDamaged += OnDamaged;
        }

        void OnDestroy() => Damage.OnDamaged -= OnDamaged;

        void OnDamaged(HitInfo h, bool killed)
        {
            if (h.source != gameObject) return;
            hitMarkerUntil = Time.time + 0.25f;
            killMarker = killed;
        }

        public void Say(string s, float secs = 2.5f) { message = s; messageUntil = Time.time + secs; }

        // ---------------------------------------------------------------- pick up / drop
        /// <summary>Take a weapon: it goes onto the belt and into the hands (the one held before is stowed).</summary>
        public void PickUp(Weapon w) => PickUp(w, true);

        public void PickUp(Weapon w, bool equip)
        {
            if (!w || Carried.Contains(w)) { if (w && equip) Equip(w); return; }
            // one of each kind: a second one of the same kind swaps places with the carried one
            var same = Carried.FirstOrDefault(x => x.type == w.type);
            if (same)
            {
                bool wasHeld = same == Held;
                Carried.Remove(same);
                if (wasHeld) { Held = null; ReleaseArms(); }
                same.gameObject.SetActive(true);
                same.transform.SetParent(w.transform.parent, true);
                same.transform.SetPositionAndRotation(w.transform.position, w.transform.rotation);
                same.SetHeld(false);
            }
            Carried.Add(w);
            Carried.Sort((a, b) => a.type.CompareTo(b.type));
            w.SetHeld(true);
            w.transform.SetParent(transform, true);
            w.ShowLoaded(w.ammo > 0);
            if (equip) Equip(w);
            else w.gameObject.SetActive(false);
            SubAudio.PlayAt(SubAudio.Clank, transform.position + Vector3.up, 0.3f, 1.3f);
        }

        /// <summary>Take every weapon in a rack at once (the "Take all weapons" prompt on the cage).</summary>
        public int PickUpAll(IEnumerable<Weapon> weapons)
        {
            int n = 0;
            foreach (var w in weapons.ToList())
                if (w && !w.Held && w.isActiveAndEnabled) { PickUp(w, false); n++; }
            if (!Held && Carried.Count > 0) Equip(Carried[0]);
            Say($"Took {n} weapons.  1-9 or Q to switch, 0 to put away.", 5f);
            return n;
        }

        /// <summary>Put a carried weapon in the hands (stowing the current one).</summary>
        public void Equip(Weapon w)
        {
            if (!w || !Carried.Contains(w) || w == Held) return;
            if (tools && tools.Held) tools.Drop();
            Holster();
            Held = w;
            w.gameObject.SetActive(true);
            w.SetHeld(true);
            w.ShowLoaded(w.ammo > 0);
            reloadUntil = 0f; kick = stab = 0f;
            nextShot = Mathf.Max(nextShot, Time.time + 0.25f);
            SubAudio.PlayAt(WeaponAudio.Click, transform.position + Vector3.up, 0.4f, 0.9f, 10f);
            Say($"{w.displayName}:  {HelpFor(w)}", 3f);
        }

        /// <summary>Stow the weapon in hand on the belt (hands free, e.g. to pick up a repair tool).</summary>
        public void Holster()
        {
            if (!Held) return;
            var w = Held;
            Held = null;
            reloadUntil = 0f;
            ReleaseArms();
            w.gameObject.SetActive(false);
        }

        /// <summary>Refill every carried weapon (ammo crate). Returns how many needed it.</summary>
        public int RestockAll()
        {
            int n = 0;
            foreach (var w in Carried) if (w.Restock()) n++;
            return n;
        }

        void Cycle(int dir)
        {
            if (Carried.Count == 0) return;
            int i = Held ? Carried.IndexOf(Held) : (dir > 0 ? -1 : 0);
            Equip(Carried[(i + dir + Carried.Count) % Carried.Count]);
        }

        static string HelpFor(Weapon w) => w.mode switch
        {
            FireMode.Melee => "Left mouse: stab",
            FireMode.Throw => w.type == WeaponType.SeaMine ? "Left mouse: drop a mine (arms after 2 s)" : "Left mouse: throw",
            FireMode.Reel => "Left mouse: fire the spear, it reels back by itself",
            _ => "Left mouse: fire    R: reload",
        };

        public void Drop()
        {
            if (!Held) return;
            Vector3 start = transform.position + transform.forward * 0.6f + Vector3.up * 1.0f;
            Vector3 pos = transform.position + transform.forward * 0.6f;
            Vector3 normal = Vector3.up;
            Transform parent = null;
            if (Physics.Raycast(start, Vector3.down, out var hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                pos = hit.point; normal = hit.normal;
                var sub = SubmarineController.Owning(hit.collider.transform);
                if (sub) parent = sub.transform;
            }
            // lying on its side
            var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.right, normal), normal) * Quaternion.Euler(0, 0, 90);
            DropAt(pos + normal * 0.06f, rot, parent);
        }

        void DropAt(Vector3 pos, Quaternion rot, Transform parent)
        {
            var w = Held;
            Held = null;
            Carried.Remove(w);
            reloadUntil = 0f;
            ReleaseArms();
            w.transform.SetParent(parent, true);
            w.transform.SetPositionAndRotation(pos, rot);
            w.SetHeld(false);
        }

        /// <summary>A grenade / mine stack that is used up goes back to where it came from (the cage restocks it).</summary>
        void ReturnHome(Weapon w)
        {
            Held = null;
            Carried.Remove(w);
            ReleaseArms();
            var home = w.GetComponent<WeaponHome>();
            if (home) home.Return(w);
            else { w.transform.SetParent(null, true); w.SetHeld(false); w.gameObject.SetActive(false); }
        }

        void ReleaseArms()
        {
            if (pose) { pose.right.active = false; if (leftArmOurs) pose.left.active = false; }
            leftArmOurs = false;
            if (player) player.aimFacing = false;
        }

        // ---------------------------------------------------------------- update
        static readonly Key[] SlotKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

        void Update()
        {
            var kb = InputGate.Kb; var mouse = InputGate.Mouse;
            bool busy = player.IsSeated || player.IsClimbing;
            // switching: 1-9 pick a weapon, Q cycles, 0 puts it away
            if (kb != null && !busy && Carried.Count > 0)
            {
                for (int k = 0; k < SlotKeys.Length; k++)
                    if (kb[SlotKeys[k]].wasPressedThisFrame)
                    {
                        var w = Carried.FirstOrDefault(x => Slot(x.type) == k + 1);
                        if (w) Equip(w); else Say("You are not carrying that one.", 1.5f);
                    }
                if (kb.qKey.wasPressedThisFrame) Cycle(1);
                if (kb.digit0Key.wasPressedThisFrame) Holster();
            }
            if (!Held) return;
            player.aimFacing = !busy && Held.mode != FireMode.Throw;
            if (busy)
            {
                if (leftArmOurs && !player.IsSeated) pose.left.active = false;
                leftArmOurs = false;
                if (!player.IsSeated) pose.right.active = false;
                return;
            }
            if (kb != null && kb.gKey.wasPressedThisFrame) { Drop(); if (Carried.Count > 0) Cycle(1); return; }

            Aim();

            // reload
            if (Reloading == false && reloadUntil > 0f)
            {
                reloadUntil = 0f;
                int take = Mathf.Min(Held.magSize - Held.ammo, Held.reserve);
                Held.ammo += take; Held.reserve -= take;
                Held.ShowLoaded(Held.ammo > 0);
                SubAudio.PlayAt(WeaponAudio.Click, Held.transform.position, 0.5f, 0.8f, 10f);
            }
            bool canReload = !Held.Infinite && !Held.Throwable && Held.ammo < Held.magSize && Held.reserve > 0;
            if (kb != null && kb.rKey.wasPressedThisFrame && canReload && !Reloading) StartReload();

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool trigger = mouse != null && locked && (Held.automatic ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame);
            if (trigger && Time.time >= nextShot && !Reloading)
            {
                if (Held.Infinite || Held.ammo > 0) Fire();
                else if (canReload) StartReload();
                else { SubAudio.PlayAt(WeaponAudio.Click, Held.transform.position, 0.4f, 1.3f, 8f); nextShot = Time.time + 0.3f; Say("Out of ammo. Restock at an ammo crate."); }
                if (!Held) return;
            }
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 3f);
            stab = Mathf.MoveTowards(stab, 0f, Time.deltaTime * 4f);
            UpdateGoals();
        }

        void StartReload()
        {
            reloadUntil = Time.time + Held.reloadTime;
            SubAudio.PlayAt(WeaponAudio.Click, Held.transform.position, 0.5f, 1.1f, 10f);
        }

        void Aim()
        {
            var cam = player.cameraRig ? player.cameraRig.transform : null;
            Vector3 origin = cam ? cam.position : transform.position + Vector3.up * 1.5f;
            Vector3 dir = cam ? cam.forward : transform.forward;
            // start the ray level with the player so nothing behind the diver can block it
            float skip = cam ? Mathf.Max(0f, Vector3.Dot(transform.position + Vector3.up * 1.2f - origin, dir)) : 0f;
            aimPoint = origin + dir * aimRange;
            if (Physics.Raycast(origin + dir * skip, dir, out var hit, aimRange, ~(1 << 2), QueryTriggerInteraction.Ignore))
                aimPoint = hit.point;
            Vector3 from = Held.Muzzle;
            aimDir = (aimPoint - from).sqrMagnitude > 1f ? (aimPoint - from).normalized : dir;
        }

        // ---------------------------------------------------------------- shots
        void Fire()
        {
            var w = Held;
            nextShot = Time.time + w.fireInterval;
            kick = w.recoil;
            Vector3 muzzle = w.Muzzle;
            lastEnd = muzzle + aimDir * w.effectiveRange;
            if (w.recoil > 0.2f) ThirdPersonCamera.Shake(w.recoil * 0.4f);
            switch (w.mode)
            {
                case FireMode.Hitscan: FireHitscan(w); w.ammo--; break;
                case FireMode.Projectile: FireProjectile(w); w.ammo--; w.ShowLoaded(w.ammo > 0); break;
                case FireMode.Reel: FireReel(w); break;
                case FireMode.Melee: Stab(w); break;
                case FireMode.Throw: Throw(w); break;
            }
            Fired?.Invoke(w, muzzle, aimDir, lastEnd);
            if (w == Held && !w.Infinite && !w.Throwable && w.ammo == 0 && w.reserve > 0) StartReload();
        }

        void FireHitscan(Weapon w)
        {
            Vector3 m = w.Muzzle;
            SubAudio.PlayAt(w.pellets > 1 ? WeaponAudio.Blast : WeaponAudio.Zap, m, 0.8f, Random.Range(0.95f, 1.08f), 50f);
            MuzzleFlash(m, w.glow, w.pellets > 1 ? 7f : 4f);
            for (int i = 0; i < w.pellets; i++)
            {
                Vector3 d = aimDir;
                if (w.spread > 0f) d = Quaternion.AngleAxis(Random.Range(-w.spread, w.spread), Vector3.Cross(d, Vector3.up).normalized) * Quaternion.AngleAxis(Random.Range(-w.spread, w.spread), Vector3.up) * d;
                Vector3 end = m + d * w.effectiveRange;
                if (Physics.Raycast(m, d, out var hit, w.effectiveRange, ~(1 << 2), QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    Damage.Apply(hit.collider, new HitInfo { damage = w.damage, kind = DamageKind.Pulse, point = hit.point, direction = d, source = gameObject });
                    if (hit.collider.attachedRigidbody) hit.collider.attachedRigidbody.AddForceAtPosition(d * 1.5f, hit.point, ForceMode.Impulse);
                    if (i == 0) { Impact(hit.point, hit.normal, w.glow); lastEnd = hit.point; }
                }
                Tracer.Spawn(m, end, w.glow, w.pellets > 1 ? 0.035f : 0.05f);
            }
        }

        void FireProjectile(Weapon w)
        {
            if (!w.projectileModel) return;
            bool torpedo = w.type == WeaponType.TorpedoLauncher;
            Vector3 m = w.Muzzle;
            var g = Instantiate(w.projectileModel, torpedo ? m : (w.loaded ? w.loaded.position : m), Quaternion.LookRotation(aimDir));
            g.SetActive(true);
            g.name = torpedo ? "Torpedo" : "Spear";
            var p = g.AddComponent<Projectile>();
            p.kind = torpedo ? Projectile.Kind.Torpedo : Projectile.Kind.Spear;
            p.damage = w.damage; p.maxRange = w.effectiveRange; p.radius = torpedo ? 7f : 0f; p.owner = gameObject; p.fx = fx;
            p.Launch(aimDir * w.projectileSpeed);
            SubAudio.PlayAt(WeaponAudio.Thunk, m, 0.9f, torpedo ? 0.6f : Random.Range(0.95f, 1.1f), 50f);
            Bubbles(m, aimDir, torpedo ? 60 : 25);
        }

        void FireReel(Weapon w)
        {
            if (w.ammo <= 0) return;      // the spear is still out on its line
            w.ammo = 0;
            w.ShowLoaded(false);
            var g = Instantiate(w.projectileModel, w.loaded ? w.loaded.position : w.Muzzle, Quaternion.LookRotation(aimDir));
            g.SetActive(true);
            g.name = "Reel Spear";
            var p = g.AddComponent<Projectile>();
            p.kind = Projectile.Kind.ReelSpear;
            p.damage = w.damage; p.maxRange = w.effectiveRange; p.owner = gameObject; p.fx = fx;
            p.Launch(aimDir * w.projectileSpeed, w);
            SubAudio.PlayAt(WeaponAudio.Thunk, w.Muzzle, 0.9f, 1.2f, 50f);
            Bubbles(w.Muzzle, aimDir, 20);
        }

        void Stab(Weapon w)
        {
            stab = 1f;
            SubAudio.PlayAt(WeaponAudio.Swish, w.transform.position, 0.6f, Random.Range(0.9f, 1.2f), 15f);
            Vector3 eye = transform.position + Vector3.up * 1.2f;
            Vector3 dir = Vector3.Slerp(transform.forward, aimDir, 0.5f);
            if (Physics.SphereCast(eye, 0.45f, dir, out var hit, w.effectiveRange, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                bool dmg = Damage.Apply(hit.collider, new HitInfo { damage = w.damage, kind = DamageKind.Blade, point = hit.point, direction = dir, source = gameObject });
                SubAudio.PlayAt(dmg ? WeaponAudio.Hit : SubAudio.Clank, hit.point, 0.5f, dmg ? 0.8f : 1.5f, 15f);
            }
        }

        void Throw(Weapon w)
        {
            bool mine = w.type == WeaponType.SeaMine;
            var src = w.GetComponentInChildren<MeshFilter>();
            var g = new GameObject(w.displayName);
            var model = Instantiate(src.gameObject, g.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = src.transform.localRotation;
            model.transform.localScale = src.transform.lossyScale;
            g.transform.SetPositionAndRotation(w.transform.position, w.transform.rotation);
            var p = g.AddComponent<Projectile>();
            p.kind = mine ? Projectile.Kind.Mine : w.type == WeaponType.ShockGrenade ? Projectile.Kind.ShockGrenade : Projectile.Kind.SonarGrenade;
            p.damage = w.damage; p.radius = w.effectiveRange; p.owner = gameObject; p.fx = fx;
            Vector3 v = mine ? transform.forward * w.projectileSpeed + Vector3.down * 1f : (aimDir + Vector3.up * 0.25f).normalized * w.projectileSpeed;
            p.Launch(v + (player.IsSwimming ? Vector3.zero : Vector3.zero));
            SubAudio.PlayAt(WeaponAudio.Swish, w.transform.position, 0.5f, 0.8f, 15f);
            stab = 1f;
            w.ammo--;
            if (w.ammo <= 0)
            {
                ReturnHome(w);
                Say($"No {w.displayName}s left. The weapon cage has more.", 3f);
                if (Carried.Count > 0) Cycle(1);
            }
        }

        // ---------------------------------------------------------------- another player's shot (network)
        static readonly Dictionary<WeaponType, Weapon> templates = new Dictionary<WeaponType, Weapon>();

        static Weapon Template(WeaponType t)
        {
            if (templates.TryGetValue(t, out var w) && w) return w;
            foreach (var x in FindObjectsByType<Weapon>(FindObjectsInactive.Include))
                if (x.type == t) { templates[t] = x; return x; }
            return null;
        }

        /// <summary>Show a shot another player fired: flash, sound, tracer or a harmless copy of the projectile.</summary>
        public void ShowRemoteShot(GameObject shooter, WeaponType type, Vector3 m, Vector3 dir, Vector3 end)
        {
            var w = Template(type);
            if (!w) return;
            if (dir.sqrMagnitude < 1e-4f) dir = shooter ? shooter.transform.forward : Vector3.forward;
            dir.Normalize();
            switch (w.mode)
            {
                case FireMode.Hitscan:
                    SubAudio.PlayAt(w.pellets > 1 ? WeaponAudio.Blast : WeaponAudio.Zap, m, 0.8f, Random.Range(0.95f, 1.08f), 50f);
                    MuzzleFlash(m, w.glow, w.pellets > 1 ? 7f : 4f);
                    for (int i = 0; i < Mathf.Min(w.pellets, 4); i++)
                    {
                        Vector3 e = i == 0 ? end : m + (Quaternion.AngleAxis(Random.Range(-w.spread, w.spread), Vector3.up) * dir) * Vector3.Distance(m, end);
                        Tracer.Spawn(m, e, w.glow, w.pellets > 1 ? 0.035f : 0.05f);
                    }
                    if ((end - m).magnitude < w.effectiveRange - 0.5f) Impact(end, -dir, w.glow);
                    break;
                case FireMode.Projectile:
                case FireMode.Reel:
                {
                    if (!w.projectileModel) break;
                    bool torpedo = type == WeaponType.TorpedoLauncher;
                    var g = Instantiate(w.projectileModel, m, Quaternion.LookRotation(dir));
                    g.SetActive(true);
                    var p = g.AddComponent<Projectile>();
                    p.visualOnly = true;
                    p.kind = torpedo ? Projectile.Kind.Torpedo : w.mode == FireMode.Reel ? Projectile.Kind.ReelSpear : Projectile.Kind.Spear;
                    p.damage = 0f; p.maxRange = w.effectiveRange; p.radius = torpedo ? 7f : 0f; p.owner = shooter; p.fx = fx;
                    p.Launch(dir * w.projectileSpeed);
                    SubAudio.PlayAt(WeaponAudio.Thunk, m, 0.9f, torpedo ? 0.6f : Random.Range(0.95f, 1.1f), 50f);
                    Bubbles(m, dir, torpedo ? 60 : 25);
                    break;
                }
                case FireMode.Melee:
                    SubAudio.PlayAt(WeaponAudio.Swish, m, 0.6f, Random.Range(0.9f, 1.2f), 15f);
                    break;
                case FireMode.Throw:
                {
                    bool mine = type == WeaponType.SeaMine;
                    var src = w.GetComponentInChildren<MeshFilter>(true);
                    if (!src) break;
                    var g = new GameObject(w.displayName + " (other player)");
                    var model = Instantiate(src.gameObject, g.transform, false);
                    model.SetActive(true);
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = src.transform.localRotation;
                    model.transform.localScale = src.transform.lossyScale;
                    g.transform.SetPositionAndRotation(m, Quaternion.LookRotation(dir));
                    var p = g.AddComponent<Projectile>();
                    p.visualOnly = true;
                    p.kind = mine ? Projectile.Kind.Mine : type == WeaponType.ShockGrenade ? Projectile.Kind.ShockGrenade : Projectile.Kind.SonarGrenade;
                    p.damage = 0f; p.radius = w.effectiveRange; p.owner = shooter; p.fx = fx;
                    Vector3 fwd = shooter ? shooter.transform.forward : dir;
                    p.Launch(mine ? fwd * w.projectileSpeed + Vector3.down : (dir + Vector3.up * 0.25f).normalized * w.projectileSpeed);
                    SubAudio.PlayAt(WeaponAudio.Swish, m, 0.5f, 0.8f, 15f);
                    break;
                }
            }
        }

        void MuzzleFlash(Vector3 at, Color c, float intensity)
        {
            var g = new GameObject("Muzzle Flash");
            g.transform.position = at;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = 6f; l.intensity = intensity; l.shadows = LightShadows.None;
            g.AddComponent<FadeLight>().seconds = 0.12f;
        }

        void Impact(Vector3 at, Vector3 normal, Color c)
        {
            var g = new GameObject("Impact");
            g.transform.position = at + normal * 0.1f;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = 3f; l.intensity = 4f; l.shadows = LightShadows.None;
            g.AddComponent<FadeLight>().seconds = 0.2f;
            if (fx)
            {
                var ps = SubFX.Make(g.transform, SubFX.Kind.Sparks, fx, Vector3.zero, Quaternion.LookRotation(normal));
                var em = ps.emission; em.rateOverTimeMultiplier = 0f;
                ps.Emit(10);
            }
        }

        void Bubbles(Vector3 at, Vector3 dir, int count)
        {
            if (!fx || !WaterVolume.InWater(at)) return;
            var g = new GameObject("Shot Bubbles");
            g.transform.position = at;
            var ps = SubFX.Make(g.transform, SubFX.Kind.Bubbles, fx, Vector3.zero, Quaternion.LookRotation(dir));
            var em = ps.emission; em.rateOverTimeMultiplier = 0f;
            var main = ps.main; main.startSizeMultiplier = 0.1f;
            ps.Emit(count);
            Destroy(g, 5f);
        }

        // ---------------------------------------------------------------- arms
        void UpdateGoals()
        {
            Transform sh = pose.ShoulderR;
            if (!sh) return;
            Vector3 r = transform.right, u = transform.up;
            Vector3 S = sh.position;
            Vector3 d = Held.mode == FireMode.Throw ? transform.forward : aimDir;
            Vector3 hand;
            if (Held.mode == FireMode.Melee || Held.mode == FireMode.Throw)
                hand = S + d * (0.26f + 0.2f * stab) - u * (0.18f - 0.1f * stab) + r * 0.04f;
            else if (Held.twoHanded)
                hand = S + d * 0.18f - u * 0.17f - r * 0.06f;           // long guns: butt at the shoulder, held across
            else
                hand = S + d * 0.4f - u * 0.1f - r * 0.08f;             // pistol: arm stretched out
            hand -= d * kick * 0.25f;
            if (Reloading) hand += -u * 0.12f - d * 0.05f;
            pose.right.active = true; pose.right.weight = 1f; pose.right.hand = hand; pose.right.elbowHint = -u + r * 0.8f;

            if (Held.twoHanded)
            {
                // where the foregrip will be once the weapon sits in the right hand this frame
                Quaternion rot = WeaponRotation(d, u);
                Vector3 grip = hand + (hand - S).normalized * 0.07f;
                pose.left.active = true; pose.left.weight = 1f;
                pose.left.hand = grip + rot * Vector3.Scale(Held.offHandLocal, Held.transform.lossyScale) - (rot * Vector3.up) * 0.04f;
                pose.left.elbowHint = -u - r * 0.8f;
                leftArmOurs = true;
            }
            else if (leftArmOurs) { pose.left.active = false; leftArmOurs = false; }
        }

        Quaternion WeaponRotation(Vector3 d, Vector3 u)
        {
            if (Reloading) d = Quaternion.AngleAxis(25f, transform.right) * d;
            if (Held.mode == FireMode.Melee) d = Quaternion.AngleAxis(-20f * (1f - stab), transform.right) * d;
            if (Held.mode == FireMode.Throw) return Quaternion.LookRotation(transform.forward, u);
            return Quaternion.LookRotation(d, Vector3.ProjectOnPlane(u, d));
        }

        /// <summary>After the arms are posed: put the weapon's grip in the right glove, barrel along the aim.</summary>
        void PlaceWeapon()
        {
            if (!Held || !pose.HandR) return;
            Vector3 wrist = pose.HandR.position;
            Vector3 handDir = (wrist - pose.ShoulderR.position).normalized;
            Vector3 d = player.IsSeated || player.IsClimbing ? transform.forward : (Held.mode == FireMode.Throw ? transform.forward : aimDir);
            if (d.sqrMagnitude < 0.5f) d = transform.forward;
            Held.transform.SetPositionAndRotation(wrist + handDir * 0.07f, WeaponRotation(d, transform.up));
        }

        // ---------------------------------------------------------------- HUD
        void OnGUI()
        {
            if (player.IsSeated) return;
            if (!white) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
            DrawSlots();
            if (!Held) { DrawMessage(); return; }
            float cx = Screen.width / 2f, cy = Screen.height / 2f;
            // crosshair at the screen centre (the aim point)
            if (Held.mode != FireMode.Throw)
            {
                var c = new Color(0.45f, 0.95f, 1f, 0.9f);
                float gap = Held.pellets > 1 ? 14f : Held.mode == FireMode.Melee ? 3f : 6f, len = 8f;
                Rect[] bars = { new Rect(cx - gap - len, cy - 1, len, 2), new Rect(cx + gap, cy - 1, len, 2), new Rect(cx - 1, cy - gap - len, 2, len), new Rect(cx - 1, cy + gap, 2, len) };
                GUI.color = new Color(0, 0, 0, 0.6f);
                foreach (var b in bars) GUI.DrawTexture(new Rect(b.x + 1, b.y + 1, b.width, b.height), white);
                GUI.color = c;
                foreach (var b in bars) GUI.DrawTexture(b, white);
                GUI.DrawTexture(new Rect(cx - 1, cy - 1, 2, 2), white);
            }
            if (Time.time < hitMarkerUntil)
            {
                GUI.color = killMarker ? new Color(1f, 0.35f, 0.3f) : Color.white;
                for (int i = 0; i < 4; i++)
                {
                    float a = 45f + 90f * i;
                    var m = GUI.matrix;
                    GUIUtility.RotateAroundPivot(a, new Vector2(cx, cy));
                    GUI.DrawTexture(new Rect(cx + 9, cy - 1, 9, 2), white);
                    GUI.matrix = m;
                }
            }
            GUI.color = Color.white;

            // sonar contacts
            var cam = Camera.main;
            if (cam)
            {
                var ms = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperCenter, normal = { textColor = new Color(0.5f, 1f, 1f) } };
                foreach (var t in Targetable.All)
                {
                    if (!t || !t.Marked) continue;
                    Vector3 sp = cam.WorldToScreenPoint(t.Centre);
                    if (sp.z < 0) continue;
                    float y = Screen.height - sp.y;
                    float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 6f);
                    float s = 14f * pulse;
                    GUI.color = new Color(0.4f, 1f, 1f, 0.9f);
                    GUI.DrawTexture(new Rect(sp.x - s, y - s, 2 * s, 2), white); GUI.DrawTexture(new Rect(sp.x - s, y + s, 2 * s, 2), white);
                    GUI.DrawTexture(new Rect(sp.x - s, y - s, 2, 2 * s), white); GUI.DrawTexture(new Rect(sp.x + s, y - s, 2, 2 * s + 2), white);
                    GUI.Label(new Rect(sp.x - 80, y + s + 2, 160, 20), $"{t.label}  {(t.Centre - transform.position).magnitude:0} m", ms);
                }
                GUI.color = Color.white;
            }

            // ammo panel (bottom left, above the player help)
            var big = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerLeft };
            var small = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.LowerLeft };
            string ammoText = Held.Infinite ? (Held.mode == FireMode.Reel ? (Held.ammo > 0 ? "READY" : "REELING...") : "")
                            : Held.Throwable ? $"x {Held.ammo}" : $"{Held.ammo} / {Held.reserve}";
            if (Reloading) ammoText = "RELOADING...";
            var box = new Rect(Screen.width / 2f - 160, Screen.height - 86, 320, 70);
            GUI.color = new Color(0, 0, 0, 0.45f); GUI.DrawTexture(box, white); GUI.color = Color.white;
            GUI.Label(new Rect(box.x + 12, box.y + 4, 300, 22), Held.displayName.ToUpperInvariant(), small);
            big.normal.textColor = (!Held.Infinite && Held.ammo == 0 && !Reloading) ? new Color(1f, 0.45f, 0.35f) : new Color(0.55f, 1f, 1f);
            GUI.Label(new Rect(box.x + 12, box.y + 22, 300, 30), ammoText, big);
            GUI.Label(new Rect(box.x + 12, box.y + 48, 300, 20), "LMB " + (Held.mode == FireMode.Melee ? "stab" : Held.Throwable ? "throw" : "fire") + (Held.Infinite || Held.Throwable ? "" : "   R reload") + "   G drop   1-9/Q switch", small);
            DrawMessage();
        }

        static readonly string[] ShortNames = { "Harpoon", "Pistol", "Knife", "Shotgun", "Reel", "Torpedo", "Shock", "Sonar", "Mine" };

        /// <summary>The weapon belt: one box per weapon kind (key number, name, ammo), the one in hand lit up.</summary>
        void DrawSlots()
        {
            if (Carried.Count == 0) return;
            const float w = 74f, h = 44f, gap = 4f;
            float x0 = Screen.width / 2f - (9 * w + 8 * gap) / 2f, y = Screen.height - 140f;
            var num = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            var nm = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
            var am = new GUIStyle(GUI.skin.label) { fontSize = 10, alignment = TextAnchor.LowerCenter };
            for (int k = 0; k < 9; k++)
            {
                var c = Carried.FirstOrDefault(x => Slot(x.type) == k + 1);
                var r = new Rect(x0 + k * (w + gap), y, w, h);
                bool on = c && c == Held;
                GUI.color = on ? new Color(0.2f, 0.75f, 0.85f, 0.75f) : new Color(0, 0, 0, c ? 0.5f : 0.2f);
                GUI.DrawTexture(r, white);
                GUI.color = c ? Color.white : new Color(1, 1, 1, 0.3f);
                GUI.Label(new Rect(r.x + 4, r.y + 1, 20, 16), (k + 1).ToString(), num);
                GUI.Label(new Rect(r.x, r.y + 6, w, 20), ShortNames[k], nm);
                if (c) GUI.Label(new Rect(r.x, r.y, w, h - 1), c.Infinite ? "" : c.Throwable ? $"x{c.ammo}" : $"{c.ammo}/{c.reserve}", am);
            }
            GUI.color = Color.white;
            if (!Held) GUI.Label(new Rect(x0, y - 20, 9 * w + 8 * gap, 18), "Hands free.  1-9 or Q: take out a weapon", new GUIStyle(nm) { fontSize = 12 });
        }

        void DrawMessage()
        {
            if (Time.time < messageUntil && message != null)
            {
                var ms2 = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.Label(new Rect(2, Screen.height - 128, Screen.width, 30), message, ms2);
                GUI.color = new Color(0.85f, 0.97f, 1f);
                GUI.Label(new Rect(0, Screen.height - 130, Screen.width, 30), message, ms2);
                GUI.color = Color.white;
            }
        }

#if UNITY_EDITOR
        /// <summary>Play-mode tests (batch mode cannot click the mouse): aim along the camera and pull the trigger.</summary>
        public void TestFire() { if (!Held) return; Aim(); Fire(); }
#endif

        // ---------------------------------------------------------------- editor previews
        /// <summary>Editor preview: pose the diver aiming the weapon at a point.</summary>
        public void PreviewAim(Weapon w, Vector3 target)
        {
            player = GetComponent<ThirdPersonDiverController>();
            pose = GetComponent<DiverPose>();
            pose.EnsureInit();
            Held = w;
            w.transform.SetParent(transform, true);
            w.ShowLoaded(true);
            Vector3 flat = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flat);
            aimPoint = target;
            PlaceWeapon();
            aimDir = (target - w.Muzzle).normalized;
            UpdateGoals();
            pose.ApplyNow();
            PlaceWeapon();
        }
    }

    /// <summary>A short glowing streak from the muzzle to where a pulse shot hit.</summary>
    public class Tracer : MonoBehaviour
    {
        LineRenderer lr; float t; Color c;
        static Material mat;

        public static void Spawn(Vector3 a, Vector3 b, Color c, float width)
        {
            if (!mat) mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var g = new GameObject("Tracer");
            var tr = g.AddComponent<Tracer>();
            tr.c = c;
            tr.lr = g.AddComponent<LineRenderer>();
            tr.lr.positionCount = 2; tr.lr.SetPosition(0, a); tr.lr.SetPosition(1, b);
            tr.lr.widthMultiplier = width; tr.lr.sharedMaterial = mat;
            tr.lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.lr.startColor = tr.lr.endColor = c * 2f;
        }

        void Update()
        {
            t += Time.deltaTime / 0.12f;
            var k = new Color(c.r, c.g, c.b, 1f - t) * (2f - t);
            lr.startColor = lr.endColor = k;
            lr.widthMultiplier *= 0.9f;
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
