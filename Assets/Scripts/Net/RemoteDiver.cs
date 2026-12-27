using IntoTheAbyss.Characters;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using IntoTheAbyss.Weapons;
using UnityEngine;

namespace IntoTheAbyss.Net
{
    /// <summary>What one diver looks like this instant, as sent over the network (about 20 times a second).</summary>
    public struct DiverState
    {
        public const byte Aboard = 1, Swim = 2, Alive = 4, Exposed = 8, Lamp = 16;
        public byte id, flags;
        public Vector3 pos;          // submarine-local when Aboard, else world
        public float yaw;            // relative to the submarine when Aboard
        public float anim;
        public sbyte seat;           // index into NetGame's seat list, -1 standing
        public sbyte weapon;         // WeaponType held, -1 none
        public Vector3 aim;          // world aim direction

        public bool Has(byte f) => (flags & f) != 0;

        public void Write(NetWriter w)
        {
            w.Put(id).Put(flags).Put(pos).Put(yaw).Put(anim).Put(seat).Put(weapon)
             .Put((short)Mathf.RoundToInt(aim.x * 30000f)).Put((short)Mathf.RoundToInt(aim.y * 30000f)).Put((short)Mathf.RoundToInt(aim.z * 30000f));
        }

        public static DiverState Read(NetReader r)
        {
            var s = new DiverState { id = r.Byte(), flags = r.Byte(), pos = r.Vec(), yaw = r.Float(), anim = r.Float(), seat = r.SByte(), weapon = r.SByte() };
            s.aim = new Vector3(r.Short() / 30000f, r.Short() / 30000f, r.Short() / 30000f);
            return s;
        }
    }

    /// <summary>
    /// Another player's diver: a copy of the diver body that follows their updates (smoothed), plays the swim / walk
    /// animation, sits in seats, holds the weapon they hold and shows their name above the head.
    /// On the host, monsters hunt it like any diver (its <see cref="DiverHealth"/> is in remote mode).
    /// </summary>
    public class RemoteDiver : MonoBehaviour
    {
        public byte id;
        public string playerName = "Diver";
        public int variant;
        public DiverState state;
        public DiverHealth health;
        public float lastUpdate;

        readonly NetInterp interp = new NetInterp();
        bool interpAboard;
        Animator animator;
        DiverPose pose;
        DiverAppearance look;
        Light lamp;
        Renderer[] renderers;
        GameObject heldModel;
        int heldType = -1;
        Seat seat;
        bool visible = true;
        static GUIStyle tagStyle, tagShadow;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int UnderwaterId = Animator.StringToHash("Underwater");

        /// <summary>A body for other players, made from the local diver with everything that reads input removed.</summary>
        public static GameObject MakeTemplate(GameObject localPlayer)
        {
            var holder = new GameObject("Remote Diver Template");
            holder.SetActive(false);
            holder.hideFlags = HideFlags.HideInHierarchy;
            var go = Instantiate(localPlayer, holder.transform);
            go.name = "Remote Diver";
            // anything carried (weapons, tools) belongs to the local player only
            foreach (var it in go.GetComponentsInChildren<Interactable>(true)) if (it) DestroyImmediate(it.gameObject);
            foreach (var c in go.GetComponents<WeaponHolder>()) DestroyImmediate(c);
            foreach (var c in go.GetComponents<ToolHolder>()) DestroyImmediate(c);
            foreach (var c in go.GetComponents<ThirdPersonDiverController>()) DestroyImmediate(c);
            foreach (var c in go.GetComponents<CharacterController>()) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<AudioListener>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Camera>(true)) DestroyImmediate(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;
            return go;
        }

        public static RemoteDiver Spawn(GameObject template, byte id, string name, int variant)
        {
            var go = Instantiate(template);
            go.name = $"Remote Diver {id} ({name})";
            var h = go.GetComponent<DiverHealth>();
            if (h) { h.remote = true; h.netId = id; }
            var rd = go.AddComponent<RemoteDiver>();
            rd.id = id; rd.playerName = name; rd.variant = variant; rd.health = h;
            go.SetActive(true);
            rd.SetVariant(variant);
            return rd;
        }

        void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            pose = GetComponent<DiverPose>();
            look = GetComponentInChildren<DiverAppearance>();
            var l = transform.Find("Helmet_Lamp");
            lamp = l ? l.GetComponent<Light>() : null;
            renderers = GetComponentsInChildren<Renderer>(true);
            if (pose) { pose.EnsureInit(); pose.AfterPose += PlaceHeld; }
            lastUpdate = Time.unscaledTime;
        }

        public void SetVariant(int v)
        {
            variant = v;
            if (look) look.Variant = v;
        }

        public Color Colour => DiverAppearance.Palettes[Mathf.Clamp(variant, 0, DiverAppearance.Palettes.Length - 1)].suit;

        public void Push(DiverState s, Seat[] seats)
        {
            bool aboard = s.Has(DiverState.Aboard);
            if (aboard != interpAboard) { interp.Clear(); interpAboard = aboard; }
            state = s;
            interp.Push(s.pos, Quaternion.Euler(0f, s.yaw, 0f));
            lastUpdate = Time.unscaledTime;
            if (health) { health.netAlive = s.Has(DiverState.Alive); health.netExposed = s.Has(DiverState.Exposed); }

            var newSeat = s.seat >= 0 && seats != null && s.seat < seats.Length ? seats[s.seat] : null;
            if (newSeat != seat)
            {
                if (seat && seat.netOccupant == id) seat.netOccupant = 255;
                seat = newSeat;
                if (seat) seat.netOccupant = id;
            }
        }

        public Seat Seat => seat;

        void OnDestroy()
        {
            if (seat && seat.netOccupant == id) seat.netOccupant = 255;
            if (pose) pose.AfterPose -= PlaceHeld;
        }

        void Update()
        {
            var sub = SubmarineController.Main;
            if (interp.Sample(out var p, out var r))
            {
                if (seat && seat.anchor)
                {
                    // sit exactly like a local diver does
                    var a = seat.anchor;
                    Vector3 f = Vector3.ProjectOnPlane(a.forward, Vector3.up).normalized;
                    transform.SetPositionAndRotation(a.position - Vector3.up * 0.48f - f * 0.03f, Quaternion.LookRotation(f));
                }
                else if (interpAboard && sub)
                    transform.SetPositionAndRotation(sub.transform.TransformPoint(p), Quaternion.Euler(0f, sub.transform.eulerAngles.y, 0f) * r);
                else
                    transform.SetPositionAndRotation(p, r);
            }

            bool alive = state.Has(DiverState.Alive);
            if (alive != visible)
            {
                visible = alive;
                foreach (var rr in renderers) if (rr) rr.enabled = alive;
                if (heldModel) heldModel.SetActive(alive);
            }

            if (animator)
            {
                animator.SetFloat(SpeedId, seat ? 0f : state.anim);
                animator.SetBool(UnderwaterId, state.Has(DiverState.Swim));
            }
            if (lamp)
            {
                lamp.enabled = alive && state.Has(DiverState.Lamp);
                if (state.aim.sqrMagnitude > 0.5f) lamp.transform.rotation = Quaternion.Slerp(lamp.transform.rotation, Quaternion.LookRotation(state.aim), 1f - Mathf.Exp(-10f * Time.deltaTime));
            }

            UpdateHeld();
            UpdateArms();
        }

        // ---------------------------------------------------------------- held weapon
        void UpdateHeld()
        {
            int want = seat ? -1 : state.weapon;
            if (want == heldType) return;
            heldType = want;
            if (heldModel) Destroy(heldModel);
            heldModel = null;
            if (want < 0) return;
            Weapon src = null;
            foreach (var w in FindObjectsByType<Weapon>(FindObjectsInactive.Include)) if ((int)w.type == want) { src = w; break; }
            if (!src) return;
            var holder = new GameObject("tmp"); holder.SetActive(false);
            var copy = Instantiate(src.gameObject, holder.transform);
            foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var rb in copy.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
            foreach (var a in copy.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(a);
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; t.gameObject.SetActive(true); }
            copy.transform.SetParent(transform, false);
            copy.transform.localScale = src.transform.lossyScale;
            copy.name = "Held " + src.displayName;
            Destroy(holder);
            heldModel = copy;
            heldModel.SetActive(visible);
        }

        Vector3 AimDir => state.aim.sqrMagnitude > 0.5f ? state.aim.normalized : transform.forward;

        void UpdateArms()
        {
            if (!pose) return;
            pose.seated = Mathf.MoveTowards(pose.seated, seat ? 1f : 0f, Time.deltaTime * 4f);
            if (seat && seat.pilot && seat.gripLeft && seat.gripRight)
            {
                pose.right.active = pose.left.active = true;
                pose.right.weight = pose.left.weight = 1f;
                pose.right.hand = seat.gripRight.position;
                pose.left.hand = seat.gripLeft.position;
                pose.right.elbowHint = transform.right - transform.up * 0.6f;
                pose.left.elbowHint = -transform.right - transform.up * 0.6f;
                return;
            }
            if (!heldModel || !pose.ShoulderR) { pose.right.active = pose.left.active = false; return; }
            Vector3 r = transform.right, u = transform.up, S = pose.ShoulderR.position, d = AimDir;
            bool twoHanded = heldType == (int)WeaponType.HarpoonRifle || heldType == (int)WeaponType.PulseShotgun || heldType == (int)WeaponType.ReelHarpoon || heldType == (int)WeaponType.TorpedoLauncher;
            Vector3 hand = twoHanded ? S + d * 0.18f - u * 0.17f - r * 0.06f : S + d * 0.4f - u * 0.1f - r * 0.08f;
            pose.right.active = true; pose.right.weight = 1f; pose.right.hand = hand; pose.right.elbowHint = -u + r * 0.8f;
            if (twoHanded)
            {
                pose.left.active = true; pose.left.weight = 1f;
                pose.left.hand = hand + d * 0.35f - u * 0.03f;
                pose.left.elbowHint = -u - r * 0.8f;
            }
            else pose.left.active = false;
        }

        void PlaceHeld()
        {
            if (!heldModel || !pose || !pose.HandR) return;
            Vector3 wrist = pose.HandR.position;
            Vector3 handDir = (wrist - pose.ShoulderR.position).normalized;
            Vector3 d = AimDir;
            heldModel.transform.SetPositionAndRotation(wrist + handDir * 0.07f, Quaternion.LookRotation(d, Vector3.ProjectOnPlane(transform.up, d)));
        }

        /// <summary>The muzzle of what they hold (for showing their shots), else their hand.</summary>
        public Vector3 Hand => pose && pose.HandR ? pose.HandR.position : transform.position + Vector3.up * 1.2f;

        // ---------------------------------------------------------------- name tag
        void OnGUI()
        {
            if (!visible || Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            if (!cam) return;
            Vector3 head = transform.position + Vector3.up * 2.05f;
            Vector3 sp = cam.WorldToScreenPoint(head);
            if (sp.z < 0.3f || sp.z > 90f) return;
            if (tagStyle == null)
            {
                tagStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                tagShadow = new GUIStyle(tagStyle);
                tagShadow.normal.textColor = new Color(0, 0, 0, 0.75f);
            }
            float a = Mathf.Clamp01(1.4f - sp.z / 70f);
            var c = Color.Lerp(Colour, Color.white, 0.35f); c.a = a;
            tagStyle.normal.textColor = c;
            var rect = new Rect(sp.x - 100, Screen.height - sp.y - 12, 200, 24);
            GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), playerName, tagShadow);
            GUI.Label(rect, playerName, tagStyle);
        }
    }
}
