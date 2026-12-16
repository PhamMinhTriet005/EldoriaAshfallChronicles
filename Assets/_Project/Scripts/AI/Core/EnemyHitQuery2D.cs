using System;
using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Enemy-to-Player hit delivery helper.
    /// M1's HitQuery2D filters out PlayerLayer hits unless IsPvP is true and Faction != Neutral,
    /// so AI/hazards use EnemyHitQuery2D to damage Neutral/Faction players cleanly while
    /// preserving Line-of-Sight checks, dodge i-frames, knockback (Eq. 2.1), and stuns.
    /// </summary>
    public static class EnemyHitQuery2D
    {
        private static readonly List<Collider2D> OverlapBuffer = new List<Collider2D>(16);
        private static readonly HashSet<IDamageable> SeenTargets = new HashSet<IDamageable>();

        public static int Circle(
            Vector2 center,
            float radius,
            in DamagePayload payload,
            float knockbackImpulse,
            bool requireLoS = true,
            Action<int, Transform> onHit = null)
        {
            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer < 0) return 0;

            OverlapBuffer.Clear();
            Physics2D.OverlapCircle(center, radius, HitQuery2D.MakeFilter(1 << playerLayer), OverlapBuffer);
            return Resolve(center, payload, knockbackImpulse, requireLoS, onHit, null);
        }

        public static int Box(
            Vector2 center,
            Vector2 size,
            in DamagePayload payload,
            float knockbackImpulse,
            bool requireLoS = false,
            Action<int, Transform> onHit = null)
        {
            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer < 0) return 0;

            OverlapBuffer.Clear();
            Physics2D.OverlapBox(center, size, 0f, HitQuery2D.MakeFilter(1 << playerLayer), OverlapBuffer);
            return Resolve(center, payload, knockbackImpulse, requireLoS, onHit, null);
        }

        public static int Cone(
            Vector2 origin,
            Vector2 facing,
            float radius,
            float coneAngle,
            in DamagePayload payload,
            float knockbackImpulse,
            bool requireLoS = true,
            Action<int, Transform> onHit = null)
        {
            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer < 0) return 0;

            OverlapBuffer.Clear();
            Physics2D.OverlapCircle(origin, radius, HitQuery2D.MakeFilter(1 << playerLayer), OverlapBuffer);
            Vector2 dir = facing.sqrMagnitude > 1e-6f ? facing.normalized : Vector2.right;

            return Resolve(origin, payload, knockbackImpulse, requireLoS, onHit, col =>
                HitQuery2D.IsInsideCone(origin, dir, radius, coneAngle, col.ClosestPoint(origin))
                || HitQuery2D.IsInsideCone(origin, dir, radius, coneAngle, HitQuery2D.TargetPoint(col)));
        }

        public static bool TryHitCollider(
            Collider2D col,
            Vector2 knockbackOrigin,
            in DamagePayload payload,
            float knockbackImpulse,
            Action<int, Transform> onHit = null)
        {
            if (col == null) return false;
            IDamageable target = col.GetComponentInParent<IDamageable>();
            if (target == null || target.IsDead) return false;

            target.ReceiveDamageServer(payload, out int finalDamage, out _);
            if (finalDamage <= 0) return false; // e.g. dodge i-frames blocked the hit

            if (knockbackImpulse > 0f && !target.IsDead)
            {
                IKnockbackable kb = col.GetComponentInParent<IKnockbackable>();
                kb?.ApplyKnockbackServer(knockbackOrigin, knockbackImpulse);
            }

            onHit?.Invoke(finalDamage, col.transform);
            return true;
        }

        private static int Resolve(
            Vector2 origin,
            in DamagePayload payload,
            float knockbackImpulse,
            bool requireLoS,
            Action<int, Transform> onHit,
            Func<Collider2D, bool> shapeFilter)
        {
            SeenTargets.Clear();
            int hitCount = 0;

            for (int i = 0; i < OverlapBuffer.Count; i++)
            {
                Collider2D col = OverlapBuffer[i];
                if (col == null) continue;
                if (shapeFilter != null && !shapeFilter(col)) continue;

                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target == null || target.IsDead || !SeenTargets.Add(target)) continue;

                if (requireLoS && !HitQuery2D.HasLineOfSight(origin, HitQuery2D.TargetPoint(col), PhysicsLayers.ObstacleMask))
                    continue;

                if (TryHitCollider(col, origin, payload, knockbackImpulse, onHit))
                    hitCount++;
            }
            return hitCount;
        }
    }
}
