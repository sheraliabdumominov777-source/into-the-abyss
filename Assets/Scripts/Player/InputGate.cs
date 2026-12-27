using UnityEngine.InputSystem;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// While a menu is open (pause, results, chat) the game must not react to keys or the mouse.
    /// Gameplay scripts read the keyboard and mouse through here: null while blocked.
    /// </summary>
    public static class InputGate
    {
        /// <summary>Set by the in-game menus.</summary>
        public static bool Blocked;
        public static Keyboard Kb => Blocked ? null : Keyboard.current;
        public static Mouse Mouse => Blocked ? null : UnityEngine.InputSystem.Mouse.current;
    }
}
