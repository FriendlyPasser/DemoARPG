using UnityEngine;

namespace DemoARPG
{
    public enum ActionKind { Slash, Chop, Thrust, Spin, Cast }

    /// <summary>
    /// A reusable body motion (a slash, a chop, a cast...). Skills bind to base actions, so a new
    /// skill only brings its own numbers and effects and reuses the motion and its timing.
    /// </summary>
    [CreateAssetMenu(menuName = "DemoARPG/Base Action")]
    public class BaseAction : ScriptableObject
    {
        public string displayName;
        public ActionKind kind;
        [Tooltip("Played back to back: the motion itself, then any follow-through or recovery.")]
        public AnimationClip[] clips;
        [Header("Timing, in seconds of animation at action speed 1")]
        [Tooltip("When the blade connects or the spell is released.")]
        public float hitTime;
        [Tooltip("From here the next action, a roll or movement may interrupt the recovery.")]
        public float cancelTime;
        public float endTime;
        public bool weaponTrail = true;

        /// <summary>Animator state that starts this action; the player controller is built from the action assets.</summary>
        public string StateName => name;
    }
}
