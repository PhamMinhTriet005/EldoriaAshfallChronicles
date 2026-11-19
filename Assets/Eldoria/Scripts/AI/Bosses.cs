using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// Tier 4 boss base: phase-driven state machine Idle → Aggro/Chase → Telegraphed Skill Selector (weighted utility)
    /// → Enrage (HP &lt; 50%) → Staggered (Poise = 100%: 4.0 s, +30% damage taken, interrupts channels).
    /// </summary>
    public abstract class BossBase : EnemyUnit
    {
        public float poise;            // 0..100
        public int phase = 1;
        public bool staggered;
        public string phaseLabel = "Phase 1";
        protected float staggerTimer;
        protected float poiseDecayDelay;
        protected int skillToken;      // incremented to cancel pending telegraphs on stagger
        protected float skillLock;     // time remaining in current skill
        protected HState sIdle, sChase, sSkill, sStagger, sEnrage;

        public override float DamageTakenMultiplier
        {
            get { return base.DamageTakenMultiplier * (staggered ? 1.30f : 1f); }
        }

        protected override void OnInit()
        {
            showName = false;
            immovable = true;
            activationRange = 10f;
            aggroRange = 40f;
            sIdle = new HState("Idle") { tick = dt => Stop() };
            sChase = new HState("Aggro/Chase") { tick = ChaseTick };
            sSkill = new HState("Telegraphed Skill") { tick = dt => { Stop(); skillLock -= dt; if (skillLock <= 0f) fsm.Change(sChase); } };
            sStagger = new HState("Staggered")
            {
                enter = () =>
                {
                    staggered = true; staggerTimer = 4f; skillToken++;
                    Stop();
                    if (Game.I != null) Game.I.audio.Play("sfx_poise_break", 1f, SfxBus.BossAlert);
                    EventBus.ShowToast(displayName + " is STAGGERED! (+30% damage taken)", Pal.Gold);
                    CameraRig.Shake(0.3f, 0.25f);
                    Fx.RingPulse(Pos, 3f, Pal.Gold, 0.5f);
                },
                exit = () => { staggered = false; poise = 0f; },
                tick = dt => { Stop(); staggerTimer -= dt; if (body != null) body.color = Color.Lerp(def.tint, Pal.Shield, 0.4f); if (staggerTimer <= 0f) { if (body != null) body.color = def.tint; fsm.Change(sChase); } }
            };
            sEnrage = new HState("Enrage") { enter = OnEnrage, tick = dt => { Stop(); if (fsm.timeInState > 1.4f) fsm.Change(sChase); } };
            fsm.Change(sIdle);
            BossInit();
        }

        protected abstract void BossInit();
        protected abstract bool SelectSkill();
        protected virtual void OnEnrage() { }
        protected virtual float EnrageThreshold { get { return 0.5f; } }

        protected override void OnActivated()
        {
            fsm.Change(sChase);
            if (Game.I != null) { Game.I.audio.PlayMusic("bgm_boss"); Game.I.audio.Play("vo_fight", 0.8f); }
            if (ZoneController.Current != null) ZoneController.Current.OnBossActivated(this);
        }

        void ChaseTick(float dt)
        {
            if (target == null) { Stop(); return; }
            if (attackCd <= 0f && SelectSkill()) { fsm.Change(sSkill); return; }
            if (DistToTarget > 2.2f) MoveTowards(target.Pos, phase >= 2 ? 1.2f : 1f, dt, 0.2f); else Stop();
        }

        protected override void Think(float dt)
        {
            if (poiseDecayDelay > 0) poiseDecayDelay -= dt;
            else if (!staggered) poise = Mathf.Max(0f, poise - 4f * dt);
            if (phase == 1 && HPFrac < EnrageThreshold && fsm.current != sStagger)
            {
                phase = 2;
                phaseLabel = "Phase 2 (Enraged)";
                skillToken++;
                fsm.Change(sEnrage);
            }
            fsm.Tick(dt);
        }

        protected override void AfterDamaged(DamageInfo d, float total)
        {
            if (staggered || d.isDot) return;
            poise = Mathf.Min(100f, poise + d.poise * 0.35f);
            poiseDecayDelay = 2.5f;
            if (poise >= 100f) fsm.Change(sStagger);
        }

        /// <summary>Begin a skill: locks the boss for 'lock' seconds; returns a token so telegraphs can check they weren't interrupted.</summary>
        protected int BeginSkill(float lockTime, float cooldown)
        {
            skillLock = lockTime;
            attackCd = cooldown * (phase >= 2 ? 0.75f : 1f);
            return skillToken;
        }

        protected bool StillValid(int token) { return !isDead && token == skillToken && !staggered; }

        protected void HitPlayersInCircle(Vector2 c, float r, float mult, float knock)
        {
            foreach (var u in CombatQuery.Circle(this, c, r, true)) Combat.Hit(this, u, mult, Element.Physical, knock, 0, c);
        }

        protected Unit RandomHostile(float range)
        {
            var list = new List<Unit>();
            foreach (var u in Unit.All) if (u != null && !u.isDead && IsHostileTo(u) && Vector2.Distance(u.Pos, Pos) < range) list.Add(u);
            return list.Count > 0 ? list[Random.Range(0, list.Count)] : null;
        }

        protected override void OnDied(Unit killer)
        {
            skillToken++;
            if (Game.I != null) { Game.I.audio.Play("vo_victory", 0.8f); Game.I.audio.Play("sfx_victory", 0.8f); }
            Fx.Explosion(Pos, 3f, Pal.Ember);
            CameraRig.Shake(0.5f, 0.3f);
            base.OnDied(killer);
        }
    }

    // =====================================================================
    //  Warden Malakor — Forgotten Crypt dungeon boss
    // =====================================================================

    public class BossMalakor : BossBase
    {
        float summonCd;
        SpriteRenderer mace;

        protected override void BossInit()
        {
            displayName = "Warden Malakor";
            mace = Util.AddChildSprite(visualRoot, "Mace", Art.Get("weapon_mace"), new Vector3(0.9f, 1.4f, 0));
            if (mace != null) { mace.transform.localScale = Vector3.one * 2f; sorter.Add(mace, 1); }
        }

        protected override bool SelectSkill()
        {
            if (target == null) return false;
            float d = DistToTarget;
            // Weighted utility selector
            var options = new List<KeyValuePair<System.Action, float>>();
            options.Add(new KeyValuePair<System.Action, float>(MaceSlam, 3f));
            options.Add(new KeyValuePair<System.Action, float>(Cleave, d < 3.5f ? 5f : 0.5f));
            options.Add(new KeyValuePair<System.Action, float>(LeapSmash, d > 5f ? 5f : 1f));
            if (phase >= 2)
            {
                options.Add(new KeyValuePair<System.Action, float>(FireRings, 4f));
                int priests = 0;
                foreach (var u in Unit.All) if (u is AshPriest && !u.isDead) priests++;
                if (summonCd <= 0f && priests < 2) options.Add(new KeyValuePair<System.Action, float>(SummonPriests, 6f));
            }
            float total = 0f;
            foreach (var o in options) total += o.Value;
            float r = Random.value * total;
            foreach (var o in options)
            {
                r -= o.Value;
                if (r <= 0f) { o.Key(); return true; }
            }
            options[0].Key();
            return true;
        }

        protected override void Update()
        {
            base.Update();
            if (summonCd > 0) summonCd -= Time.deltaTime;
            if (mace != null && target != null)
                mace.transform.localPosition = new Vector3((target.Pos.x < Pos.x ? -0.9f : 0.9f), 1.4f, 0);
        }

        void MaceSlam()
        {
            int tok = BeginSkill(1.3f, 1.6f);
            Vector2 at = target.Pos;
            Telegraph.Circle(at, 2.2f, 1.0f, () =>
            {
                if (!StillValid(tok)) return;
                Fx.Explosion(at, 2.2f, Pal.Red);
                CameraRig.Shake(0.25f, 0.2f);
                if (Game.I != null) Game.I.audio.Play("sfx_slam", 1f);
                HitPlayersInCircle(at, 2.2f, 1.4f, 8f);
            }, true);
        }

        void Cleave()
        {
            int tok = BeginSkill(1.2f, 1.4f);
            Vector2 dir = (target.Pos - Pos).normalized;
            Telegraph.Cone(Pos, dir, 3.6f, 120f, 0.9f, () =>
            {
                if (!StillValid(tok)) return;
                Fx.Slash(Pos, dir, 3.6f, 120f, Pal.Red);
                if (Game.I != null) Game.I.audio.Play("sfx_heavy_hit", 1f);
                foreach (var u in CombatQuery.Cone(this, Pos, dir, 3.6f, 120f, true))
                    Combat.Hit(this, u, 1.2f, Element.Physical, 9f, 0, Pos);
            }, true);
        }

        void LeapSmash()
        {
            int tok = BeginSkill(1.6f, 2.2f);
            Vector2 at = target.Pos;
            Telegraph.Circle(at, 2.8f, 1.3f, () =>
            {
                if (!StillValid(tok)) return;
                if (rb != null) rb.position = at;
                transform.position = at;
                Fx.Explosion(at, 2.8f, Pal.Ember);
                CameraRig.Shake(0.35f, 0.3f);
                if (Game.I != null) Game.I.audio.Play("sfx_slam", 1f);
                HitPlayersInCircle(at, 2.8f, 1.6f, 11f);
            }, true);
        }

        void FireRings()
        {
            int tok = BeginSkill(2.4f, 3.2f);
            float dmg = attack * 0.9f;
            Telegraph.Circle(Pos, 1.8f, 0.8f, () =>
            {
                if (!StillValid(tok)) return;
                if (Game.I != null) Game.I.audio.Play("sfx_explosion", 0.9f);
                for (int i = 0; i < 3; i++)
                {
                    var go = Util.Spawn("RingDelay", Pos);
                    var d = go.AddComponent<DelayedAction>();
                    d.delay = i * 0.7f;
                    Vector2 c = Pos;
                    d.action = () => { if (!isDead) FireRing.Create(this, c, dmg, 3.4f, 13f); };
                }
            }, true);
        }

        void SummonPriests()
        {
            BeginSkill(1.2f, 1.5f);
            summonCd = 25f;
            if (Game.I != null) Game.I.audio.Play("sfx_boss_roar", 1f, SfxBus.BossAlert);
            EventBus.ShowToast("Warden Malakor summons Ash-Priests!", Pal.Red);
            var sq = new Squad();
            for (int i = 0; i < 2; i++)
            {
                Vector2 p = Pos + Util.Rotate(Vector2.right, i * 180f + Random.Range(-30f, 30f)) * 4f;
                if (ZoneController.Current != null && !ZoneController.Current.level.WalkableWorld(p)) p = Pos + Random.insideUnitCircle * 1.5f;
                var e = EnemyUnit.Spawn(EnemyKind.AshPriest, p, zoneLevel, 1, false);
                sq.Add(e);
                e.Activate();
                Fx.RingPulse(p, 1.5f, Pal.Moss);
            }
        }

        protected override void OnEnrage()
        {
            if (Game.I != null) Game.I.audio.Play("sfx_boss_roar", 1f, SfxBus.BossAlert);
            EventBus.ShowToast("Warden Malakor is ENRAGED! Fire rings incoming — dodge through them!", Pal.Red);
            CameraRig.Shake(0.5f, 0.25f);
            Fx.RingPulse(Pos, 5f, Pal.Red, 0.6f);
            var b = AddBuff("enrage", "Enraged", 99999f);
            b.damageMult = 1.15f; b.speedMult = 1.2f;
            SummonPriests();
        }
    }

    // =====================================================================
    //  Ignis-Vahl — Contested Frontier World Boss
    // =====================================================================

    public class BossIgnisVahl : BossBase
    {
        public bool shieldPhase;
        readonly List<EmberPillar> pillars = new List<EmberPillar>();
        bool did66, did33;
        SpriteRenderer shieldBubble;

        protected override float EnrageThreshold { get { return 0.5f; } }

        protected override void BossInit()
        {
            displayName = "Ignis-Vahl";
            Fx.AttachGlow(visualRoot, Pal.Ember, 7f, new Vector3(0, 1.5f, 0));
            shieldBubble = Util.AddChildSprite(visualRoot, "ShieldBubble", Art.Circle, new Vector3(0, 1.4f, 0), 0, true);
            shieldBubble.color = Pal.Azure.WithA(0.3f);
            shieldBubble.transform.localScale = Vector3.one * 5f;
            shieldBubble.enabled = false;
            activationRange = 9f;
        }

        protected override void Think(float dt)
        {
            if (!shieldPhase)
            {
                if (!did66 && HPFrac < 0.66f) { did66 = true; StartShieldPhase(); }
                else if (!did33 && HPFrac < 0.33f) { did33 = true; StartShieldPhase(); }
            }
            if (shieldPhase)
            {
                pillars.RemoveAll(p => p == null || p.isDead);
                if (pillars.Count == 0) EndShieldPhase();
            }
            base.Think(dt);
        }

        void StartShieldPhase()
        {
            shieldPhase = true;
            invulnerable = true;
            phaseLabel = "Ember Pillar Shield";
            skillToken++;
            if (shieldBubble != null) shieldBubble.enabled = true;
            EventBus.ShowToast("Ignis-Vahl raises an Ember Shield! Destroy the 4 Ember Pillars!", Pal.Ember);
            if (Game.I != null) Game.I.audio.Play("sfx_boss_roar", 1f, SfxBus.BossAlert);
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = Pos + Util.Rotate(Vector2.right, 45f + i * 90f) * 6f;
                var e = (EmberPillar)EnemyUnit.Spawn(EnemyKind.EmberPillar, p, zoneLevel, Mathf.Max(1, CurrentN()), false);
                pillars.Add(e);
                Fx.RingPulse(p, 1.5f, Pal.Ember);
            }
        }

        void EndShieldPhase()
        {
            shieldPhase = false;
            invulnerable = false;
            phaseLabel = phase >= 2 ? "Phase 2 (Enraged)" : "Phase 1";
            if (shieldBubble != null) shieldBubble.enabled = false;
            EventBus.ShowToast("The Ember Shield shatters!", Pal.Gold);
            poise = 100f;
            fsm.Change(sStagger);
        }

        int CurrentN() { return ZoneController.Current != null ? ZoneController.Current.ScalingN(Pos) : 1; }

        protected override bool SelectSkill()
        {
            if (target == null) return false;
            float d = DistToTarget;
            float r = Random.value * 10f;
            if (d < 4f && r < 4f) TailSweep();
            else if (r < 7f) MeteorShower();
            else FlameBreath();
            return true;
        }

        void MeteorShower()
        {
            int tok = BeginSkill(1.8f, 3f);
            if (Game.I != null) Game.I.audio.Play("sfx_boss_telegraph", 1f, SfxBus.BossAlert);
            var targets = new List<Unit>();
            foreach (var u in Unit.All) if (u != null && !u.isDead && IsHostileTo(u) && Vector2.Distance(u.Pos, Pos) < 16f) targets.Add(u);
            int count = 8;
            for (int i = 0; i < count; i++)
            {
                Vector2 at = targets.Count > 0 && i < targets.Count * 2
                    ? targets[i % targets.Count].Pos + Random.insideUnitCircle * 1.5f
                    : Pos + Random.insideUnitCircle * 9f;
                float delay = 1.2f + Random.Range(0f, 0.4f);
                Telegraph.Circle(at, 1.6f, delay, () =>
                {
                    if (!StillValid(tok)) return;
                    Fx.Explosion(at, 1.6f, Pal.Ember);
                    if (Game.I != null) Game.I.audio.Play("sfx_explosion", 0.5f);
                    foreach (var u in CombatQuery.Circle(this, at, 1.6f, false))
                    {
                        Combat.Hit(this, u, 1.0f, Element.Fire, 5f, 0, at);
                        u.AddIgnite(this, attack * 0.05f, 3f);
                    }
                }, i == 0);
            }
        }

        void TailSweep()
        {
            int tok = BeginSkill(1.4f, 2.2f);
            Telegraph.Circle(Pos, 4.2f, 1.0f, () =>
            {
                if (!StillValid(tok)) return;
                Fx.RingPulse(Pos, 4.2f, Pal.Red, 0.3f);
                CameraRig.Shake(0.3f, 0.25f);
                if (Game.I != null) Game.I.audio.Play("sfx_heavy_hit", 1f);
                HitPlayersInCircle(Pos, 4.2f, 1.2f, 14f); // tail knockback
            }, true);
        }

        void FlameBreath()
        {
            int tok = BeginSkill(1.6f, 2.6f);
            Vector2 dir = (target.Pos - Pos).normalized;
            Telegraph.Cone(Pos, dir, 8f, 55f, 1.1f, () =>
            {
                if (!StillValid(tok)) return;
                Fx.Slash(Pos, dir, 8f, 55f, Pal.Ember);
                if (Game.I != null) Game.I.audio.Play("sfx_fireball", 1f);
                foreach (var u in CombatQuery.Cone(this, Pos, dir, 8f, 55f, true))
                {
                    Combat.Hit(this, u, 1.3f, Element.Fire, 6f, 0, Pos);
                    u.AddIgnite(this, attack * 0.06f, 4f);
                }
            }, true);
        }

        protected override void OnEnrage()
        {
            EventBus.ShowToast("Ignis-Vahl erupts in fury!", Pal.Red);
            var b = AddBuff("enrage", "Enraged", 99999f);
            b.damageMult = 1.2f;
        }
    }
}
