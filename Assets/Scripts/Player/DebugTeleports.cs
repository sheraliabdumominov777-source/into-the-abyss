using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// Test-scene shortcuts: F1..F4 jump the player to the given points (dock, deck, control room, engine room).
    /// </summary>
    public class DebugTeleports : MonoBehaviour
    {
        public ThirdPersonDiverController player;
        public Transform[] points;

        static readonly Key[] Keys = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7 };

        void Update()
        {
            var kb = InputGate.Kb;
            if (kb == null || !player) return;
            for (int i = 0; i < points.Length && i < Keys.Length; i++)
            {
                if (points[i] && kb[Keys[i]].wasPressedThisFrame)
                {
                    player.Teleport(points[i].position, points[i].rotation);
                    if (player.cameraRig) player.cameraRig.SnapBehindTarget();
                }
            }
        }


    }
}
