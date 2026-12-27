using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>Refills the ammo of the weapon in your hands (E). Found in the sub's weapon cage and at the gear tent.</summary>
    public class AmmoCrate : Interactable
    {
        public Openable gate;
        public override string Prompt => "Restock ammo";
        public override bool Available => !gate || gate.IsOpen;

        public override void Interact(GameObject user)
        {
            var h = user.GetComponent<WeaponHolder>();
            if (!h) return;
            if (h.Carried.Count == 0) { h.Say("Take some weapons first, then restock them here."); return; }
            int n = h.RestockAll();
            if (n > 0)
            {
                SubAudio.PlayAt(SubAudio.Ratchet, transform.position, 0.6f, 0.8f, 12f);
                h.Say(n == 1 ? "1 weapon restocked." : $"{n} weapons restocked.");
            }
            else h.Say("Everything you carry is already full.");
        }

    }
}
