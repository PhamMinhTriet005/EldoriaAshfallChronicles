using System;
using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Swept CircleCast projectile fired by Tier 2 enemies (Cinder-Archer, Ash-Priest)
    /// that renders on the "Player" sorting layer and hits PlayerLayer via EnemyHitQuery2D.
    /// Exposes a trigger collider on ProjectileLayer so Iron-Bound Sentinel / sensors can detect it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class EnemyProjectile2D : MonoBehaviour
    {
        private static readonly List<RaycastHit2D> CastBuffer = new List<RaycastHit2D>(8);
        private static Sprite circleSprite;

        private Rigidbody2D body;
        private Vector2 position;
        private Vector2 velocity;
        private float radius;
        private float maxRange;
        private float travelled;
        private DamagePayload payload;
        private float knockbackImpulse;
        private Action<int, Transform> onHit;
        private bool alive;
        private SpriteRenderer projRenderer;
        private Sprite[] animFrames;
        private float animTimer;

        public byte VisualKindByte { get; private set; }

        public static EnemyProjectile2D Spawn(
            Vector2 origin,
            Vector2 direction,
            float speed,
            float radius,
            float maxRange,
            Color tint,
            DamagePayload payload,
            float knockbackImpulse,
            Action<int, Transform> onHit = null,
            Sprite overrideSprite = null,
            Sprite[] overrideFrames = null,
            byte visualKindOverride = 0)
        {
            var go = new GameObject("EnemyProjectile");
            go.transform.position = origin;

            int projLayer = PhysicsLayers.ProjectileLayer;
            if (projLayer >= 0) go.layer = projLayer;

            var sr = go.AddComponent<SpriteRenderer>();
            bool hasFrames = overrideFrames != null && overrideFrames.Length > 0;
            bool hasCustomArt = overrideSprite != null || hasFrames;
            sr.sprite = hasFrames
                ? overrideFrames[0]
                : (overrideSprite != null ? overrideSprite : GetCircleSprite());
            sr.color = tint;
            M2VisualHelper.ApplySpriteSorting(sr, 11);
            go.transform.localScale = hasCustomArt ? Vector3.one * 0.9f : Vector3.one * (radius * 2f);

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.5f;

            var proj = go.AddComponent<EnemyProjectile2D>();
            proj.projRenderer = sr;
            proj.animFrames = overrideFrames;
            proj.VisualKindByte = visualKindOverride != 0
                ? visualKindOverride
                : (hasFrames ? (byte)2 : (overrideSprite != null ? (byte)1 : (byte)0));
            proj.Launch(origin, direction, speed, radius, maxRange, payload, knockbackImpulse, onHit);
            return proj;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        private void Launch(
            Vector2 origin,
            Vector2 direction,
            float speed,
            float rad,
            float range,
            DamagePayload dmgPayload,
            float knockback,
            Action<int, Transform> hitCb)
        {
            position = origin;
            Vector2 dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector2.right;
            velocity = dir * Mathf.Max(0.1f, speed);
            radius = Mathf.Max(0.05f, rad);
            maxRange = Mathf.Max(0.5f, range);
            travelled = 0f;
            payload = dmgPayload;
            knockbackImpulse = knockback;
            onHit = hitCb;
            alive = true;

            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void FixedUpdate()
        {
            if (!alive) return;

            if (projRenderer != null && animFrames != null && animFrames.Length > 1)
            {
                animTimer += Time.fixedDeltaTime;
                int idx = (int)(animTimer * 12f) % animFrames.Length;
                if (animFrames[idx] != null) projRenderer.sprite = animFrames[idx];
            }

            float stepDist = velocity.magnitude * Time.fixedDeltaTime;
            Vector2 dir = velocity.normalized;

            int playerMask = PhysicsLayers.PlayerLayer >= 0 ? (1 << PhysicsLayers.PlayerLayer) : 0;
            LayerMask castMask = (LayerMask)(playerMask | PhysicsLayers.ObstacleMask.value);

            CastBuffer.Clear();
            Physics2D.CircleCast(position, radius, dir, HitQuery2D.MakeFilter(castMask), CastBuffer, stepDist);

            for (int i = 0; i < CastBuffer.Count; i++)
            {
                Collider2D col = CastBuffer[i].collider;
                if (col == null) continue;

                if (PhysicsLayers.IsInMask(col.gameObject.layer, PhysicsLayers.ObstacleMask))
                {
                    alive = false;
                    Destroy(gameObject);
                    return;
                }

                if (EnemyHitQuery2D.TryHitCollider(col, position, payload, knockbackImpulse, onHit))
                {
                    M2VfxHelper.PlayFlameBurst(position, 0.7f);
                    alive = false;
                    Destroy(gameObject);
                    return;
                }
            }

            position += dir * stepDist;
            travelled += stepDist;
            body.MovePosition(position);

            if (travelled >= maxRange)
            {
                alive = false;
                Destroy(gameObject);
            }
        }

        private static Sprite GetCircleSprite()
        {
            if (circleSprite != null) return circleSprite;
            const int s = 16;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                tex.SetPixel(x, y, dx * dx + dy * dy <= half * half ? Color.white : Color.clear);
            }
            tex.Apply();
            circleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return circleSprite;
        }
    }
}
