using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Player sound effects: shared actions (dodge, potion, level up) and per-class skill sounds.
    /// One asset is made <see cref="Active"/> by the scene or by the Player prefab and read by <see cref="PlayerAudio"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Eldoria/Player SFX Set", fileName = "PlayerSfx")]
    public class PlayerSfxSet : ScriptableObject
    {
        [Serializable]
        public struct SkillSfx
        {
            public CharacterClassType ClassType;
            public SkillSlot Slot;
            [Tooltip("Played when the skill is released (after its windup).")]
            public SfxClip Cast;
        }

        public static PlayerSfxSet Active { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Active = null;

        [Header("Shared")]
        public SfxClip Dodge;
        public SfxClip DrinkPotion;
        public SfxClip LevelUp;

        [Header("Skills")]
        public SkillSfx[] Skills;

        public bool TryGetSkill(CharacterClassType type, SkillSlot slot, out SfxClip clip)
        {
            if (Skills != null)
            {
                foreach (SkillSfx s in Skills)
                {
                    if (s.ClassType == type && s.Slot == slot && s.Cast.IsValid) { clip = s.Cast; return true; }
                }
            }
            clip = default;
            return false;
        }
    }
}
