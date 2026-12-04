using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// The sprite effects of one class, per skill slot. Kept apart from <see cref="ClassDefinition"/>
    /// so artists can swap art without touching balance data. Applied by <see cref="SkillCaster"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Eldoria/Skill VFX Set", fileName = "SkillVfx")]
    public class SkillVfxSet : ScriptableObject
    {
        [Serializable]
        public struct SlotVfx
        {
            public SkillSlot Slot;

            [Header("Projectile (art faces +X)")]
            public Sprite[] ProjectileFrames;
            [Min(1f)] public float ProjectileFrameRate;
            [Min(0.01f)] public float ProjectileScale;

            [Header("One-shot effects")]
            [Tooltip("Played at the caster when the skill fires.")]
            public VfxClip Cast;
            [Tooltip("Played on every unit the skill hits.")]
            public VfxClip Impact;
            [Tooltip("Played where a projectile ends (explosion, fizzle).")]
            public VfxClip Detonate;
        }

        public CharacterClassType ClassType;
        public SlotVfx[] Slots = Array.Empty<SlotVfx>();

        public void ApplyTo(ClassDefinition definition)
        {
            if (definition == null || Slots == null) return;
            foreach (SlotVfx vfx in Slots)
            {
                SkillDefinition skill = definition.GetSkill(vfx.Slot);
                if (skill == null) continue;
                skill.Projectile.Frames = vfx.ProjectileFrames;
                skill.Projectile.FrameRate = vfx.ProjectileFrameRate;
                skill.Projectile.VisualScale = vfx.ProjectileScale;
                skill.CastVfx = vfx.Cast;
                skill.ImpactVfx = vfx.Impact;
                skill.DetonateVfx = vfx.Detonate;
            }
        }
    }
}
