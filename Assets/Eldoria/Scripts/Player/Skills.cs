using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>Base class for active skills (LMB / RMB / Q / E / R slots).</summary>
    public abstract class Skill
    {
        public string name = "Skill";
        public string desc = "";
        public string icon = "weapon_regular_sword";
        public Color iconTint = Color.white;
        public float cooldown = 1f;
        public float emberCost;
        public float cd;
        public bool isPrimary;
        public bool locked;
        public string lockReason = "";

        public float CooldownFrac(PlayerUnit p)
        {
            float total = isPrimary ? 1f / Mathf.Max(0.2f, p.AttackSpeed) : cooldown * p.cooldownMult;
            return total > 0 ? Mathf.Clamp01(cd / total) : 0f;
        }

        public void Tick(float dt) { if (cd > 0) cd -= dt; }

        public bool Ready(PlayerUnit p) { return !locked && cd <= 0f && p.ember >= emberCost; }

        public bool TryUse(PlayerUnit p)
        {
            if (locked)
            {
                EventBus.ShowToast(lockReason, Pal.TextDim);
                cd = 0.5f;
                return false;
            }
            if (cd > 0f) return false;
            if (p.ember < emberCost)
            {
                EventBus.ShowNumber(p.Center + Vector2.up, "Not enough Ember", Pal.Ember, false);
                cd = 0.25f;
                return false;
            }
            p.ember -= emberCost;
            cd = isPrimary ? 1f / Mathf.Max(0.2f, p.AttackSpeed) : cooldown * p.cooldownMult;
            Execute(p);
            return true;
        }

        protected abstract void Execute(PlayerUnit p);

        protected static void Sfx(string id, float v = 0.8f) { if (Game.I != null) Game.I.audio.Play(id, v); }
    }

    public class LockedHybrid : Skill
    {
        public LockedHybrid()
        {
            name = "Hybrid Slot"; desc = "Bind a secondary soul at the Soul Altar (Lv. 15) to unlock your Hybrid ability.";
            locked = true; lockReason = "Hybrid skill locked: Soul-Bind at Level 15 in the Sanctuary.";
            icon = "skull";
        }
        protected override void Execute(PlayerUnit p) { }
    }

    // =====================================================================
    //  ASH-WARDEN
    // =====================================================================

    public class WardenStrike : Skill
    {
        public WardenStrike() { name = "Ashen Strike"; desc = "Sweeping weapon swing in a 110° arc. Generates 5 Ember per hit."; isPrimary = true; icon = "weapon_knight_sword"; }
        protected override void Execute(PlayerUnit p)
        {
            p.SwingWeapon();
            Fx.Slash(p.Pos, p.aimDir, 1.7f, 110f, Color.white);
            Sfx("sfx_swing", 0.5f);
            int hits = 0;
            foreach (var u in CombatQuery.Cone(p, p.Pos, p.aimDir, 1.7f, 110f))
            {
                Combat.Hit(p, u, 1.0f, Element.Physical, 2.5f, 8f, p.Pos);
                hits++;
            }
            if (hits > 0) { p.GainEmber(5f * hits); Sfx("sfx_cleave_hit", 0.6f); }
        }
    }

    public class AshSlam : Skill
    {
        public AshSlam() { name = "Ash Slam"; desc = "Slam the ground (2.2m AoE, 220% dmg, knockback). Ash Barrier: gain a shield equal to 15% Max HP."; emberCost = 40; cooldown = 0.8f; icon = "weapon_big_hammer"; }
        protected override void Execute(PlayerUnit p)
        {
            Vector2 c = p.Pos + p.aimDir * 0.9f;
            p.SwingWeapon();
            Fx.Explosion(c, 2.2f, Pal.AshesOrder);
            Fx.RingPulse(c, 2.2f, Pal.Gold);
            Sfx("sfx_slam", 1f);
            CameraRig.Shake(0.2f, 0.18f);
            foreach (var u in CombatQuery.Circle(p, c, 2.2f, true))
                Combat.Hit(p, u, 2.2f, Element.Physical, 7f, 30f, c);
            p.AddShield(p.maxHP * (0.15f + p.barrierBonus), 6f);
            Sfx("sfx_shield", 0.6f);
            CameraRig.HitStop(0.05f);
        }
    }

    public class ShieldCharge : Skill
    {
        public ShieldCharge() { name = "Shield Charge"; desc = "Charge 5m forward, damaging (120%) and knocking back enemies in your path."; cooldown = 7f; icon = "weapon_mace"; }
        protected override void Execute(PlayerUnit p)
        {
            Vector2 start = p.Pos;
            var hitSet = new HashSet<Unit>();
            Sfx("sfx_dodge", 1f);
            p.StartDash(p.aimDir, 5f, 0.28f, 0.1f, () =>
            {
                foreach (var u in CombatQuery.Circle(p, p.Pos, 1.1f, false))
                {
                    if (hitSet.Contains(u)) continue;
                    hitSet.Add(u);
                    Combat.Hit(p, u, 1.2f, Element.Physical, 8f, 25f, p.Pos - p.aimDir);
                    Sfx("sfx_heavy_hit", 0.7f);
                }
            });
        }
    }

    public class WarCry : Skill
    {
        public WarCry() { name = "War Cry"; desc = "Taunt enemies within 6m and gain +40% Armor and +15% damage for 6s."; cooldown = 14f; icon = "weapon_axe"; }
        protected override void Execute(PlayerUnit p)
        {
            Fx.RingPulse(p.Pos, 6f, Pal.Gold, 0.45f);
            Sfx("sfx_boss_roar", 0.6f);
            var b = p.AddBuff("warcry", "War Cry", 6f);
            b.armorMult = 1.4f; b.damageMult = 1.15f; b.color = Pal.Gold;
            foreach (var u in CombatQuery.Circle(p, p.Pos, 6f, false))
            {
                var e = u as EnemyUnit;
                if (e != null) e.Taunt(p, 4f);
            }
        }
    }

    // =====================================================================
    //  FLAME-WEAVER
    // =====================================================================

    public class Firebolt : Skill
    {
        public Firebolt() { name = "Firebolt"; desc = "Hurl a bolt of ember (90% dmg) that applies an Ignite stack. Generates 5 Ember per hit."; isPrimary = true; icon = "weapon_red_magic_staff"; }
        protected override void Execute(PlayerUnit p)
        {
            p.SwingWeapon();
            Sfx("sfx_ember_cast", 0.45f);
            var pr = Projectile.Fire(p, p.CastOrigin, p.aimDir, 13f, Art.SoftCircle, Pal.Ember, 0.45f, true);
            pr.skillMult = 0.9f;
            pr.element = Element.Fire;
            pr.igniteDps = p.IgniteStackDps;
            pr.life = 0.9f;
            pr.hitSfx = "sfx_ignite";
            pr.onHit = (proj, u) => p.GainEmber(5f);
        }
    }

    public class Fireball : Skill
    {
        public Fireball() { name = "Fireball"; desc = "A heavy fireball that explodes for 240% damage in a 2m radius (line-of-sight checked)."; emberCost = 35; cooldown = 0.6f; icon = "flask_big_red"; }
        protected override void Execute(PlayerUnit p)
        {
            p.SwingWeapon();
            Sfx("sfx_fireball", 0.9f);
            var pr = Projectile.Fire(p, p.CastOrigin, p.aimDir, 10f, Art.SoftCircle, Pal.Ember, 0.9f, true);
            pr.skillMult = 2.4f;
            pr.element = Element.Fire;
            pr.explodeRadius = 2f;
            pr.knockback = 4f;
            pr.poise = 35f;
            pr.igniteDps = p.IgniteStackDps;
            pr.life = 1.4f;
            pr.splitOnImpact = p.HasUnique("eternal_pyre");
        }
    }

    public class FlameNova : Skill
    {
        public FlameNova() { name = "Flame Nova"; desc = "Erupt in a 3m ring of fire (150% dmg) that knocks enemies away."; cooldown = 8f; icon = "flask_big_yellow"; }
        protected override void Execute(PlayerUnit p)
        {
            Fx.RingPulse(p.Pos, 3f, Pal.Ember, 0.3f);
            Fx.Glow(p.Pos, Pal.Ember, 6f, 0.4f);
            Sfx("sfx_explosion", 0.9f);
            CameraRig.Shake(0.15f, 0.12f);
            foreach (var u in CombatQuery.Circle(p, p.Pos, 3f, true))
            {
                Combat.Hit(p, u, 1.5f, Element.Fire, 8f, 20f, p.Pos);
                u.AddIgnite(p, p.IgniteStackDps, 4f);
            }
        }
    }

    public class RicochetEmber : Skill
    {
        public RicochetEmber() { name = "Ricochet Ember"; desc = "A bouncing ember that ricochets off walls 3 times and pierces 2 enemies (130% dmg)."; cooldown = 5f; icon = "flask_big_blue"; }
        protected override void Execute(PlayerUnit p)
        {
            Sfx("sfx_ember_cast", 0.8f);
            var pr = Projectile.Fire(p, p.CastOrigin, p.aimDir, 12f, Art.SoftCircle, Pal.Azure, 0.6f, true);
            pr.skillMult = 1.3f;
            pr.element = Element.Fire;
            pr.ricochet = 3;
            pr.pierce = 2;
            pr.life = 2.6f;
            pr.igniteDps = p.IgniteStackDps;
        }
    }

    // =====================================================================
    //  HELLBLADE (Hybrid: Warden + Weaver)
    // =====================================================================

    public class MoltenCleave : Skill
    {
        public MoltenCleave() { name = "Molten Cleave"; desc = "Fiery cleave (110%) that releases a piercing shockwave (50%) and ignites. Generates 5 Ember per hit."; isPrimary = true; icon = "weapon_lavish_sword"; }
        protected override void Execute(PlayerUnit p)
        {
            p.SwingWeapon();
            Fx.Slash(p.Pos, p.aimDir, 1.9f, 120f, Pal.Ember);
            Sfx("sfx_swing", 0.5f);
            int hits = 0;
            bool pull = p.HasUnique("cleave_pull");
            foreach (var u in CombatQuery.Cone(p, p.Pos, p.aimDir, 1.9f, 120f))
            {
                Combat.Hit(p, u, 1.1f, Element.Fire, pull ? 0f : 2f, 10f, p.Pos);
                u.AddIgnite(p, p.IgniteStackDps, 4f);
                hits++;
            }
            if (pull)
            {
                foreach (var u in CombatQuery.Circle(p, p.Pos, 4.5f, true))
                    u.ApplyKnockback(u.Pos + (u.Pos - p.Pos), 3.5f); // pulls inward
            }
            if (hits > 0) { p.GainEmber(5f * hits); Sfx("sfx_cleave_hit", 0.6f); }
            // Signature: fiery AoE shockwave
            var w = Projectile.Fire(p, p.CastOrigin, p.aimDir, 11f, Art.Cone(70f), Pal.Ember, 0.9f, true);
            w.skillMult = 0.5f; w.element = Element.Fire; w.pierce = 99; w.life = 0.35f; w.radius = 0.45f; w.hitSfx = "sfx_ignite";
        }
    }

    public class InfernalSlam : Skill
    {
        public InfernalSlam() { name = "Infernal Slam"; desc = "Massive burning slam (2.6m, 260% dmg, ignite). Grants an Ash Barrier of 10% Max HP."; emberCost = 40; cooldown = 0.8f; icon = "weapon_big_hammer"; }
        protected override void Execute(PlayerUnit p)
        {
            Vector2 c = p.Pos + p.aimDir * 1f;
            p.SwingWeapon();
            Fx.Explosion(c, 2.6f, Pal.Ember);
            Sfx("sfx_slam", 1f);
            CameraRig.Shake(0.25f, 0.2f);
            CameraRig.HitStop(0.05f);
            foreach (var u in CombatQuery.Circle(p, c, 2.6f, true))
            {
                Combat.Hit(p, u, 2.6f, Element.Fire, 7f, 35f, c);
                u.AddIgnite(p, p.IgniteStackDps, 4f);
            }
            p.AddShield(p.maxHP * (0.10f + p.barrierBonus), 6f);
        }
    }

    public class BlazingDash : Skill
    {
        public BlazingDash() { name = "Blazing Dash"; desc = "Dash 5m leaving a trail of fire that burns enemies for 2.5s."; cooldown = 6f; icon = "weapon_spear"; }
        protected override void Execute(PlayerUnit p)
        {
            Sfx("sfx_dodge", 1f);
            float acc = 0f;
            Vector2 last = p.Pos;
            p.StartDash(p.aimDir, 5f, 0.25f, 0.15f, () =>
            {
                acc += Vector2.Distance(last, p.Pos);
                last = p.Pos;
                if (acc > 0.9f)
                {
                    acc = 0f;
                    var h = HazardZone.Create(p, p.Pos, 0.8f, 2.5f, 0f, Pal.Ember, Team.Monsters);
                    h.useOwnerFormula = true; h.skillMult = 0.35f; h.affects = Team.Monsters;
                }
            });
        }
    }

    public class EmberBolts : Skill
    {
        public EmberBolts() { name = "Ember Bolts"; desc = "Fire 3 piercing ember bolts in a spread (90% dmg each)."; cooldown = 5f; icon = "flask_big_red"; }
        protected override void Execute(PlayerUnit p)
        {
            Sfx("sfx_ember_cast", 0.9f);
            for (int i = -1; i <= 1; i++)
            {
                var d = Util.Rotate(p.aimDir, i * 14f);
                var pr = Projectile.Fire(p, p.CastOrigin, d, 14f, Art.SoftCircle, Pal.Ember, 0.5f, true);
                pr.skillMult = 0.9f; pr.element = Element.Fire; pr.pierce = 3; pr.life = 0.8f; pr.igniteDps = p.IgniteStackDps;
            }
        }
    }

    public class HellfireEruption : Skill
    {
        public HellfireEruption() { name = "Hellfire Eruption"; desc = "HYBRID: 5 eruptions burst along the aim line (180% dmg each, knockback)."; cooldown = 12f; emberCost = 30; icon = "skull"; iconTint = Pal.Ember; }
        protected override void Execute(PlayerUnit p)
        {
            Vector2 dir = p.aimDir;
            Vector2 start = p.Pos;
            Sfx("sfx_boss_roar", 0.5f);
            for (int i = 0; i < 5; i++)
            {
                Vector2 at = start + dir * (1.5f + i * 1.4f);
                if (!CombatQuery.HasLoS(start + Vector2.up * 0.2f, at)) break;
                float delay = 0.08f + i * 0.12f;
                var t = Telegraph.Circle(at, 1.3f, delay, null);
                t.onFire = () =>
                {
                    Fx.Explosion(at, 1.4f, Pal.Ember);
                    Sfx("sfx_explosion", 0.6f);
                    CameraRig.Shake(0.1f, 0.1f);
                    if (p == null) return;
                    foreach (var u in CombatQuery.Circle(p, at, 1.5f, true))
                    {
                        Combat.Hit(p, u, 1.8f, Element.Fire, 6f, 30f, at);
                        u.AddIgnite(p, p.IgniteStackDps, 4f);
                    }
                };
            }
        }
    }
}
