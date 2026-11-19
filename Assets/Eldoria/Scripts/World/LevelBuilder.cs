using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Eldoria
{
    /// <summary>
    /// Builds a level from an ASCII layout into Unity Tilemaps (16×16 tiles, 1 cell = 1 world unit) with a
    /// TilemapCollider2D on the Obstacle layer. Exposes the walkability grid for A* and marker positions for spawns.
    /// </summary>
    public class LevelBuilder : MonoBehaviour
    {
        public int width, height;
        bool[,] walk;
        char[,] cells;
        readonly Dictionary<char, List<Vector2>> markers = new Dictionary<char, List<Vector2>>();
        static readonly Dictionary<Sprite, Tile> tileCache = new Dictionary<Sprite, Tile>();
        static readonly Dictionary<Sprite, Tile> solidCache = new Dictionary<Sprite, Tile>();
        public Texture2D minimap;

        public static void ResetStatics() { tileCache.Clear(); solidCache.Clear(); }

        public static bool IsWallChar(char c) { return c == '#' || c == 'b' || c == 'f' || c == 'g'; }
        public static bool IsFloorChar(char c) { return c != ' ' && !IsWallChar(c); }

        public static LevelBuilder Build(Transform parent, string[] rows, Color floorTint, Color wallTint, string bannerColor)
        {
            var go = new GameObject("Level");
            go.transform.SetParent(parent, false);
            var grid = go.AddComponent<Grid>();
            grid.cellSize = new Vector3(1, 1, 0);
            var lb = go.AddComponent<LevelBuilder>();
            lb.Parse(rows);

            var floor = lb.MakeMap("Floor", -30000, false);
            var walls = lb.MakeMap("Walls", -29000, true);
            var tops = lb.MakeMap("WallTops", -28990, false);
            floor.color = floorTint;
            walls.color = wallTint;
            tops.color = wallTint;

            var floorSprites = new List<Sprite>();
            for (int i = 1; i <= 8; i++) { var s = Art.Get("floor_" + i); if (s != null) floorSprites.Add(s); }
            Sprite wallMid = Art.Get("wall_mid"), wallTop = Art.Get("wall_top_mid");
            Sprite banner = Art.Get("wall_banner_" + bannerColor) ?? wallMid;
            Sprite fountain = Art.Get("wall_fountain_mid_red") ?? wallMid;
            Sprite grate = Art.Get("wall_grate_1") ?? wallMid;
            Sprite dark = Art.Square;

            var rnd = new System.Random(rows.Length * 7919 + rows[0].Length);
            for (int y = 0; y < lb.height; y++)
                for (int x = 0; x < lb.width; x++)
                {
                    char c = lb.cells[x, y];
                    var pos = new Vector3Int(x, y, 0);
                    if (IsFloorChar(c) && floorSprites.Count > 0)
                    {
                        int idx = rnd.NextDouble() < 0.7 ? 0 : rnd.Next(floorSprites.Count);
                        floor.SetTile(pos, TileFor(floorSprites[idx], Tile.ColliderType.None));
                    }
                    else if (IsWallChar(c))
                    {
                        bool floorBelow = y > 0 && IsFloorChar(lb.cells[x, y - 1]);
                        bool floorAbove = y < lb.height - 1 && IsFloorChar(lb.cells[x, y + 1]);
                        Sprite s;
                        if (floorBelow)
                        {
                            s = c == 'b' ? banner : c == 'f' ? fountain : c == 'g' ? grate : wallMid;
                            if (c == '#' && rnd.NextDouble() < 0.06) s = Art.Get("wall_hole_1") ?? wallMid;
                        }
                        else s = dark;
                        if (s == null) s = dark;
                        walls.SetTile(pos, TileFor(s, Tile.ColliderType.Grid));
                        if (s == dark) walls.SetColor(pos, Pal.Hex("1B1C24"));
                        if (floorBelow && wallTop != null && y < lb.height - 1)
                        {
                            tops.SetTile(new Vector3Int(x, y + 1, 0), TileFor(wallTop, Tile.ColliderType.None));
                        }
                        else if (floorAbove && wallTop != null)
                        {
                            tops.SetTile(pos, TileFor(wallTop, Tile.ColliderType.None));
                        }
                    }
                }

            foreach (var tm in new[] { walls, tops })
            {
                // allow per-tile color overrides
                tm.RefreshAllTiles();
            }

            var col = walls.gameObject.AddComponent<TilemapCollider2D>();
            walls.gameObject.layer = Layers.Obstacle;
            lb.minimap = Art.MapTexture(lb.walk, lb.width, lb.height);
            return lb;
        }

        static Tile TileFor(Sprite s, Tile.ColliderType col)
        {
            Tile t;
            var cache = col == Tile.ColliderType.None ? tileCache : solidCache;
            if (cache.TryGetValue(s, out t) && t != null) return t;
            t = ScriptableObject.CreateInstance<Tile>();
            t.sprite = s;
            t.colliderType = col;
            t.flags = TileFlags.None;
            t.color = Color.white;
            cache[s] = t;
            return t;
        }

        Tilemap MakeMap(string name, int order, bool solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var tm = go.AddComponent<Tilemap>();
            var r = go.AddComponent<TilemapRenderer>();
            r.sortingOrder = order;
            if (Art.SpriteMat != null) r.sharedMaterial = Art.SpriteMat;
            return tm;
        }

        void Parse(string[] rows)
        {
            height = rows.Length;
            width = 0;
            foreach (var r in rows) width = Mathf.Max(width, r.Length);
            cells = new char[width, height];
            walk = new bool[width, height];
            for (int row = 0; row < height; row++)
            {
                int y = height - 1 - row;
                for (int x = 0; x < width; x++)
                {
                    char c = x < rows[row].Length ? rows[row][x] : ' ';
                    cells[x, y] = c;
                    walk[x, y] = IsFloorChar(c);
                    if (IsFloorChar(c) && c != '.')
                    {
                        List<Vector2> list;
                        if (!markers.TryGetValue(c, out list)) { list = new List<Vector2>(); markers[c] = list; }
                        list.Add(CellToWorld(x, y));
                    }
                }
            }
        }

        public List<Vector2> Markers(char c)
        {
            List<Vector2> list;
            return markers.TryGetValue(c, out list) ? list : new List<Vector2>();
        }

        public Vector2 Marker(char c, Vector2 fallback)
        {
            var l = Markers(c);
            return l.Count > 0 ? l[0] : fallback;
        }

        public Vector2Int WorldToCell(Vector2 w) { return new Vector2Int(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y)); }
        public Vector2 CellToWorld(int x, int y) { return new Vector2(x + 0.5f, y + 0.5f); }

        public bool Walkable(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return false;
            return walk[x, y];
        }

        public bool WalkableWorld(Vector2 w) { var c = WorldToCell(w); return Walkable(c.x, c.y); }

        /// <summary>Closes a cell for pathfinding (gates).</summary>
        public void SetBlocked(Vector2 w, bool blocked)
        {
            var c = WorldToCell(w);
            if (c.x < 0 || c.y < 0 || c.x >= width || c.y >= height) return;
            walk[c.x, c.y] = !blocked;
        }

        public Vector2 RandomFloor(Vector2 near, float radius)
        {
            for (int i = 0; i < 30; i++)
            {
                Vector2 p = near + Random.insideUnitCircle * radius;
                if (WalkableWorld(p)) return p;
            }
            return near;
        }
    }
}
