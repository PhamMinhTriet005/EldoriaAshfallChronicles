using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Combat
{
    /// <summary>
    /// Authoritative combat balance and progression equations from GDD §3.1, §3.4, and §3.5:
    /// Eq. (3.1) XP curve, Eq. (3.2) Armor/Elemental mitigation, Eq. (3.3) Multiplicative damage buckets,
    /// Eq. (3.4) Effective Health (EHP), Eq. (3.5) Linear target leading, Eq. (3.6) Zone/Player scaling.
    /// </summary>
    public static class CombatFormulas
    {
        public const int MaxLevel = 20;
        public const int SoulBindingLevel = 15;

        public const float XpBaseConstant = 100f;
        public const float XpExponent = 1.75f;

        public const float MitigationLevelCoeff = 50f;
        public const float MitigationConstant = 400f;
        public const float MitigationCap = 0.80f;

        public const float AttributeScalePerPoint = 0.02f;
        public const float CritBaseMultiplier = 1.50f;
        public const float PvPDampening = 0.60f;
        public const float StaggerBonus = 0.30f;

        public const float ZoneHpGrowthPerLevel = 1.14f;
        public const float ZoneDamageGrowthPerLevel = 1.10f;
        public const float PlayerHpScalePerExtraPlayer = 0.65f;

        /// <summary>
        /// GDD Eq. (3.1): XP_req(L) = floor(100 * L^1.75).
        /// </summary>
        public static int XpRequired(int level)
        {
            int clamped = Mathf.Clamp(level, 1, MaxLevel);
            return (int)System.Math.Floor(XpBaseConstant * System.Math.Pow(clamped, XpExponent));
        }

        /// <summary>
        /// GDD Eq. (3.2): Mitigation(A, L_att) = A / (A + 50 * L_att + 400), clamped to [0, 0.80].
        /// </summary>
        public static float Mitigation(float defense, int attackerLevel)
        {
            float d = Mathf.Max(0f, defense);
            float denom = d + MitigationLevelCoeff * Mathf.Max(1, attackerLevel) + MitigationConstant;
            return Mathf.Clamp(d / denom, 0f, MitigationCap);
        }

        /// <summary>
        /// GDD Eq. (3.3): D_final = (D_wpn * (1 + 0.02 * S_attr) * M_skill) * C_mod * (1 - Mitigation),
        /// with gamma_PvP = 0.60 and Staggered +30%. Physical/Bleed mitigate by Armor; elemental types by Resistance.
        /// </summary>
        public static int ResolveDamage(in DamagePayload payload, float armor, float elementalResistance, bool isStaggered, float critRoll, out bool isCrit)
        {
            float raw = payload.WeaponDamage * (1f + AttributeScalePerPoint * payload.PrimaryAttribute) * payload.SkillMultiplier;
            if (raw <= 0f)
            {
                isCrit = false;
                return 0;
            }

            isCrit = critRoll < payload.CritChance;
            float critMod = isCrit ? (CritBaseMultiplier + Mathf.Max(0f, payload.CritDamageBonus)) : 1f;

            float mitigation;
            switch (payload.Type)
            {
                case DamageType.TrueDamage:
                    mitigation = 0f;
                    break;
                case DamageType.Physical:
                case DamageType.Bleed:
                    mitigation = Mitigation(armor, payload.AttackerLevel);
                    break;
                default:
                    mitigation = Mitigation(elementalResistance, payload.AttackerLevel);
                    break;
            }

            float final = raw * critMod * (1f - mitigation);
            if (payload.IsPvP) final *= PvPDampening;
            if (isStaggered) final *= 1f + StaggerBonus;

            return final <= 0f ? 0 : Mathf.Max(1, Mathf.RoundToInt(final));
        }

        public static int ResolveDamage(in DamagePayload payload, float armor, float elementalResistance, bool isStaggered, out bool isCrit)
        {
            return ResolveDamage(payload, armor, elementalResistance, isStaggered, UnityEngine.Random.value, out isCrit);
        }

        /// <summary>
        /// GDD Eq. (3.4): EHP = MaxHP / (1 - Mitigation(A, L_att)).
        /// </summary>
        public static float EffectiveHealth(float maxHp, float armor, int attackerLevel)
        {
            float mit = Mitigation(armor, attackerLevel);
            return Mathf.Max(0f, maxHp) / Mathf.Max(0.20f, 1f - mit);
        }

        /// <summary>
        /// GDD Eq. (3.5): p_aim = p_player + v_player * t_flight, where t_flight is estimated from distance / projectileSpeed.
        /// Runs one refinement pass for improved accuracy on moving targets.
        /// </summary>
        public static Vector2 PredictInterceptPoint(Vector2 shooterPos, Vector2 targetPos, Vector2 targetVelocity, float projectileSpeed, float maxLeadTime = 2.5f)
        {
            if (projectileSpeed <= 0.05f || targetVelocity.sqrMagnitude < 1e-4f)
                return targetPos;

            float dist = Vector2.Distance(shooterPos, targetPos);
            float tFlight = Mathf.Clamp(dist / projectileSpeed, 0f, maxLeadTime);
            Vector2 predicted = targetPos + targetVelocity * tFlight;

            // Refine once using the predicted point distance.
            float refinedDist = Vector2.Distance(shooterPos, predicted);
            tFlight = Mathf.Clamp(refinedDist / projectileSpeed, 0f, maxLeadTime);
            return targetPos + targetVelocity * tFlight;
        }

        /// <summary>
        /// GDD Eq. (3.6): HP_mob(Z, N) = HP_base * (1.14)^(Z-1) * (1 + 0.65 * (N - 1)).
        /// </summary>
        public static int ScaleMobHP(float baseHp, int zoneLevel, int activePlayerCount)
        {
            int z = Mathf.Max(1, zoneLevel);
            int n = Mathf.Max(1, activePlayerCount);
            float scaled = Mathf.Max(1f, baseHp) * Mathf.Pow(ZoneHpGrowthPerLevel, z - 1) * (1f + PlayerHpScalePerExtraPlayer * (n - 1));
            return Mathf.Max(1, Mathf.RoundToInt(scaled));
        }

        /// <summary>
        /// GDD Eq. (3.6): D_mob(Z) = D_base * (1.10)^(Z-1).
        /// </summary>
        public static float ScaleMobDamage(float baseDamage, int zoneLevel)
        {
            int z = Mathf.Max(1, zoneLevel);
            return Mathf.Max(0f, baseDamage) * Mathf.Pow(ZoneDamageGrowthPerLevel, z - 1);
        }
    }
}
