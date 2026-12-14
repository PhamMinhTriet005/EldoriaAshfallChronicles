using System;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Player vitals: HP, Ember resource, Ash Barrier shield, dodge i-frames and health potions.
    /// Implements IDamageable so enemies / other players hit it through the shared Core contract.
    /// </summary>
    [RequireComponent(typeof(KinematicMotor2D))]
    [DisallowMultipleComponent]
    public class PlayerCombatant : MonoBehaviour, IDamageable
    {
        public const int MaxPotionCharges = 3;
        public const float PotionHealPercent = 0.35f;
        public const float PotionDuration = 2f;
        public const float AshBarrierDuration = 6f;

        [SerializeField] private CharacterClassType classType = CharacterClassType.AshWarden;
        [Tooltip("Optional tuned asset; falls back to the GDD baseline for the class type.")]
        [SerializeField] private ClassDefinition classDefinition;
        [Tooltip("Class assets (Prefabs/Player/Classes). ApplyClass(type) uses the matching one, else the code baseline.")]
        [SerializeField] private ClassDefinition[] classLibrary;
        [SerializeField, Range(1, 20)] private int level = 1;
        [SerializeField] private FactionType faction = FactionType.Neutral;
        [SerializeField] private float elementalResistance;

        private KinematicMotor2D motor;
        private float hp;
        private float ember;
        private float shield;
        private float shieldTimer;
        private float armorBuff;
        private float armorBuffTimer;
        private float invulnerableTimer;
        private int potionCharges = MaxPotionCharges;
        private float potionHealRemaining;
        private float potionTimer;

        public event Action<int, bool> Damaged;   // final damage, crit
        public event Action<float> Healed;
        public event Action Died;
        public event Action ClassChanged;
        public event Action PotionDrunk;
        /// <summary>Raised with the new level.</summary>
        public event Action<int> LevelledUp;

        public ClassDefinition Class => classDefinition;
        public CharacterClassType ClassType => classType;
        public int Level => level;
        public ulong ClientId { get; set; }
        /// <summary>Set by the Network/PvP module when the Faction Hostility flag is on.</summary>
        public bool PvPEnabled { get; set; }

        public float Ember => ember;
        public float MaxEmber => classDefinition != null ? classDefinition.MaxEmber : 0f;
        public float Shield => shield;
        public float BaseArmor => classDefinition != null ? classDefinition.ArmorAt(level) : 0f;
        public float Armor => (BaseArmor + armorBuff) * Mathf.Clamp(ExternalArmorMultiplier, 0.25f, 2.0f);
        public float ArmorBuff => armorBuff;
        public float ArmorBuffRemaining => Mathf.Max(0f, armorBuffTimer);
        public float Attack => classDefinition != null ? classDefinition.ATKAt(level) : 0f;
        public int PotionCharges => potionCharges;
        public bool IsInvulnerable => invulnerableTimer > 0f;

        /// <summary>External critical strike chance bonus (e.g. from Ryujin's Azure Tempest).</summary>
        public float ExternalCritChanceBonus { get; set; } = 0f;

        /// <summary>External armor multiplier (e.g. 0.85f = -15% Armor during Seiryu's Jade Maelstrom).</summary>
        public float ExternalArmorMultiplier { get; set; } = 1f;

        /// <summary>External cooldown/attack haste rate multiplier (e.g. 1.15f = +15% Haste during Seiryu's Jade Maelstrom).</summary>
        public float ExternalCooldownRateMultiplier { get; set; } = 1f;

        // IDamageable
        public int CurrentHP => Mathf.CeilToInt(hp);
        public int MaxHP => classDefinition != null ? Mathf.RoundToInt(classDefinition.MaxHPAt(level)) : 1;
        public bool IsDead { get; private set; }
        public FactionType Faction => faction;

        private void Awake()
        {
            motor = GetComponent<KinematicMotor2D>();
            ApplyClass(classDefinition != null ? classDefinition.CloneForRuntime() : ResolveClass(classType), level);
        }

        /// <summary>Runtime copy of the class asset from the library, or the code baseline when none is assigned.</summary>
        public ClassDefinition ResolveClass(CharacterClassType type)
        {
            if (classLibrary != null)
            {
                foreach (ClassDefinition def in classLibrary)
                    if (def != null && def.ClassType == type) return def.CloneForRuntime();
            }
            return ClassDefinition.CreateDefault(type);
        }

        /// <summary>Swaps class kit (character select / Level 15 Soul-Binding) and refills vitals.</summary>
        public void ApplyClass(ClassDefinition definition, int newLevel)
        {
            if (definition == null) return;
            classDefinition = definition;
            classType = definition.ClassType;
            level = Mathf.Clamp(newLevel, 1, 20);

            hp = MaxHP;
            ember = 0f;
            shield = 0f;
            potionCharges = MaxPotionCharges;
            IsDead = false;

            if (motor == null) motor = GetComponent<KinematicMotor2D>();
            motor.Configure(definition.MoveSpeed, KinematicMotor2D.MassStandard, definition.Tenacity);
            ClassChanged?.Invoke();
        }

        public void ApplyClass(CharacterClassType type, int newLevel) => ApplyClass(ResolveClass(type), newLevel);

        private void Update()
        {
            float dt = Time.deltaTime;
            if (invulnerableTimer > 0f) invulnerableTimer -= dt;

            if (shieldTimer > 0f)
            {
                shieldTimer -= dt;
                if (shieldTimer <= 0f) shield = 0f;
            }

            if (armorBuffTimer > 0f)
            {
                armorBuffTimer -= dt;
                if (armorBuffTimer <= 0f) armorBuff = 0f;
            }

            if (potionTimer > 0f && !IsDead)
            {
                float step = Mathf.Min(dt, potionTimer);
                float heal = potionHealRemaining * (step / potionTimer);
                potionHealRemaining -= heal;
                potionTimer -= step;
                Heal(heal);
            }
        }

        public DamagePayload BuildPayload(SkillDefinition skill, float multiplierScale = 1f)
        {
            return new DamagePayload
            {
                AttackerClientId = ClientId,
                AttackerFaction = faction,
                AttackerLevel = level,
                WeaponDamage = Attack,
                PrimaryAttribute = 0f,
                SkillMultiplier = (skill != null ? skill.SkillMultiplier : 1f) * multiplierScale,
                CritChance = Mathf.Clamp01((classDefinition != null ? classDefinition.CritChance : 0f) + ExternalCritChanceBonus),
                CritDamageBonus = classDefinition != null ? classDefinition.CritDamageBonus : 0f,
                PoiseDamage = skill != null ? skill.PoiseDamage : 0f,
                Type = skill != null ? skill.DamageType : DamageType.Physical,
                IsPvP = PvPEnabled,
                HitOrigin = transform.position
            };
        }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;
            if (IsDead || IsInvulnerable) return; // dodge i-frames

            finalDamage = DamageResolver.Resolve(payload, Armor, elementalResistance, false, out isCrit);

            float remaining = finalDamage;
            if (shield > 0f)
            {
                float absorbed = Mathf.Min(shield, remaining);
                shield -= absorbed;
                remaining -= absorbed;
            }

            hp = Mathf.Max(0f, hp - remaining);
            Damaged?.Invoke(finalDamage, isCrit);

            if (hp <= 0f) Die();
        }

        public void SetInvulnerable(float duration)
        {
            invulnerableTimer = Mathf.Max(invulnerableTimer, duration);
        }

        public void AddEmber(float amount)
        {
            if (IsDead || amount <= 0f) return;
            ember = Mathf.Min(MaxEmber, ember + amount);
        }

        public bool TrySpendEmber(float amount)
        {
            if (amount <= 0f) return true;
            if (ember + 1e-4f < amount) return false;
            ember = Mathf.Max(0f, ember - amount);
            return true;
        }

        /// <summary>Ash Barrier: absorbs damage for a few seconds; a new barrier refreshes rather than stacks.</summary>
        public void AddShield(float amount, float duration = AshBarrierDuration)
        {
            if (IsDead || amount <= 0f) return;
            shield = Mathf.Max(shield, amount);
            shieldTimer = duration;
        }

        /// <summary>Temporary flat Armor; a new buff refreshes the timer and keeps the larger value.</summary>
        public void AddArmorBuff(float amount, float duration)
        {
            if (IsDead || amount <= 0f || duration <= 0f) return;
            armorBuff = Mathf.Max(armorBuff, amount);
            armorBuffTimer = duration;
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            float before = hp;
            hp = Mathf.Min(MaxHP, hp + amount);
            if (hp > before) Healed?.Invoke(hp - before);
        }

        /// <summary>Consumes 1 charge to restore 35% Max HP over 2 seconds.</summary>
        public bool TryDrinkPotion()
        {
            if (IsDead || potionCharges <= 0 || potionTimer > 0f) return false;
            potionCharges--;
            potionHealRemaining = MaxHP * PotionHealPercent;
            potionTimer = PotionDuration;
            PotionDrunk?.Invoke();
            return true;
        }

        /// <summary>
        /// Gains one level (max 20) keeping the class. Max HP grows and the gained HP is added to current HP;
        /// ATK and Armor follow the new level. Returns false at the cap. XP/progression decides when to call it.
        /// </summary>
        public bool LevelUp()
        {
            if (IsDead || level >= 20 || classDefinition == null) return false;
            float oldMax = MaxHP;
            level++;
            hp = Mathf.Min(MaxHP, hp + (MaxHP - oldMax));
            LevelledUp?.Invoke(level);
            return true;
        }

        /// <summary>Combat orb pickups refill charges.</summary>
        public void RefillPotion(int charges = 1)
        {
            potionCharges = Mathf.Clamp(potionCharges + charges, 0, MaxPotionCharges);
        }

        public void Revive(float hpPercent = 1f)
        {
            IsDead = false;
            hp = Mathf.Max(1f, MaxHP * Mathf.Clamp01(hpPercent));
            invulnerableTimer = 0f;
        }

        private void Die()
        {
            if (IsDead) return;
            IsDead = true;
            potionTimer = 0f;
            shield = 0f;
            motor.Halt();
            Died?.Invoke();
        }
    }
}
