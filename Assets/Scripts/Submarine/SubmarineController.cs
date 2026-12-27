using System.Collections.Generic;
using IntoTheAbyss.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Drives the submarine while a player sits in the pilot chair. Kept simple on purpose: W/S forward and back,
    /// A/D turn, Space up, Ctrl down. It still feels like a heavy boat, but responds quickly and stops when you let go. Collisions are swept with simple capsules that wrap
    /// the hull, tower, skids and engine pods; hard hits damage the boat (see <see cref="SubmarineDamage"/>).
    /// Floats at the surface (waterline = <see cref="draft"/>), rests on its keel blocks while the dock is dry.
    /// Players standing inside are carried along (<see cref="ApplyCarry"/>).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SubmarineController : MonoBehaviour
    {
        public static readonly List<SubmarineController> All = new List<SubmarineController>();
        public static SubmarineController Main;

        [Header("Handling")]
        public float maxSpeed = 6f;
        public float reverseSpeed = 2.5f;
        public float acceleration = 2.2f;
        public float braking = 3f;
        public float turnRate = 30f;
        public float turnResponse = 4f;
        public float verticalSpeed = 2.6f;
        public float verticalAccel = 3f;
        [Tooltip("Local height of the waterline when surfaced.")]
        public float draft = 3.45f;

        [Header("Parts")]
        public Transform wheel;
        public Vector3 wheelLocalAxis = Vector3.forward;
        public float wheelMaxAngle = 140f;
        public Transform lever;
        public Vector3 leverLocalAxis = Vector3.right;
        public float leverMaxAngle = 38f;
        public Spinner[] propellers;
        public Light[] floodLights;
        [Tooltip("Visible light cones in front of the flood lights, shown while submerged.")]
        public Renderer[] beams;
        public Renderer[] engineGlows;
        public Transform engineSoundPoint;
        [Tooltip("Where the submarine is put back after a hull failure.")]
        public Transform respawnPoint;

        [Header("Collision capsules (local space)")]
        public Vector3[] capsuleA;
        public Vector3[] capsuleB;
        public float[] capsuleR;
        public float skin = 0.06f;

        // state
        public bool Docked { get; private set; } = true;
        public ThirdPersonDiverController Pilot { get; private set; }
        public float Speed => velocity.magnitude;
        public Vector3 Velocity => velocity;
        public float Depth { get; private set; }
        public bool Submerged => Depth > 0.4f;
        public Matrix4x4 FrameDelta { get; private set; } = Matrix4x4.identity;
        public float FrameYawDelta { get; private set; }

        Vector3 velocity;
        float yawVel, vertVel, wheelAngle, leverAngle, restY;
        float lastImpact;
        Quaternion wheel0, lever0;
        AudioSource hum;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly Collider[] overlaps = new Collider[32];
        Vector3 steerInput;   // x yaw, y vertical, z throttle
        string notice; float noticeUntil;

        /// <summary>Test hook: x yaw, y vertical, z throttle. Null = read the keyboard.</summary>
        public static Vector3? TestInput;

        // ---- network: the host simulates the boat; everyone else shows a copy that follows the host
        /// <summary>Network client: follow the host's updates instead of simulating.</summary>
        [System.NonSerialized] public bool puppet;
        /// <summary>Host: another player sits at the helm; their input arrives in <see cref="remoteSteer"/>.</summary>
        [System.NonSerialized] public bool remotePilot;
        [System.NonSerialized] public Vector3 remoteSteer;
        /// <summary>The helm input this frame (a client pilot sends it to the host).</summary>
        public Vector3 Steer => steerInput;
        readonly IntoTheAbyss.Net.NetInterp interp = new IntoTheAbyss.Net.NetInterp();
        Vector3 netVelocity, netSteer;
        void OnEnable() { All.Add(this); if (!Main) Main = this; }
        void OnDisable() { All.Remove(this); if (Main == this) Main = null; }

        void Awake()
        {
            restY = transform.position.y;
            if (wheel) wheel0 = wheel.localRotation;
            if (lever) lever0 = lever.localRotation;
            var src = engineSoundPoint ? engineSoundPoint.gameObject : gameObject;
            hum = SubAudio.Source(src, SubAudio.EngineHum, true, 0.25f, 3f, 45f);
        }

        // ---------------------------------------------------------------- queries
        public bool IsDry(Vector3 world) => HullShape.InsideDry(transform.InverseTransformPoint(world));

        public static bool AnyDry(Vector3 world)
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i].IsDry(world)) return true;
            return false;
        }

        public static SubmarineController Owning(Transform t)
        {
            for (int i = 0; i < All.Count; i++)
                if (t && t.IsChildOf(All[i].transform)) return All[i];
            return null;
        }

        /// <summary>Move a point / yaw that was riding on the submarine by this frame's motion.</summary>
        public Vector3 ApplyCarry(Vector3 p) => FrameDelta.MultiplyPoint3x4(p);

        public void Notice(string text, float seconds = 3f) { notice = text; noticeUntil = Time.time + seconds; }

        // ---------------------------------------------------------------- pilot
        public void SetPilot(ThirdPersonDiverController p)
        {
            Pilot = p;
            steerInput = Vector3.zero;
        }

        void ReadInput()
        {
            steerInput = Vector3.zero;
            if (remotePilot && Pilot == null) { steerInput = remoteSteer; return; }
            if (TestInput.HasValue && Pilot != null) { steerInput = TestInput.Value; return; }   // automated test drives
            var kb = InputGate.Kb;
            if (Pilot == null || kb == null) return;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) steerInput.z += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) steerInput.z -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steerInput.x += 1;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steerInput.x -= 1;
            if (kb.spaceKey.isPressed) steerInput.y += 1;
            if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) steerInput.y -= 1;
        }

        public void SetLights(bool on)
        {
            foreach (var l in floodLights) if (l) l.enabled = on;
        }

        // ---------------------------------------------------------------- simulation
        void Update()
        {
            if (puppet) { PuppetUpdate(); return; }
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Matrix4x4 before = transform.localToWorldMatrix;
            float yawBefore = transform.eulerAngles.y;

            ReadInput();
            float power = SubmarineDamage.Main ? SubmarineDamage.Main.EnginePower : 1f;

            bool inWater = WaterVolume.SurfaceAt(transform.position + Vector3.up * 1.0f, out float surface);
            float floatY = surface - draft;
            Depth = inWater ? Mathf.Max(0f, floatY - transform.position.y) : 0f;

            // resting in the dry dock / floating up as it floods
            if (Docked)
            {
                velocity = Vector3.zero; yawVel = 0; vertVel = 0;
                float y = inWater ? Mathf.Max(restY, floatY) : restY;
                var p = transform.position; p.y = Mathf.MoveTowards(p.y, y, 0.6f * dt); transform.position = p;
                bool afloat = inWater && floatY > restY - 0.05f && Mathf.Abs(p.y - floatY) < 0.02f;   // moored afloat (launch pool) or floated off its blocks
                if (afloat && steerInput.sqrMagnitude > 0.01f) { Docked = false; Notice("Undocked. Hold Ctrl to dive under the walkway, then W.", 6f); }
                else if (Pilot && steerInput.sqrMagnitude > 0.01f && !afloat && Time.time > noticeUntil)
                    Notice("Waiting to float free...");
            }
            else
            {
                // throttle
                float topSpeed = maxSpeed * power;
                float targetSpeed = steerInput.z > 0 ? steerInput.z * topSpeed : steerInput.z * reverseSpeed * power;
                if (!inWater) targetSpeed = 0;
                Vector3 fwd = transform.forward;
                float along = Vector3.Dot(velocity, fwd);
                along = Mathf.MoveTowards(along, targetSpeed, (Mathf.Abs(targetSpeed) < Mathf.Abs(along) ? braking : acceleration) * dt);
                Vector3 lateral = velocity - fwd * Vector3.Dot(velocity, fwd);
                lateral.y = 0;
                lateral = Vector3.MoveTowards(lateral, Vector3.zero, 3f * dt);         // water resistance sideways

                // vertical (ballast)
                float targetVert = steerInput.y * verticalSpeed * Mathf.Lerp(0.5f, 1f, power);
                vertVel = Mathf.MoveTowards(vertVel, targetVert, verticalAccel * dt);
                velocity = fwd * along + lateral + Vector3.up * vertVel;
                if (!inWater) velocity += Vector3.down * 2f;   // beached: settle

                // yaw: better rudder authority with speed, still turns slowly when stopped
                float authority = Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(Mathf.Abs(along) / 2.5f));
                yawVel = Mathf.MoveTowards(yawVel, steerInput.x * turnRate * authority, turnRate * turnResponse * dt);
                Rotate(yawVel * dt);

                Move(velocity * dt);

                // the surface: positive buoyancy keeps the boat from rising above its waterline
                if (inWater && transform.position.y > floatY)
                {
                    var p = transform.position;
                    p.y = Mathf.MoveTowards(p.y, floatY, 2f * dt);
                    transform.position = p;
                    if (vertVel > 0) vertVel = 0;
                    velocity.y = Mathf.Min(velocity.y, 0);
                }
            }

            AnimateParts(dt, power);
            FrameDelta = transform.localToWorldMatrix * before.inverse;
            FrameYawDelta = Mathf.DeltaAngle(yawBefore, transform.eulerAngles.y);
            Physics.SyncTransforms();
        }

        // ---------------------------------------------------------------- network copy
        /// <summary>Client: the host's latest state of the boat.</summary>
        public void PushNet(Vector3 pos, float yaw, Vector3 vel, bool docked, Vector3 steer)
        {
            interp.Push(pos, Quaternion.Euler(0f, yaw, 0f));
            netVelocity = vel; netSteer = steer;
            Docked = docked;
        }

        void PuppetUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Matrix4x4 before = transform.localToWorldMatrix;
            float yawBefore = transform.eulerAngles.y;
            ReadInput();                                   // a local pilot's input is sent to the host by NetGame
            if (interp.Sample(out var p, out var r)) transform.SetPositionAndRotation(p, r);
            velocity = netVelocity;
            bool inWater = WaterVolume.SurfaceAt(transform.position + Vector3.up * 1.0f, out float surface);
            Depth = inWater ? Mathf.Max(0f, surface - draft - transform.position.y) : 0f;
            var keep = steerInput;
            steerInput = netSteer;                         // the wheel and lever move with the real helm
            float power = SubmarineDamage.Main ? SubmarineDamage.Main.EnginePower : 1f;
            AnimateParts(dt, power);
            steerInput = keep;
            FrameDelta = transform.localToWorldMatrix * before.inverse;     // players inside ride along
            FrameYawDelta = Mathf.DeltaAngle(yawBefore, transform.eulerAngles.y);
            Physics.SyncTransforms();
        }

        void AnimateParts(float dt, float power)
        {
            wheelAngle = Mathf.MoveTowards(wheelAngle, steerInput.x * wheelMaxAngle, 220f * dt);
            if (wheel) wheel.localRotation = wheel0 * Quaternion.AngleAxis(wheelAngle, wheelLocalAxis);
            leverAngle = Mathf.MoveTowards(leverAngle, -steerInput.y * leverMaxAngle, 90f * dt);
            if (lever) lever.localRotation = lever0 * Quaternion.AngleAxis(leverAngle, leverLocalAxis);

            float along = Vector3.Dot(velocity, transform.forward);
            float spin = Docked ? 0.15f : Mathf.Clamp(along / maxSpeed, -1f, 1f) * 1.0f + 0.15f * Mathf.Sign(along + 0.001f);
            foreach (var p in propellers) if (p) p.speedScale = spin * 4f * Mathf.Lerp(0.4f, 1f, power);
            if (hum)
            {
                float load = Docked ? 0f : Mathf.Clamp01(Speed / maxSpeed + Mathf.Abs(vertVel) * 0.2f);
                hum.pitch = 0.7f + load * 0.6f;
                hum.volume = (Pilot || !Docked ? 0.2f : 0.08f) + load * 0.25f;
            }
            if (beams != null)
            {
                // the light cones are for looking at the boat from outside; from the cockpit they would fog the window
                var cam = Camera.main;
                bool inside = cam && IsDry(cam.transform.position);
                foreach (var b in beams)
                    if (b) b.enabled = Depth > 1.5f && !inside;
            }
            if (engineGlows != null)
                foreach (var g in engineGlows)
                    if (g) g.enabled = power > 0.3f || Mathf.PerlinNoise(Time.time * 6f, 0f) > 0.4f;
        }

        void Rotate(float degrees)
        {
            if (Mathf.Abs(degrees) < 0.0001f) return;
            var old = transform.rotation;
            transform.rotation = Quaternion.AngleAxis(degrees, Vector3.up) * old;
            Physics.SyncTransforms();
            if (Overlapping(out var c))
            {
                transform.rotation = old;
                yawVel = 0;
            }
        }

        void Move(Vector3 delta)
        {
            for (int iter = 0; iter < 3 && delta.sqrMagnitude > 1e-8f; iter++)
            {
                float dist = delta.magnitude;
                Vector3 dir = delta / dist;
                if (!Sweep(dir, dist + skin, out var hit))
                {
                    transform.position += delta;
                    return;
                }
                float allowed = Mathf.Max(0f, hit.distance - skin);
                transform.position += dir * allowed;
                float into = Vector3.Dot(velocity, -hit.normal);
                if (into > 0)
                {
                    if (into > 0.9f && Time.time - lastImpact > 0.8f)
                    {
                        lastImpact = Time.time;
                        if (SubmarineDamage.Main) SubmarineDamage.Main.OnImpact(hit.point, into);
                        ThirdPersonCamera.Shake(Mathf.Clamp01(into / 4f));
                    }
                    velocity += hit.normal * into * 1.25f;          // stop + small bounce
                    if (Vector3.Dot(Vector3.up, hit.normal) > 0.6f) vertVel = Mathf.Max(0, vertVel);
                }
                delta = Vector3.ProjectOnPlane(dir * (dist - allowed), hit.normal);
            }
        }

        bool Accept(Collider c) => c && !c.isTrigger && !c.transform.IsChildOf(transform) && c.gameObject.layer != 2;

        bool Sweep(Vector3 dir, float dist, out RaycastHit best)
        {
            best = default;
            bool any = false;
            best.distance = float.MaxValue;
            for (int i = 0; i < capsuleR.Length; i++)
            {
                Vector3 a = transform.TransformPoint(capsuleA[i]), b = transform.TransformPoint(capsuleB[i]);
                int n = Physics.CapsuleCastNonAlloc(a, b, capsuleR[i], dir, hits, dist, ~(1 << 2), QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    var h = hits[k];
                    if (!Accept(h.collider) || h.distance <= 0f) continue;     // ignore what we already touch
                    if (h.distance < best.distance) { best = h; any = true; }
                }
            }
            return any;
        }

        bool Overlapping(out Collider found)
        {
            found = null;
            for (int i = 0; i < capsuleR.Length; i++)
            {
                Vector3 a = transform.TransformPoint(capsuleA[i]), b = transform.TransformPoint(capsuleB[i]);
                int n = Physics.OverlapCapsuleNonAlloc(a, b, capsuleR[i] - skin, overlaps, ~(1 << 2), QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                    if (Accept(overlaps[k])) { found = overlaps[k]; return true; }
            }
            return false;
        }

        /// <summary>Verification helpers (editor checks).</summary>
        public bool TestSweep(Vector3 dir, float dist, out RaycastHit hit) => Sweep(dir, dist, out hit);
        public bool TestOverlap(out Collider c) => Overlapping(out c);

        /// <summary>Knock the boat (creature attacks).</summary>
        public void Jolt(Vector3 worldVelocity, float yawKick)
        {
            if (Docked) return;
            velocity += worldVelocity;
            yawVel += yawKick;
        }

        public void ResetTo(Transform t)
        {
            if (!t) return;
            transform.SetPositionAndRotation(t.position, Quaternion.Euler(0, t.eulerAngles.y, 0));
            velocity = Vector3.zero; yawVel = vertVel = 0;
            Docked = false;
            FrameDelta = Matrix4x4.identity;
            Physics.SyncTransforms();
        }

        // ---------------------------------------------------------------- HUD
        void OnGUI()
        {
            if (Time.time < noticeUntil && !string.IsNullOrEmpty(notice)) DiveHud.Prompt(notice, true);
            if (!Pilot) return;
            var dmg = SubmarineDamage.Main;
            DiveHud.Helm(Docked ? "DOCKED" : Submerged ? "SUBMERGED" : "SURFACED",
                Vector3.Dot(velocity, transform.forward) * 1.944f,
                Mathf.Round(transform.eulerAngles.y) % 360f, dmg ? dmg.EnginePower : 1f);
        }
    }
}
