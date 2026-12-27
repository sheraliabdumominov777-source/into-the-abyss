using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// Orbit camera that follows the player from behind and pulls in when walls are in the way,
    /// so the character stays visible even in narrow submarine corridors.
    /// While piloting it follows the whole submarine from outside, or sits in the cockpit (C toggles).
    /// Mouse: look. Mouse wheel: zoom. Esc: release / recapture the cursor.
    /// </summary>
    [DefaultExecutionOrder(250)]
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        [Tooltip("Height of the orbit pivot above the target's feet.")]
        public float pivotHeight = 1.15f;
        [Tooltip("Sideways shoulder offset of the pivot (positive = right).")]
        public float shoulderOffset = 0.25f;
        public float distance = 3.0f;
        public float minDistance = 1.0f;
        public float maxDistance = 6.0f;
        public float sensitivity = 0.12f;
        public float minPitch = -60f, maxPitch = 75f;
        public float collisionRadius = 0.18f;
        public LayerMask collisionMask = ~(1 << 2); // everything except Ignore Raycast (the player)
        [Tooltip("Colliders under this transform never push the camera in (the submarine when following it).")]
        public Transform ignoreRoot;

        float yaw, pitch = 12f, currentDistance;
        Vector3 smoothedPivot;
        Transform cockpit;
        float cockYaw, cockPitch;
        static float shake;
        readonly RaycastHit[] hits = new RaycastHit[24];

        // saved player-follow settings while following something else
        Transform savedTarget; float savedPivot, savedDist, savedMin, savedMax, savedShoulder;

        public float Yaw => cockpit ? cockpit.eulerAngles.y + cockYaw : yaw;
        public bool InCockpit => cockpit;

        public static void Shake(float amount) => shake = Mathf.Max(shake, amount);

        void Start()
        {
            if (target) yaw = target.eulerAngles.y;
            currentDistance = distance;
            if (target) smoothedPivot = Pivot();
            LockCursor(true);
        }

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        Vector3 Pivot() =>
            target.position + Vector3.up * pivotHeight + Quaternion.Euler(0, yaw, 0) * Vector3.right * shoulderOffset;

        public void SnapBehindTarget()
        {
            if (!target) return;
            yaw = target.eulerAngles.y;
            smoothedPivot = Pivot();
        }

        /// <summary>Follow another object (the submarine) from further away; <see cref="RestorePlayerFollow"/> undoes it.</summary>
        public void FollowVehicle(Transform vehicle, float pivot, float dist, float minD, float maxD)
        {
            if (!savedTarget)
            {
                savedTarget = target; savedPivot = pivotHeight; savedDist = distance; savedMin = minDistance; savedMax = maxDistance;
                savedShoulder = shoulderOffset;
            }
            target = vehicle; pivotHeight = pivot; distance = dist; minDistance = minD; maxDistance = maxD; shoulderOffset = 0;
            ignoreRoot = vehicle;
            yaw = vehicle.eulerAngles.y; pitch = 14f;
            smoothedPivot = Pivot();
            currentDistance = dist;
        }

        public void RestorePlayerFollow()
        {
            cockpit = null;
            if (!savedTarget) return;
            target = savedTarget; pivotHeight = savedPivot; distance = savedDist; minDistance = savedMin; maxDistance = savedMax;
            shoulderOffset = savedShoulder;
            savedTarget = null;
            ignoreRoot = null;
            SnapBehindTarget();
            currentDistance = Mathf.Min(currentDistance, distance);
        }

        public void SetCockpit(Transform anchor)
        {
            cockpit = anchor;
            cockYaw = 0; cockPitch = 4f;
        }

        void LateUpdate()
        {
            if (!target) return;
            var mouse = Mouse.current;
            // Esc opens the pause menu (GameMenus): while a menu is open the cursor is free and the view does not turn
            if (InputGate.Blocked) { if (Cursor.lockState != CursorLockMode.None) LockCursor(false); mouse = null; }
            else if (mouse != null && Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame) LockCursor(true);

            Vector2 d = Vector2.zero;
            float wheel = 0f;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                d = mouse.delta.ReadValue() * sensitivity * GameSettings.Sensitivity;
                wheel = mouse.scroll.ReadValue().y;
            }

            Vector3 shakeOffset = Vector3.zero;
            if (shake > 0.001f)
            {
                shakeOffset = Random.insideUnitSphere * shake * 0.12f;
                shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 1.6f);
            }

            if (cockpit)
            {
                cockYaw = Mathf.Clamp(cockYaw + d.x, -120f, 120f);
                cockPitch = Mathf.Clamp(cockPitch - d.y, -55f, 60f);
                transform.position = cockpit.position + shakeOffset * 0.4f;
                transform.rotation = Quaternion.Euler(cockPitch, cockpit.eulerAngles.y + cockYaw, 0);
                return;
            }

            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, minPitch, maxPitch);
            float step = Mathf.Max(0.4f, distance * 0.12f);
            if (Mathf.Abs(wheel) > 0.01f) distance = Mathf.Clamp(distance - Mathf.Sign(wheel) * step, minDistance, maxDistance);

            Vector3 pivot = Pivot();
            // follow quickly but smooth out ladder/step jitter
            smoothedPivot = Vector3.Lerp(smoothedPivot, pivot, 1f - Mathf.Exp(-18f * Time.deltaTime));
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 back = rot * Vector3.back;

            float wanted = distance;
            int n = Physics.SphereCastNonAlloc(smoothedPivot, collisionRadius, back, hits, distance, collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (ignoreRoot && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (h.distance <= 0f) continue;
                wanted = Mathf.Min(wanted, Mathf.Max(0.25f, h.distance - 0.05f));
            }
            // pull in instantly, ease back out
            currentDistance = wanted < currentDistance ? wanted : Mathf.Lerp(currentDistance, wanted, 1f - Mathf.Exp(-4f * Time.deltaTime));

            transform.position = smoothedPivot + back * currentDistance + shakeOffset;
            transform.rotation = rot;
        }
    }
}
