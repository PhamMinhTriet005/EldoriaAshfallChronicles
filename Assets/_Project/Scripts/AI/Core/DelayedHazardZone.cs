using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Shared death-hazard runner (Ash Husk 0.6s delayed 1.5m ash cloud; Ember Slime 3s 2.0m lava puddle;
    /// Corrupted Elite Molten delayed fireballs) that outlives the dying enemy GameObject.
    /// </summary>
    public class DelayedHazardZone : MonoBehaviour
    {
        private DamagePayload payload;
        private float radius;
        private float tickInterval;
        private float durationRemaining;
        private float tickTimer;
        private float knockback;
        private SpriteRenderer visual;

        public static void SpawnDelayedBurst(Vector2 center, float delay, float radius, DamagePayload payload, Color color, float knockback = 3f)
        {
            GroundTelegraph2D.SpawnCircle(center, radius, delay, color, () =>
            {
                var req = new HitRequest
                {
                    Payload = payload,
                    TargetMask = 1 << PhysicsLayers.PlayerLayer,
                    ObstacleMask = PhysicsLayers.ObstacleMask,
                    RequireLineOfSight = true,
                    KnockbackImpulse = knockback,
                    KnockbackOrigin = center
                };
                if (PhysicsLayers.PlayerLayer >= 0)
                {
                    HitQuery2D.Circle(center, radius, req);
                }
            });
        }

        public static DelayedHazardZone SpawnPersistentPuddle(Vector2 center, float radius, float duration, float tickInterval, DamagePayload payload, Color color)
        {
            var go = new GameObject("HazardPuddle");
            go.transform.position = center;
            var zone = go.AddComponent<DelayedHazardZone>();
            zone.InitPuddle(radius, duration, tickInterval, payload, color);
            return zone;
        }

        private void InitPuddle(float r, float dur, float interval, DamagePayload p, Color color)
        {
            radius = r;
            durationRemaining = dur;
            tickInterval = Mathf.Max(0.1f, interval);
            tickTimer = 0.1f;
            payload = p;
            knockback = 0f;

            visual = gameObject.AddComponent<SpriteRenderer>();
            visual.sprite = CreateCircleSprite();
            visual.color = new Color(color.r, color.g, color.b, 0.45f);
            visual.sortingOrder = 1;
            transform.localScale = Vector3.one * (r * 2f);
        }

        private void Update()
        {
            if (durationRemaining <= 0f) return;

            float dt = Time.deltaTime;
            durationRemaining -= dt;
            tickTimer -= dt;

            if (tickTimer <= 0f)
            {
                tickTimer += tickInterval;
                if (PhysicsLayers.PlayerLayer >= 0)
                {
                    var req = new HitRequest
                    {
                        Payload = payload,
                        TargetMask = 1 << PhysicsLayers.PlayerLayer,
                        ObstacleMask = PhysicsLayers.ObstacleMask,
                        RequireLineOfSight = true,
                        KnockbackImpulse = knockback,
                        KnockbackOrigin = transform.position
                    };
                    HitQuery2D.Circle(transform.position, radius, req);
                }
            }

            if (durationRemaining <= 0f) Destroy(gameObject);
        }

        private static Sprite circleSprite;
        private static Sprite CreateCircleSprite()
        {
            if (circleSprite != null) return circleSprite;
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                tex.SetPixel(x, y, dx * dx + dy * dy <= 1f ? Color.white : Color.clear);
            }
            tex.Apply();
            circleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return circleSprite;
        }
    }
}
