using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    public enum Team { Players, Monsters, Neutral }
    public enum Faction { None, AshesOrder, EmberVanguard }

    public class Buff
    {
        public string id;
        public string label;
        public float time;
        public float armorMult = 1f, damageMult = 1f, speedMult = 1f, damageTakenMult = 1f, attackSpeedMult = 1f;
        public Color color = Color.white;
    }

    public class IgniteStack
    {
        public Unit source;
        public float dps;
        public float time;
    }

    /// <summary>
    /// Base combat entity: HP, armor, shield, statuses, knockback physics, hit flash and visuals.
    /// Uses a dynamic Rigidbody2D with zero gravity and linear damping µd = 12 (GDD 2.3.1).
    /// </summary>
    public class Unit : MonoBehaviour
    {
        public static readonly List<Unit> All = new List<Unit>();
        public const float LinearDamping = 12f;

        [Header("Identity")]
        public string displayName = "Unit";
        public string subtitle = "";
        public Team team = Team.Monsters;
        public Faction faction = Faction.None;
        public bool pvpFlagged;
        public int partyId;
        public int level = 1;
        public bool showName = true;
        public bool showHpBar = true;
        public Color nameColor = Color.white;
        public bool isBoss;
        public bool isPlayerControlled;

        [Header("Stats")]
        public float maxHP = 100f, hp = 100f;
        public float armor, fireResist;
        public float shield, shieldTime;
        public float attack = 10f;
        public float moveSpeed = 4f;
        public float mass = 1f;
        public float tenacity;
        public bool immovable;
        public float critChance = 0.05f, critBonus;
        public float backstabCrit;
        public float vampiric;          // fraction of damage dealt healed
        public float radius = 0.35f;
        public float heightCenter = 0.55f;

        [Header("Runtime")]
        public bool isDead;
        public float iframes;
        public bool invulnerable;
        public Vector2 facing = Vector2.right;
        public Vector2 desiredVelocity;
        public float accel = 60f;

        public Rigidbody2D rb;
        public CircleCollider2D col;
        public SpriteRenderer body;
        public SpriteRenderer shadow;
        public SpriteAnimator anim;
        public Transform visualRoot;
        public SortByY sorter;
        public readonly List<Buff> buffs = new List<Buff>();
        public readonly List<IgniteStack> ignites = new List<IgniteStack>();

        public System.Action<DamageInfo, float> onDamaged;
        public System.Action<Unit> onDeath;
        public Unit lastAttacker;
        public readonly Dictionary<Unit, float> damageContributors = new Dictionary<Unit, float>();

        protected float knockLock;
        protected float flash;
        protected float igniteTick;
        MaterialPropertyBlock mpb;
        float bodyBaseScale = 1f;
        public Color bodyTint = Color.white;
        bool flashing;

        public Vector2 Pos { get { return transform.position; } }
        public Vector2 Center { get { return (Vector2)transform.position + Vector2.up * heightCenter; } }
        public Vector2 Velocity { get { return rb != null ? rb.linearVelocity : Vector2.zero; } }
        public float HPFrac { get { return maxHP > 0 ? Mathf.Clamp01(hp / maxHP) : 0f; } }
        public int IgniteStacks { get { return ignites.Count; } }

        protected virtual void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }

        // ---------- Setup ----------

        public void SetupPhysics(int layer, float r, float m)
        {
            gameObject.layer = layer;
            radius = r;
            mass = m;
            rb = gameObject.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.linearDamping = LinearDamping;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.mass = float.IsInfinity(m) ? 1000f : Mathf.Max(0.1f, m);
            if (float.IsInfinity(m)) immovable = true;
            col = gameObject.AddComponent<CircleCollider2D>();
            col.radius = r;
            col.offset = new Vector2(0, r * 0.6f);
        }

        public void SetupBody(string spritePrefix, Color tint, float scale)
        {
            visualRoot = new GameObject("Visual").transform;
            visualRoot.SetParent(transform, false);
            sorter = gameObject.AddComponent<SortByY>();
            shadow = Util.AddChildSprite(visualRoot, "Shadow", Art.SoftCircle, new Vector3(0, 0.05f, 0));
            shadow.color = new Color(0, 0, 0, 0.45f);
            shadow.transform.localScale = new Vector3(0.9f * scale, 0.35f * scale, 1);
            sorter.Add(shadow, -2);
            body = Util.AddChildSprite(visualRoot, "Body", Art.First(spritePrefix + "_idle_anim"), Vector3.zero);
            body.color = tint;
            bodyTint = tint;
            body.transform.localScale = Vector3.one * scale;
            bodyBaseScale = scale;
            sorter.Add(body, 0);
            anim = body.gameObject.AddComponent<SpriteAnimator>();
            anim.target = body;
            anim.AddClip("idle", Art.Anim(spritePrefix + "_idle_anim"));
            anim.AddClip("run", Art.Anim(spritePrefix + "_run_anim"));
            var hit = Art.Anim(spritePrefix + "_hit_anim");
            if (hit.Length > 0) anim.AddClip("hit", hit);
            anim.Play("idle");
            heightCenter = 0.55f * scale;
        }

        // ---------- Virtual stat hooks ----------

        public virtual float Attribute { get { return 0f; } }

        public virtual float WeaponDamageRoll(Element el) { return attack * Random.Range(0.9f, 1.1f); }

        public float DamageDealtMultiplier
        {
            get
            {
                float m = 1f;
                foreach (var b in buffs) m *= b.damageMult;
                return m * ExtraDamageMult();
            }
        }

        protected virtual float ExtraDamageMult() { return 1f; }

        public float SpeedMultiplier
        {
            get { float m = 1f; foreach (var b in buffs) m *= b.speedMult; return m; }
        }

        public float AttackSpeedMultiplier
        {
            get { float m = 1f; foreach (var b in buffs) m *= b.attackSpeedMult; return m; }
        }

        public float EffectiveArmor
        {
            get { float m = 1f; foreach (var b in buffs) m *= b.armorMult; return armor * m; }
        }

        public virtual float DamageTakenMultiplier
        {
            get { float m = 1f; foreach (var b in buffs) m *= b.damageTakenMult; return m; }
        }

        public virtual void OnDealtDamage(Unit target, float dealt, bool backstab)
        {
            if (vampiric > 0) Heal(dealt * vampiric, false);
        }

        // ---------- Hostility ----------

        public virtual bool IsHostileTo(Unit o)
        {
            if (o == null || o == this || o.isDead) return false;
            if (team == Team.Neutral || o.team == Team.Neutral) return false;
            if (team != o.team) return true;
            if (team == Team.Players)
            {
                if (!ZoneController.PvPAllowed) return false;
                if (partyId != 0 && partyId == o.partyId) return false; // party friendly-fire protection
                if (faction == Faction.None || o.faction == Faction.None || faction == o.faction) return false;
                return pvpFlagged && o.pvpFlagged;
            }
            return false;
        }

        // ---------- Damage ----------

        public virtual float TakeDamage(DamageInfo d)
        {
            if (isDead) return 0f;
            if (invulnerable)
            {
                EventBus.ShowNumber(Center + Vector2.up * 0.6f, "IMMUNE", Pal.Shield, false);
                return 0f;
            }
            if (iframes > 0f && !d.isDot)
            {
                EventBus.ShowNumber(Center + Vector2.up * 0.6f, "Dodged", Pal.Azure, false);
                return 0f;
            }
            float amount = d.amount;
            int attLevel = d.source != null ? d.source.level : level;
            if (!d.trueDamage)
            {
                float mit = d.element == Element.Fire
                    ? CombatMath.Mitigation(fireResist + EffectiveArmor * 0.35f, attLevel)
                    : CombatMath.Mitigation(EffectiveArmor, attLevel);
                amount *= (1f - mit);
            }
            if (d.source != null && d.source.team == Team.Players && team == Team.Players)
                amount *= CombatMath.PvPDampening; // γPvP = 0.60
            amount *= DamageTakenMultiplier;
            amount = ModifyIncoming(d, amount);
            if (amount <= 0f) return 0f;

            float absorbed = 0f;
            if (shield > 0f)
            {
                absorbed = Mathf.Min(shield, amount);
                shield -= absorbed;
                amount -= absorbed;
            }
            hp -= amount;
            if (d.source != null)
            {
                lastAttacker = d.source;
                float prev;
                damageContributors.TryGetValue(d.source, out prev);
                damageContributors[d.source] = prev + amount + absorbed;
            }
            flash = 1f;
            Color numColor = team == Team.Players ? Pal.Red : (d.element == Element.Fire ? Pal.Ember : Color.white);
            if (d.crit) numColor = Pal.Gold;
            string txt = Mathf.CeilToInt(amount + absorbed).ToString() + (d.crit ? "!" : "");
            if (Game.I == null || Game.I.settings.damageNumbers || team == Team.Players)
                EventBus.ShowNumber(Center + Vector2.up * 0.5f + Random.insideUnitCircle * 0.25f, txt, absorbed > 0 && amount <= 0 ? Pal.Shield : numColor, d.crit);
            if (d.knockback > 0f) ApplyKnockback(d.origin, d.knockback);
            if (onDamaged != null) onDamaged(d, amount + absorbed);
            AfterDamaged(d, amount + absorbed);
            if (hp <= 0f)
            {
                hp = 0f;
                Die(d.source);
            }
            return amount + absorbed;
        }

        /// <summary>Directional shields (Iron-Bound Sentinel) can intercept projectiles.</summary>
        public virtual bool TryBlockProjectile(Projectile p) { return false; }

        protected virtual float ModifyIncoming(DamageInfo d, float amount) { return amount; }
        protected virtual void AfterDamaged(DamageInfo d, float total) { }

        public void Heal(float amount, bool show = true)
        {
            if (isDead || amount <= 0f) return;
            float before = hp;
            hp = Mathf.Min(maxHP, hp + amount);
            if (show && hp - before >= 1f)
                EventBus.ShowNumber(Center + Vector2.up * 0.6f, "+" + Mathf.RoundToInt(hp - before), Pal.Heal, false);
        }

        public void AddShield(float amount, float duration)
        {
            shield = Mathf.Max(shield, amount);
            shieldTime = duration;
        }

        public void ApplyKnockback(Vector2 sourcePos, float impulse)
        {
            if (immovable || rb == null || isDead) return;
            Vector2 v = CombatMath.KnockbackVelocity(impulse, mass, tenacity, Pos, sourcePos);
            if (v.sqrMagnitude < 0.01f) return;
            rb.linearVelocity = v;
            knockLock = 0.2f;
        }

        public void AddIgnite(Unit source, float dps, float duration, int maxStacks = 10)
        {
            if (isDead) return;
            if (ignites.Count >= maxStacks)
            {
                // refresh the oldest stack
                ignites[0].time = duration;
                ignites[0].dps = Mathf.Max(ignites[0].dps, dps);
                return;
            }
            ignites.Add(new IgniteStack { source = source, dps = dps, time = duration });
        }

        public Buff AddBuff(string id, string label, float duration)
        {
            foreach (var b in buffs) if (b.id == id) { b.time = Mathf.Max(b.time, duration); return b; }
            var nb = new Buff { id = id, label = label, time = duration };
            buffs.Add(nb);
            return nb;
        }

        public bool HasBuff(string id)
        {
            foreach (var b in buffs) if (b.id == id) return true;
            return false;
        }

        public virtual void Die(Unit killer)
        {
            if (isDead) return;
            isDead = true;
            desiredVelocity = Vector2.zero;
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (col != null) col.enabled = false;
            ignites.Clear();
            if (EventBus.UnitDied != null) EventBus.UnitDied(this, killer);
            if (onDeath != null) onDeath(killer);
            OnDied(killer);
        }

        protected virtual void OnDied(Unit killer)
        {
            if (body != null)
            {
                body.color = new Color(0.4f, 0.4f, 0.4f, 0.8f);
                body.transform.localRotation = Quaternion.Euler(0, 0, 90);
            }
            Destroy(gameObject, 0.8f);
        }

        public virtual void Revive(float hpFrac)
        {
            isDead = false;
            hp = maxHP * hpFrac;
            shield = 0;
            if (col != null) col.enabled = true;
            if (body != null)
            {
                body.transform.localRotation = Quaternion.identity;
            }
        }

        // ---------- Movement / update ----------

        public void Face(Vector2 dir)
        {
            if (dir.sqrMagnitude < 0.0001f) return;
            facing = dir.normalized;
            if (body != null && Mathf.Abs(dir.x) > 0.05f) body.flipX = dir.x < 0;
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (iframes > 0) iframes -= dt;
            if (knockLock > 0) knockLock -= dt;
            if (shieldTime > 0) { shieldTime -= dt; if (shieldTime <= 0) shield = 0; }

            for (int i = buffs.Count - 1; i >= 0; i--)
            {
                buffs[i].time -= dt;
                if (buffs[i].time <= 0) buffs.RemoveAt(i);
            }

            if (!isDead && ignites.Count > 0)
            {
                igniteTick -= dt;
                if (igniteTick <= 0f)
                {
                    igniteTick = 0.5f;
                    float total = 0f;
                    Unit src = null;
                    for (int i = ignites.Count - 1; i >= 0; i--)
                    {
                        ignites[i].time -= 0.5f;
                        total += ignites[i].dps * 0.5f;
                        src = ignites[i].source;
                        if (ignites[i].time <= 0) ignites.RemoveAt(i);
                    }
                    if (total > 0f) Combat.Raw(src, this, total, Element.Fire, 0f, Pos, true);
                }
            }

            UpdateVisuals(dt);
        }

        protected virtual void UpdateVisuals(float dt)
        {
            if (body == null) return;
            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - dt * 8f);
                if (mpb == null) mpb = new MaterialPropertyBlock();
                body.GetPropertyBlock(mpb);
                mpb.SetFloat("_FlashAmount", flash);
                body.SetPropertyBlock(mpb);
                // color-based hit flash (works with any sprite shader)
                if (!isDead) body.color = Color.Lerp(bodyTint, new Color(1f, 0.25f, 0.25f), flash);
                flashing = true;
            }
            else if (flashing && !isDead)
            {
                flashing = false;
                body.color = bodyTint;
            }
            if (isDead) return;
            bool moving = Velocity.sqrMagnitude > 0.3f;
            if (anim != null) anim.Play(moving ? "run" : "idle");
            if (ignites.Count > 0 && Random.value < dt * 6f)
            {
                var s = Util.Spawn("ember", Center + Random.insideUnitCircle * 0.3f);
                var sr = Util.AddSprite(s, Art.Spark, 5000);
                sr.color = Pal.Ember;
                s.transform.localScale = Vector3.one * 0.6f;
                var f = s.AddComponent<FadeAndDie>();
                f.life = 0.5f; f.drift = new Vector3(0, 1.2f, 0);
            }
            float squash = 1f + (moving ? Mathf.Sin(Time.time * 18f) * 0.03f : 0f);
            body.transform.localScale = new Vector3(bodyBaseScale, bodyBaseScale * squash, 1);
        }

        protected virtual void FixedUpdate()
        {
            if (rb == null) return;
            if (isDead) { rb.linearVelocity = Vector2.zero; return; }
            if (knockLock > 0f) return; // let damping decay the impulse
            if (desiredVelocity.sqrMagnitude > 0.0001f)
            {
                Vector2 target = desiredVelocity * SpeedMultiplier;
                Vector2 v = Vector2.MoveTowards(rb.linearVelocity, target, accel * Time.fixedDeltaTime);
                // Pre-compensate linear damping so the clamped maximum speed is reached exactly.
                rb.linearVelocity = v * (1f + LinearDamping * Time.fixedDeltaTime);
            }
        }

        public float DistanceTo(Unit u) { return Vector2.Distance(Pos, u.Pos); }

        public static Unit NearestHostile(Unit from, float range, bool requireLoS = false)
        {
            Unit best = null;
            float bd = range;
            foreach (var u in All)
            {
                if (u == null || u.isDead || !from.IsHostileTo(u)) continue;
                float d = Vector2.Distance(from.Pos, u.Pos);
                if (d >= bd) continue;
                if (requireLoS && !CombatQuery.HasLoS(from.Center, u.Center)) continue;
                bd = d; best = u;
            }
            return best;
        }
    }
}
