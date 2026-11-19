using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    public enum EnemyKind { AshHusk, CinderArcher, IronSentinel, AshPriest, CryptSkitterer, WardenMalakor, IgnisVahl, EmberPillar }
    public enum AIRole { Swarmer, Ranged, Tank, Healer, Boss, Object }
    public enum EliteAffix { Molten, Vampiric, Hasted }

    /// <summary>Monster roster data (GDD Table 4.2).</summary>
    public class EnemyDef
    {
        public EnemyKind kind;
        public string name;
        public int tier;
        public float hp, atk, armor, speed, mass, tenacity;
        public int xp, shards;
        public string sprite;
        public Color tint = Color.white;
        public float scale = 1f;
        public AIRole role;
        public float itemChance;

        public static readonly Dictionary<EnemyKind, EnemyDef> Table = new Dictionary<EnemyKind, EnemyDef>
        {
            { EnemyKind.AshHusk, new EnemyDef { kind = EnemyKind.AshHusk, name = "Ash Husk", tier = 1, hp = 80, atk = 12, armor = 10, speed = 3.2f, mass = 1f, xp = 14, shards = 2, sprite = "zombie", tint = new Color(0.78f, 0.74f, 0.7f), role = AIRole.Swarmer, itemChance = 0.05f } },
            { EnemyKind.CryptSkitterer, new EnemyDef { kind = EnemyKind.CryptSkitterer, name = "Crypt Skitterer", tier = 1, hp = 50, atk = 15, armor = 5, speed = 5.2f, mass = 1f, xp = 12, shards = 1, sprite = "zombie_tiny", role = AIRole.Swarmer, itemChance = 0.04f } },
            { EnemyKind.CinderArcher, new EnemyDef { kind = EnemyKind.CinderArcher, name = "Cinder-Archer", tier = 2, hp = 65, atk = 18, armor = 10, speed = 3.6f, mass = 1f, xp = 22, shards = 3, sprite = "goblin", tint = new Color(1f, 0.85f, 0.75f), role = AIRole.Ranged, itemChance = 0.10f } },
            { EnemyKind.IronSentinel, new EnemyDef { kind = EnemyKind.IronSentinel, name = "Iron-Bound Sentinel", tier = 2, hp = 240, atk = 22, armor = 90, speed = 2.6f, mass = 2.5f, tenacity = 0.3f, xp = 40, shards = 5, sprite = "ogre", tint = new Color(0.75f, 0.8f, 0.95f), scale = 0.9f, role = AIRole.Tank, itemChance = 0.18f } },
            { EnemyKind.AshPriest, new EnemyDef { kind = EnemyKind.AshPriest, name = "Ash-Priest", tier = 2, hp = 110, atk = 10, armor = 20, speed = 3.3f, mass = 1f, xp = 30, shards = 4, sprite = "orc_shaman", role = AIRole.Healer, itemChance = 0.14f } },
            { EnemyKind.WardenMalakor, new EnemyDef { kind = EnemyKind.WardenMalakor, name = "Warden Malakor", tier = 4, hp = 2800, atk = 45, armor = 140, speed = 3.0f, mass = float.PositiveInfinity, tenacity = 1f, xp = 600, shards = 60, sprite = "demon_big", scale = 2.1f, role = AIRole.Boss, itemChance = 1f } },
            { EnemyKind.IgnisVahl, new EnemyDef { kind = EnemyKind.IgnisVahl, name = "Ignis-Vahl", tier = 4, hp = 12000, atk = 65, armor = 180, speed = 2.4f, mass = float.PositiveInfinity, tenacity = 1f, xp = 1500, shards = 120, sprite = "zombie_big", tint = new Color(1f, 0.6f, 0.35f), scale = 3.0f, role = AIRole.Boss, itemChance = 1f } },
            { EnemyKind.EmberPillar, new EnemyDef { kind = EnemyKind.EmberPillar, name = "Ember Pillar", tier = 3, hp = 600, atk = 0, armor = 40, speed = 0f, mass = float.PositiveInfinity, tenacity = 1f, xp = 50, shards = 6, sprite = "column", role = AIRole.Object, itemChance = 0f } },
        };
    }

    /// <summary>
    /// Base enemy: stat scaling with Zone Level and player count (Eq. 3.6), Corrupted Elite affixes (Tier 3),
    /// target acquisition, Boids separation steering and A* navigation.
    /// </summary>
    public abstract class EnemyUnit : Unit
    {
        public EnemyDef def;
        public int zoneLevel = 1;
        public int stage;
        public bool elite;
        public readonly List<EliteAffix> affixes = new List<EliteAffix>();
        public Squad squad;
        public Unit target;
        public bool activated;
        public float activationRange = 9f;
        public float aggroRange = 14f;
        public Vector2 home;
        protected readonly Navigator nav = new Navigator();
        protected float attackCd;
        protected float thinkTimer;
        protected HStateMachine fsm = new HStateMachine();
        Unit tauntTarget;
        float tauntTime;
        protected float windup;
        SpriteRenderer eliteGlow;

        public virtual AIRole Role { get { return def != null ? def.role : AIRole.Swarmer; } }
        public string StatePath { get { return fsm.Path; } }

        public static EnemyUnit Spawn(EnemyKind kind, Vector2 pos, int zoneLevel, int n, bool elite)
        {
            var def = EnemyDef.Table[kind];
            var go = Util.Spawn(def.name, pos);
            EnemyUnit e;
            switch (kind)
            {
                case EnemyKind.CinderArcher: e = go.AddComponent<CinderArcher>(); break;
                case EnemyKind.IronSentinel: e = go.AddComponent<IronSentinel>(); break;
                case EnemyKind.AshPriest: e = go.AddComponent<AshPriest>(); break;
                case EnemyKind.WardenMalakor: e = go.AddComponent<BossMalakor>(); break;
                case EnemyKind.IgnisVahl: e = go.AddComponent<BossIgnisVahl>(); break;
                case EnemyKind.EmberPillar: e = go.AddComponent<EmberPillar>(); break;
                default: e = go.AddComponent<AshHusk>(); break;
            }
            e.Init(def, zoneLevel, n, elite);
            return e;
        }

        public virtual void Init(EnemyDef d, int z, int n, bool isElite)
        {
            def = d;
            zoneLevel = Mathf.Max(1, z);
            level = zoneLevel;
            team = Team.Monsters;
            displayName = d.name;
            elite = isElite && d.tier <= 2;
            home = Pos;
            isBoss = d.role == AIRole.Boss;
            maxHP = CombatMath.MobHP(d.hp, zoneLevel, n);
            attack = CombatMath.MobDamage(d.atk, zoneLevel);
            armor = d.armor * (1f + 0.08f * (zoneLevel - 1));
            fireResist = armor * 0.3f;
            moveSpeed = d.speed;
            tenacity = d.tenacity;
            float scale = d.scale;
            if (elite)
            {
                // Tier 3 Corrupted Elite: 1.3× scale, 2.5× HP, 1.4× DMG, 1–2 affixes
                scale *= 1.3f;
                maxHP *= 2.5f;
                attack *= 1.4f;
                var pool = new List<EliteAffix> { EliteAffix.Molten, EliteAffix.Vampiric, EliteAffix.Hasted };
                int count = Random.value < 0.4f ? 2 : 1;
                for (int i = 0; i < count; i++)
                {
                    var a = pool[Random.Range(0, pool.Count)];
                    pool.Remove(a);
                    affixes.Add(a);
                }
                subtitle = "Corrupted Elite · " + string.Join(", ", affixes.ConvertAll(x => x.ToString()).ToArray());
                nameColor = Pal.Gold;
                if (affixes.Contains(EliteAffix.Vampiric)) vampiric = 0.2f;
                if (affixes.Contains(EliteAffix.Hasted))
                {
                    var b = AddBuff("hasted", "Hasted", 99999f);
                    b.speedMult = 1.35f; b.attackSpeedMult = 1.35f;
                }
            }
            hp = maxHP;
            float m = d.mass;
            if (elite && !float.IsInfinity(m)) m = 2.5f; // Elite mass tier
            SetupPhysics(Layers.Enemy, 0.32f * Mathf.Max(1f, scale * 0.85f), m);
            SetupBody(d.sprite, d.tint, scale);
            if (elite)
            {
                Color gc = affixes.Contains(EliteAffix.Molten) ? Pal.Ember : affixes.Contains(EliteAffix.Vampiric) ? Pal.Red : Pal.Azure;
                eliteGlow = Fx.AttachGlow(visualRoot, gc, 2.2f * scale, new Vector3(0, 0.5f * scale, 0));
                sorter.Add(eliteGlow, -1);
            }
            OnInit();
        }

        protected virtual void OnInit() { }

        public void Activate()
        {
            if (activated) return;
            activated = true;
            OnActivated();
        }

        protected virtual void OnActivated() { }

        public void Taunt(Unit u, float time) { tauntTarget = u; tauntTime = time; Activate(); }

        protected Unit AcquireTarget()
        {
            if (tauntTarget != null && tauntTime > 0f && !tauntTarget.isDead) return tauntTarget;
            if (target != null && !target.isDead && Vector2.Distance(target.Pos, Pos) < aggroRange * 1.3f) return target;
            return Unit.NearestHostile(this, aggroRange, false);
        }

        protected override void Update()
        {
            base.Update();
            if (isDead) return;
            float dt = Time.deltaTime;
            if (tauntTime > 0) tauntTime -= dt;
            if (attackCd > 0) attackCd -= dt * AttackSpeedMultiplier;

            if (!activated)
            {
                desiredVelocity = Vector2.zero;
                var near = Unit.NearestHostile(this, activationRange, true);
                if (near != null)
                {
                    Activate();
                    if (squad != null) squad.Alert(near);
                }
                return;
            }
            target = AcquireTarget();
            if (target != null && squad != null) squad.lastKnownPlayer = target.Pos;
            Think(dt);
            if (target != null && windup <= 0f) Face(target.Pos - Pos);
        }

        protected abstract void Think(float dt);

        // ---------- Steering helpers ----------

        /// <summary>Boids separation (avoid overlapping neighbours).</summary>
        protected Vector2 Separation(float radius)
        {
            Vector2 push = Vector2.zero;
            foreach (var u in Unit.All)
            {
                if (u == this || u == null || u.isDead || u.team != team) continue;
                Vector2 d = Pos - u.Pos;
                float dist = d.magnitude;
                if (dist < radius && dist > 0.001f) push += d / dist * (1f - dist / radius);
            }
            return push;
        }

        protected void MoveTowards(Vector2 goal, float speedMul, float dt, float sepWeight = 0.8f)
        {
            Vector2 dir = nav.DirectionTo(this, goal, dt);
            Vector2 steer = dir + Separation(1.0f) * sepWeight;
            if (steer.sqrMagnitude > 1f) steer.Normalize();
            desiredVelocity = steer * moveSpeed * speedMul;
        }

        protected void MoveAway(Vector2 from, float speedMul)
        {
            Vector2 d = Pos - from;
            Vector2 dir = d.sqrMagnitude > 0.001f ? d.normalized : Random.insideUnitCircle.normalized;
            // avoid walls: if blocked, slide perpendicular
            var hit = Physics2D.CircleCast(Pos + Vector2.up * 0.2f, radius, dir, 1.2f, Layers.ObstacleMask);
            if (hit.collider != null)
            {
                Vector2 perp = new Vector2(-dir.y, dir.x);
                if (Physics2D.CircleCast(Pos + Vector2.up * 0.2f, radius, perp, 1.2f, Layers.ObstacleMask).collider != null) perp = -perp;
                dir = (perp + dir * 0.2f).normalized;
            }
            desiredVelocity = (dir + Separation(1f) * 0.6f).normalized * moveSpeed * speedMul;
        }

        protected void Stop() { desiredVelocity = Vector2.zero; }

        protected float DistToTarget { get { return target != null ? Vector2.Distance(Pos, target.Pos) : 999f; } }

        // ---------- Death ----------

        protected override void OnDied(Unit killer)
        {
            if (ZoneController.Current != null) ZoneController.Current.OnEnemyKilled(this, killer);
            if (elite && affixes.Contains(EliteAffix.Molten)) MoltenDeath();
            base.OnDied(killer);
        }

        void MoltenDeath()
        {
            // Molten: spawns delayed fireballs on death
            Vector2 at = Pos;
            float dmg = attack * 1.2f;
            for (int i = 0; i < 3; i++)
            {
                Vector2 p = at + Random.insideUnitCircle * 2.2f;
                Telegraph.Circle(p, 1.3f, 1.0f, () =>
                {
                    Fx.Explosion(p, 1.3f, Pal.Ember);
                    foreach (var u in Unit.All.ToArray())
                        if (u != null && !u.isDead && u.team == Team.Players && Vector2.Distance(u.Pos, p) < 1.3f + u.radius)
                            Combat.Raw(null, u, dmg, Element.Fire, 5f, p);
                });
            }
        }

        protected void MeleeFlash(float t)
        {
            windup = t;
            if (body != null) body.color = Color.Lerp(def.tint, Pal.Ember, 0.6f);
        }

        protected void EndWindup()
        {
            windup = 0f;
            if (body != null) body.color = def.tint;
        }
    }

    // =====================================================================
    //  Tier 1 — Ash Husk (Boids Separation + Seek, death ash cloud)
    // =====================================================================

    public class AshHusk : EnemyUnit
    {
        protected override void OnInit() { activationRange = 6.5f; attackCd = Random.Range(0.3f, 1.2f); }

        protected override void Think(float dt)
        {
            if (target == null) { MoveTowards(home, 0.6f, dt); if (Vector2.Distance(Pos, home) < 0.5f) Stop(); return; }
            if (windup > 0f)
            {
                windup -= dt;
                Stop();
                if (windup <= 0f)
                {
                    EndWindup();
                    Fx.Slash(Pos, facing, 1.1f, 90f, Pal.Red);
                    foreach (var u in CombatQuery.Cone(this, Pos, facing, 1.1f, 100f, false))
                        Combat.Hit(this, u, 0.65f, Element.Physical, 2.5f, 0, Pos);
                    attackCd = 1.7f;
                }
                return;
            }
            float d = DistToTarget;
            if (d < 1.0f && attackCd <= 0f)
            {
                Face(target.Pos - Pos);
                MeleeFlash(0.35f);
                return;
            }
            MoveTowards(target.Pos, 1f, dt, 1.2f);
        }

        protected override void OnDied(Unit killer)
        {
            base.OnDied(killer);
            // bursts into a 1.5m ash cloud 0.6s after death
            Vector2 at = Pos;
            float dmg = attack * 0.25f;
            var go = Util.Spawn("AshCloudTimer", at);
            var t = go.AddComponent<DelayedAction>();
            t.delay = 0.6f;
            t.action = () =>
            {
                HazardZone.Create(null, at, 1.5f, 2.5f, dmg, Pal.Hex("6E6A66"), Team.Players);
                if (Game.I != null) Game.I.audio.Play("sfx_husk_burst", 0.5f);
            };
        }
    }

    public class DelayedAction : MonoBehaviour
    {
        public float delay;
        public System.Action action;
        void Update()
        {
            delay -= Time.deltaTime;
            if (delay <= 0f)
            {
                if (action != null) action();
                Destroy(gameObject);
            }
        }
    }

    // =====================================================================
    //  Tier 2 — Cinder-Archer (Ranged DPS, Eq. 3.5 target leading, evade hop)
    // =====================================================================

    public class CinderArcher : EnemyUnit
    {
        float hopCd;
        float strafeSign = 1f;
        float strafeTimer;
        const float ArrowSpeed = 11f;

        HState sKite, sShoot, sHop;

        protected override void OnInit()
        {
            sKite = new HState("Kite") { tick = KiteTick };
            sShoot = new HState("Aim") { enter = () => { windup = 0.45f; Stop(); }, tick = ShootTick };
            sHop = new HState("EvadeHop") { tick = dt => { if (fsm.timeInState > 0.25f) fsm.Change(sKite); } };
            var combat = new HState("Combat") { child = new HStateMachine() };
            fsm.Change(combat);
            combat.child.Change(sKite);
            fsm = combat.child;
            attackCd = Random.Range(0.5f, 1.5f);
        }

        protected override void Think(float dt)
        {
            if (hopCd > 0) hopCd -= dt;
            if (target == null) { Stop(); return; }
            fsm.Tick(dt);
        }

        void KiteTick(float dt)
        {
            float d = DistToTarget;
            if (d < 3.5f && hopCd <= 0f)
            {
                // backward evade hop (3m), cooldown 6s
                hopCd = 6f;
                Vector2 away = (Pos - target.Pos).normalized;
                Vector2 end = CombatQuery.ClampDash(Pos, away, 3f, radius);
                rb.linearVelocity = (end - Pos) / 0.22f;
                knockLock = 0.22f;
                fsm.Change(sHop);
                return;
            }
            strafeTimer -= dt;
            if (strafeTimer <= 0f) { strafeTimer = Random.Range(1f, 2.2f); strafeSign = -strafeSign; }
            bool los = CombatQuery.HasLoS(Center, target.Center);
            if (d > 8f || !los) MoveTowards(target.Pos, 1f, dt);
            else if (d < 5f) MoveAway(target.Pos, 0.9f);
            else
            {
                Vector2 to = (target.Pos - Pos).normalized;
                desiredVelocity = (new Vector2(-to.y, to.x) * strafeSign + Separation(1f)).normalized * moveSpeed * 0.5f;
            }
            if (attackCd <= 0f && los && d < 11f) fsm.Change(sShoot);
        }

        void ShootTick(float dt)
        {
            Stop();
            windup -= dt;
            if (body != null) body.color = Color.Lerp(def.tint, Pal.Ember, 0.5f + 0.5f * Mathf.Sin(Time.time * 30f));
            if (windup > 0f) return;
            EndWindup();
            if (target != null)
            {
                Vector2 aim = CombatMath.LeadTarget(Center, target.Center, target.Velocity, ArrowSpeed); // Eq. 3.5
                Vector2 dir = (aim - Center).normalized;
                var p = Projectile.Fire(this, Center + dir * 0.4f, dir, ArrowSpeed, Art.Arrow, Color.white, 1.3f, true);
                p.rawDamage = attack;
                p.element = Element.Fire;
                p.life = 1.6f;
                p.hitSfx = "sfx_player_hurt";
                if (Game.I != null) Game.I.audio.Play("sfx_arrow", 0.45f);
            }
            attackCd = 2.2f;
            fsm.Change(sKite);
        }
    }

    // =====================================================================
    //  Tier 2 — Iron-Bound Sentinel (Tank AI: A* intercept, frontal shield, cone slam)
    // =====================================================================

    public class IronSentinel : EnemyUnit
    {
        public bool shieldUp;
        float shieldTimer;
        SpriteRenderer shieldSr;
        HState sIntercept, sShield, sSlam;

        protected override void OnInit()
        {
            shieldSr = Util.AddChildSprite(visualRoot, "Shield", Art.ShieldIcon, new Vector3(0.5f, 0.55f, 0));
            shieldSr.transform.localScale = Vector3.one * 1.3f;
            shieldSr.enabled = false;
            sorter.Add(shieldSr, 2);
            sIntercept = new HState("Intercept") { tick = InterceptTick };
            sShield = new HState("Shield") { enter = () => { shieldUp = true; shieldTimer = 1.6f; }, exit = () => shieldUp = false, tick = ShieldTick };
            sSlam = new HState("ConeSlam") { enter = BeginSlam, tick = dt => { Stop(); if (fsm.timeInState > 0.9f) fsm.Change(sIntercept); } };
            var combat = new HState("Combat") { child = new HStateMachine() };
            fsm.Change(combat);
            combat.child.Change(sIntercept);
            fsm = combat.child;
        }

        protected override void Think(float dt)
        {
            if (target == null) { MoveTowards(home, 0.6f, dt); return; }
            fsm.Tick(dt);
            if (shieldSr != null)
            {
                shieldSr.enabled = shieldUp;
                Vector2 f = facing;
                shieldSr.transform.localPosition = new Vector3(f.x * 0.55f, 0.55f + f.y * 0.3f, 0);
            }
        }

        bool ProjectileIncoming()
        {
            foreach (var p in Projectile.All)
            {
                if (p == null || p.owner == null || !IsHostileTo(p.owner)) continue;
                if (Vector2.Distance(p.transform.position, Pos) < 5f) return true; // 5m sensor radius
            }
            return false;
        }

        void InterceptTick(float dt)
        {
            if (ProjectileIncoming()) { fsm.Change(sShield); return; }
            float d = DistToTarget;
            if (d < 2.1f && attackCd <= 0f) { fsm.Change(sSlam); return; }
            Vector2 goal = target.Pos;
            Vector2 back;
            if (squad != null && squad.BacklineCentroid(out back))
            {
                // position along the vector between the player and allied ranged/healer units
                Vector2 toBack = back - target.Pos;
                if (toBack.magnitude > 1.5f) goal = target.Pos + toBack.normalized * 1.6f;
            }
            if (Vector2.Distance(Pos, goal) < 0.4f) Stop();
            else MoveTowards(goal, 1f, dt, 0.6f);
        }

        void ShieldTick(float dt)
        {
            shieldTimer -= dt;
            desiredVelocity *= 0.5f;
            if (target != null)
            {
                float d = DistToTarget;
                if (d > 1.5f) MoveTowards(target.Pos, 0.45f, dt, 0.5f); else Stop();
                if (d < 2.1f && attackCd <= 0f) { fsm.Change(sSlam); return; }
            }
            if (shieldTimer <= 0f && !ProjectileIncoming()) fsm.Change(sIntercept);
        }

        void BeginSlam()
        {
            Stop();
            Vector2 dir = target != null ? (target.Pos - Pos).normalized : facing;
            Face(dir);
            windup = 0.7f;
            float dmg = attack;
            Telegraph.Cone(Pos, dir, 2.6f, 110f, 0.7f, () =>
            {
                windup = 0f;
                if (isDead) return;
                Fx.Slash(Pos, dir, 2.6f, 110f, Pal.Shield);
                CameraRig.Shake(0.15f, 0.12f);
                if (Game.I != null) Game.I.audio.Play("sfx_slam", 0.7f);
                foreach (var u in CombatQuery.Cone(this, Pos, dir, 2.6f, 110f, true))
                    Combat.Hit(this, u, 1.5f, Element.Physical, 8f, 0, Pos);
            });
            attackCd = 3.5f;
        }

        public override bool TryBlockProjectile(Projectile p)
        {
            if (!shieldUp) return false;
            Vector2 dir = p.velocity.normalized;
            // frontal shield blocks 70% of projectiles coming from the front
            if (Vector2.Dot(dir, facing) < -0.3f && Random.value < 0.7f)
            {
                EventBus.ShowNumber(Center + Vector2.up * 0.6f, "Blocked", Pal.Shield, false);
                return true;
            }
            return false;
        }
    }

    // =====================================================================
    //  Tier 2 — Ash-Priest (Healer AI: blackboard query every 1.0s, tether heal, flee if tank dies)
    // =====================================================================

    public class AshPriest : EnemyUnit
    {
        EnemyUnit healTarget;
        float queryTimer;
        float boltCd = 2f;
        SpriteRenderer tether;
        HState sSupport, sFlee;

        protected override void OnInit()
        {
            tether = Util.AddSprite(Util.Spawn("Tether", Pos), Art.Tether, -500);
            tether.color = Pal.Moss.WithA(0.9f);
            tether.enabled = false;
            sSupport = new HState("Support") { tick = SupportTick };
            sFlee = new HState("Flee/Kite") { tick = FleeTick };
            var combat = new HState("Combat") { child = new HStateMachine() };
            fsm.Change(combat);
            combat.child.Change(sSupport);
            fsm = combat.child;
        }

        protected override void Think(float dt)
        {
            queryTimer -= dt;
            if (queryTimer <= 0f)
            {
                queryTimer = 1.0f;
                healTarget = squad != null ? squad.LowestHPAlly(this, Pos, 9f) : null;
                if (healTarget == null)
                {
                    // also heal any wounded monster nearby (boss summons)
                    float best = 0.999f;
                    foreach (var u in Unit.All)
                    {
                        var e = u as EnemyUnit;
                        if (e == null || e.isDead || e == this || Vector2.Distance(e.Pos, Pos) > 9f) continue;
                        if (e.HPFrac < best) { best = e.HPFrac; healTarget = e; }
                    }
                }
            }
            if (squad != null && squad.HadTank && squad.Tank == null && fsm.current != sFlee) fsm.Change(sFlee);
            if (target == null) { Stop(); UpdateTether(dt); return; }
            fsm.Tick(dt);
            UpdateTether(dt);
        }

        void SupportTick(float dt)
        {
            float d = DistToTarget;
            // keep d ∈ [6m, 9m] from the player
            if (d < 6f) MoveAway(target.Pos, 0.9f);
            else if (d > 9f || !CombatQuery.HasLoS(Center, target.Center)) MoveTowards(target.Pos, 0.8f, dt);
            else Stop();
            TryBolt(dt);
        }

        void FleeTick(float dt)
        {
            if (DistToTarget < 10f) MoveAway(target.Pos, 1.15f); else Stop();
        }

        void TryBolt(float dt)
        {
            boltCd -= dt;
            if (boltCd > 0f || healTarget != null || target == null) return;
            if (!CombatQuery.HasLoS(Center, target.Center)) return;
            boltCd = 3f;
            Vector2 dir = (target.Center - Center).normalized;
            var p = Projectile.Fire(this, Center + dir * 0.4f, dir, 7f, Art.SoftCircle, Pal.Moss, 0.5f, true);
            p.rawDamage = attack;
            p.life = 2f;
        }

        void UpdateTether(float dt)
        {
            if (tether == null) return;
            bool active = healTarget != null && !healTarget.isDead && Vector2.Distance(healTarget.Pos, Pos) < 9f && healTarget.HPFrac < 0.999f;
            tether.enabled = active;
            if (!active) return;
            healTarget.Heal(healTarget.maxHP * 0.08f * dt, false); // 8% HP/s
            Vector2 a = Center, b = healTarget.Center;
            tether.transform.position = (a + b) * 0.5f;
            tether.transform.rotation = Quaternion.Euler(0, 0, Util.Angle(b - a));
            tether.transform.localScale = new Vector3(Vector2.Distance(a, b), 0.12f + 0.04f * Mathf.Sin(Time.time * 12f), 1f);
            if (Random.value < dt * 2f && Game.I != null && Game.I.player != null && Vector2.Distance(Game.I.player.Pos, Pos) < 12f)
                Game.I.audio.Play("sfx_priest_chant", 0.2f);
        }

        protected override void OnDied(Unit killer)
        {
            if (tether != null) Destroy(tether.gameObject);
            base.OnDied(killer);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (tether != null) Destroy(tether.gameObject);
        }
    }

    /// <summary>Destructible Ember Pillar that powers Ignis-Vahl's shield phase.</summary>
    public class EmberPillar : EnemyUnit
    {
        protected override void OnInit()
        {
            immovable = true;
            if (rb != null) rb.bodyType = RigidbodyType2D.Kinematic;
            if (body != null)
            {
                body.sprite = Art.Get("column_mid") ?? Art.Square;
                body.color = Pal.Ember;
            }
            if (anim != null) anim.enabled = false;
            Fx.AttachGlow(visualRoot, Pal.Ember, 3f, new Vector3(0, 0.5f, 0));
            activated = true;
        }

        protected override void Think(float dt) { Stop(); }

        protected override void UpdateVisuals(float dt) { }
    }
}
