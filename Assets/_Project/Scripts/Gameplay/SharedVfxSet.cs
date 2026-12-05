using System;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>A looping sprite effect attached to a unit while a status lasts (stun halo, burn, shield bubble).</summary>
    [Serializable]
    public struct LoopVfx
    {
        public Sprite[] Frames;
        [Min(1f)] public float FrameRate;
        [Tooltip("World size multiplier. 16 px sprites at 16 PPU are 1 unit at scale 1.")]
        [Min(0.01f)] public float Scale;
        [Range(0f, 1f)] public float Alpha;
        [Tooltip("Anchor above the unit's collider instead of at its centre.")]
        public bool AboveHead;
        public Vector2 Offset;
        [Tooltip("Draw behind the unit's sprite instead of in front.")]
        public bool BehindUnit;

        public bool IsValid => Frames != null && Frames.Length > 0;
    }

    /// <summary>
    /// Class-independent effects (dodge trail, heal, shield, stun, burn, armor buff). One asset is made
    /// active by the scene (see <see cref="Active"/>) and read by <see cref="StatusVfxDriver"/> and
    /// <see cref="PlayerController"/>. Purely visual.
    /// </summary>
    [CreateAssetMenu(menuName = "Eldoria/Shared VFX Set", fileName = "SharedVfx")]
    public class SharedVfxSet : ScriptableObject
    {
        public static SharedVfxSet Active { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Active = null;

        [Header("Dodge")]
        public VfxClip DodgeTrail;
        [Min(0.01f)] public float DodgeTrailInterval = 0.03f;

        [Header("Heal")]
        [Tooltip("Played when a heal starts (e.g. drinking a potion).")]
        public VfxClip HealBurst;
        [Tooltip("Repeated while healing continues.")]
        public VfxClip HealTick;
        [Min(0.05f)] public float HealTickInterval = 0.5f;

        [Header("Shield")]
        public VfxClip ShieldGain;
        public LoopVfx ShieldLoop;

        [Header("Crowd control & damage over time")]
        public LoopVfx StunLoop;
        public LoopVfx BurnLoop;

        [Header("Armor buff")]
        [Tooltip("Sprite scale while an Armor buff is active. The hitbox keeps its size.")]
        [Min(1f)] public float ArmorBuffVisualScale = 1.15f;
        [Min(0.1f)] public float ArmorBuffScaleSpeed = 2f;
    }
}
