using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>The art used by one class: its animator controller (same parameters as Player.controller) and idle sprite.</summary>
    [Serializable]
    public struct ClassVisual
    {
        public CharacterClassType ClassType;
        public RuntimeAnimatorController Animator;
        [Tooltip("First idle frame, shown until the animator updates.")]
        public Sprite IdleSprite;
    }
}
