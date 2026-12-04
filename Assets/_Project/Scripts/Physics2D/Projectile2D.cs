using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace Eldoria.PhysicsSystems
{
    [Serializable]
    public struct ProjectileSpec
    {
        [Min(0.1f)] public float Speed;
        [Min(0.01f)] public float Radius;
        [Min(0.1f)] public float MaxRange;
        [Tooltip("Extra units the projectile passes through. 0 = Single-Target Impact.")]
        [Min(0)] public int PierceCount;
        [Tooltip("Wall bounces using v' = v − 2(v·n)n. 0 = despawn on wall.")]
        [Min(0)] public int RicochetCount;
        [Min(0f)] public float KnockbackImpulse;

        [Header("Detonation (optional)")]
        [Min(0f)] public float ExplosionRadius;
        [Min(0f)] public float ExplosionDamageScale;
        [Min(0f)] public float ExplosionKnockback;

        public Color Tint;

        [Header("Visual (optional)")]
        [Tooltip("Flipbook frames (art facing +X) replacing the placeholder circle. Tint is ignored when set.")]
        public Sprite[] Frames;
        [Min(0f)] public float FrameRate;
        [Tooltip("World size of the frames. 16 px sprites at 16 PPU are 1 unit at scale 1. 0 = 1.")]
        [Min(0f)] public float VisualScale;

        public bool HasFrames => Frames != null && Frames.Length > 0;

        public static ProjectileSpec Default => new ProjectileSpec
        {
            Speed = 14f,
            Radius = 0.15f,
            MaxRange = 12f,
            Tint = new Color(1f, 0.42f, 0.1f)
        };
    }

    /// <summary>
    /// Physical projectile (GDD §2.3.3). Movement is a swept CircleCast every physics step — continuous
    /// collision detection that cannot tunnel through thin walls or fast-moving units — supporting
    /// Single-Target Impact, Pierce and Ricochet (Eq. 2.2). Instances are pooled.
    /// The trigger collider on the Projectile layer only exists so AI sensors (e.g. Vanguard shield)
    /// can detect incoming shots; hits are resolved by the sweep, not by trigger callbacks.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Projectile2D : MonoBehaviour
    {
        private const float Skin = 0.02f;
        private const int MaxSweepIterations = 8;

        private static readonly List<RaycastHit2D> CastBuffer = new List<RaycastHit2D>(16);
        private static readonly Comparison<RaycastHit2D> ByDistance = (a, b) => a.distance.CompareTo(b.distance);

        private static Dictionary<Projectile2D, ObjectPool<Projectile2D>> pools = new Dictionary<Projectile2D, ObjectPool<Projectile2D>>();
        private static ObjectPool<Projectile2D> runtimePool;
        private static Sprite runtimeSprite;

        /// <summary>Sorting layer for the placeholder projectile sprite (so it draws above tilemaps).</summary>
        public static int RuntimeSortingLayerId;

        private Rigidbody2D body;
        private CircleCollider2D sensor;
        private SpriteRenderer spriteRenderer;
        private ObjectPool<Projectile2D> ownerPool;
        private bool isRuntimeVisual;

        private ProjectileSpec spec;
        private HitRequest request;
        private Vector2 position;
        private Vector2 velocity;
        private float travelled;
        private int pierceLeft;
        private int ricochetLeft;
        private bool alive;
        private float launchTime;
        private readonly HashSet<IDamageable> alreadyHit = new HashSet<IDamageable>();

        public event Action<Projectile2D> Despawned;

        public Vector2 Velocity => velocity;
        public Vector2 Position => position;
        public int PierceLeft => pierceLeft;
        public int RicochetLeft => ricochetLeft;
        public bool IsAlive => alive;
        public GameObject Owner => request.IgnoreRoot != null ? request.IgnoreRoot.gameObject : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pools = new Dictionary<Projectile2D, ObjectPool<Projectile2D>>();
            runtimePool = null;
            RuntimeSortingLayerId = 0;
        }

        /// <summary>
        /// Fires a pooled projectile. When <paramref name="prefab"/> is null a plain runtime sprite is used,
        /// which keeps sandboxes working before art/prefabs exist.
        /// </summary>
        public static Projectile2D Spawn(Projectile2D prefab, Vector2 origin, Vector2 direction, ProjectileSpec spec, HitRequest request)
        {
            ObjectPool<Projectile2D> pool = GetPool(prefab);
            // Pooled instances live in the scene, so a scene unload can destroy them while pooled: skip those.
            Projectile2D projectile = pool.Get();
            while (projectile == null) projectile = pool.Get();
            projectile.ownerPool = pool;
            projectile.Launch(origin, direction, spec, request);
            return projectile;
        }

        /// <summary>GDD Eq. (2.2) specular reflection: v' = v − 2(v·n̂)n̂.</summary>
        public static Vector2 Reflect(Vector2 velocity, Vector2 normal)
        {
            Vector2 n = normal.normalized;
            return velocity - 2f * Vector2.Dot(velocity, n) * n;
        }

        private static ObjectPool<Projectile2D> GetPool(Projectile2D prefab)
        {
            if (prefab == null)
            {
                return runtimePool ??= CreatePool(CreateRuntimeProjectile);
            }

            if (!pools.TryGetValue(prefab, out ObjectPool<Projectile2D> pool))
            {
                pool = CreatePool(() => Instantiate(prefab));
                pools.Add(prefab, pool);
            }
            return pool;
        }

        private static ObjectPool<Projectile2D> CreatePool(Func<Projectile2D> factory)
        {
            return new ObjectPool<Projectile2D>(
                createFunc: factory,
                actionOnGet: p => { if (p != null) p.gameObject.SetActive(true); },
                actionOnRelease: p => { if (p != null) p.gameObject.SetActive(false); },
                actionOnDestroy: p => { if (p != null) Destroy(p.gameObject); },
                collectionCheck: false,
                defaultCapacity: 32,
                maxSize: 512);
        }

        private static Projectile2D CreateRuntimeProjectile()
        {
            var go = new GameObject("Projectile (runtime)");
            go.AddComponent<Rigidbody2D>();
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = RuntimeSprite();
            sr.sortingOrder = 10;
            var projectile = go.AddComponent<Projectile2D>();
            projectile.isRuntimeVisual = true;
            return projectile;
        }

        private static Sprite RuntimeSprite()
        {
            if (runtimeSprite != null) return runtimeSprite;
            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                tex.SetPixel(x, y, dx * dx + dy * dy <= r * r ? Color.white : Color.clear);
            }
            tex.Apply();
            runtimeSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return runtimeSprite;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            sensor = GetComponent<CircleCollider2D>();
            if (sensor == null) sensor = gameObject.AddComponent<CircleCollider2D>();
            sensor.isTrigger = true;

            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

            int layer = PhysicsLayers.ProjectileLayer;
            if (layer >= 0) gameObject.layer = layer;
        }

        private void Launch(Vector2 origin, Vector2 direction, ProjectileSpec projectileSpec, HitRequest hitRequest)
        {
            spec = projectileSpec;
            request = hitRequest;
            request.RequireLineOfSight = false; // the sweep itself already stops at walls
            position = origin;
            velocity = (direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector2.right) * spec.Speed;
            travelled = 0f;
            pierceLeft = spec.PierceCount;
            ricochetLeft = spec.RicochetCount;
            alreadyHit.Clear();
            alive = true;

            launchTime = Time.time;
            if (isRuntimeVisual && spec.HasFrames)
            {
                // Sprite art keeps its own size; the collider radius (local space) still matches spec.Radius.
                float scale = spec.VisualScale > 0f ? spec.VisualScale : 1f;
                transform.localScale = Vector3.one * scale;
                sensor.radius = spec.Radius / scale;
                spriteRenderer.sprite = spec.Frames[0];
                spriteRenderer.color = Color.white;
            }
            else if (isRuntimeVisual)
            {
                // 1-unit sprite scaled to the projectile diameter; the collider radius is in local space.
                transform.localScale = Vector3.one * (spec.Radius * 2f);
                sensor.radius = 0.5f;
                spriteRenderer.sprite = RuntimeSprite();
                spriteRenderer.color = spec.Tint.a > 0f ? spec.Tint : Color.white;
            }
            else
            {
                float scale = Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.x));
                sensor.radius = spec.Radius / scale;
                if (spriteRenderer != null && spec.Tint.a > 0f) spriteRenderer.color = spec.Tint;
            }
            if (isRuntimeVisual && spriteRenderer != null) spriteRenderer.sortingLayerID = RuntimeSortingLayerId;

            body.position = origin;
            transform.position = origin;
            UpdateRotation();
        }

        private void Update()
        {
            if (!alive || !isRuntimeVisual || !spec.HasFrames || spec.Frames.Length < 2) return;
            int index = (int)((Time.time - launchTime) * Mathf.Max(1f, spec.FrameRate)) % spec.Frames.Length;
            spriteRenderer.sprite = spec.Frames[index];
        }

        private void FixedUpdate()
        {
            if (!alive) return;
            Step(Time.fixedDeltaTime);
            if (alive) body.MovePosition(position);
        }

        /// <summary>Advances the projectile by dt using swept circle casts. Public for deterministic tests.</summary>
        public void Step(float dt)
        {
            float remaining = spec.Speed * dt;
            LayerMask castMask = request.TargetMask | request.ObstacleMask;
            ContactFilter2D filter = HitQuery2D.MakeFilter(castMask);

            for (int iteration = 0; iteration < MaxSweepIterations && remaining > 1e-5f && alive; iteration++)
            {
                Vector2 dir = velocity.normalized;
                CastBuffer.Clear();
                Physics2D.CircleCast(position, spec.Radius, dir, filter, CastBuffer, remaining);
                CastBuffer.Sort(ByDistance);

                bool redirected = false;
                for (int i = 0; i < CastBuffer.Count && alive; i++)
                {
                    RaycastHit2D hit = CastBuffer[i];
                    Collider2D col = hit.collider;
                    if (col == null) continue;
                    if (request.IgnoreRoot != null && col.transform.IsChildOf(request.IgnoreRoot)) continue;

                    if (PhysicsLayers.IsInMask(col.gameObject.layer, request.ObstacleMask))
                    {
                        float advance = Mathf.Max(0f, hit.distance);
                        position += dir * advance;
                        travelled += advance;
                        remaining -= advance;

                        if (ricochetLeft > 0)
                        {
                            ricochetLeft--;
                            velocity = Reflect(velocity, hit.normal);
                            position += hit.normal * Skin;
                            alreadyHit.Clear(); // a rebound may strike the same unit again
                            UpdateRotation();
                            redirected = true;
                        }
                        else
                        {
                            Detonate(position);
                        }
                        break;
                    }

                    IDamageable target = col.GetComponentInParent<IDamageable>();
                    if (target == null || alreadyHit.Contains(target)) continue;
                    if (!HitQuery2D.TryHit(col, position, request, out _)) continue;

                    alreadyHit.Add(target);
                    if (pierceLeft > 0)
                    {
                        pierceLeft--; // Pierce: counter decrements per unit passed through
                    }
                    else
                    {
                        Detonate(hit.centroid);
                    }
                }

                if (!alive) return;
                if (redirected) continue;

                // Nothing (else) blocked the path this iteration.
                position += dir * remaining;
                travelled += remaining;
                remaining = 0f;
            }

            if (alive && travelled >= spec.MaxRange) Detonate(position);
        }

        private void Detonate(Vector2 point)
        {
            if (!alive) return;
            alive = false;
            position = point;

            if (spec.ExplosionRadius > 0f)
            {
                HitRequest blast = request;
                blast.Payload.SkillMultiplier *= spec.ExplosionDamageScale > 0f ? spec.ExplosionDamageScale : 1f;
                blast.KnockbackImpulse = spec.ExplosionKnockback;
                blast.KnockbackOrigin = point;
                blast.RequireLineOfSight = true;
                // Pull the blast origin slightly off the wall so the LoS ray does not start inside it.
                Vector2 origin = point - velocity.normalized * Skin;
                HitQuery2D.Circle(origin, spec.ExplosionRadius, blast);
            }

            Despawned?.Invoke(this);
            Despawned = null;

            if (ownerPool != null) ownerPool.Release(this);
            else Destroy(gameObject);
        }

        private void UpdateRotation()
        {
            float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}
