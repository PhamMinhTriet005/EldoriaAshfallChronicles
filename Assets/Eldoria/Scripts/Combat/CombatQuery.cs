using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// Hitbox queries (circle, sector cone, line) against the unit registry. Area attacks verify Line-of-Sight
    /// with 2D linecasts against the Obstacle layer so explosions cannot hit through walls (GDD 2.3.4).
    /// </summary>
    public static class CombatQuery
    {
        public static bool HasLoS(Vector2 a, Vector2 b)
        {
            var hit = Physics2D.Linecast(a, b, Layers.ObstacleMask);
            return hit.collider == null;
        }

        public static List<Unit> Circle(Unit owner, Vector2 center, float r, bool requireLoS = true)
        {
            var list = new List<Unit>();
            var snapshot = Unit.All.ToArray();
            foreach (var u in snapshot)
            {
                if (u == null || u.isDead || !owner.IsHostileTo(u)) continue;
                if (Vector2.Distance(center, u.Pos) > r + u.radius) continue;
                if (requireLoS && !HasLoS(center, u.Center) && !HasLoS(center, u.Pos + Vector2.up * 0.1f)) continue;
                list.Add(u);
            }
            return list;
        }

        public static List<Unit> Cone(Unit owner, Vector2 origin, Vector2 dir, float r, float angleDeg, bool requireLoS = true)
        {
            var list = new List<Unit>();
            float half = angleDeg * 0.5f;
            dir = dir.sqrMagnitude > 0 ? dir.normalized : Vector2.right;
            var snapshot = Unit.All.ToArray();
            foreach (var u in snapshot)
            {
                if (u == null || u.isDead || !owner.IsHostileTo(u)) continue;
                Vector2 to = u.Pos - origin;
                float d = to.magnitude;
                if (d > r + u.radius) continue;
                if (d > u.radius + 0.2f && Vector2.Angle(dir, to) > half) continue;
                if (requireLoS && !HasLoS(origin + Vector2.up * 0.3f, u.Center)) continue;
                list.Add(u);
            }
            return list;
        }

        public static List<Unit> Line(Unit owner, Vector2 a, Vector2 b, float width)
        {
            var list = new List<Unit>();
            var snapshot = Unit.All.ToArray();
            foreach (var u in snapshot)
            {
                if (u == null || u.isDead || !owner.IsHostileTo(u)) continue;
                if (Util.DistToSegment(u.Pos, a, b) <= width + u.radius) list.Add(u);
            }
            return list;
        }

        public static List<Unit> AlliesInRadius(Unit of, Vector2 c, float r)
        {
            var list = new List<Unit>();
            foreach (var u in Unit.All)
            {
                if (u == null || u.isDead || u.team != of.team) continue;
                if (of.IsHostileTo(u)) continue;
                if (Vector2.Distance(c, u.Pos) <= r) list.Add(u);
            }
            return list;
        }

        /// <summary>Clamps a dash end point against walls.</summary>
        public static Vector2 ClampDash(Vector2 from, Vector2 dir, float dist, float radius)
        {
            var hit = Physics2D.CircleCast(from + Vector2.up * 0.2f, radius, dir, dist, Layers.ObstacleMask);
            if (hit.collider != null) return from + dir * Mathf.Max(0f, hit.distance - 0.05f);
            return from + dir * dist;
        }
    }
}
