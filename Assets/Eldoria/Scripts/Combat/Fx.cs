using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>Visual effects helpers (functional VFX color-coded by damage type, GDD 6.1).</summary>
    public static class Fx
    {
        public static void Sparks(Vector2 at, Color c, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var go = Util.Spawn("spark", at);
                var sr = Util.AddSprite(go, Art.Spark, 7000);
                sr.color = c;
                go.transform.localScale = Vector3.one * Random.Range(0.4f, 0.8f);
                var f = go.AddComponent<FadeAndDie>();
                f.life = Random.Range(0.2f, 0.4f);
                f.fadeTime = 0.2f;
                f.drift = (Vector3)(Random.insideUnitCircle.normalized * Random.Range(1.5f, 4f));
            }
        }

        public static void Explosion(Vector2 at, float radius, Color c)
        {
            var frames = Art.Anim(radius > 2.2f ? "explosion_c" : "explosion_b");
            if (frames.Length == 0) frames = Art.Anim("explosion_a");
            var go = Util.Spawn("explosion", at);
            var sr = Util.AddSprite(go, frames.Length > 0 ? frames[0] : Art.Circle, 7000);
            float px = frames.Length > 0 ? frames[0].rect.width / Art.PPU : 1f;
            go.transform.localScale = Vector3.one * (radius * 2f / Mathf.Max(0.5f, px)) * 1.1f;
            if (frames.Length > 0)
            {
                var a = go.AddComponent<SpriteAnimator>();
                a.target = sr;
                a.destroyOnEnd = true;
                a.PlayFrames(frames, 22f, false);
            }
            else go.AddComponent<FadeAndDie>().life = 0.4f;
            Glow(at, c, radius * 2.4f, 0.35f);
        }

        public static void Glow(Vector2 at, Color c, float size, float life)
        {
            var g = Util.Spawn("glow", at);
            var gs = g.AddComponent<SpriteRenderer>();
            gs.sprite = Art.SoftCircle;
            if (Art.AdditiveMat != null) gs.sharedMaterial = Art.AdditiveMat;
            gs.sortingOrder = 6900;
            gs.color = c.WithA(0.6f);
            g.transform.localScale = Vector3.one * size;
            var f = g.AddComponent<FadeAndDie>();
            f.life = life; f.fadeTime = life;
        }

        public static void Slash(Vector2 origin, Vector2 dir, float radius, float angle, Color c)
        {
            var go = Util.Spawn("slash", origin + Vector2.up * 0.3f);
            var sr = Util.AddSprite(go, Art.Cone(angle), 6500);
            sr.color = c.WithA(0.55f);
            if (Art.AdditiveMat != null) sr.sharedMaterial = Art.AdditiveMat;
            go.transform.rotation = Quaternion.Euler(0, 0, Util.Angle(dir));
            go.transform.localScale = Vector3.one * radius;
            var f = go.AddComponent<FadeAndDie>();
            f.life = 0.16f; f.fadeTime = 0.14f;
        }

        public static void RingPulse(Vector2 at, float radius, Color c, float life = 0.35f)
        {
            var go = Util.Spawn("ring", at);
            var sr = Util.AddSprite(go, Art.Ring, 6500);
            sr.color = c;
            go.transform.localScale = Vector3.one * 0.5f;
            var f = go.AddComponent<FadeAndDie>();
            f.life = life; f.fadeTime = life; f.grow = radius * 2f / life;
        }

        public static void Text(Vector2 at, string text, Color c) { EventBus.ShowNumber(at, text, c, true); }

        /// <summary>Persistent additive glow attached to an object (fake Light2D ember glow).</summary>
        public static SpriteRenderer AttachGlow(Transform t, Color c, float size, Vector3 offset)
        {
            var g = Util.AddChildSprite(t, "Glow", Art.SoftCircle, offset, -100, true);
            g.color = c.WithA(0.35f);
            g.transform.localScale = Vector3.one * size;
            return g;
        }
    }

    public enum TelegraphShape { Circle, Cone }

    /// <summary>
    /// High-contrast red/orange ground telegraph (0.8–1.5 s) shown before a lethal attack's damage frame (GDD 3.4).
    /// Uses shape + fill animation (not only color) for colorblind safety (GDD 6.6).
    /// </summary>
    public class Telegraph : MonoBehaviour
    {
        public float duration = 1f;
        public System.Action onFire;
        SpriteRenderer fill, outline;
        float t;
        float size;

        public static Telegraph Circle(Vector2 pos, float radius, float duration, System.Action onFire, bool boss = false)
        {
            var go = Util.Spawn("Telegraph", pos);
            var tg = go.AddComponent<Telegraph>();
            tg.duration = duration;
            tg.onFire = onFire;
            tg.size = radius * 2f;
            tg.outline = Util.AddChildSprite(go.transform, "Outline", Art.Ring, Vector3.zero, -15000);
            tg.outline.color = Pal.Red;
            tg.outline.transform.localScale = Vector3.one * tg.size;
            var bg = Util.AddChildSprite(go.transform, "Bg", Art.Circle, Vector3.zero, -15002);
            bg.color = Pal.Red.WithA(0.18f);
            bg.transform.localScale = Vector3.one * tg.size;
            tg.fill = Util.AddChildSprite(go.transform, "Fill", Art.Circle, Vector3.zero, -15001);
            tg.fill.color = Pal.Ember.WithA(0.45f);
            tg.fill.transform.localScale = Vector3.zero;
            if (boss) tg.Alert(duration);
            return tg;
        }

        public static Telegraph Cone(Vector2 pos, Vector2 dir, float radius, float angle, float duration, System.Action onFire, bool boss = false)
        {
            var go = Util.Spawn("TelegraphCone", pos);
            go.transform.rotation = Quaternion.Euler(0, 0, Util.Angle(dir));
            var tg = go.AddComponent<Telegraph>();
            tg.duration = duration;
            tg.onFire = onFire;
            tg.size = radius;
            var bg = Util.AddChildSprite(go.transform, "Bg", Art.Cone(angle), Vector3.zero, -15002);
            bg.color = Pal.Red.WithA(0.35f);
            bg.transform.localScale = Vector3.one * radius;
            tg.fill = Util.AddChildSprite(go.transform, "Fill", Art.Cone(angle), Vector3.zero, -15001);
            tg.fill.color = Pal.Ember.WithA(0.5f);
            tg.fill.transform.localScale = Vector3.zero;
            if (boss) tg.Alert(duration);
            return tg;
        }

        void Alert(float d)
        {
            if (Game.I == null) return;
            Game.I.audio.Play("sfx_boss_telegraph", 0.9f, SfxBus.BossAlert, 0.02f);
            Game.I.audio.Duck(d + 0.3f);
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            if (fill != null) fill.transform.localScale = Vector3.one * size * k;
            if (outline != null) outline.color = Pal.Red.WithA(0.6f + 0.4f * Mathf.Sin(t * 20f));
            if (t >= duration)
            {
                if (onFire != null) onFire();
                Destroy(gameObject);
            }
        }
    }

    /// <summary>Damaging ground zone (ash cloud, fire trail, lava) that ticks on hostile units.</summary>
    public class HazardZone : MonoBehaviour
    {
        public Unit owner;
        public float radius = 1.5f;
        public float life = 2f;
        public float tick = 0.5f;
        public float damage = 5f;
        public bool useOwnerFormula;
        public float skillMult = 0.3f;
        public Team affects = Team.Players;
        float t, tickT;
        SpriteRenderer sr;

        public static HazardZone Create(Unit owner, Vector2 pos, float radius, float life, float damage, Color c, Team affects)
        {
            var go = Util.Spawn("Hazard", pos);
            var h = go.AddComponent<HazardZone>();
            h.owner = owner; h.radius = radius; h.life = life; h.damage = damage; h.affects = affects;
            h.sr = Util.AddSprite(go, Art.SoftCircle, -14000);
            h.sr.color = c.WithA(0.75f);
            go.transform.localScale = Vector3.one * radius * 2.2f;
            return h;
        }

        void Update()
        {
            t += Time.deltaTime;
            tickT -= Time.deltaTime;
            if (tickT <= 0f)
            {
                tickT = tick;
                var snapshot = Unit.All.ToArray();
                foreach (var u in snapshot)
                {
                    if (u == null || u.isDead || u.team != affects) continue;
                    if (owner != null && !owner.isDead && !owner.IsHostileTo(u)) continue;
                    if (Vector2.Distance(u.Pos, transform.position) > radius + u.radius) continue;
                    if (useOwnerFormula && owner != null) Combat.Hit(owner, u, skillMult, Element.Fire, 0f, 2f, (Vector2)transform.position);
                    else Combat.Raw(owner, u, damage, Element.Fire, 0f, transform.position, true);
                }
            }
            if (sr != null)
            {
                float a = Mathf.Clamp01((life - t) / 0.5f);
                var c = sr.color; c.a = 0.6f * a + 0.1f * Mathf.Sin(t * 10f); sr.color = c;
            }
            if (t >= life) Destroy(gameObject);
        }
    }

    /// <summary>Expanding fire ring (Warden Malakor phase 2). Dodge through it with i-frames or stay outside the band.</summary>
    public class FireRing : MonoBehaviour
    {
        public Unit owner;
        public float speed = 3.2f;
        public float maxRadius = 12f;
        public float thickness = 0.55f;
        public float damage = 30f;
        float r = 0.3f;
        SpriteRenderer sr;
        readonly HashSet<Unit> hit = new HashSet<Unit>();

        public static FireRing Create(Unit owner, Vector2 pos, float damage, float speed, float maxR)
        {
            var go = Util.Spawn("FireRing", pos);
            var f = go.AddComponent<FireRing>();
            f.owner = owner; f.damage = damage; f.speed = speed; f.maxRadius = maxR;
            f.sr = Util.AddSprite(go, Art.Ring, -13000);
            f.sr.color = Pal.Ember;
            var g = Util.AddChildSprite(go.transform, "glow", Art.Ring, Vector3.zero, -13001, true);
            g.color = Pal.Red.WithA(0.6f);
            g.transform.localScale = Vector3.one * 1.04f;
            return f;
        }

        void Update()
        {
            r += speed * Time.deltaTime;
            transform.localScale = Vector3.one * r * 2f;
            var snapshot = Unit.All.ToArray();
            foreach (var u in snapshot)
            {
                if (u == null || u.isDead || hit.Contains(u) || owner == null || !owner.IsHostileTo(u)) continue;
                float d = Vector2.Distance(u.Pos, transform.position);
                if (Mathf.Abs(d - r) <= thickness * 0.5f + u.radius * 0.5f)
                {
                    hit.Add(u);
                    Combat.Raw(owner, u, damage, Element.Fire, 5f, transform.position);
                    if (u.iframes <= 0f) u.AddIgnite(owner, damage * 0.05f, 3f);
                }
            }
            if (r >= maxRadius) Destroy(gameObject);
        }
    }

    /// <summary>Knockback spike trap (Zone 2–3 hazards). Cycles retracted / extended.</summary>
    public class SpikeTrap : MonoBehaviour
    {
        public float damage = 14f;
        public float period = 2.6f;
        public float offset;
        SpriteRenderer sr;
        Sprite[] frames;
        float t;
        bool firedThisCycle;
        readonly HashSet<Unit> hitThisCycle = new HashSet<Unit>();

        public static SpikeTrap Create(Vector2 pos, float damage, float offset)
        {
            var go = Util.Spawn("SpikeTrap", pos);
            var s = go.AddComponent<SpikeTrap>();
            s.damage = damage; s.offset = offset;
            s.frames = Art.Anim("floor_spikes_anim");
            s.sr = Util.AddSprite(go, s.frames.Length > 0 ? s.frames[0] : Art.Square, -20000);
            return s;
        }

        void Update()
        {
            t = (Time.time + offset) % period;
            float k = t / period;
            int idx;
            bool active = false;
            if (k < 0.55f) { idx = 0; firedThisCycle = false; hitThisCycle.Clear(); }
            else if (k < 0.62f) idx = 1;
            else if (k < 0.68f) idx = 2;
            else if (k < 0.88f) { idx = 3; active = true; }
            else idx = 1;
            if (frames != null && frames.Length > 0) sr.sprite = frames[Mathf.Min(idx, frames.Length - 1)];
            if (active)
            {
                if (!firedThisCycle && Game.I != null && Game.I.player != null && Vector2.Distance(Game.I.player.Pos, transform.position) < 8f)
                    Game.I.audio.Play("sfx_spikes", 0.35f);
                firedThisCycle = true;
                var snapshot = Unit.All.ToArray();
                foreach (var u in snapshot)
                {
                    if (u == null || u.isDead || hitThisCycle.Contains(u) || u.isBoss) continue;
                    Vector2 d = u.Pos - (Vector2)transform.position;
                    if (Mathf.Abs(d.x) < 0.55f && Mathf.Abs(d.y) < 0.55f)
                    {
                        hitThisCycle.Add(u);
                        Combat.Raw(null, u, u.team == Team.Players ? damage : damage * 2f, Element.Physical, 7f, (Vector2)transform.position - d.normalized * 0.5f);
                    }
                }
            }
        }
    }
}
