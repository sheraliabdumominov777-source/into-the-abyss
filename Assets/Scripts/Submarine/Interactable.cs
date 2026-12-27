using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Something the player can use with the interact key (E). Every enabled interactable registers itself
    /// so the player can find the nearest one without physics queries.
    /// </summary>
    public abstract class Interactable : MonoBehaviour
    {
        public static readonly List<Interactable> All = new List<Interactable>();

        [Tooltip("Text shown after \"[E]\" when the player is in range.")]
        public string prompt = "Use";
        [Tooltip("How close (metres) the player must be to the focus point.")]
        public float range = 1.8f;
        [Tooltip("Point used for the range check. Defaults to the renderer bounds centre.")]
        public Transform focus;

        Renderer cachedRenderer;

        protected virtual void OnEnable() => All.Add(this);
        protected virtual void OnDisable() => All.Remove(this);

        public Vector3 FocusPoint
        {
            get
            {
                if (focus) return focus.position;
                if (!cachedRenderer) cachedRenderer = GetComponentInChildren<Renderer>();
                return cachedRenderer ? cachedRenderer.bounds.center : transform.position;
            }
        }

        public virtual string Prompt => prompt;
        /// <summary>False hides it from the player's interaction search (e.g. an occupied chair).</summary>
        public virtual bool Available => true;
        public abstract void Interact(GameObject user);
    }
}
