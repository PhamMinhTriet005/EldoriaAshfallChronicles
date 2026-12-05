using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Gameplay.Sandbox
{
    /// <summary>
    /// Sandbox target used to verify the physics module: takes damage, knockback (through its motor's
    /// mass tier / tenacity) and optional poise, then respawns. Not a production enemy — the AI module
    /// owns real enemies.
    /// </summary>
    [RequireComponent(typeof(KinematicMotor2D))]
    public class TrainingDummy : MonoBehaviour, IDamageable, IPoiseBreakable
    {
        public const float StaggerDuration = 4f;

        [SerializeField] private int maxHP = 500;
        [SerializeField] private float armor = 40f;
        [SerializeField] private float elementalResistance;
        [SerializeField] private float maxPoise; // 0 = no poise gauge
        [SerializeField] private float respawnDelay = 1.5f;

        private float hp;
        private float poise;
        private float staggerTimer;
        private float respawnTimer;
        private float flashTimer;
        private Vector2 homePosition;
        private SpriteRenderer sprite;
        private Color baseColor = Color.white;
        private KinematicMotor2D motor;

        public int LastDamage { get; private set; }
        public bool LastWasCrit { get; private set; }
        public int HitCount { get; private set; }
        public float TotalDamage { get; private set; }
        public Vector2 HomePosition => homePosition;

        public int CurrentHP => Mathf.CeilToInt(hp);
        public int MaxHP => maxHP;
        public bool IsDead { get; private set; }
        public FactionType Faction => FactionType.Neutral;

        public float CurrentPoise => poise;
        public float MaxPoise => maxPoise;
        public bool IsStaggered => staggerTimer > 0f;

        public void Configure(int hitPoints, float armorValue, float poiseGauge)
        {
            maxHP = Mathf.Max(1, hitPoints);
            armor = armorValue;
            maxPoise = Mathf.Max(0f, poiseGauge);
            ResetDummy();
        }

        private void Awake()
        {
            motor = GetComponent<KinematicMotor2D>();
            sprite = GetComponentInChildren<SpriteRenderer>();
            if (sprite != null) baseColor = sprite.color;
            int layer = PhysicsLayers.EnemyLayer;
            if (layer >= 0) gameObject.layer = layer;
            homePosition = transform.position;
            ResetDummy();
        }

        public void ResetDummy()
        {
            hp = maxHP;
            poise = 0f;
            staggerTimer = 0f;
            IsDead = false;
            HitCount = 0;
            TotalDamage = 0f;
            LastDamage = 0;
            if (motor != null) motor.ClearStun();
            if (sprite != null) sprite.color = baseColor;
        }

        public void ReturnHome()
        {
            if (motor == null) return;
            motor.Halt();
            motor.Body.position = homePosition;
            transform.position = homePosition;
        }

        private void Update()
        {
            if (staggerTimer > 0f) staggerTimer -= Time.deltaTime;

            if (flashTimer > 0f)
            {
                flashTimer -= Time.deltaTime;
                if (sprite != null) sprite.color = flashTimer > 0f ? Color.white : (IsStaggered ? Color.magenta : baseColor);
            }

            if (IsDead)
            {
                respawnTimer -= Time.deltaTime;
                if (respawnTimer <= 0f)
                {
                    ResetDummy();
                    ReturnHome();
                }
            }
        }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;
            if (IsDead) return;

            finalDamage = DamageResolver.Resolve(payload, armor, elementalResistance, IsStaggered, out isCrit);
            hp -= finalDamage;
            LastDamage = finalDamage;
            LastWasCrit = isCrit;
            HitCount++;
            TotalDamage += finalDamage;
            flashTimer = 0.06f; // hit-flash

            if (hp <= 0f)
            {
                hp = 0f;
                IsDead = true;
                respawnTimer = respawnDelay;
                if (sprite != null) sprite.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.25f);
            }
        }

        public void AddPoiseDamageServer(float poiseDamage)
        {
            if (maxPoise <= 0f || IsStaggered || IsDead) return;
            poise = Mathf.Min(maxPoise, poise + poiseDamage);
            if (poise >= maxPoise)
            {
                poise = 0f;
                staggerTimer = StaggerDuration;
                if (sprite != null) sprite.color = Color.magenta;
            }
        }
    }
}
