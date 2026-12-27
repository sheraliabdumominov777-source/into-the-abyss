using UnityEngine;

namespace IntoTheAbyss.Characters
{
    /// <summary>
    /// Preview scene helper: on-screen buttons to play each diver animation and spin the camera.
    /// </summary>
    public class DiverShowcase : MonoBehaviour
    {
        public Animator[] divers;
        public Transform cameraPivot;
        public float turntableSpeed = 20f;
        public bool turntable;
        public float waterLift = 0.6f;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int UnderwaterId = Animator.StringToHash("Underwater");
        static readonly int WaveId = Animator.StringToHash("Wave");

        string current = "Idle";
        float[] baseY;

        void Start()
        {
            baseY = new float[divers.Length];
            for (int i = 0; i < divers.Length; i++) baseY[i] = divers[i].transform.position.y;
            Play("Idle");
        }

        void Update()
        {
            if (turntable && cameraPivot) cameraPivot.Rotate(0f, turntableSpeed * Time.deltaTime, 0f, Space.World);
        }

        public void Play(string anim)
        {
            current = anim;
            bool water = anim == "Swim Idle" || anim == "Swim";
            float speed = anim switch { "Walk" => 0.5f, "Run" => 1f, "Swim" => 1f, _ => 0f };
            for (int i = 0; i < divers.Length; i++)
            {
                var a = divers[i];
                a.SetBool(UnderwaterId, water);
                a.SetFloat(SpeedId, speed);
                if (anim == "Wave") a.SetTrigger(WaveId);
                var p = a.transform.position;
                p.y = baseY[i] + (water ? waterLift : 0f);
                a.transform.position = p;
            }
        }

        void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12, 12, 190, 420), GUI.skin.box);
            GUILayout.Label("Diver animations  (now: " + current + ")");
            foreach (var n in new[] { "Idle", "Walk", "Run", "Swim Idle", "Swim", "Wave" })
                if (GUILayout.Button(n, GUILayout.Height(30))) Play(n);
            GUILayout.Space(8);
            turntable = GUILayout.Toggle(turntable, " Spin camera");
            GUILayout.EndArea();
        }
    }
}
