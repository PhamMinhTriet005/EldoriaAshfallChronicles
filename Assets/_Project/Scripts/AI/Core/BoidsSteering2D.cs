using System.Collections.Generic;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Lightweight Boids Separation + Seek Steering for GDD §3.4 Tier 1 Swarmers
    /// (Ash Husks, Crypt Skitterers, Ember Slimes) so packs of 6-12 surround without stacking.
    /// </summary>
    public static class BoidsSteering2D
    {
        public static Vector2 ComputeSteering(
            Vector2 selfPos,
            Vector2 targetPos,
            IReadOnlyList<Vector2> neighborPositions,
            float separationRadius = 1.25f,
            float separationWeight = 1.6f,
            float seekWeight = 1.0f)
        {
            Vector2 seek = Vector2.zero;
            Vector2 toTarget = targetPos - selfPos;
            if (toTarget.sqrMagnitude > 1e-4f)
            {
                seek = toTarget.normalized * seekWeight;
            }

            Vector2 separation = Vector2.zero;
            float rSq = separationRadius * separationRadius;
            if (neighborPositions != null && separationRadius > 0.01f)
            {
                int count = 0;
                for (int i = 0; i < neighborPositions.Count; i++)
                {
                    Vector2 offset = selfPos - neighborPositions[i];
                    float dSq = offset.sqrMagnitude;
                    if (dSq > 1e-6f && dSq < rSq)
                    {
                        float d = Mathf.Sqrt(dSq);
                        separation += (offset / d) * (1f - d / separationRadius);
                        count++;
                    }
                }
                if (count > 0) separation = (separation / count) * separationWeight;
            }

            Vector2 combined = seek + separation;
            return combined.sqrMagnitude > 1e-4f ? combined.normalized : Vector2.zero;
        }
    }
}
