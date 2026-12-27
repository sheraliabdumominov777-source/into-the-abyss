using IntoTheAbyss.Submarine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// Single-player third-person controller for the diver: walk/run relative to the camera, jump, climb ladders,
    /// swim (in water volumes, outside the dry submarine), climb out onto ledges, ride inside the moving submarine,
    /// sit in chairs (the pilot chair drives the boat) and use the nearest interactable with E.
    /// Drives the diver Animator ("Speed" 0 idle, 0.5 walk, 1 run, "Underwater" for the swim clips).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class ThirdPersonDiverController : MonoBehaviour
    {
        public ThirdPersonCamera cameraRig;
        public Animator animator;
        public float walkSpeed = 1.9f;
        public float runSpeed = 4.2f;
        public float swimSpeed = 1.8f;
        public float swimFastSpeed = 3.2f;
        public float turnSpeed = 12f;
        public float gravity = -20f;
        public float jumpHeight = 0.8f;
        [Tooltip("Respawn here if the player falls below killHeight.")]
        public Transform respawnPoint;
        public float killHeight = -120f;
        bool showHelp;
        [Tooltip("Spot light on the helmet: on automatically while swimming, T toggles it.")]
        public Light helmetLamp;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int UnderwaterId = Animator.StringToHash("Underwater");

        enum State { Walk, Climb, Swim, Seated, Vault }

        CharacterController cc;
        DiverPose pose;
        Vector3 velocity;
        float animSpeed;
        Ladder ladder;
        State state;
        float climbCooldown;
        Interactable focused;
        readonly Collider[] overlap = new Collider[16];
        SubmarineController groundSub, lastGroundSub;
        Seat seat;
        Vector3 vaultFrom, vaultTo; float vaultT;
        Renderer[] renderers;
        bool hidden;
        bool lampManual, lampWasSwimming;

        public bool IsClimbing => state == State.Climb;
        public bool IsSwimming => state == State.Swim;
        public bool IsSeated => state == State.Seated;
        public bool IsPilot => state == State.Seated && seat && seat.pilot;
        /// <summary>For the network: what the other players need to show this diver.</summary>
        public Seat CurrentSeat => state == State.Seated ? seat : null;
        public float AnimSpeed => animSpeed;
        public bool LampOn => helmetLamp && helmetLamp.enabled;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            pose = GetComponent<DiverPose>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            renderers = GetComponentsInChildren<Renderer>(true);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (InputGate.Blocked)
            {
                // a menu is open: no input, but keep riding the boat / sitting
                if (state == State.Seated) { if (seat) PlaceOnSeat(); }
                else if (state != State.Vault) Carry();
                if (state != State.Seated) SetAnim(0f, state == State.Swim);
                focused = null;
                return;
            }

            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1;
            input = Vector2.ClampMagnitude(input, 1f);
            bool run = kb.leftShiftKey.isPressed;
            bool jump = kb.spaceKey.wasPressedThisFrame;
            if (kb.hKey.wasPressedThisFrame) showHelp = !showHelp;
            if (kb.f9Key.wasPressedThisFrame && !(IntoTheAbyss.Net.NetSession.I && IntoTheAbyss.Net.NetSession.I.Networked)) { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); return; }
            UpdateLamp(kb);

            if (state == State.Seated)
            {
                UpdateSeated(kb);
                return;
            }

            Carry();

            float camYaw = cameraRig ? cameraRig.Yaw : transform.eulerAngles.y;
            Quaternion camRot = Quaternion.Euler(0, camYaw, 0);
            Vector3 move = camRot * new Vector3(input.x, 0, input.y);

            climbCooldown -= Time.deltaTime;
            bool inWater = WaterVolume.IsUnderwater(transform.position + Vector3.up * 0.9f);
            if (state == State.Walk && inWater) state = State.Swim;
            if (state == State.Swim && !inWater) state = State.Walk;

            switch (state)
            {
                case State.Climb: UpdateClimb(input, jump); break;
                case State.Swim: UpdateSwim(input, run, kb); break;
                case State.Vault: UpdateVault(); break;
                default: UpdateWalk(move, run, jump); break;
            }

            UpdateInteraction(kb);
            if (transform.position.y < killHeight) Respawn();
        }

        void UpdateLamp(Keyboard kb)
        {
            if (!helmetLamp) return;
            bool swimming = state == State.Swim;
            if (swimming != lampWasSwimming) { lampManual = swimming; lampWasSwimming = swimming; }   // auto on in the water, off on land
            if (kb.tKey.wasPressedThisFrame) lampManual = !lampManual;
            helmetLamp.enabled = lampManual && !hidden;
            if (cameraRig && state != State.Seated)
            {
                var look = cameraRig.transform.forward;
                helmetLamp.transform.rotation = Quaternion.Slerp(helmetLamp.transform.rotation, Quaternion.LookRotation(look), 1f - Mathf.Exp(-10f * Time.deltaTime));
            }
        }

        // ------------------------------------------------------------------ riding the submarine
        void Carry()
        {
            SubmarineController ride = null;
            Vector3 chest = transform.position + Vector3.up * 0.9f;
            foreach (var s in SubmarineController.All)
                if (s.IsDry(chest) || s == lastGroundSub) { ride = s; break; }
            lastGroundSub = groundSub;
            groundSub = null;
            if (!ride) return;
            Vector3 p = ride.ApplyCarry(transform.position);
            if ((p - transform.position).sqrMagnitude < 1e-10f && Mathf.Abs(ride.FrameYawDelta) < 1e-5f) return;
            cc.enabled = false;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0, transform.eulerAngles.y + ride.FrameYawDelta, 0));
            cc.enabled = true;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > 0.5f) groundSub = SubmarineController.Owning(hit.collider.transform) ?? groundSub;
        }

        // ------------------------------------------------------------------ walking
        void UpdateWalk(Vector3 move, bool run, bool jump)
        {
            bool grounded = cc.isGrounded;
            if (grounded && velocity.y < 0) velocity.y = -2f;
            velocity.x = velocity.z = 0f;

            float speed = run ? runSpeed : walkSpeed;
            Vector3 horizontal = move * speed;
            if (aimFacing && AimYaw(out var aimRot))
                transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, 1f - Mathf.Exp(-18f * Time.deltaTime));
            else if (move.sqrMagnitude > 0.001f)
            {
                Quaternion face = Quaternion.LookRotation(move, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, face, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
            }

            if (jump && grounded) velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            velocity.y += gravity * Time.deltaTime;
            cc.Move((horizontal + Vector3.up * velocity.y) * Time.deltaTime);

            float target = move.sqrMagnitude < 0.001f ? 0f : (run ? 1f : 0.5f);
            SetAnim(target, false);

            // ladder: attach when pushing towards it, or when dropping into it (e.g. through the hatch)
            if (climbCooldown <= 0f)
            {
                var l = FindLadder();
                if (l)
                {
                    bool pushing = move.sqrMagnitude > 0.01f && Vector3.Dot(move.normalized, l.Facing) > 0.5f
                                   && transform.position.y < l.ExitHeight - 0.2f;
                    bool falling = !cc.isGrounded && velocity.y < -1f;
                    if (pushing || falling) StartClimb(l);
                }
            }
        }

        Ladder FindLadder()
        {
            Vector3 p0 = transform.position + Vector3.up * cc.radius;
            Vector3 p1 = transform.position + Vector3.up * (cc.height - cc.radius);
            int n = Physics.OverlapCapsuleNonAlloc(p0, p1, cc.radius, overlap, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
                if (overlap[i].isTrigger && overlap[i].TryGetComponent(out Ladder l)) return l;
            return null;
        }

        // ------------------------------------------------------------------ swimming
        void UpdateSwim(Vector2 input, bool fast, Keyboard kb)
        {
            Transform cam = cameraRig ? cameraRig.transform : transform;
            Vector3 fwd = cam.forward, right = cam.right;
            float vertical = (kb.spaceKey.isPressed ? 1f : 0f) - (kb.leftCtrlKey.isPressed || kb.cKey.isPressed ? 1f : 0f);
            Vector3 wish = fwd * input.y + right * input.x + Vector3.up * vertical;
            wish = Vector3.ClampMagnitude(wish, 1f) * (fast ? swimFastSpeed : swimSpeed);
            velocity = Vector3.Lerp(velocity, wish, 1f - Mathf.Exp(-3f * Time.deltaTime));

            // stay in the water: float at the surface instead of flying out of it
            if (WaterVolume.SurfaceAt(transform.position, out float surface))
            {
                float chest = transform.position.y + 0.9f;
                if (chest > surface - 0.25f && velocity.y > 0f) velocity.y = Mathf.Min(velocity.y, (surface - 0.25f - chest) * 4f);
                if (chest > surface - 0.6f && TryVault(input, surface)) return;
            }

            cc.Move(velocity * Time.deltaTime);
            Vector3 flat = new Vector3(velocity.x, 0, velocity.z);
            if (aimFacing && AimYaw(out var aimRot))
                transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, 1f - Mathf.Exp(-12f * Time.deltaTime));
            else if (flat.sqrMagnitude > 0.05f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), 1f - Mathf.Exp(-6f * Time.deltaTime));
            SetAnim(wish.sqrMagnitude > 0.05f ? 1f : 0f, true);

            // dropping into the hatch shaft from the water: hand over to the ladder
            if (climbCooldown <= 0f && velocity.y < -0.3f)
            {
                var l = FindLadder();
                if (l && SubmarineController.AnyDry(transform.position + Vector3.up * 0.9f)) StartClimb(l);
            }
        }

        /// <summary>Climb out of the water onto a ledge (deck, pier) when swimming into it at the surface.</summary>
        bool TryVault(Vector2 input, float surface)
        {
            if (input.y < 0.5f) return false;
            Vector3 fwd = transform.forward;
            Vector3 chestPos = transform.position + Vector3.up * 0.9f;
            if (!Physics.Raycast(chestPos, fwd, 0.9f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && !Physics.Raycast(transform.position + Vector3.up * 0.3f, fwd, 0.9f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
            Vector3 top = transform.position + fwd * 0.75f;
            top.y = surface + 2.2f;
            if (!Physics.Raycast(top, Vector3.down, out var hit, 3.2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y < 0.7f || hit.point.y > surface + 1.9f || hit.point.y < surface - 0.3f) return false;
            Vector3 p0 = hit.point + Vector3.up * (cc.radius + 0.05f), p1 = hit.point + Vector3.up * (cc.height - cc.radius);
            if (Physics.CheckCapsule(p0, p1, cc.radius * 0.9f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
            state = State.Vault;
            vaultFrom = transform.position; vaultTo = hit.point + Vector3.up * 0.02f; vaultT = 0f;
            velocity = Vector3.zero;
            return true;
        }

        void UpdateVault()
        {
            vaultT += Time.deltaTime / 0.6f;
            float t = Mathf.Clamp01(vaultT);
            Vector3 p = Vector3.Lerp(vaultFrom, vaultTo, t);
            p.y = Mathf.Lerp(vaultFrom.y, vaultTo.y + 0.25f, Mathf.Sin(t * Mathf.PI * 0.5f)) - 0.25f * t * t;
            cc.enabled = false; transform.position = p; cc.enabled = true;
            SetAnim(0.5f, false);
            if (t >= 1f) { state = State.Walk; velocity = Vector3.zero; }
        }

        // ------------------------------------------------------------------ climbing
        void StartClimb(Ladder l)
        {
            ladder = l;
            state = State.Climb;
            velocity = Vector3.zero;
        }

        void StopClimb(float cooldown = 0.4f)
        {
            if (state == State.Climb) state = State.Walk;
            ladder = null;
            climbCooldown = cooldown;
        }

        void UpdateClimb(Vector2 input, bool jump)
        {
            if (!ladder) { StopClimb(); return; }
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(ladder.Facing), 1f - Mathf.Exp(-10f * Time.deltaTime));

            if (jump)
            {
                velocity = -ladder.Facing * 2f + Vector3.up * 2f;
                StopClimb(0.6f);
                return;
            }

            Vector3 pos = transform.position;
            Vector3 onLine = ladder.ClimbPoint(pos.y);
            Vector3 toLine = onLine - pos; toLine.y = 0;
            float vertical = input.y * ladder.climbSpeed;
            cc.Move((toLine * 8f + Vector3.up * vertical) * Time.deltaTime);
            SetAnim(Mathf.Abs(input.y) > 0.1f ? 0.5f : 0f, false);

            if (transform.position.y >= ladder.ExitHeight && ladder.topExit)
            {
                Teleport(ladder.topExit.position, ladder.topExit.rotation);
                StopClimb(0.8f);
                return;
            }
            if (input.y < -0.1f && cc.isGrounded) StopClimb(0.5f);
            if (!ladder.Bounds.Contains(transform.position + Vector3.up * 0.5f) && transform.position.y < ladder.Bounds.min.y + 0.1f) StopClimb();
        }

        // ------------------------------------------------------------------ chairs / piloting
        public void Sit(Seat s)
        {
            if (!s || !s.anchor) return;
            if (state == State.Climb) StopClimb();
            seat = s;
            s.Occupant = this;
            state = State.Seated;
            cc.enabled = false;
            velocity = Vector3.zero;
            if (pose) pose.seated = 1f;
            PlaceOnSeat();
            if (s.pilot && s.submarine)
            {
                s.submarine.SetPilot(this);
                if (cameraRig) cameraRig.FollowVehicle(s.submarine.transform, 7.5f, 22f, 9f, 45f);   // high enough to see over the hull into the lights
                SetHidden(true);   // the pilot is inside the hull: never show the diver from the outside camera
            }
        }

        public void Stand()
        {
            if (state != State.Seated || !seat) return;
            var s = seat;
            if (s.pilot && s.submarine) s.submarine.SetPilot(null);
            if (cameraRig) cameraRig.RestorePlayerFollow();
            SetHidden(false);
            s.Occupant = null;
            seat = null;
            if (pose) { pose.seated = 0f; pose.left.active = false; pose.right.active = false; }
            state = State.Walk;
            Vector3 p = s.anchor.position - s.anchor.forward * 0.8f;
            if (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var hit, 2.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) p = hit.point;
            Teleport(p + Vector3.up * 0.02f, Quaternion.LookRotation(s.anchor.forward));
            if (cameraRig) cameraRig.SnapBehindTarget();
        }

        void PlaceOnSeat()
        {
            var a = seat.anchor;
            Vector3 f = Vector3.ProjectOnPlane(a.forward, Vector3.up).normalized;
            transform.SetPositionAndRotation(a.position - Vector3.up * 0.48f - f * 0.03f, Quaternion.LookRotation(f));
        }

        void UpdateSeated(Keyboard kb)
        {
            if (!seat) { state = State.Walk; cc.enabled = true; return; }
            PlaceOnSeat();
            SetAnim(0f, false);
            if (seat.pilot && pose && seat.gripLeft && seat.gripRight)
            {
                pose.right.active = pose.left.active = true;
                pose.right.weight = pose.left.weight = 1f;
                pose.right.hand = seat.gripRight.position;
                pose.left.hand = seat.gripLeft.position;
                pose.right.elbowHint = transform.right - transform.up * 0.6f;
                pose.left.elbowHint = -transform.right - transform.up * 0.6f;
            }
            if (seat.pilot && kb.vKey.wasPressedThisFrame) ToggleCockpit();
            if (seat.pilot && !hidden) SetHidden(true);
            if (kb.eKey.wasPressedThisFrame) Stand();
            focused = null;
        }

        void ToggleCockpit()
        {
            if (!cameraRig || !seat || !seat.cockpitView) return;
            if (cameraRig.InCockpit)
            {
                cameraRig.SetCockpit(null);
                SetHidden(true);
            }
            else
            {
                cameraRig.SetCockpit(seat.cockpitView);
                SetHidden(true);
            }
        }

        void SetHidden(bool h)
        {
            hidden = h;
            // looked up each time so a held tool or weapon is hidden too
            foreach (var r in GetComponentsInChildren<Renderer>(true)) if (r) r.forceRenderingOff = h;
        }

        /// <summary>Set by the weapon holder while a gun is in hand: the body turns with the camera (strafe and aim).</summary>
        [System.NonSerialized] public bool aimFacing;

        bool AimYaw(out Quaternion rot)
        {
            rot = transform.rotation;
            if (!cameraRig) return false;
            Vector3 f = Vector3.ProjectOnPlane(cameraRig.transform.forward, Vector3.up);
            if (f.sqrMagnitude < 0.01f) return false;
            rot = Quaternion.LookRotation(f);
            return true;
        }

        public void FaceTowards(Vector3 point)
        {
            Vector3 d = point - transform.position; d.y = 0;
            if (d.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        /// <summary>Put the player at a spawn point (e.g. back in the control room after a hull failure).</summary>
        public void ResetInto(Transform spawn)
        {
            if (state == State.Seated) Stand();
            if (state == State.Climb) StopClimb();
            state = State.Walk;
            Teleport(spawn.position, spawn.rotation);
            if (cameraRig) cameraRig.SnapBehindTarget();
        }

        // ------------------------------------------------------------------ interaction
        void UpdateInteraction(Keyboard kb)
        {
            focused = null;
            float best = float.MaxValue;
            Vector3 eye = transform.position + Vector3.up * (cc.height * 0.7f);
            Vector3 look = cameraRig ? cameraRig.transform.forward : transform.forward;
            foreach (var it in Interactable.All)
            {
                if (!it || !it.isActiveAndEnabled || !it.Available) continue;
                Vector3 to = it.FocusPoint - eye;
                float d = to.magnitude;
                if (d > it.range) continue;
                float facing = d > 0.01f ? Vector3.Dot(look, to / d) : 1f;
                if (facing < -0.3f) continue;
                float score = d * (1.8f - facing);
                if (score < best) { best = score; focused = it; }
            }
            if (focused && kb.eKey.wasPressedThisFrame) focused.Interact(gameObject);
        }

        // ------------------------------------------------------------------ helpers
        void SetAnim(float target, bool underwater)
        {
            animSpeed = Mathf.MoveTowards(animSpeed, target, Time.deltaTime * 3f);
            if (animator)
            {
                animator.SetFloat(SpeedId, animSpeed);
                animator.SetBool(UnderwaterId, underwater);
            }
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (state == State.Seated && seat)
            {
                if (seat.pilot && seat.submarine) seat.submarine.SetPilot(null);
                if (cameraRig) { cameraRig.SetCockpit(null); cameraRig.RestorePlayerFollow(); }
                SetHidden(false);
                seat.Occupant = null; seat = null; state = State.Walk;
                if (pose) { pose.seated = 0f; pose.left.active = false; pose.right.active = false; }
            }
            cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, rotation.eulerAngles.y, 0));
            cc.enabled = true;
            velocity = Vector3.zero;
        }

        void Respawn()
        {
            StopClimb();
            if (respawnPoint) Teleport(respawnPoint.position, respawnPoint.rotation);
            if (cameraRig) cameraRig.SnapBehindTarget();
        }

        void OnGUI()
        {
            if (InputGate.Blocked) return;
            if (showHelp) DiveHud.Guide(IsPilot, IsSwimming, IsSeated, state == State.Climb);
            else if (focused) DiveHud.Prompt("[E]   " + focused.Prompt);
        }
    }
}
