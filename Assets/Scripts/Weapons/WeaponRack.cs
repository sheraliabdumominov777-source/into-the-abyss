using System.Linq;
using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>The weapon cage rack: "Take all weapons" puts every weapon still in it on the diver's belt.</summary>
    public class WeaponRack : Interactable
    {
        public Openable gate;
        public Weapon[] weapons;

        int InRack => weapons.Count(w => w && !w.Held && w.isActiveAndEnabled);
        public override string Prompt => $"Take all weapons ({InRack})";
        public override bool Available => (!gate || gate.IsOpen) && InRack > 1;

        public override void Interact(GameObject user)
        {
            var h = user.GetComponent<WeaponHolder>();
            if (h) h.PickUpAll(weapons.Where(w => w && !w.Held && w.isActiveAndEnabled));
        }
    }
}
