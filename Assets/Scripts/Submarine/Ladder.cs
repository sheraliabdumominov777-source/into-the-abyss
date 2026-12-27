using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Climbable volume (a trigger BoxCollider). The player climbs on the line through the trigger centre,
    /// facing <see cref="faceDirection"/>, and is placed on <see cref="topExit"/> when climbing out at the top.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class Ladder : MonoBehaviour
    {
        [Tooltip("World direction the climber faces (towards the rungs).")]
        public Vector3 faceDirection = Vector3.forward;
        [Tooltip("Where the player is put after climbing out of the top.")]
        public Transform topExit;
        public float climbSpeed = 1.9f;

        BoxCollider box;
        Vector3 localFacing;
        bool init;

        void Awake() => Init();

        void Init()
        {
            if (init) return;
            init = true;
            // stored in local space so the ladder still works after the submarine turns
            localFacing = transform.InverseTransformDirection(faceDirection);
        }

        public Bounds Bounds
        {
            get
            {
                if (!box) box = GetComponent<BoxCollider>();
                return box.bounds;
            }
        }

        /// <summary>Height the feet must reach to climb out at the top.</summary>
        public float ExitHeight => topExit ? topExit.position.y + 0.15f : Bounds.max.y - 0.3f;

        public Vector3 ClimbPoint(float y)
        {
            var c = Bounds.center;
            return new Vector3(c.x, y, c.z);
        }

        public Vector3 Facing
        {
            get
            {
                Init();
                var f = transform.TransformDirection(localFacing); f.y = 0;
                return f.sqrMagnitude > 0.001f ? f.normalized : transform.forward;
            }
        }
    }
}
