using System.Collections.Generic;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Shared tactical blackboard for Tier 2 HFSM Squads (GDD §3.4):
    /// coordinates Tank interception, Ash-Priest lowest-HP ally queries (every 1.0s),
    /// Tank-death Flee/Kite fallback, and shared squad aggro.
    /// </summary>
    public class SquadBlackboard
    {
        private readonly List<EnemyBase> members = new List<EnemyBase>();

        public string SquadId { get; }
        public Transform PrimaryTarget { get; private set; }
        public IReadOnlyList<EnemyBase> Members => members;

        public SquadBlackboard(string squadId = "Squad")
        {
            SquadId = squadId;
        }

        public void Register(EnemyBase enemy)
        {
            if (enemy == null || members.Contains(enemy)) return;
            members.Add(enemy);
            enemy.AssignSquad(this);
        }

        public void Unregister(EnemyBase enemy)
        {
            if (enemy != null) members.Remove(enemy);
        }

        public void BroadcastAggro(Transform target)
        {
            if (target == null) return;
            PrimaryTarget = target;
        }

        public Transform ResolveBestTarget()
        {
            if (PrimaryTarget == null) return null;
            if (!EnemyBase.IsValidPlayerTarget(PrimaryTarget))
            {
                PrimaryTarget = null;
                return null;
            }
            return PrimaryTarget;
        }

        public void ClearAggro()
        {
            PrimaryTarget = null;
        }

        public bool HasLivingTank
        {
            get
            {
                for (int i = 0; i < members.Count; i++)
                {
                    EnemyBase m = members[i];
                    if (m != null && !m.IsDead && m.Role == EnemyRole.Tank) return true;
                }
                return false;
            }
        }

        public EnemyBase GetLivingTank()
        {
            for (int i = 0; i < members.Count; i++)
            {
                EnemyBase m = members[i];
                if (m != null && !m.IsDead && m.Role == EnemyRole.Tank) return m;
            }
            return null;
        }

        public EnemyBase GetLowestHpDamagedAlly(EnemyBase exclude = null)
        {
            EnemyBase best = null;
            float lowestRatio = 1f;

            for (int i = 0; i < members.Count; i++)
            {
                EnemyBase m = members[i];
                if (m == null || m.IsDead || m == exclude) continue;
                float ratio = m.MaxHP > 0 ? (float)m.CurrentHP / m.MaxHP : 1f;
                if (ratio < 0.999f && ratio < lowestRatio)
                {
                    lowestRatio = ratio;
                    best = m;
                }
            }
            return best;
        }

        public void GetLivingBackliners(List<EnemyBase> results)
        {
            results.Clear();
            for (int i = 0; i < members.Count; i++)
            {
                EnemyBase m = members[i];
                if (m == null || m.IsDead) continue;
                if (m.Role == EnemyRole.Healer || m.Role == EnemyRole.KiterDPS) results.Add(m);
            }
        }
    }
}
