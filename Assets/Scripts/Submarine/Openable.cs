using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Rotates a part around its pivot between a closed and an open angle: hatches, doors, the helm wheel,
    /// the depth lever. The pivot is the object's origin (authored in Blender on the hinge).
    /// </summary>
    public class Openable : Interactable
    {
        [Tooltip("Hinge axis in the object's local space.")]
        public Vector3 localAxis = Vector3.up;
        [Tooltip("Signed angle (degrees) of the open pose.")]
        public float openAngle = 95f;
        public float degreesPerSecond = 140f;
        public bool startOpen;
        public string openPrompt = "Open";
        public string closePrompt = "Close";
        [Tooltip("Return to closed automatically after this many seconds (0 = stays).")]
        public float autoReturnAfter;
        public AudioSource sound;

        Quaternion closedRotation;
        float current, target, openedAt;
        bool initialised;
        bool deckHatch;
        SubmarineController vessel;
        public bool PressureLocked => deckHatch && ((vessel && vessel.Submerged) || WaterVolume.InWater(transform.position));

        public bool IsOpen => target > 0.5f;
        /// <summary>A player opened / closed it (the network passes it on to the others).</summary>
        public static event System.Action<Openable> Toggled;

        void Awake() => Init();

        void Init()
        {
            if (initialised) return;
            initialised = true;
            deckHatch = name == "Hatch_Top_Lid" || openPrompt == "Open hatch";
            if (deckHatch) vessel = GetComponentInParent<SubmarineController>();
            closedRotation = transform.localRotation;
            current = target = startOpen && !PressureLocked ? 1f : 0f;
            Apply();
        }

        public override string Prompt => PressureLocked ? "Hatch locked underwater" : IsOpen ? closePrompt : openPrompt;

        public override void Interact(GameObject user)
        {
            Init();
            if (PressureLocked)
            {
                SetOpen(false, true);
                if (vessel) vessel.Notice("You are not allowed to open the hatch underwater.", 3f);
                return;
            }
            target = IsOpen ? 0f : 1f;
            openedAt = Time.time;
            if (sound) sound.Play();
            Toggled?.Invoke(this);
        }

        /// <summary>Received from another player: move to that state with the sound, without passing it on again.</summary>
        public void SetOpenFromNet(bool open)
        {
            Init();
            if (PressureLocked) { SetOpen(false, true); return; }
            if (IsOpen == open) return;
            target = open ? 1f : 0f;
            openedAt = Time.time;
            if (sound) sound.Play();
        }

        public void SetOpen(bool open, bool instant = false)
        {
            Init();
            if (PressureLocked) { open = false; instant = true; }
            target = open ? 1f : 0f;
            if (instant) { current = target; Apply(); }
        }

        void LateUpdate()
        {
            if ((IsOpen || current > 0f) && PressureLocked)
            {
                SetOpen(false, true);
                if (sound) sound.Play();
            }
        }

        void Update()
        {
            if (autoReturnAfter > 0 && IsOpen && Time.time - openedAt > autoReturnAfter) target = 0f;
            if (Mathf.Approximately(current, target)) return;
            float step = degreesPerSecond / Mathf.Max(1f, Mathf.Abs(openAngle)) * Time.deltaTime;
            current = Mathf.MoveTowards(current, target, step);
            Apply();
        }

        void Apply()
        {
            float t = Mathf.SmoothStep(0f, 1f, current);
            transform.localRotation = closedRotation * Quaternion.AngleAxis(openAngle * t, localAxis);
        }
    }
}
