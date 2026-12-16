using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Combat.Inventory
{
    /// <summary>
    /// Bridges Member 2's Equipment stats and Legendary Unique Modifiers onto M1's PlayerCombatant,
    /// SkillCaster, PlayerController, and KinematicMotor2D WITHOUT modifying any M1 scripts.
    /// </summary>
    [RequireComponent(typeof(PlayerCombatant), typeof(PlayerInventory), typeof(KinematicMotor2D))]
    [DisallowMultipleComponent]
    public class EquipmentStatBridge : MonoBehaviour
    {
        private PlayerCombatant combatant;
        private PlayerInventory inventory;
        private KinematicMotor2D motor;
        private PlayerController controller;
        private SkillCaster caster;

        // Baseline snapshot of the current ClassDefinition before equipment bonuses are layered
        private ClassDefinition snapshottedClass;
        private float baseHP;
        private float baseATK;
        private float baseArmor;
        private float baseMoveSpeed;
        private float baseCritChance;
        private float baseCritDamageBonus;
        private float baseTenacity;
        private float[] baseSkillCooldowns;
        private float[] baseSkillPoise;

        private bool suppressingInternalNova;
        private float nextStormBarrierAllowedTime;
        private float nextPrismBurstAllowedTime;

        public LegacyAccountState LegacyState { get; } = new LegacyAccountState();
        public event System.Action LegacyChanged;

        public void NotifyLegacyChanged()
        {
            ApplyEquipmentToPlayer();
            LegacyChanged?.Invoke();
        }

        private void Awake()
        {
            combatant = GetComponent<PlayerCombatant>();
            inventory = GetComponent<PlayerInventory>();
            motor = GetComponent<KinematicMotor2D>();
            controller = GetComponent<PlayerController>();
            caster = GetComponent<SkillCaster>();
        }

        private void OnEnable()
        {
            if (combatant != null)
            {
                combatant.ClassChanged += OnClassChanged;
                combatant.Damaged += OnPlayerDamaged;
            }
            if (inventory != null) inventory.Changed += ApplyEquipmentToPlayer;
            if (caster != null) caster.SkillHit += OnPlayerSkillHit;
            CombatEvents.EnemyKilled += OnEnemyKilledForMastery;

            SnapshotCurrentClass();
            ApplyEquipmentToPlayer();
        }

        private void OnDisable()
        {
            if (combatant != null)
            {
                combatant.ClassChanged -= OnClassChanged;
                combatant.Damaged -= OnPlayerDamaged;
            }
            if (inventory != null) inventory.Changed -= ApplyEquipmentToPlayer;
            if (caster != null) caster.SkillHit -= OnPlayerSkillHit;
            CombatEvents.EnemyKilled -= OnEnemyKilledForMastery;
        }

        private void OnEnemyKilledForMastery(EnemyKilledInfo info)
        {
            if (combatant == null || combatant.IsDead) return;

            float lifeOnKill = LegacyState.LifeOnKillPercent;
            if (lifeOnKill > 0f)
                combatant.Heal(Mathf.Max(1f, combatant.MaxHP * lifeOnKill * 0.01f));

            float bonusPct = LegacyState.XpAndAshBonusPercent;
            if (bonusPct > 0f)
            {
                if (info.XpReward > 0 && TryGetComponent(out PlayerProgression prog))
                {
                    int bonusXp = Mathf.Max(1, Mathf.RoundToInt(info.XpReward * bonusPct * 0.01f));
                    prog.GrantXP(bonusXp);
                }

                if (TryGetComponent(out PlayerWallet wallet))
                {
                    int baseAsh = info.IsBoss ? 12 : 3;
                    int bonusAsh = Mathf.Max(1, Mathf.RoundToInt(baseAsh * bonusPct * 0.01f));
                    wallet.Add(CurrencyType.AshShards, bonusAsh);
                }
            }
        }

        private void OnClassChanged()
        {
            SnapshotCurrentClass();
            ApplyEquipmentToPlayer();
        }

        private void SnapshotCurrentClass()
        {
            if (combatant == null || combatant.Class == null) return;
            ClassDefinition cls = combatant.Class;
            snapshottedClass = cls;
            baseHP = cls.BaseHP;
            baseATK = cls.BaseATK;
            baseArmor = cls.BaseArmor;
            baseMoveSpeed = cls.MoveSpeed;
            baseCritChance = cls.CritChance;
            baseCritDamageBonus = cls.CritDamageBonus;
            baseTenacity = cls.Tenacity;

            int count = cls.Skills != null ? cls.Skills.Length : 0;
            baseSkillCooldowns = new float[count];
            baseSkillPoise = new float[count];
            for (int i = 0; i < count; i++)
            {
                if (cls.Skills[i] == null) continue;
                baseSkillCooldowns[i] = cls.Skills[i].Cooldown;
                baseSkillPoise[i] = cls.Skills[i].PoiseDamage;
            }
        }

        public void ApplyEquipmentToPlayer()
        {
            if (combatant == null || combatant.Class == null || inventory == null) return;
            if (snapshottedClass != combatant.Class) SnapshotCurrentClass();

            ClassDefinition cls = combatant.Class;
            EquipmentStatTotals t = inventory.Totals;

            // Weapon & flat/percent attack bonuses (+ Mythic Prismatic & Mastery Skill Tree modifiers)
            float mythicDmgMult = t.ActiveUniques.Contains(UniqueModifierId.OuroborosPrismaticEcho) ? 1.15f : 1.0f;
            float mythicCritBonus = t.ActiveUniques.Contains(UniqueModifierId.OuroborosPrismaticEcho) ? 10f : 0f;
            float mythicSpeedBonus = t.ActiveUniques.Contains(UniqueModifierId.SeiryuGaleFury) ? 18f : 0f;

            float fireScale = 1f + Mathf.Max(0f, t.FireDamagePercent + LegacyState.FireDamagePercentBonus) * 0.01f;
            float attrScale = 1f + Mathf.Max(0f, t.PrimaryAttribute) * CombatFormulas.AttributeScalePerPoint;
            float treeAtkMult = 1f + Mathf.Max(0f, LegacyState.AttackPercentBonus) * 0.01f;
            float addedWeaponAtk = (t.FlatPhysicalDamage + t.FlatFireDamage) * fireScale;

            cls.BaseHP = baseHP + t.MaxHP + LegacyState.MaxHpFlatBonus;
            cls.BaseATK = (baseATK + addedWeaponAtk) * attrScale * mythicDmgMult * treeAtkMult;
            cls.BaseArmor = baseArmor + t.Armor + LegacyState.ArmorFlatBonus;
            cls.CritChance = Mathf.Clamp01(baseCritChance + (t.CritChancePercent + mythicCritBonus + LegacyState.CritChancePercentBonus) * 0.01f);
            cls.CritDamageBonus = baseCritDamageBonus + (t.CritDamagePercent + LegacyState.CritDamagePercentBonus) * 0.01f;
            cls.Tenacity = Mathf.Clamp01(baseTenacity + (t.TenacityPercent + LegacyState.TenacityPercentBonus) * 0.01f);

            float moveBonus = (t.MoveSpeedPercent + LegacyState.HubMoveSpeedBonusPercent) * 0.01f;
            cls.MoveSpeed = baseMoveSpeed * (1f + Mathf.Max(-0.5f, moveBonus));

            if (motor != null)
            {
                motor.Configure(cls.MoveSpeed, KinematicMotor2D.MassStandard, cls.Tenacity);
            }

            // Apply attack speed (cooldown reduction) & poise bonus onto runtime skill clones
            if (cls.Skills != null && baseSkillCooldowns != null)
            {
                float speedScale = 1f + Mathf.Max(0f, t.AttackSpeedPercent + mythicSpeedBonus + LegacyState.AttackSpeedPercentBonus) * 0.01f;
                float poiseScale = 1f + Mathf.Max(0f, t.PoiseDamagePercent + LegacyState.PoisePercentBonus) * 0.01f;
                for (int i = 0; i < cls.Skills.Length && i < baseSkillCooldowns.Length; i++)
                {
                    if (cls.Skills[i] == null) continue;
                    cls.Skills[i].Cooldown = baseSkillCooldowns[i] / speedScale;
                    cls.Skills[i].PoiseDamage = baseSkillPoise[i] * poiseScale;
                }
            }
        }

        private void OnPlayerSkillHit(SkillDefinition skill, HitResult hit)
        {
            if (suppressingInternalNova || inventory == null) return;
            EquipmentStatTotals t = inventory.Totals;

            // Unique 1: Staff of the Eternal Pyre — Fireballs split into 3 projectiles on impact
            if (t.ActiveUniques.Contains(UniqueModifierId.EternalPyreFireballSplit) &&
                skill != null && skill.DisplayName != null &&
                skill.DisplayName.IndexOf("Fireball", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SpawnEternalPyreSplitProjectiles(skill, hit.Point);
            }

            // Unique 2: Twin Fangs of Dusk — Backstabs refund 50% of Dodge cooldown
            if (t.ActiveUniques.Contains(UniqueModifierId.TwinFangsBackstabDodgeRefund) &&
                controller != null && hit.Collider != null)
            {
                Vector2 toVictim = (hit.Point - (Vector2)transform.position).normalized;
                Vector2 victimFacing = hit.Collider.transform.localScale.x < 0f ? Vector2.left : Vector2.right;
                if (hit.Collider.TryGetComponent(out SpriteRenderer sr) && sr.flipX) victimFacing = Vector2.left;

                // Striking from behind means attack vector aligns with victim's facing direction
                if (Vector2.Dot(toVictim, victimFacing) > 0.2f)
                {
                    controller.RefundDodgeCooldown(0.50f);
                }
            }

            // Mythic 1: Prismfang, Blade of the Twin Dragons — Crits unleash a 3.2m prismatic shockwave
            if (hit.IsCrit && t.ActiveUniques.Contains(UniqueModifierId.PrismfangTwinTempestSurge) &&
                caster != null && combatant != null && Time.time >= nextPrismBurstAllowedTime)
            {
                nextPrismBurstAllowedTime = Time.time + 1.25f;
                suppressingInternalNova = true;
                var req = new HitRequest
                {
                    Payload = new DamagePayload
                    {
                        AttackerClientId = combatant.ClientId,
                        AttackerFaction = combatant.Faction,
                        AttackerLevel = combatant.Level,
                        WeaponDamage = combatant.Attack,
                        SkillMultiplier = 0.75f,
                        Type = DamageType.Arcane,
                        HitOrigin = hit.Point
                    },
                    TargetMask = caster.TargetMask,
                    ObstacleMask = caster.ObstacleMask,
                    RequireLineOfSight = true,
                    KnockbackImpulse = 5f,
                    IgnoreRoot = transform
                };
                HitQuery2D.Circle(hit.Point, 3.2f, req);
                suppressingInternalNova = false;
            }

            // Mythic 3: Diadem of the Jade Maelstrom — Critical strikes restore 4% Max HP
            if (hit.IsCrit && t.ActiveUniques.Contains(UniqueModifierId.SeiryuGaleFury) && combatant != null)
            {
                combatant.Heal(Mathf.Max(1f, combatant.MaxHP * 0.04f));
            }
        }

        private void SpawnEternalPyreSplitProjectiles(SkillDefinition skill, Vector2 origin)
        {
            if (combatant == null || caster == null) return;
            DamagePayload payload = combatant.BuildPayload(skill, 0.55f);
            payload.Type = DamageType.Fire;
            payload.PoiseDamage = 0f;

            var spec = new ProjectileSpec
            {
                Speed = 13f,
                Radius = 0.16f,
                MaxRange = 5.5f,
                PierceCount = 0,
                RicochetCount = 0,
                KnockbackImpulse = 1.5f,
                Tint = new Color(1f, 0.42f, 0.1f)
            };

            var req = new HitRequest
            {
                Payload = payload,
                TargetMask = caster.TargetMask,
                ObstacleMask = caster.ObstacleMask,
                RequireLineOfSight = true,
                KnockbackImpulse = 1.5f,
                IgnoreRoot = transform
            };

            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f;
                Vector2 dir = Quaternion.Euler(0f, 0f, angle) * Vector2.right;
                Projectile2D.Spawn(null, origin + dir * 0.35f, dir, spec, req);
            }
        }

        private void OnPlayerDamaged(int finalDamage, bool isCrit)
        {
            if (combatant == null || inventory == null || caster == null) return;
            EquipmentStatTotals t = inventory.Totals;

            // Mythic 2: Celestial Regalia of Ryujin — Taking damage periodically grants 12% Max HP Storm Shield
            if (t.ActiveUniques.Contains(UniqueModifierId.RyujinStormBarrier) && Time.time >= nextStormBarrierAllowedTime)
            {
                nextStormBarrierAllowedTime = Time.time + 8.0f;
                combatant.AddShield(Mathf.Max(5f, combatant.MaxHP * 0.12f), 4.0f);
            }

            if (!t.ActiveUniques.Contains(UniqueModifierId.AegisQuarterHpKnockbackNova)) return;

            // Unique 3: Aegis of the First Ashfall — Hits exceeding 25% Max HP trigger a knockback nova
            if (finalDamage >= combatant.MaxHP * 0.25f)
            {
                suppressingInternalNova = true;
                var req = new HitRequest
                {
                    Payload = new DamagePayload
                    {
                        AttackerClientId = combatant.ClientId,
                        AttackerFaction = combatant.Faction,
                        AttackerLevel = combatant.Level,
                        WeaponDamage = combatant.Attack,
                        SkillMultiplier = 1.0f,
                        Type = DamageType.Fire,
                        HitOrigin = transform.position
                    },
                    TargetMask = caster.TargetMask,
                    ObstacleMask = caster.ObstacleMask,
                    RequireLineOfSight = true,
                    KnockbackImpulse = 11f,
                    IgnoreRoot = transform
                };
                HitQuery2D.Circle(transform.position, 3.2f, req);
                suppressingInternalNova = false;
                CombatEvents.RaiseStatusBanner("Aegis of the First Ashfall triggered Knockback Nova!");
            }
        }
    }
}
