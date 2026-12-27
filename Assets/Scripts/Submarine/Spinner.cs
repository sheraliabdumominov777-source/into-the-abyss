using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>Spins a part (propellers) around a local axis. <see cref="speedScale"/> is driven by the engines.</summary>
    public class Spinner : MonoBehaviour
    {
        public Vector3 localAxis = Vector3.forward;
        public float degreesPerSecond = 220f;
        public float speedScale = 1f;

        void Update() => transform.Rotate(localAxis, degreesPerSecond * speedScale * Time.deltaTime, Space.Self);
    }
}
