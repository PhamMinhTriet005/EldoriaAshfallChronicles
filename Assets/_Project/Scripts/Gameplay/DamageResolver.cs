using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// GDD Eq. (3.2) mitigation and Eq. (3.3) final damage, used by player-side IDamageable implementations.
    /// NOTE: combat balance is owned by the AI &amp; Combat module; replace these calls with that module's
    /// formula service once it lands so both sides share a single implementation.
    /// </summary>
    public static class DamageResolver
    {
        public const float MitigationCap = 0.80f;
        public const float CritBaseMultiplier = 1.50f;
        public const float PvPDampening = 0.60f;
        public const float StaggerBonus = 0.30f;

        /// <summary>Eq. (3.2): A / (A + 50·L_att + 400), clamped to [0, 0.80].</summary>
        public static float Mitigation(float armor, int attackerLevel)
        {
            float a = Mathf.Max(0f, armor);
            float denom = a + 50f * Mathf.Max(1, attackerLevel) + 400f;
            return Mathf.Clamp(a / denom, 0f, MitigationCap);
        }

        /// <summary>Eq. (3.3) with crit roll r ∈ [0,1), PvP dampening γ = 0.60, stagger +30%.</summary>
        public static int Resolve(in DamagePayload p, float armor, float elementalResistance, bool staggered, float roll, out bool isCrit)
        {
            float raw = p.WeaponDamage * (1f + 0.02f * p.PrimaryAttribute) * p.SkillMultiplier;
            isCrit = roll < p.CritChance;
            float cMod = isCrit ? CritBaseMultiplier + p.CritDamageBonus : 1f;

            float mitigation;
            switch (p.Type)
            {
                case DamageType.TrueDamage: mitigation = 0f; break;
                case DamageType.Physical:
                case DamageType.Bleed: mitigation = Mitigation(armor, p.AttackerLevel); break;
                default: mitigation = Mitigation(elementalResistance, p.AttackerLevel); break;
            }

            float final = raw * cMod * (1f - mitigation);
            if (p.IsPvP) final *= PvPDampening;
            if (staggered) final *= 1f + StaggerBonus;

            if (final <= 0f) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(final));
        }

        public static int Resolve(in DamagePayload p, float armor, float elementalResistance, bool staggered, out bool isCrit)
        {
            return Resolve(p, armor, elementalResistance, staggered, Random.value, out isCrit);
        }
    }
}
