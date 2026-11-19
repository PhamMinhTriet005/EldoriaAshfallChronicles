using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// Physical projectile with swept (continuous) collision against walls and units.
    /// Behaviours: single-target, pierce (counter decremented per unit), ricochet via specular reflection (Eq. 2.2),
    /// optional AoE explosion with Line-of-Sight and split-on-impact (Staff of the Eternal Pyre).
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        public static readonly List<Projectile> All = new List<Projectile>();

        public Unit owner;
        public Vector2 velocity;
        public float radius = 0.15f;
        public float life = 2f;
        public int pierce;
        public int ricochet;
        public float skillMult = 1f;
        public Element element = Element.Physical;
        public float knockback;
        public float poise;
        public float igniteDps;
        public float explodeRadius;
        public float explodeMult = 1f;
        public bool splitOnImpact;
        public float rawDamage = -1f;   // if >= 0, uses flat damage (monsters) instead of attacker formula
        public string hitSfx = "sfx_cleave_hit";
        public System.Action<Projectile, Unit> onHit;

        readonly HashSet<Unit> hitUnits = new HashSet<Unit>();
        SpriteRenderer sr;
        bool dead;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public static Projectile Fire(Unit owner, Vector2 pos, Vector2 dir, float speed, Sprite sprite, Color color, float scale, bool glow)
        {
            var go = Util.Spawn("Projectile", pos);
            var p = go.AddComponent<Projectile>();
            p.owner = owner;
            p.velocity = dir.normalized * speed;
            p.sr = Util.AddSprite(go, sprite, 6000);
            p.sr.color = color;
            go.transform.localScale = Vector3.one * scale;
            go.transform.rotation = Quaternion.Euler(0, 0, Util.Angle(dir));
            if (glow)
            {
                var g = Util.AddChildSprite(go.transform, "Glow", Art.SoftCircle, Vector3.zero, 5999, true);
                g.color = color.WithA(0.55f);
                g.transform.localScale = Vector3.one * 2.2f;
            }
            if (owner != null && owner.team == Team.Players && !owner.isPlayerControlled && Game.I != null)
            {
                // Ally spell opacity slider (GDD 6.6) keeps boss telegraphs readable.
                float op = Game.I.settings.allySpellOpacity;
                p.sr.color = color.WithA(color.a * op);
            }
            return p;
        }

        void Update()
        {
            if (dead) return;
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Expire(transform.position, false); return; }

            Vector2 pos = transform.position;
            Vector2 step = velocity * dt;
            float dist = step.magnitude;
            Vector2 dir = dist > 0 ? step / dist : Vector2.right;

            // --- units along the swept segment ---
            Vector2 end = pos + step;
            var wallHit = Physics2D.CircleCast(pos, radius * 0.5f, dir, dist, Layers.ObstacleMask);
            if (wallHit.collider != null) end = wallHit.centroid;

            Unit first = null;
            float firstT = float.MaxValue;
            var snapshot = Unit.All.ToArray();
            foreach (var u in snapshot)
            {
                if (u == null || u.isDead || hitUnits.Contains(u) || owner == null || !owner.IsHostileTo(u)) continue;
                Vector2 c = u.Pos + Vector2.up * (u.heightCenter * 0.6f);
                if (Util.DistToSegment(c, pos, end) <= radius + u.radius + 0.1f)
                {
                    float t = Vector2.Dot(c - pos, dir);
                    if (t < firstT) { firstT = t; first = u; }
                }
            }
            if (first != null)
            {
                HitUnit(first, dir);
                if (dead) return;
            }

            if (wallHit.collider != null)
            {
                if (ricochet > 0)
                {
                    ricochet--;
                    velocity = CombatMath.Reflect(velocity, wallHit.normal);
                    transform.position = wallHit.centroid + wallHit.normal * 0.02f;
                    transform.rotation = Quaternion.Euler(0, 0, Util.Angle(velocity));
                    hitUnits.Clear();
                    Fx.Sparks(wallHit.point, element == Element.Fire ? Pal.Ember : Color.white, 4);
                    return;
                }
                Expire(wallHit.point + wallHit.normal * 0.15f, true);
                return;
            }
            transform.position = end;
        }

        void HitUnit(Unit u, Vector2 dir)
        {
            hitUnits.Add(u);
            if (u.TryBlockProjectile(this))
            {
                Fx.Sparks(u.Center, Pal.Shield, 6);
                if (Game.I != null) Game.I.audio.Play("sfx_block", 0.7f);
                Expire(transform.position, false);
                return;
            }
            if (explodeRadius > 0f)
            {
                Expire(transform.position, true);
                return;
            }
            DamageUnit(u, dir);
            if (onHit != null) onHit(this, u);
            if (pierce > 0) { pierce--; return; }
            Expire(transform.position, true);
        }

        void DamageUnit(Unit u, Vector2 dir)
        {
            if (rawDamage >= 0f) Combat.Raw(owner, u, rawDamage, element, knockback, (Vector2)transform.position - dir);
            else Combat.Hit(owner, u, skillMult, element, knockback, poise, (Vector2)transform.position - dir, true, dir);
            if (igniteDps > 0f) u.AddIgnite(owner, igniteDps, 4f);
            if (Game.I != null && !string.IsNullOrEmpty(hitSfx)) Game.I.audio.Play(hitSfx, 0.5f);
        }

        void Expire(Vector2 at, bool impact)
        {
            if (dead) return;
            dead = true;
            if (impact && explodeRadius > 0f) Explode(at);
            else if (impact) Fx.Sparks(at, sr != null ? sr.color : Color.white, 3);
            if (impact && splitOnImpact && owner != null)
            {
                Vector2 back = -velocity.normalized;
                for (int i = -1; i <= 1; i++)
                {
                    var d = Util.Rotate(back, 180f + i * 35f);
                    var p = Fire(owner, at - velocity.normalized * 0.3f, d, 9f, Art.SoftCircle, Pal.Ember, 0.45f, true);
                    p.skillMult = skillMult * 0.4f;
                    p.element = Element.Fire;
                    p.life = 0.6f;
                    p.igniteDps = igniteDps * 0.5f;
                    p.hitSfx = "sfx_ignite";
                }
            }
            Destroy(gameObject);
        }

        void Explode(Vector2 at)
        {
            Fx.Explosion(at, explodeRadius, element == Element.Fire ? Pal.Ember : Color.white);
            if (Game.I != null) Game.I.audio.Play("sfx_explosion", 0.8f);
            if (owner == null) return;
            foreach (var u in CombatQuery.Circle(owner, at, explodeRadius, true))
            {
                if (rawDamage >= 0f) Combat.Raw(owner, u, rawDamage * explodeMult, element, knockback, at);
                else Combat.Hit(owner, u, skillMult * explodeMult, element, knockback, poise, at, true);
                if (igniteDps > 0f) u.AddIgnite(owner, igniteDps, 4f);
            }
            CameraRig.Shake(0.15f, 0.12f);
        }
    }
}
