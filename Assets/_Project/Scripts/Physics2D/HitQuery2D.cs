using System;
using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace Eldoria.PhysicsSystems
{
    public struct HitResult
    {
        public IDamageable Target;
        public Collider2D Collider;
        public Vector2 Point;
        public int FinalDamage;
        public bool IsCrit;
    }

    /// <summary>
    /// Hitbox / hurtbox queries (GDD §2.3.4). Circle, Box and Sector-Cone shapes resolve unique
    /// IDamageable targets, and every AoE verifies Line-of-Sight with a 2D raycast against the
    /// Obstacle layer so explosions cannot hit through dungeon walls.
    /// Hurtboxes are the non-trigger colliders of units; trigger colliders (AI sensors) are ignored.
    /// </summary>
    public static class HitQuery2D
    {
        private static readonly List<Collider2D> OverlapBuffer = new List<Collider2D>(64);
        private static readonly HashSet<IDamageable> SeenTargets = new HashSet<IDamageable>();

        public static ContactFilter2D MakeFilter(LayerMask mask)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(mask);
            return filter;
        }

        /// <summary>True when no Obstacle collider lies on the segment from → to.</summary>
        public static bool HasLineOfSight(Vector2 from, Vector2 to, LayerMask obstacleMask)
        {
            if (obstacleMask.value == 0) return true;
            return !Physics2D.Linecast(from, to, obstacleMask.value);
        }

        /// <summary>World point used for LoS checks against a hurtbox: its body position, or the collider centre.</summary>
        public static Vector2 TargetPoint(Collider2D collider)
        {
            return collider.attachedRigidbody != null ? collider.attachedRigidbody.position : (Vector2)collider.bounds.center;
        }

        /// <summary>True when <paramref name="point"/> lies inside a sector of radius r, centred on facing, total angle coneAngle (deg).</summary>
        public static bool IsInsideCone(Vector2 origin, Vector2 facing, float radius, float coneAngle, Vector2 point)
        {
            Vector2 offset = point - origin;
            if (offset.sqrMagnitude > radius * radius) return false;
            if (offset.sqrMagnitude < 1e-6f || coneAngle >= 360f) return true;
            return Vector2.Angle(facing, offset) <= coneAngle * 0.5f;
        }

        public static int Circle(Vector2 center, float radius, in HitRequest request, List<HitResult> results = null)
        {
            OverlapBuffer.Clear();
            Physics2D.OverlapCircle(center, radius, MakeFilter(request.TargetMask), OverlapBuffer);
            return Resolve(center, request, results, null);
        }

        public static int Box(Vector2 center, Vector2 size, float angleDeg, in HitRequest request, List<HitResult> results = null)
        {
            OverlapBuffer.Clear();
            Physics2D.OverlapBox(center, size, angleDeg, MakeFilter(request.TargetMask), OverlapBuffer);
            return Resolve(center, request, results, null);
        }

        public static int Cone(Vector2 origin, Vector2 facing, float radius, float coneAngle, in HitRequest request, List<HitResult> results = null)
        {
            OverlapBuffer.Clear();
            Physics2D.OverlapCircle(origin, radius, MakeFilter(request.TargetMask), OverlapBuffer);
            Vector2 dir = facing.sqrMagnitude > 1e-6f ? facing.normalized : Vector2.right;
            return Resolve(origin, request, results, col =>
            {
                // Accept the collider if its closest point (large bodies) or its centre lies in the sector.
                return IsInsideCone(origin, dir, radius, coneAngle, col.ClosestPoint(origin))
                       || IsInsideCone(origin, dir, radius, coneAngle, TargetPoint(col));
            });
        }

        /// <summary>Applies one hit to a single collider (used by projectiles and dash strikes).</summary>
        public static bool TryHit(Collider2D collider, Vector2 sourcePoint, in HitRequest request, out HitResult result)
        {
            result = default;
            IDamageable target = collider.GetComponentInParent<IDamageable>();
            if (!IsValidTarget(target, collider, request)) return false;
            result = Apply(target, collider, sourcePoint, request);
            return true;
        }

        private static int Resolve(Vector2 origin, in HitRequest request, List<HitResult> results, Func<Collider2D, bool> shapeFilter)
        {
            // Candidates live in a pooled local list: OnHit callbacks may start nested queries
            // (e.g. Molten Cleave shockwaves), which reuse the shared overlap buffer.
            List<(IDamageable target, Collider2D collider)> candidates = ListPool<(IDamageable, Collider2D)>.Get();
            SeenTargets.Clear();

            for (int i = 0; i < OverlapBuffer.Count; i++)
            {
                Collider2D col = OverlapBuffer[i];
                if (col == null) continue;
                if (shapeFilter != null && !shapeFilter(col)) continue;

                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (!IsValidTarget(target, col, request)) continue;
                if (!SeenTargets.Add(target)) continue;
                if (request.RequireLineOfSight && !HasLineOfSight(origin, TargetPoint(col), request.ObstacleMask)) continue;

                candidates.Add((target, col));
            }

            int count = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                var (target, col) = candidates[i];
                if (target.IsDead || col == null) continue;
                HitResult hit = Apply(target, col, request.KnockbackOrigin ?? origin, request);
                results?.Add(hit);
                count++;
            }

            ListPool<(IDamageable, Collider2D)>.Release(candidates);
            return count;
        }

        private static bool IsValidTarget(IDamageable target, Collider2D collider, in HitRequest request)
        {
            if (target == null || target.IsDead) return false;
            if (request.IgnoreRoot != null && collider.transform.IsChildOf(request.IgnoreRoot)) return false;

            // Player vs Player only when the attack is flagged PvP and the factions are hostile.
            if (collider.gameObject.layer == PhysicsLayers.PlayerLayer)
            {
                if (!request.Payload.IsPvP) return false;
                if (target.Faction == FactionType.Neutral || target.Faction == request.Payload.AttackerFaction) return false;
            }

            return true;
        }

        private static HitResult Apply(IDamageable target, Collider2D collider, Vector2 knockbackSource, in HitRequest request)
        {
            target.ReceiveDamageServer(request.Payload, out int finalDamage, out bool isCrit);

            if (request.KnockbackImpulse > 0f)
            {
                IKnockbackable knockbackable = collider.GetComponentInParent<IKnockbackable>();
                knockbackable?.ApplyKnockbackServer(knockbackSource, request.KnockbackImpulse);
            }

            // Contract: poise is applied here, separately from ReceiveDamageServer, so bosses must not
            // also consume payload.PoiseDamage inside ReceiveDamageServer (would double count).
            if (request.Payload.PoiseDamage > 0f)
            {
                IPoiseBreakable poise = collider.GetComponentInParent<IPoiseBreakable>();
                poise?.AddPoiseDamageServer(request.Payload.PoiseDamage);
            }

            if (request.StunDuration > 0f && !target.IsDead)
            {
                IStunnable stunnable = collider.GetComponentInParent<IStunnable>();
                stunnable?.ApplyStunServer(request.StunDuration);
            }

            var result = new HitResult
            {
                Target = target,
                Collider = collider,
                Point = TargetPoint(collider),
                FinalDamage = finalDamage,
                IsCrit = isCrit
            };
            request.OnHit?.Invoke(result);
            return result;
        }
    }

    /// <summary>Everything a hit query needs besides its shape.</summary>
    public struct HitRequest
    {
        public DamagePayload Payload;
        public LayerMask TargetMask;
        public LayerMask ObstacleMask;
        public bool RequireLineOfSight;
        public float KnockbackImpulse;
        /// <summary>Optional knockback source; defaults to the query origin (cone apex / AoE centre).</summary>
        public Vector2? KnockbackOrigin;
        /// <summary>Attacker root transform; its own colliders are never hit.</summary>
        public Transform IgnoreRoot;
        /// <summary>Base stun in seconds (reduced by the target's Tenacity). 0 = none.</summary>
        public float StunDuration;
        public Action<HitResult> OnHit;
    }
}
