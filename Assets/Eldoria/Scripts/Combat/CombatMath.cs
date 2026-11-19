using UnityEngine;

namespace Eldoria
{
    /// <summary>All balancing formulas from GDD Section 3 (Eq. 2.1, 3.1 – 3.6).</summary>
    public static class CombatMath
    {
        public const int MaxLevel = 20;
        public const int SoulBindLevel = 15;
        public const float PvPDampening = 0.60f;     // γPvP
        public const float MitigationCap = 0.80f;
        public const float CritBase = 1.50f;
        public const float ProximityRadius = 25f;    // N counts online players within 25m

        /// <summary>Eq. 3.1: XPreq(L) = floor(100 × L^1.75) — cumulative XP needed to reach level L.</summary>
        public static int XPRequired(int level)
        {
            if (level <= 1) return 0;
            return Mathf.FloorToInt(100f * Mathf.Pow(level, 1.75f));
        }

        public static int LevelFromXP(int xp)
        {
            int l = 1;
            while (l < MaxLevel && xp >= XPRequired(l + 1)) l++;
            return l;
        }

        /// <summary>Eq. 3.2: Mitigation = A / (A + 50·Latt + 400), clamped to [0, 0.80].</summary>
        public static float Mitigation(float armor, int attackerLevel)
        {
            if (armor <= 0) return 0f;
            return Mathf.Clamp(armor / (armor + 50f * attackerLevel + 400f), 0f, MitigationCap);
        }

        /// <summary>Eq. 3.4: EHP = MaxHP / (1 − Mitigation).</summary>
        public static float EffectiveHP(float maxHP, float armor, int attackerLevel)
        {
            return maxHP / (1f - Mitigation(armor, attackerLevel));
        }

        /// <summary>
        /// Eq. 3.3: D = (Dwpn × (1 + 0.02·Sattr) × Mskill) × Cmod × (1 − Mitigation).
        /// Returns the pre-mitigation part; mitigation is applied by the target.
        /// </summary>
        public static float PreMitigation(float weaponDamage, float attribute, float skillMult, float critChance, float critBonus, out bool crit)
        {
            crit = Random.value < critChance;
            float cmod = crit ? CritBase + critBonus : 1f;
            return weaponDamage * (1f + 0.02f * attribute) * skillMult * cmod;
        }

        /// <summary>Eq. 3.6: HPmob(Z, N) = HPbase × 1.14^(Z−1) × (1 + 0.65(N−1)).</summary>
        public static float MobHP(float baseHP, int zoneLevel, int n)
        {
            n = Mathf.Clamp(n, 1, 4);
            return baseHP * Mathf.Pow(1.14f, zoneLevel - 1) * (1f + 0.65f * (n - 1));
        }

        /// <summary>Eq. 3.6: Dmob(Z) = Dbase × 1.10^(Z−1).</summary>
        public static float MobDamage(float baseDmg, int zoneLevel)
        {
            return baseDmg * Mathf.Pow(1.10f, zoneLevel - 1);
        }

        /// <summary>Eq. 2.1: v = J/m · (1 − Tenacity) · unit(p_target − p_source).</summary>
        public static Vector2 KnockbackVelocity(float impulse, float mass, float tenacity, Vector2 targetPos, Vector2 sourcePos)
        {
            if (float.IsInfinity(mass) || mass <= 0f) return Vector2.zero;
            Vector2 d = targetPos - sourcePos;
            if (d.sqrMagnitude < 1e-5f) d = Random.insideUnitCircle.normalized;
            return (impulse / mass) * (1f - Mathf.Clamp01(tenacity)) * d.normalized;
        }

        /// <summary>Eq. 2.2: specular reflection v' = v − 2(v·n)n.</summary>
        public static Vector2 Reflect(Vector2 v, Vector2 n)
        {
            n = n.normalized;
            return v - 2f * Vector2.Dot(v, n) * n;
        }

        /// <summary>Eq. 3.5: first-order target leading p_aim = p_player + v_player · t_flight.</summary>
        public static Vector2 LeadTarget(Vector2 shooter, Vector2 targetPos, Vector2 targetVel, float projectileSpeed)
        {
            float tFlight = Vector2.Distance(shooter, targetPos) / Mathf.Max(0.1f, projectileSpeed);
            Vector2 aim = targetPos + targetVel * tFlight;
            // one refinement iteration
            tFlight = Vector2.Distance(shooter, aim) / Mathf.Max(0.1f, projectileSpeed);
            return targetPos + targetVel * tFlight;
        }
    }

    public enum Element { Physical, Fire }

    public struct DamageInfo
    {
        public float amount;      // pre-mitigation
        public Unit source;
        public Element element;
        public bool crit;
        public float knockback;   // impulse J
        public float poise;
        public Vector2 origin;
        public Vector2 direction;
        public bool isProjectile;
        public bool isDot;
        public bool trueDamage;
    }

    /// <summary>Helper that resolves a hit from an attacker against a target using the damage-bucket formula.</summary>
    public static class Combat
    {
        public static float Hit(Unit attacker, Unit target, float skillMult, Element el, float knockback = 0f, float poise = 0f,
            Vector2? origin = null, bool projectile = false, Vector2 dir = default(Vector2))
        {
            if (attacker == null || target == null || target.isDead) return 0f;
            bool crit;
            float critChance = attacker.critChance;
            // Backstab: hitting from behind (GDD Shadow-Stalker mechanic, reused for the Twin Fangs legendary)
            bool backstab = false;
            Vector2 toAttacker = (attacker.Pos - target.Pos).normalized;
            if (Vector2.Dot(toAttacker, target.facing) < -0.35f) { backstab = true; critChance += attacker.backstabCrit; }
            float wpn = attacker.WeaponDamageRoll(el);
            float raw = CombatMath.PreMitigation(wpn, attacker.Attribute, skillMult, critChance, attacker.critBonus, out crit);
            raw *= attacker.DamageDealtMultiplier;
            var info = new DamageInfo
            {
                amount = raw,
                source = attacker,
                element = el,
                crit = crit,
                knockback = knockback,
                poise = poise > 0 ? poise : raw * 0.15f,
                origin = origin.HasValue ? origin.Value : attacker.Pos,
                isProjectile = projectile,
                direction = dir
            };
            float dealt = target.TakeDamage(info);
            if (dealt > 0) attacker.OnDealtDamage(target, dealt, backstab);
            return dealt;
        }

        /// <summary>Raw environmental / scripted damage (traps, hazards) that still respects mitigation.</summary>
        public static float Raw(Unit source, Unit target, float amount, Element el, float knockback, Vector2 origin, bool dot = false)
        {
            if (target == null || target.isDead) return 0f;
            var info = new DamageInfo { amount = amount, source = source, element = el, knockback = knockback, origin = origin, isDot = dot, poise = amount * 0.1f };
            return target.TakeDamage(info);
        }
    }
}
