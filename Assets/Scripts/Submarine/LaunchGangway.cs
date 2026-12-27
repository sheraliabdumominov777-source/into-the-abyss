using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// The boarding gangway at the island's launch pool. It lies across to the submarine's deck while the boat is
    /// moored, and swings up out of the way as soon as the pilot gets under way.
    /// </summary>
    public class LaunchGangway : MonoBehaviour
    {
        public SubmarineController submarine;
        public Vector3 hingeAxis = Vector3.forward;
        public float raiseAngle = 75f;
        public float seconds = 2.5f;

        Quaternion down;
        float t;

        void Awake() => down = transform.rotation;

        void Update()
        {
            bool up = submarine && !submarine.Docked;
            t = Mathf.MoveTowards(t, up ? 1f : 0f, Time.deltaTime / seconds);
            float e = t * t * (3f - 2f * t);
            transform.rotation = Quaternion.AngleAxis(raiseAngle * e, hingeAxis) * down;
        }
    }
}
