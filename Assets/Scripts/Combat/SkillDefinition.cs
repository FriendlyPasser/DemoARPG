using UnityEngine;

namespace DemoARPG
{
    public enum HitShape
    {
        /// <summary>A sector in front of the character: `range` and `arc`.</summary>
        Arc,
        /// <summary>A circle of `radius` at the cursor, at most `range` away.</summary>
        CircleAtAim,
    }

    /// <summary>What a skill does. How the body moves comes from the base actions it is bound to.</summary>
    [CreateAssetMenu(menuName = "DemoARPG/Skill")]
    public class SkillDefinition : ScriptableObject
    {
        public string displayName;
        [Tooltip("Base actions used in turn each time the skill is used.")]
        public BaseAction[] actions;

        [Header("Hit")]
        public HitShape shape;
        public float range = 2.4f;
        public float arc = 120f;
        public float radius = 2f;
        public float damage = 20f;
        public float knockback = 2f;
        [Tooltip("Step towards the cursor during the wind-up.")]
        public float lunge = 0.5f;
        public float cooldown;

        [Header("Feel and effects")]
        public float hitStop = 0.05f;
        public float shake = 0.12f;
        public Color trailColor = new Color(0.85f, 0.9f, 1f);
        [Tooltip("Enchantment attached to the weapon while the skill plays.")]
        public GameObject weaponEffect;
        [Tooltip("Spawned where the skill lands at the hit time.")]
        public GameObject hitEffect;
    }
}
