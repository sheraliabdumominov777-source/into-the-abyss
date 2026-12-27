using IntoTheAbyss.Player;
using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// A chair the player can sit in (E). The pilot seat hands the controls to <see cref="SubmarineController"/>.
    /// <see cref="anchor"/> marks the seat cushion and faces the way a seated diver looks.
    /// </summary>
    public class Seat : Interactable
    {
        public Transform anchor;
        public bool pilot;
        [Tooltip("Pilot only: where the diver's hands hold the wheel.")]
        public Transform gripLeft, gripRight;
        [Tooltip("Pilot only: camera position for the cockpit view.")]
        public Transform cockpitView;
        public SubmarineController submarine;

        public ThirdPersonDiverController Occupant { get; set; }
        /// <summary>Another player (network) sits here: 255 = nobody.</summary>
        [System.NonSerialized] public byte netOccupant = 255;

        public override string Prompt => pilot ? "Take the helm" : "Sit down";

        public override void Interact(GameObject user)
        {
            if (Occupant || netOccupant != 255) return;
            var p = user.GetComponent<ThirdPersonDiverController>();
            if (p) p.Sit(this);
        }

        public override bool Available => !Occupant && netOccupant == 255;
    }
}
