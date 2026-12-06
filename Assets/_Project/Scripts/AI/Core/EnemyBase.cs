using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.PhysicsSystems;
using Pathfinding;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Base enemy controller shared by all 4 AI Tiers (GDD §3.4).
    /// Integrates KinematicMotor2D (knockback &amp; IStunnable), CombatFormulas Eq. (3.3)/(3.6),
    /// IPoiseBreakable (without double-counting HitQuery2D poise), SquadBlackboard, and WorldLootDrop spawning.
    /// </summary>
    [RequireComponent(typeof(KinematicMotor2D))]
    [DisallowMultipleComponent]
    public abstract class EnemyBase : MonoBehaviour, IDamageable, IPoiseBreakable
    {
        public const float StaggerDuration = 4.0f;

        [SerializeField] protected EnemyDefinition definitionAsset;
        [SerializeField] protected EnemyData fallbackData;
        [SerializeField] protected float pathUpdateInterval = 0.25f;
        [SerializeField] protected float waypointReachDist = 0.45f;

        protected KinematicMotor2D motor;
        protected Seeker seeker;
        protected SpriteRenderer spriteRenderer;
        protected AIStateMachine fsm = new AIStateMachine();

        private EnemyData runtimeData;
        private int scaledMaxHp;
        private float currentHp;
        private float scaledAtk;
        private float currentPoise;
        private float staggerTimer;
        private float hitFlashTimer;
        private Color baseColor = Color.white;

        private Path currentPath;
        private int currentWaypoint;
        private float pathTimer;

        private bool isElite;
        private readonly List<EliteAffix> eliteAffixes = new List<EliteAffix>();
        private float speedMultiplier = 1f;
        private float attackRateMultiplier = 1f;
        private int lastAppliedPlayerCount = 1;
        private float scalingCheckTimer;
        private const float ScalingCheckInterval = 0.5f;
        private M2VisualAssets.DirectionalFrames walkFrames;
        private bool hasWalkFrames;
        private float walkAnimTimer;
        private float lastMoveSpeedSq;

        private static readonly System.Random SharedRng = new System.Random();

        public event Action<EnemyBase> Died;
        public event Action<int> Damaged;
        public event Action<int, Transform> DamageDealtToTarget;

        public EnemyData Data => runtimeData ?? (definitionAsset != null ? definitionAsset.Data : fallbackData);
        public EnemyRole Role => Data != null ? Data.Role : EnemyRole.Swarmer;
        public EnemyTier Tier => isElite ? EnemyTier.Tier3Elite : (Data != null ? Data.Tier : EnemyTier.Tier1Creep);
        public bool IsElite => isElite;
        public IReadOnlyList<EliteAffix> EliteAffixes => eliteAffixes;
        public SquadBlackboard Squad { get; private set; }
        public Transform Target { get; protected set; }
        public Vector2 Facing { get; protected set; } = Vector2.down;
        public KinematicMotor2D Motor => motor;
        public float AttackDamage => scaledAtk;
        public float SpeedMultiplier => speedMultiplier;
        public float AttackRateMultiplier => attackRateMultiplier;
        public int ActiveScalingPlayerCount => lastAppliedPlayerCount;

        // IDamageable
        public int CurrentHP => Mathf.CeilToInt(currentHp);
        public int MaxHP => scaledMaxHp;
        public bool IsDead { get; private set; }
        public FactionType Faction => FactionType.Neutral;

        // IPoiseBreakable
        public float CurrentPoise => currentPoise;
        public float MaxPoise => Data != null ? Data.MaxPoise : 0f;
        public bool IsStaggered => staggerTimer > 0f;

        protected virtual void Awake()
        {
            motor = GetComponent<KinematicMotor2D>();
            seeker = GetComponent<Seeker>();
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer != null) baseColor = spriteRenderer.color;

            int enemyLayer = PhysicsLayers.EnemyLayer;
            if (enemyLayer >= 0) gameObject.layer = enemyLayer;

            EnsureData();
            InitializeStats();

            if (GetComponent<EnemyHealthBar2D>() == null)
            {
                var hb = gameObject.AddComponent<EnemyHealthBar2D>();
                hb.Bind(this, Role == EnemyRole.Boss ? 1.8f : 1.0f, Role == EnemyRole.Boss ? 1.3f : 0.8f);
            }
        }

        private void EnsureData()
        {
            if (runtimeData == null)
            {
                if (definitionAsset != null) runtimeData = CloneData(definitionAsset.Data);
                else if (fallbackData != null && !string.IsNullOrEmpty(fallbackData.Id)) runtimeData = CloneData(fallbackData);
                else runtimeData = CreateDefaultData();
            }
        }

        protected virtual EnemyData CreateDefaultData() => EnemyCatalogFactory.AshHusk();

        public void Configure(EnemyData data, int zoneOverride = -1)
        {
            runtimeData = CloneData(data);
            if (zoneOverride > 0) runtimeData.ZoneLevel = zoneOverride;
            InitializeStats();
        }

        public void InitializeStats()
        {
            EnsureData();
            int nPlayers = DifficultyScaler.EvaluateStatic(transform.position);
            int z = Mathf.Max(1, runtimeData.ZoneLevel);
            lastAppliedPlayerCount = nPlayers;

            float hpMult = isElite ? 2.5f : 1f;
            float dmgMult = isElite ? 1.4f : 1f;

            scaledMaxHp = Mathf.RoundToInt(CombatFormulas.ScaleMobHP(runtimeData.BaseHP, z, nPlayers) * hpMult);
            scaledAtk = CombatFormulas.ScaleMobDamage(runtimeData.BaseATK, z) * dmgMult;
            currentHp = scaledMaxHp;
            currentPoise = 0f;
            staggerTimer = 0f;
            IsDead = false;

            float mass = isElite && !float.IsInfinity(runtimeData.Mass) ? KinematicMotor2D.MassElite : runtimeData.Mass;
            float tenacity = isElite ? Mathf.Max(0.2f, runtimeData.Tenacity) : runtimeData.Tenacity;
            bool immune = float.IsInfinity(mass);

            if (motor != null)
            {
                motor.Configure(runtimeData.MoveSpeed * speedMultiplier, mass, tenacity, immune);
            }

            float scale = Mathf.Max(0.2f, runtimeData.Scale) * (isElite ? 1.3f : 1f);
            transform.localScale = Vector3.one * scale;
        }

        public void RefreshPlayerScalingNow()
        {
            if (IsDead || runtimeData == null) return;
            int currentN = DifficultyScaler.EvaluateStatic(transform.position);
            if (currentN == lastAppliedPlayerCount) return;

            float hpRatio = scaledMaxHp > 0 ? Mathf.Clamp01(currentHp / scaledMaxHp) : 1f;
            int z = Mathf.Max(1, runtimeData.ZoneLevel);
            float hpMult = isElite ? 2.5f : 1f;

            scaledMaxHp = Mathf.RoundToInt(CombatFormulas.ScaleMobHP(runtimeData.BaseHP, z, currentN) * hpMult);
            currentHp = Mathf.Clamp(Mathf.RoundToInt(scaledMaxHp * hpRatio), 1, scaledMaxHp);
            lastAppliedPlayerCount = currentN;
        }

        public void ApplyElitePromotion(IReadOnlyList<EliteAffix> affixes, Color auraColor)
        {
            isElite = true;
            eliteAffixes.Clear();
            bool hasted = false;
            for (int i = 0; i < affixes.Count; i++)
            {
                eliteAffixes.Add(affixes[i]);
                if (affixes[i] == EliteAffix.Hasted) hasted = true;
            }

            if (hasted)
            {
                speedMultiplier = 1.35f;
                attackRateMultiplier = 1.35f;
            }

            EnsureData();
            if (runtimeData.MaxPoise <= 0f) runtimeData.MaxPoise = 60f;
            runtimeData.LootTable = ItemCatalogFactory.CreateTier3EliteLootTable();
            runtimeData.XpReward = Mathf.RoundToInt(runtimeData.XpReward * 2.5f);

            baseColor = Color.Lerp(baseColor, auraColor, 0.08f);
            if (spriteRenderer != null) spriteRenderer.color = baseColor;

            InitializeStats();
        }

        public void AssignSquad(SquadBlackboard board)
        {
            Squad = board;
        }

        public void SetWalkAnimation(M2VisualAssets.DirectionalFrames frames)
        {
            walkFrames = frames;
            hasWalkFrames = (frames.Down != null && frames.Down.Length > 0)
                || (frames.Left != null && frames.Left.Length > 0)
                || (frames.Right != null && frames.Right.Length > 0)
                || (frames.Up != null && frames.Up.Length > 0);
        }

        protected virtual void OnEnable()
        {
            if (motor != null) motor.Stunned += OnMotorStunned;
        }

        protected virtual void OnDisable()
        {
            if (motor != null) motor.Stunned -= OnMotorStunned;
        }

        private void OnMotorStunned(float duration)
        {
            OnInterrupted();
        }

        protected virtual void Update()
        {
            if (IsDead) return;

            float dt = Time.deltaTime;
            scalingCheckTimer += dt;
            if (scalingCheckTimer >= ScalingCheckInterval)
            {
                scalingCheckTimer = 0f;
                RefreshPlayerScalingNow();
            }

            if (staggerTimer > 0f)
            {
                staggerTimer -= dt;
            }

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= dt;
                if (spriteRenderer != null && hitFlashTimer <= 0f)
                {
                    spriteRenderer.color = IsStaggered ? Color.magenta : baseColor;
                }
            }

            if (motor != null && motor.IsStunned)
            {
                motor.SetMoveInput(Vector2.zero);
                return;
            }

            if (IsStaggered)
            {
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            AcquireTarget();
            TickAI(dt);
            TickWalkAnimation(dt);
        }

        protected virtual void TickWalkAnimation(float dt)
        {
            if (!hasWalkFrames || spriteRenderer == null || motor == null) return;

            Sprite[] dirFrames;
            if (Mathf.Abs(Facing.x) > Mathf.Abs(Facing.y) * 1.1f)
            {
                dirFrames = Facing.x < 0f && walkFrames.Left != null && walkFrames.Left.Length > 0
                    ? walkFrames.Left
                    : walkFrames.Right;
            }
            else if (Facing.y > 0.15f && walkFrames.Up != null && walkFrames.Up.Length > 0)
            {
                dirFrames = walkFrames.Up;
            }
            else
            {
                dirFrames = walkFrames.Down;
            }

            if (dirFrames == null || dirFrames.Length == 0) dirFrames = walkFrames.Down;
            if (dirFrames == null || dirFrames.Length == 0) return;

            // Flip right sprites if Left array wasn't populated
            if (Facing.x < -0.05f && ReferenceEquals(dirFrames, walkFrames.Right))
                spriteRenderer.flipX = true;
            else if (ReferenceEquals(dirFrames, walkFrames.Left) || ReferenceEquals(dirFrames, walkFrames.Down) || ReferenceEquals(dirFrames, walkFrames.Up))
                spriteRenderer.flipX = false;

            if (lastMoveSpeedSq > 0.04f)
            {
                walkAnimTimer += dt;
                int f = (int)(walkAnimTimer * 8f) % dirFrames.Length;
                if (dirFrames[f] != null) spriteRenderer.sprite = dirFrames[f];
            }
            else
            {
                walkAnimTimer = 0f;
                if (dirFrames[0] != null) spriteRenderer.sprite = dirFrames[0];
            }
        }

        protected virtual void FixedUpdate()
        {
            if (IsDead || IsStaggered || (motor != null && motor.IsStunned)) return;
            fsm.FixedTick(Time.fixedDeltaTime);
        }

        protected virtual void TickAI(float dt)
        {
            fsm.Tick(dt);
        }

        protected virtual void AcquireTarget()
        {
            if (Squad != null && Squad.PrimaryTarget != null)
            {
                Target = Squad.PrimaryTarget;
                return;
            }

            if (Target != null)
            {
                IDamageable dmg = Target.GetComponentInParent<IDamageable>();
                if (dmg != null && dmg.IsDead) Target = null;
            }

            if (Target != null) return;

            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer < 0) return;

            Collider2D hit = Physics2D.OverlapCircle(transform.position, Data.AggroRange, 1 << playerLayer);
            if (hit != null)
            {
                Target = hit.transform;
                Squad?.BroadcastAggro(Target);
            }
        }

        protected void MoveTowardWithAStar(Vector2 destination, float speedScale = 1f)
        {
            if (motor == null) return;
            motor.MaxSpeed = Data.MoveSpeed * speedMultiplier * speedScale;

            Vector2 pos = motor.Position;
            if (HitQuery2D.HasLineOfSight(pos, destination, PhysicsLayers.ObstacleMask) || seeker == null || AstarPath.active == null)
            {
                Vector2 dir = (destination - pos);
                MoveInDirection(dir.sqrMagnitude > 0.01f ? dir.normalized : Vector2.zero);
                return;
            }

            pathTimer -= Time.deltaTime;
            if (pathTimer <= 0f && seeker.IsDone())
            {
                pathTimer = pathUpdateInterval;
                seeker.StartPath(pos, destination, OnPathComplete);
            }

            if (currentPath != null && currentWaypoint < currentPath.vectorPath.Count)
            {
                Vector2 wp = currentPath.vectorPath[currentWaypoint];
                Vector2 dir = wp - pos;
                if (dir.magnitude <= waypointReachDist && currentWaypoint + 1 < currentPath.vectorPath.Count)
                {
                    currentWaypoint++;
                    wp = currentPath.vectorPath[currentWaypoint];
                    dir = wp - pos;
                }
                MoveInDirection(dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.zero);
            }
            else
            {
                Vector2 fallback = (destination - pos);
                MoveInDirection(fallback.sqrMagnitude > 0.01f ? fallback.normalized : Vector2.zero);
            }
        }

        private void OnPathComplete(Path p)
        {
            if (!p.error)
            {
                currentPath = p;
                currentWaypoint = 0;
            }
        }

        protected void MoveInDirection(Vector2 dir)
        {
            lastMoveSpeedSq = dir.sqrMagnitude;
            if (motor == null) return;
            motor.SetMoveInput(dir);
            if (dir.sqrMagnitude > 0.01f) UpdateFacing(dir);
        }

        protected virtual float FacingFlipThreshold => 0.05f;

        protected void UpdateFacing(Vector2 dir)
        {
            if (dir.sqrMagnitude < 1e-4f) return;
            Facing = dir.normalized;
            if (spriteRenderer != null && Mathf.Abs(dir.x) > FacingFlipThreshold)
            {
                spriteRenderer.flipX = dir.x < 0f;
            }
        }

        protected virtual float ModifyIncomingDamage(in DamagePayload payload, float resolvedDamage) => resolvedDamage;
        protected virtual void OnStaggered() => OnInterrupted();
        protected virtual void OnInterrupted() { }
        protected virtual void OnDeathEffect() { }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;
            if (IsDead) return;

            int resolved = CombatFormulas.ResolveDamage(payload, Data.Armor, Data.ElementalResistance, IsStaggered, out isCrit);
            float modified = ModifyIncomingDamage(payload, resolved);
            finalDamage = Mathf.Max(0, Mathf.RoundToInt(modified));

            if (finalDamage <= 0) return;

            currentHp = Mathf.Max(0f, currentHp - finalDamage);
            hitFlashTimer = 0.07f;
            if (spriteRenderer != null) spriteRenderer.color = Color.white;
            Damaged?.Invoke(finalDamage);

            if (Target == null) AcquireTarget();

            if (currentHp <= 0f) Die();
        }

        public void AddPoiseDamageServer(float poiseDamage)
        {
            if (MaxPoise <= 0f || IsStaggered || IsDead || poiseDamage <= 0f) return;
            currentPoise = Mathf.Min(MaxPoise, currentPoise + poiseDamage);
            if (currentPoise >= MaxPoise)
            {
                currentPoise = 0f;
                staggerTimer = StaggerDuration;
                if (spriteRenderer != null) spriteRenderer.color = Color.magenta;
                OnStaggered();
                CombatEvents.RaiseStatusBanner($"{Data.DisplayName} STAGGERED (+30% Damage for 4s)!");
            }
        }

        public void HealFromAlly(float amount)
        {
            if (IsDead || amount <= 0f) return;
            currentHp = Mathf.Min(scaledMaxHp, currentHp + amount);
        }

        protected void NotifyDamageDealt(int dmg, Transform victim)
        {
            if (dmg > 0) DamageDealtToTarget?.Invoke(dmg, victim);
        }

        protected DamagePayload BuildEnemyPayload(float multiplier = 1f, DamageType? overrideType = null, float poise = 5f)
        {
            return new DamagePayload
            {
                AttackerClientId = 0,
                AttackerFaction = Faction,
                AttackerLevel = Data.ZoneLevel,
                WeaponDamage = scaledAtk,
                PrimaryAttribute = 0f,
                SkillMultiplier = multiplier,
                CritChance = 0.05f,
                CritDamageBonus = 0f,
                PoiseDamage = poise,
                Type = overrideType ?? Data.PrimaryDamageType,
                IsPvP = false,
                HitOrigin = motor != null ? motor.Position : (Vector2)transform.position
            };
        }

        private void Die()
        {
            if (IsDead) return;
            IsDead = true;
            motor?.Halt();
            OnInterrupted();
            Squad?.Unregister(this);

            Collider2D col = GetComponent<Collider2D>();
            if (col != null) col.enabled = false;

            OnDeathEffect();
            SpawnLoot();

            CombatEvents.RaiseEnemyKilled(new EnemyKilledInfo
            {
                EnemyObject = gameObject,
                EnemyId = Data.Id,
                ZoneLevel = Data.ZoneLevel,
                XpReward = Data.XpReward,
                Position = transform.position,
                IsElite = isElite,
                IsBoss = Tier == EnemyTier.Tier4Boss
            });

            Died?.Invoke(this);
            Destroy(gameObject, 0.2f);
        }

        private void SpawnLoot()
        {
            LootTableData table = Data.LootTable ?? ItemCatalogFactory.CreateTier1LootTable();
            Vector2 pos = transform.position;

            int shards = SharedRng.Next(table.MinAshShards, table.MaxAshShards + 1);
            if (shards > 0) WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, shards, pos);

            if (SharedRng.NextDouble() < table.UnstableEmberChance)
            {
                int ember = SharedRng.Next(table.MinUnstableEmber, table.MaxUnstableEmber + 1);
                WorldLootDrop.SpawnCurrency(CurrencyType.UnstableEmber, ember, pos);
            }

            if (SharedRng.NextDouble() < table.PotionOrbChance)
            {
                WorldLootDrop.SpawnPotionOrb(pos);
            }

            int gearCount = table.MinGearDrops;
            if (table.MaxGearDrops > table.MinGearDrops && SharedRng.NextDouble() < table.GearDropChance)
            {
                gearCount = SharedRng.Next(Mathf.Max(1, table.MinGearDrops), table.MaxGearDrops + 1);
            }
            else if (table.MinGearDrops == 0 && table.MaxGearDrops > 0 && SharedRng.NextDouble() < table.GearDropChance)
            {
                gearCount = 1;
            }

            if (gearCount > 0)
            {
                var gen = new LootGenerator();
                for (int i = 0; i < gearCount; i++)
                {
                    ItemRarity rarity = table.RollRarity(SharedRng);
                    ItemInstance item = gen.GenerateItem(rarity, Data.ZoneLevel);
                    WorldLootDrop.SpawnGear(item, pos);
                }
            }
        }

        private static EnemyData CloneData(EnemyData src)
        {
            if (src == null) return new EnemyData();
            return new EnemyData
            {
                Id = src.Id,
                DisplayName = src.DisplayName,
                Tier = src.Tier,
                Role = src.Role,
                BaseHP = src.BaseHP,
                BaseATK = src.BaseATK,
                Armor = src.Armor,
                ElementalResistance = src.ElementalResistance,
                MoveSpeed = src.MoveSpeed,
                Mass = src.Mass,
                Tenacity = src.Tenacity,
                MaxPoise = src.MaxPoise,
                AggroRange = src.AggroRange,
                AttackRange = src.AttackRange,
                AttackCooldown = src.AttackCooldown,
                TelegraphTime = src.TelegraphTime,
                PoiseDamage = src.PoiseDamage,
                KnockbackImpulse = src.KnockbackImpulse,
                PrimaryDamageType = src.PrimaryDamageType,
                ZoneLevel = src.ZoneLevel,
                XpReward = src.XpReward,
                Scale = src.Scale,
                LootTable = src.LootTable
            };
        }
    }
}
