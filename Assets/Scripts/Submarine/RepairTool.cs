using IntoTheAbyss.Player;
using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// A hand tool lying around (workbench, pier tool crate) that the player picks up with E and carries in the
    /// right hand. The model's grip is at its origin, handle along +Y, working end / face along +Z.
    /// </summary>
    public class RepairTool : Interactable
    {
        public ToolType type;
        [Tooltip("Tip of the tool in its local space (welder flame, hammer face, wrench jaw).")]
        public Vector3 tipLocal = new Vector3(0, 0.3f, 0);

        public bool Held { get; private set; }

        public static string NameOf(ToolType t) => t == ToolType.Welder ? "welding torch" : t == ToolType.Hammer ? "hammer" : "pipe wrench";

        public override string Prompt => "Pick up the " + NameOf(type);
        public override bool Available => !Held;

        public override void Interact(GameObject user)
        {
            var h = user.GetComponent<ToolHolder>();
            if (h) h.PickUp(this);
        }

        public void SetHeld(bool held)
        {
            Held = held;
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = held ? 2 : 0;
        }

        public Vector3 Tip => transform.TransformPoint(tipLocal);
    }
}
