using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    // =====================================================================
    //  Hierarchical Finite State Machine (GDD 3.4 Tier 2 / Tier 4)
    // =====================================================================

    public class HState
    {
        public string name;
        public System.Action enter, exit;
        public System.Action<float> tick;
        public HStateMachine child;   // nested sub-machine (hierarchy)
        public HState(string n) { name = n; }
    }

    public class HStateMachine
    {
        public HState current;
        public float timeInState;

        public void Change(HState s)
        {
            if (s == current) return;
            if (current != null && current.exit != null) current.exit();
            current = s;
            timeInState = 0f;
            if (current != null && current.enter != null) current.enter();
        }

        public void Tick(float dt)
        {
            if (current == null) return;
            timeInState += dt;
            if (current.tick != null) current.tick(dt);
            if (current.child != null) current.child.Tick(dt);
        }

        public string Path
        {
            get
            {
                if (current == null) return "-";
                return current.child != null ? current.name + "/" + current.child.Path : current.name;
            }
        }
    }

    // =====================================================================
    //  A* grid pathfinding (8-directional, no corner cutting)
    // =====================================================================

    public static class AStar
    {
        class Node { public int x, y; public float g, f; public Node parent; public int heapIndex; }

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        public static bool FindPath(LevelBuilder lv, Vector2 fromWorld, Vector2 toWorld, List<Vector2> result, int maxNodes = 3000)
        {
            result.Clear();
            if (lv == null) return false;
            Vector2Int s = lv.WorldToCell(fromWorld), g = lv.WorldToCell(toWorld);
            if (!lv.Walkable(g.x, g.y))
            {
                // find nearest walkable cell to goal
                bool found = false;
                for (int r = 1; r <= 3 && !found; r++)
                    for (int dx = -r; dx <= r && !found; dx++)
                        for (int dy = -r; dy <= r && !found; dy++)
                            if (lv.Walkable(g.x + dx, g.y + dy)) { g = new Vector2Int(g.x + dx, g.y + dy); found = true; }
                if (!found) return false;
            }
            if (!lv.Walkable(s.x, s.y)) return false;
            if (s == g) { result.Add(lv.CellToWorld(g.x, g.y)); return true; }

            var open = new MinHeap();
            var all = new Dictionary<int, Node>();
            var closed = new HashSet<int>();
            int W = lv.width;
            var start = new Node { x = s.x, y = s.y, g = 0, f = H(s.x, s.y, g.x, g.y) };
            all[s.y * W + s.x] = start;
            open.Push(start);
            int expanded = 0;
            while (open.Count > 0 && expanded < maxNodes)
            {
                var cur = open.Pop();
                int ck = cur.y * W + cur.x;
                if (closed.Contains(ck)) continue;
                closed.Add(ck);
                expanded++;
                if (cur.x == g.x && cur.y == g.y)
                {
                    var stack = new List<Vector2>();
                    for (var n = cur; n != null; n = n.parent) stack.Add(lv.CellToWorld(n.x, n.y));
                    stack.Reverse();
                    result.AddRange(stack);
                    return true;
                }
                for (int i = 0; i < 8; i++)
                {
                    int nx = cur.x + DX[i], ny = cur.y + DY[i];
                    if (!lv.Walkable(nx, ny)) continue;
                    if (i >= 4 && (!lv.Walkable(cur.x + DX[i], cur.y) || !lv.Walkable(cur.x, cur.y + DY[i]))) continue;
                    int nk = ny * W + nx;
                    if (closed.Contains(nk)) continue;
                    float cost = cur.g + (i >= 4 ? 1.4142f : 1f);
                    Node nn;
                    if (!all.TryGetValue(nk, out nn))
                    {
                        nn = new Node { x = nx, y = ny, g = float.MaxValue };
                        all[nk] = nn;
                    }
                    if (cost < nn.g)
                    {
                        nn.g = cost;
                        nn.f = cost + H(nx, ny, g.x, g.y);
                        nn.parent = cur;
                        open.Push(nn);
                    }
                }
            }
            return false;
        }

        static float H(int x, int y, int gx, int gy)
        {
            int dx = Mathf.Abs(x - gx), dy = Mathf.Abs(y - gy);
            return (dx + dy) + (1.4142f - 2f) * Mathf.Min(dx, dy); // octile distance
        }

        class MinHeap
        {
            readonly List<Node> items = new List<Node>();
            public int Count { get { return items.Count; } }
            public void Push(Node n)
            {
                items.Add(n);
                int i = items.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (items[p].f <= items[i].f) break;
                    var t = items[p]; items[p] = items[i]; items[i] = t;
                    i = p;
                }
            }
            public Node Pop()
            {
                var top = items[0];
                int last = items.Count - 1;
                items[0] = items[last];
                items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < items.Count && items[l].f < items[m].f) m = l;
                    if (r < items.Count && items[r].f < items[m].f) m = r;
                    if (m == i) break;
                    var t = items[m]; items[m] = items[i]; items[i] = t;
                    i = m;
                }
                return top;
            }
        }
    }

    /// <summary>Path-following helper: direct steering when line of sight is clear, A* otherwise.</summary>
    public class Navigator
    {
        readonly List<Vector2> path = new List<Vector2>();
        int index;
        float repath;
        Vector2 lastGoal;

        public Vector2 DirectionTo(Unit self, Vector2 goal, float dt)
        {
            Vector2 from = self.Pos + Vector2.up * 0.2f;
            if (CombatQuery.HasLoS(from, goal + Vector2.up * 0.2f) && FreeCorridor(self, goal))
            {
                path.Clear();
                Vector2 d = goal - self.Pos;
                return d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.zero;
            }
            repath -= dt;
            if (repath <= 0f || path.Count == 0 || Vector2.Distance(goal, lastGoal) > 1.5f)
            {
                repath = 0.5f;
                lastGoal = goal;
                var lv = ZoneController.Current != null ? ZoneController.Current.level : null;
                if (AStar.FindPath(lv, self.Pos, goal, path)) index = path.Count > 1 ? 1 : 0;
                else path.Clear();
            }
            if (path.Count == 0)
            {
                Vector2 d = goal - self.Pos;
                return d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.zero;
            }
            while (index < path.Count - 1 && Vector2.Distance(self.Pos, path[index]) < 0.45f) index++;
            Vector2 dir = path[Mathf.Min(index, path.Count - 1)] - self.Pos;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.zero;
        }

        static bool FreeCorridor(Unit self, Vector2 goal)
        {
            Vector2 d = goal - self.Pos;
            float len = d.magnitude;
            if (len < 0.05f) return true;
            var hit = Physics2D.CircleCast(self.Pos + Vector2.up * 0.2f, self.radius * 0.9f, d / len, len, Layers.ObstacleMask);
            return hit.collider == null;
        }
    }

    // =====================================================================
    //  Squad blackboard (Tank / Healer / DPS synergy)
    // =====================================================================

    public class Squad
    {
        public readonly List<EnemyUnit> members = new List<EnemyUnit>();
        public Vector2 lastKnownPlayer;
        public Unit focusTarget;
        public bool alerted;

        public void Add(EnemyUnit e) { members.Add(e); e.squad = this; }

        public EnemyUnit Tank
        {
            get
            {
                foreach (var m in members) if (m != null && !m.isDead && m.Role == AIRole.Tank) return m;
                return null;
            }
        }

        public bool HadTank
        {
            get { foreach (var m in members) if (m != null && m.Role == AIRole.Tank) return true; return false; }
        }

        public EnemyUnit LowestHPAlly(EnemyUnit except, Vector2 near, float range)
        {
            EnemyUnit best = null;
            float bf = 0.999f;
            foreach (var m in members)
            {
                if (m == null || m.isDead || m == except) continue;
                if (Vector2.Distance(m.Pos, near) > range) continue;
                if (m.HPFrac < bf) { bf = m.HPFrac; best = m; }
            }
            if (best == null && except != null && except.HPFrac < 0.999f) best = except;
            return best;
        }

        /// <summary>Centroid of ranged/healer units the Tank should protect.</summary>
        public bool BacklineCentroid(out Vector2 c)
        {
            c = Vector2.zero;
            int n = 0;
            foreach (var m in members)
            {
                if (m == null || m.isDead) continue;
                if (m.Role == AIRole.Healer || m.Role == AIRole.Ranged) { c += m.Pos; n++; }
            }
            if (n == 0) return false;
            c /= n;
            return true;
        }

        public void Alert(Unit target)
        {
            alerted = true;
            focusTarget = target;
            if (target != null) lastKnownPlayer = target.Pos;
            foreach (var m in members) if (m != null && !m.isDead) m.Activate();
        }
    }
}
