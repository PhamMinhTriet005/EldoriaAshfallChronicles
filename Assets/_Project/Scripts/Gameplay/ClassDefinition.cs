using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Class stat block (GDD Table 3.2) plus its five skill slots (LMB, RMB, Q, E, R).
    /// Create assets via the menu for tuning, or use <see cref="CreateDefault"/> for the GDD baseline.
    /// </summary>
    [CreateAssetMenu(menuName = "Eldoria/Gameplay/Class Definition", fileName = "Class_")]
    public class ClassDefinition : ScriptableObject
    {
        public CharacterClassType ClassType;

        [Header("Level 1 stats (Δ per level)")]
        public float BaseHP = 220f;
        public float HPPerLevel = 35f;
        public float MaxEmber = 100f;
        public float BaseATK = 18f;
        public float ATKPerLevel = 3f;
        public float BaseArmor = 60f;
        public float ArmorPerLevel = 12f;
        [Tooltip("Move speed in m/s.")]
        public float MoveSpeed = 4.2f;

        [Header("Combat")]
        [Range(0f, 1f)] public float CritChance = 0.05f;
        public float CritDamageBonus;
        [Range(0f, 1f)] public float Tenacity;

        [Tooltip("Indexed by SkillSlot: Primary, Core, Skill1, Skill2, Hybrid.")]
        public SkillDefinition[] Skills = new SkillDefinition[5];

        public float MaxHPAt(int level) => BaseHP + HPPerLevel * (Mathf.Max(1, level) - 1);
        public float ATKAt(int level) => BaseATK + ATKPerLevel * (Mathf.Max(1, level) - 1);
        public float ArmorAt(int level) => BaseArmor + ArmorPerLevel * (Mathf.Max(1, level) - 1);

        public SkillDefinition GetSkill(SkillSlot slot)
        {
            int i = (int)slot;
            return Skills != null && i < Skills.Length ? Skills[i] : null;
        }

        /// <summary>Builds the GDD baseline kit for the three MVP classes (runtime instances, not assets).</summary>
        public static ClassDefinition CreateDefault(CharacterClassType type)
        {
            var def = CreateInstance<ClassDefinition>();
            def.name = type.ToString();
            def.ClassType = type;

            switch (type)
            {
                case CharacterClassType.FlameWeaver:
                    def.SetStats(130, 18, 180, 28, 5.2f, 20, 4, 4.5f);
                    BuildFlameWeaverKit(def);
                    break;
                case CharacterClassType.Hellblade:
                    def.SetStats(190, 29, 140, 24, 4.2f, 45, 9, 4.5f);
                    BuildHellbladeKit(def);
                    break;
                case CharacterClassType.AshWarden:
                default:
                    def.SetStats(220, 35, 100, 18, 3f, 60, 12, 4.2f);
                    BuildAshWardenKit(def);
                    break;
            }
            return def;
        }

        private void SetStats(float hp, float hpLv, float ember, float atk, float atkLv, float armor, float armorLv, float speed)
        {
            BaseHP = hp; HPPerLevel = hpLv; MaxEmber = ember;
            BaseATK = atk; ATKPerLevel = atkLv;
            BaseArmor = armor; ArmorPerLevel = armorLv;
            MoveSpeed = speed;
        }

        // ---------------------------------------------------------------- Ash-Warden (Tank)
        private static void BuildAshWardenKit(ClassDefinition def)
        {
            var cleave = SkillDefinition.Create("Ashen Cleave", SkillSlot.Primary, SkillDelivery.MeleeCone);
            cleave.Cooldown = 0.55f; cleave.EmberGainPerHit = 5f; cleave.SkillMultiplier = 1f;
            cleave.Radius = 1.6f; cleave.ConeAngle = 110f; cleave.KnockbackImpulse = 2f; cleave.PoiseDamage = 4f;
            cleave.ScreenShake = 0.08f; cleave.HitStop = 0.03f;

            var slam = SkillDefinition.Create("Cinder Slam", SkillSlot.Core, SkillDelivery.CircleAoE);
            slam.Cooldown = 1f; slam.EmberCost = 35f; slam.SkillMultiplier = 2.2f; slam.Windup = 0.25f;
            slam.Radius = 2.6f; slam.KnockbackImpulse = 9f; slam.PoiseDamage = 20f;
            slam.ShieldPercentMaxHp = 0.15f; // Ash Barrier signature
            slam.ScreenShake = 0.35f; slam.HitStop = 0.06f; slam.MoveSpeedWhileCasting = 0f;

            var charge = SkillDefinition.Create("Bulwark Charge", SkillSlot.Skill1, SkillDelivery.DashStrike);
            charge.Cooldown = 6f; charge.SkillMultiplier = 1.4f; charge.Windup = 0.05f;
            charge.DashDistance = 4.5f; charge.DashDuration = 0.3f; charge.Radius = 0.8f;
            charge.KnockbackImpulse = 7f; charge.PoiseDamage = 12f; charge.ScreenShake = 0.2f;

            var tremor = SkillDefinition.Create("Tremor Wave", SkillSlot.Skill2, SkillDelivery.Projectile);
            tremor.Cooldown = 8f; tremor.SkillMultiplier = 1.3f; tremor.Windup = 0.15f;
            tremor.Projectile = new ProjectileSpec
            {
                Speed = 9f, Radius = 0.45f, MaxRange = 8f, PierceCount = 99, KnockbackImpulse = 5f,
                Tint = new Color(0.75f, 0.7f, 0.65f)
            };
            tremor.ScreenShake = 0.15f;

            def.Skills = new[] { cleave, slam, charge, tremor, null };
        }

        // ---------------------------------------------------------------- Flame-Weaver (Mage)
        private static void BuildFlameWeaverKit(ClassDefinition def)
        {
            var bolt = SkillDefinition.Create("Ember Bolt", SkillSlot.Primary, SkillDelivery.Projectile);
            bolt.Cooldown = 0.4f; bolt.EmberGainPerHit = 5f; bolt.SkillMultiplier = 0.9f;
            bolt.DamageType = DamageType.Fire; bolt.AppliesIgnite = true; bolt.Windup = 0.05f; bolt.Recovery = 0.1f;
            bolt.Projectile = new ProjectileSpec
            {
                Speed = 16f, Radius = 0.15f, MaxRange = 11f, KnockbackImpulse = 0.5f, Tint = new Color(1f, 0.42f, 0.1f)
            };

            var fireball = SkillDefinition.Create("Fireball", SkillSlot.Core, SkillDelivery.Projectile);
            fireball.Cooldown = 0.8f; fireball.EmberCost = 30f; fireball.SkillMultiplier = 1.2f;
            fireball.DamageType = DamageType.Fire; fireball.AppliesIgnite = true; fireball.Windup = 0.2f;
            fireball.Projectile = new ProjectileSpec
            {
                Speed = 11f, Radius = 0.3f, MaxRange = 10f,
                ExplosionRadius = 2.2f, ExplosionDamageScale = 1.5f, ExplosionKnockback = 6f,
                Tint = new Color(1f, 0.3f, 0f)
            };
            fireball.PoiseDamage = 15f; fireball.ScreenShake = 0.25f;

            var ricochet = SkillDefinition.Create("Rebounding Cinder", SkillSlot.Skill1, SkillDelivery.Projectile);
            ricochet.Cooldown = 5f; ricochet.SkillMultiplier = 1.1f; ricochet.DamageType = DamageType.Fire;
            ricochet.ProjectileCount = 3; ricochet.SpreadAngle = 30f; ricochet.AppliesIgnite = true;
            ricochet.Projectile = new ProjectileSpec
            {
                Speed = 13f, Radius = 0.18f, MaxRange = 22f, RicochetCount = 3, KnockbackImpulse = 1f,
                Tint = new Color(1f, 0.75f, 0.2f)
            };

            var lance = SkillDefinition.Create("Flame Lance", SkillSlot.Skill2, SkillDelivery.Projectile);
            lance.Cooldown = 7f; lance.SkillMultiplier = 1.8f; lance.DamageType = DamageType.Fire; lance.Windup = 0.2f;
            lance.Projectile = new ProjectileSpec
            {
                Speed = 20f, Radius = 0.22f, MaxRange = 14f, PierceCount = 3, KnockbackImpulse = 3f,
                Tint = new Color(1f, 0.9f, 0.4f)
            };
            lance.PoiseDamage = 10f; lance.ScreenShake = 0.12f;

            def.Skills = new[] { bolt, fireball, ricochet, lance, null };
        }

        // ---------------------------------------------------------------- Hellblade (Warden + Weaver)
        private static void BuildHellbladeKit(ClassDefinition def)
        {
            var cleave = SkillDefinition.Create("Molten Cleave", SkillSlot.Primary, SkillDelivery.MeleeCone);
            cleave.Cooldown = 0.5f; cleave.EmberGainPerHit = 5f; cleave.SkillMultiplier = 1f; cleave.DamageType = DamageType.Fire;
            cleave.Radius = 1.7f; cleave.ConeAngle = 120f; cleave.KnockbackImpulse = 2f; cleave.PoiseDamage = 5f;
            cleave.ShockwaveRadius = 1.2f; cleave.ShockwaveMultiplier = 0.35f; // Molten Cleave signature
            cleave.ScreenShake = 0.1f; cleave.HitStop = 0.03f;

            var slam = SkillDefinition.Create("Infernal Slam", SkillSlot.Core, SkillDelivery.CircleAoE);
            slam.Cooldown = 1f; slam.EmberCost = 35f; slam.SkillMultiplier = 2.4f; slam.DamageType = DamageType.Fire;
            slam.Radius = 2.4f; slam.ForwardOffset = 1.2f; slam.Windup = 0.25f; slam.KnockbackImpulse = 8f;
            slam.PoiseDamage = 22f; slam.AppliesIgnite = true; slam.MoveSpeedWhileCasting = 0f;
            slam.ScreenShake = 0.35f; slam.HitStop = 0.06f;

            var dash = SkillDefinition.Create("Searing Rush", SkillSlot.Skill1, SkillDelivery.DashStrike);
            dash.Cooldown = 5f; dash.SkillMultiplier = 1.5f; dash.DamageType = DamageType.Fire; dash.AppliesIgnite = true;
            dash.DashDistance = 5f; dash.DashDuration = 0.25f; dash.Radius = 0.9f; dash.KnockbackImpulse = 4f;
            dash.PoiseDamage = 10f; dash.ScreenShake = 0.18f; dash.Windup = 0.05f;

            var wave = SkillDefinition.Create("Ember Crescent", SkillSlot.Skill2, SkillDelivery.Projectile);
            wave.Cooldown = 7f; wave.SkillMultiplier = 1.6f; wave.DamageType = DamageType.Fire; wave.Windup = 0.15f;
            wave.Projectile = new ProjectileSpec
            {
                Speed = 12f, Radius = 0.4f, MaxRange = 16f, PierceCount = 2, RicochetCount = 1, KnockbackImpulse = 4f,
                Tint = new Color(1f, 0.5f, 0.15f)
            };
            wave.ScreenShake = 0.15f;

            var inferno = SkillDefinition.Create("Soulfire Cataclysm", SkillSlot.Hybrid, SkillDelivery.CircleAoE);
            inferno.Cooldown = 18f; inferno.EmberCost = 50f; inferno.SkillMultiplier = 4f; inferno.DamageType = DamageType.Fire;
            inferno.Radius = 4f; inferno.Windup = 0.45f; inferno.KnockbackImpulse = 12f; inferno.PoiseDamage = 40f;
            inferno.AppliesIgnite = true; inferno.ShieldPercentMaxHp = 0.15f; inferno.MoveSpeedWhileCasting = 0f;
            inferno.ScreenShake = 0.6f; inferno.HitStop = 0.1f;

            def.Skills = new[] { cleave, slam, dash, wave, inferno };
        }
    }
}
