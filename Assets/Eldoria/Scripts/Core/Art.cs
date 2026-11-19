using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// Runtime sprite database. Textures are loaded from Resources/Sprites and turned into sprites at 16 PPU
    /// (16x16 px = 1 world unit, GDD 6.1). Procedural shapes (telegraph circles, cones, rings, glows) are generated here.
    /// </summary>
    public static class Art
    {
        public const float PPU = 16f;
        static Dictionary<string, Sprite> sprites;
        static readonly Dictionary<string, Sprite[]> anims = new Dictionary<string, Sprite[]>();
        static readonly Dictionary<int, Sprite> cones = new Dictionary<int, Sprite>();

        public static Material SpriteMat;
        public static Material AdditiveMat;
        public static Sprite Pixel, Circle, SoftCircle, Ring, Square, Beam, Arrow, ShieldIcon, AmuletIcon, Spark, Tether;

        public static bool Ready { get { return sprites != null; } }

        /// <summary>Clears caches (needed when "Enter Play Mode Options" disables domain reload).</summary>
        public static void ResetStatics()
        {
            sprites = null;
            anims.Clear();
            cones.Clear();
            SpriteMat = AdditiveMat = null;
        }

        public static void Init()
        {
            if (sprites != null) return;
            sprites = new Dictionary<string, Sprite>();
            var textures = Resources.LoadAll<Texture2D>("Sprites");
            foreach (var tex in textures)
            {
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                string n = tex.name;
                Vector2 pivot = new Vector2(0.5f, 0.5f);
                if (n.Contains("_anim_f") && !n.StartsWith("floor_spikes") && !n.StartsWith("chest") && !n.StartsWith("coin") && !n.StartsWith("wall_"))
                    pivot = new Vector2(0.5f, 0f);
                if (n.StartsWith("weapon_")) pivot = new Vector2(0.5f, 0.1f);
                var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, PPU, 0, SpriteMeshType.FullRect);
                s.name = n;
                sprites[n] = s;
            }
            if (textures.Length == 0)
                Debug.LogWarning("[Eldoria] No sprites found in Resources/Sprites. Make sure the art folder was imported.");

            var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Eldoria/Sprite");
            if (sh != null) SpriteMat = new Material(sh);
            var ad = Shader.Find("Eldoria/SpriteAdditive");
            if (ad != null) AdditiveMat = new Material(ad);
            if (AdditiveMat == null) AdditiveMat = SpriteMat;

            Pixel = MakeSolid(4, Color.white, 4);
            Square = MakeSolid(16, Color.white, 16);
            Circle = MakeCircle(64, false);
            SoftCircle = MakeCircle(64, true);
            Ring = MakeRing(128, 5);
            Beam = MakeBeam();
            Arrow = MakeArrow();
            Spark = MakeSpark();
            ShieldIcon = MakeShieldIcon();
            AmuletIcon = MakeAmuletIcon();
            Tether = MakeSolid(4, Color.white, 4);
        }

        public static Sprite Get(string name)
        {
            if (sprites == null) Init();
            Sprite s;
            if (name != null && sprites.TryGetValue(name, out s)) return s;
            return null;
        }

        /// <summary>Returns ordered animation frames for a prefix such as "knight_m_run_anim".</summary>
        public static Sprite[] Anim(string prefix)
        {
            if (sprites == null) Init();
            Sprite[] cached;
            if (anims.TryGetValue(prefix, out cached)) return cached;
            var list = new List<KeyValuePair<int, Sprite>>();
            string p = prefix + "_f";
            foreach (var kv in sprites)
            {
                if (!kv.Key.StartsWith(p)) continue;
                int idx;
                if (int.TryParse(kv.Key.Substring(p.Length), out idx)) list.Add(new KeyValuePair<int, Sprite>(idx, kv.Value));
            }
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            var arr = new Sprite[list.Count];
            for (int i = 0; i < list.Count; i++) arr[i] = list[i].Value;
            anims[prefix] = arr;
            return arr;
        }

        public static Sprite First(string prefix)
        {
            var a = Anim(prefix);
            return a.Length > 0 ? a[0] : Get(prefix);
        }

        // ---------- Procedural sprites ----------

        static Texture2D NewTex(int w, int h, FilterMode f)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.filterMode = f;
            t.wrapMode = TextureWrapMode.Clamp;
            return t;
        }

        static Sprite MakeSolid(int size, Color c, float ppu)
        {
            var t = NewTex(size, size, FilterMode.Point);
            var px = new Color[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), ppu);
        }

        /// <summary>Circle of diameter 1 world unit.</summary>
        static Sprite MakeCircle(int size, bool soft)
        {
            var t = NewTex(size, size, soft ? FilterMode.Bilinear : FilterMode.Point);
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                    float a = soft ? Mathf.Clamp01(1f - d) : (d <= 1f ? 1f : 0f);
                    if (soft) a = a * a;
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        static Sprite MakeRing(int size, int thickness)
        {
            var t = NewTex(size, size, FilterMode.Bilinear);
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    float a = (d <= r && d >= r - thickness) ? 1f : 0f;
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>Sector cone pointing +X with radius 1 world unit, pivot at the apex.</summary>
        public static Sprite Cone(float angleDeg)
        {
            int key = Mathf.RoundToInt(angleDeg);
            Sprite s;
            if (cones.TryGetValue(key, out s)) return s;
            int size = 128;
            var t = NewTex(size, size, FilterMode.Bilinear);
            float half = angleDeg * 0.5f;
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 d = new Vector2(x + 0.5f - r, y + 0.5f - r);
                    float dist = d.magnitude;
                    float ang = Mathf.Abs(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    float a = (dist <= r && ang <= half) ? 1f : 0f;
                    if (a > 0 && (dist > r - 3 || ang > half - 2.5f)) a = 1f; else if (a > 0) a = 0.55f;
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            s = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size * 0.5f);
            cones[key] = s;
            return s;
        }

        static Sprite MakeBeam()
        {
            int w = 8, h = 64;
            var t = NewTex(w, h, FilterMode.Bilinear);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float fx = 1f - Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                    float fy = 1f - (float)y / h;
                    t.SetPixel(x, y, new Color(1, 1, 1, fx * fy));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), 16);
        }

        static Sprite MakeArrow()
        {
            var t = NewTex(12, 3, FilterMode.Point);
            var clear = new Color(0, 0, 0, 0);
            for (int y = 0; y < 3; y++) for (int x = 0; x < 12; x++) t.SetPixel(x, y, clear);
            for (int x = 0; x < 9; x++) t.SetPixel(x, 1, Pal.Hex("8B5A2B"));
            t.SetPixel(0, 0, Color.white); t.SetPixel(0, 2, Color.white); t.SetPixel(1, 0, Color.white); t.SetPixel(1, 2, Color.white);
            for (int x = 9; x < 12; x++) t.SetPixel(x, 1, Pal.Ember);
            t.SetPixel(10, 0, Pal.Ember); t.SetPixel(10, 2, Pal.Ember);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, 12, 3), new Vector2(0.5f, 0.5f), 16);
        }

        static Sprite MakeSpark()
        {
            int s = 8;
            var t = NewTex(s, s, FilterMode.Point);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    bool on = (x == 3 || x == 4) || (y == 3 || y == 4);
                    float d = Mathf.Abs(x - 3.5f) + Mathf.Abs(y - 3.5f);
                    t.SetPixel(x, y, new Color(1, 1, 1, on && d < 4.5f ? 1f : 0f));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16);
        }

        static Sprite MakeShieldIcon()
        {
            int s = 16;
            var t = NewTex(s, s, FilterMode.Point);
            Color body = Pal.Hex("8E95A8"), rim = Pal.Hex("D7DBE6"), clear = new Color(0, 0, 0, 0);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float cx = Mathf.Abs(x - 7.5f);
                    float width = y > 6 ? 6.5f : 6.5f * (y / 6.5f);
                    bool inside = y >= 1 && y <= 14 && cx <= width;
                    bool edge = inside && (cx > width - 1.2f || y == 14 || y == 1);
                    t.SetPixel(x, y, inside ? (edge ? rim : body) : clear);
                }
            for (int y = 3; y < 13; y++) t.SetPixel(7, y, Pal.Ember);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16);
        }

        static Sprite MakeAmuletIcon()
        {
            int s = 16;
            var t = NewTex(s, s, FilterMode.Point);
            var clear = new Color(0, 0, 0, 0);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(7.5f, 5.5f));
                    Color c = clear;
                    if (d < 4.2f) c = d < 2.4f ? Pal.Ember : Pal.Gold;
                    float chain = Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(7.5f, 9f)) - 5.5f);
                    if (y > 8 && chain < 0.6f) c = Pal.Hex("B9B9B9");
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 16);
        }

        /// <summary>Generates a top-down minimap texture from a walkability grid.</summary>
        public static Texture2D MapTexture(bool[,] walk, int w, int h)
        {
            var t = NewTex(w, h, FilterMode.Point);
            Color floor = Pal.Hex("5A5D70"), wall = Pal.Hex("1C1D25");
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    t.SetPixel(x, y, walk[x, y] ? floor : wall);
            t.Apply();
            return t;
        }
    }
}
