using IntoTheAbyss.Submarine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// Carries one repair tool in the diver's right hand. The arm is posed with IK so the hand really grips the tool,
    /// and the tool swings / ratchets / welds while the player holds the left mouse button on a damaged spot.
    /// G drops the tool. Picking up another tool swaps them.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class ToolHolder : MonoBehaviour
    {
        public float reach = 2.1f;
        public SubFXLibrary fx;

        public RepairTool Held { get; private set; }
        public DamagePoint Target { get; private set; }
        public bool Working { get; private set; }

        ThirdPersonDiverController player;
        DiverPose pose;
        float phase, lastHitSound;
        ParticleSystem weldSparks, hitSparks;
        AudioSource weldAudio;
        string hint;

        void Awake()
        {
            player = GetComponent<ThirdPersonDiverController>();
            pose = GetComponent<DiverPose>();
            pose.AfterPose += PlaceTool;
            weldAudio = SubAudio.Source(gameObject, SubAudio.Weld, true, 0.5f, 1f, 15f, false);
        }

        /// <summary>Editor preview: pose the diver holding a tool (working on a target if given).</summary>
        public void PreviewHold(RepairTool t, DamagePoint target, float atPhase)
        {
            player = GetComponent<ThirdPersonDiverController>();
            pose = GetComponent<DiverPose>();
            pose.EnsureInit();
            Held = t; Target = target; phase = atPhase; Working = target;
            t.transform.SetParent(transform, true);
            if (target) player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up));
            UpdateGoal(Working);
            pose.ApplyNow();
            PlaceTool();
        }

        // ---------------------------------------------------------------- pick up / drop
        public void PickUp(RepairTool t)
        {
            var weapons = GetComponent<Weapons.WeaponHolder>();
            if (weapons && weapons.Held) weapons.Holster();  // one thing in the hands at a time: the weapon goes on the belt
            if (Held) DropAt(t.transform.position, t.transform.rotation, t.transform.parent);
            Held = t;
            t.SetHeld(true);
            t.transform.SetParent(transform, true);
            if (fx)
            {
                weldSparks = SubFX.Make(t.transform, SubFX.Kind.WeldSparks, fx, t.tipLocal, Quaternion.identity);
                hitSparks = SubFX.Make(t.transform, SubFX.Kind.HammerSparks, fx, t.tipLocal, Quaternion.identity);
            }
            SubAudio.PlayAt(SubAudio.Clank, t.transform.position, 0.25f, 1.6f);
        }

        public void Drop()
        {
            if (!Held) return;
            Vector3 start = transform.position + transform.forward * 0.55f + Vector3.up * 1.0f;
            Vector3 pos = transform.position + transform.forward * 0.5f;
            Vector3 normal = Vector3.up;
            Transform parent = null;
            if (Physics.Raycast(start, Vector3.down, out var hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                pos = hit.point; normal = hit.normal;
                var sub = SubmarineController.Owning(hit.collider.transform);
                if (sub) parent = sub.transform;
            }
            // lying down: handle along the player's facing, face pointing up
            var rot = Quaternion.LookRotation(normal, Vector3.ProjectOnPlane(transform.forward, normal));
            DropAt(pos + normal * 0.03f, rot, parent);
        }

        void DropAt(Vector3 pos, Quaternion rot, Transform parent)
        {
            var t = Held;
            Held = null;
            Working = false;
            if (weldSparks) Destroy(weldSparks.gameObject);
            if (hitSparks) Destroy(hitSparks.gameObject);
            weldAudio.Stop();
            t.transform.SetParent(parent, true);
            t.transform.SetPositionAndRotation(pos, rot);
            t.SetHeld(false);
        }

        // ---------------------------------------------------------------- update
        void Update()
        {
            var kb = InputGate.Kb; var mouse = InputGate.Mouse;
            Working = false; hint = null; Target = null;
            if (!Held) { pose.right.active = false; weldAudio.Stop(); return; }
            if (kb != null && kb.gKey.wasPressedThisFrame && !player.IsSeated) { Drop(); pose.right.active = false; return; }

            Target = FindTarget();
            bool lmb = mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
            if (Target)
            {
                if (Target.Tool != Held.type) hint = $"{Target.Label}: needs the {RepairTool.NameOf(Target.Tool)}";
                else
                {
                    hint = $"[Hold left mouse]  {Target.Verb}: {Target.Label}";
                    if (lmb && !player.IsSeated)
                    {
                        Working = true;
                        player.FaceTowards(Target.transform.position);
                        if (Target.Work(Time.deltaTime))
                        {
                            hint = null;
                            Working = false;
                            if (SubmarineDamage.Main) SubmarineDamage.Main.Say("Repaired.", 1.5f);
                        }
                    }
                }
            }
            // swinging at nothing still animates (and is satisfying)
            bool animate = Working || (lmb && !player.IsSeated);
            phase = animate ? phase + Time.deltaTime : 0f;

            bool welding = animate && Held.type == ToolType.Welder;
            if (weldSparks)
            {
                if (welding && !weldSparks.isEmitting) weldSparks.Play();
                if (!welding && weldSparks.isEmitting) weldSparks.Stop();
            }
            if (welding && !weldAudio.isPlaying) weldAudio.Play();
            if (!welding && weldAudio.isPlaying) weldAudio.Stop();
            UpdateGoal(animate);
        }

        DamagePoint FindTarget()
        {
            Vector3 eye = transform.position + Vector3.up * 1.15f;
            Vector3 look = player.cameraRig ? player.cameraRig.transform.forward : transform.forward;
            DamagePoint best = null;
            float bestScore = float.MaxValue;
            foreach (var d in DamagePoint.All)
            {
                if (!d || !d.Broken) continue;
                Vector3 to = d.WorkPoint - eye;
                float dist = to.magnitude;
                if (dist > reach) continue;
                float facing = Vector3.Dot(look, to / dist);
                if (facing < 0.2f) continue;
                // the work point must face the player (no repairing the outside of the hull from inside)
                if (Vector3.Dot(d.transform.forward, -to) < -0.05f) continue;
                float score = dist * (2f - facing);
                if (score < bestScore) { bestScore = score; best = d; }
            }
            return best;
        }

        void UpdateGoal(bool animate)
        {
            if (player.IsPilot) return;     // the hands are on the helm
            Transform sh = pose.ShoulderR;
            if (!sh) return;
            Vector3 f = transform.forward, r = transform.right, u = transform.up;
            Vector3 S = sh.position;
            Vector3 hand = S + f * 0.27f - u * 0.2f + r * 0.05f;
            if (Held.type == ToolType.Welder) hand = S + f * 0.3f - u * 0.12f + r * 0.02f;
            if (animate && Target)
            {
                Vector3 to = Target.WorkPoint - S;
                hand = S + to.normalized * Mathf.Min(0.34f, to.magnitude * 0.6f) - u * 0.04f;
            }
            if (animate)
            {
                float t = phase;
                switch (Held.type)
                {
                    case ToolType.Hammer:
                    {
                        float cyc = (t / 0.5f) % 1f;              // raise 60%, strike 40%
                        float raise = cyc < 0.6f ? Mathf.SmoothStep(0, 1, cyc / 0.6f) : 1f - Mathf.SmoothStep(0, 1, (cyc - 0.6f) / 0.4f);
                        hand += u * 0.16f * raise - f * 0.08f * raise;
                        if (cyc > 0.95f && Time.time - lastHitSound > 0.3f)
                        {
                            lastHitSound = Time.time;
                            if (Working) { SubAudio.PlayAt(SubAudio.Clank, Held.Tip, 0.6f, Random.Range(0.9f, 1.15f)); if (hitSparks) hitSparks.Emit(12); }
                            ThirdPersonCamera.Shake(0.08f);
                        }
                        break;
                    }
                    case ToolType.Wrench:
                    {
                        float a = Mathf.Sin(t * 2 * Mathf.PI / 0.9f);
                        hand += r * 0.06f * a + u * 0.05f * Mathf.Cos(t * 2 * Mathf.PI / 0.9f);
                        if (Working && Mathf.Abs(a) > 0.97f && Time.time - lastHitSound > 0.35f)
                        {
                            lastHitSound = Time.time;
                            SubAudio.PlayAt(SubAudio.Ratchet, Held.Tip, 0.5f, Random.Range(0.9f, 1.1f));
                        }
                        break;
                    }
                    case ToolType.Welder:
                        hand += Random.insideUnitSphere * 0.004f + r * 0.02f * Mathf.Sin(t * 5f);
                        break;
                }
            }
            pose.right.active = true;
            pose.right.weight = 1f;
            pose.right.hand = hand;
            pose.right.elbowHint = -u + r * 0.7f;
        }

        /// <summary>After the arm is posed: put the tool's grip in the hand, oriented for the current action.</summary>
        void PlaceTool()
        {
            if (!Held || !pose.HandR) return;
            Vector3 f = transform.forward, r = transform.right, u = transform.up;
            Vector3 wrist = pose.HandR.position;
            Vector3 handDir = (wrist - pose.ShoulderR.position).normalized;
            Vector3 grip = wrist + handDir * 0.07f;      // centre of the glove
            Vector3 up, face;
            float t = phase;
            switch (Held.type)
            {
                case ToolType.Hammer:
                {
                    float cyc = (t / 0.5f) % 1f;
                    float raise = Working || t > 0 ? (cyc < 0.6f ? Mathf.SmoothStep(0, 1, cyc / 0.6f) : 1f - Mathf.SmoothStep(0, 1, (cyc - 0.6f) / 0.4f)) : 0.15f;
                    float ang = Mathf.Lerp(-55f, 50f, raise);          // forward strike -> raised back
                    up = Quaternion.AngleAxis(-ang, r) * u;
                    face = Vector3.Cross(r, up);
                    break;
                }
                case ToolType.Wrench:
                {
                    float a = t > 0 ? Mathf.Sin(t * 2 * Mathf.PI / 0.9f) * 35f : 0f;
                    up = Quaternion.AngleAxis(a, f) * (u * 0.8f + f * 0.6f).normalized;
                    face = -r;          // jaw (+X of the model) ends up pointing forward
                    break;
                }
                default: // welder: pistol grip, nozzle forward / at the work
                    face = f;
                    if (Target && t > 0) face = (Target.WorkPoint - grip).normalized;
                    up = Vector3.ProjectOnPlane(u, face).normalized;
                    break;
            }
            if (Vector3.Cross(face, up).sqrMagnitude < 1e-4f) up = u;
            Held.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(face, up).normalized, up);
            Held.transform.position = grip;
            if (weldSparks) weldSparks.transform.rotation = Quaternion.LookRotation(-Held.transform.forward + Held.transform.up * 0.3f);
            if (hitSparks) hitSparks.transform.rotation = Quaternion.LookRotation(-Held.transform.forward);
        }

        void OnGUI()
        {
            var st = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            if (Held)
            {
                GUI.Label(new Rect(14, Screen.height - 34, 600, 26), RepairTool.NameOf(Held.type).ToUpperInvariant(),
                    new GUIStyle(GUI.skin.label) { fontSize = 14 });
            }
            if (hint != null)
            {
                GUI.Label(new Rect(0, Screen.height * 0.64f, Screen.width, 30), hint, st);
                if (Target && Target.Progress > 0f)
                {
                    var bar = new Rect(Screen.width / 2f - 120, Screen.height * 0.64f + 32, 240, 12);
                    GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(bar, Texture2D.whiteTexture);
                    GUI.color = new Color(1f, 0.75f, 0.3f); GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Target.Progress, bar.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
            }
            else if (!Held)
            {
                // looking at damage without a tool
                Vector3 eye = transform.position + Vector3.up * 1.15f;
                foreach (var d in DamagePoint.All)
                    if (d && d.Broken && Vector3.Distance(eye, d.WorkPoint) < reach)
                    {
                        GUI.Label(new Rect(0, Screen.height * 0.64f, Screen.width, 30), $"{d.Label}: get the {RepairTool.NameOf(d.Tool)}", st);
                        break;
                    }
            }
        }
    }
}
