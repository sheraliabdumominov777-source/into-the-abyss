using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>Control box on the pier: floods the dry dock and opens the sea gate.</summary>
    public class DockPanel : Interactable
    {
        public DockController dock;

        public override string Prompt => "Flood the dock and open the sea gate";
        public override bool Available => dock && !dock.Flooding && !dock.Flooded;

        public override void Interact(GameObject user)
        {
            if (dock) dock.Flood();
            SubAudio.PlayAt(SubAudio.Clank, transform.position, 0.6f, 0.7f);
        }
    }
}
