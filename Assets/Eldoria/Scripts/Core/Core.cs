using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>Physics layer indices (named in ProjectSettings/TagManager, but used numerically so the code never depends on names).</summary>
    public static class Layers
    {
        public const int Default = 0;
        public const int Player = 6;
        public const int Enemy = 7;
        public const int Obstacle = 8;
        public const int Projectile = 9;
        public const int Dodging = 10;
        public const int Interactable = 11;

        public static int ObstacleMask { get { return 1 << Obstacle; } }

        public static void SetupCollisionMatrix()
        {
            Physics2D.gravity = Vector2.zero;
            // Players never body-block each other (shared online world feel).
            Physics2D.IgnoreLayerCollision(Player, Player, true);
            // Dodging units ignore all unit collision but still collide with walls.
            Physics2D.IgnoreLayerCollision(Dodging, Player, true);
            Physics2D.IgnoreLayerCollision(Dodging, Enemy, true);
            Physics2D.IgnoreLayerCollision(Dodging, Dodging, true);
            Physics2D.IgnoreLayerCollision(Dodging, Obstacle, false);
            Physics2D.IgnoreLayerCollision(Projectile, Player, true);
            Physics2D.IgnoreLayerCollision(Projectile, Enemy, true);
            Physics2D.IgnoreLayerCollision(Interactable, Player, true);
            Physics2D.IgnoreLayerCollision(Interactable, Enemy, true);
        }
    }

    /// <summary>Core color palette (GDD Table 6.1).</summary>
    public static class Pal
    {
        public static readonly Color Charcoal = Hex("2B2D38");
        public static readonly Color Moss = Hex("3A5F43");
        public static readonly Color Ember = Hex("FF6B1A");
        public static readonly Color Azure = Hex("00A8E8");
        public static readonly Color Gold = Hex("F4C430");
        public static readonly Color Red = Hex("D91E36");
        public static readonly Color Void = Hex("14151B");
        public static readonly Color PanelBg = new Color(0.08f, 0.08f, 0.11f, 0.94f);
        public static readonly Color PanelBorder = Hex("4A4C5C");
        public static readonly Color TextDim = Hex("A8A9B4");
        public static readonly Color Heal = Hex("6FE36F");
        public static readonly Color Magic = Hex("5A8DFF");
        public static readonly Color Common = Hex("E6E6E6");
        public static readonly Color Shield = Hex("9FD8FF");
        public static readonly Color AshesOrder = Hex("C9C2B0");
        public static readonly Color EmberVanguard = Hex("FF8A3D");

        public static Color Hex(string hex)
        {
            Color c;
            if (ColorUtility.TryParseHtmlString("#" + hex, out c)) return c;
            return Color.magenta;
        }

        public static Color WithA(this Color c, float a) { c.a = a; return c; }

        public static string Tag(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }
    }

    /// <summary>Lightweight global event bus decoupling gameplay modules from presentation (GDD Fig 7.1).</summary>
    public static class EventBus
    {
        public static System.Action<Vector3, string, Color, bool> DamageNumber;
        public static System.Action<string, Color> Toast;
        public static System.Action<Unit, Unit> UnitDied;
        public static System.Action<ChatMessage> Chat;
        public static System.Action InventoryChanged;
        public static System.Action StatsChanged;
        public static System.Action CurrencyChanged;
        public static System.Action<int> LevelUp;
        public static System.Action<Unit, string> ChatBubble;
        public static System.Action PartyChanged;
        public static System.Action ZoneLoaded;

        public static void ResetStatics()
        {
            DamageNumber = null; Toast = null; UnitDied = null; Chat = null; InventoryChanged = null; StatsChanged = null;
            CurrencyChanged = null; LevelUp = null; ChatBubble = null; PartyChanged = null; ZoneLoaded = null;
        }

        public static void ShowToast(string text, Color c) { if (Toast != null) Toast(text, c); }
        public static void ShowNumber(Vector3 pos, string text, Color c, bool big) { if (DamageNumber != null) DamageNumber(pos, text, c, big); }
        public static void FireInventory() { if (InventoryChanged != null) InventoryChanged(); }
        public static void FireStats() { if (StatsChanged != null) StatsChanged(); }
        public static void FireCurrency() { if (CurrencyChanged != null) CurrencyChanged(); }
    }

    public static class Util
    {
        public static Vector2 Rotate(Vector2 v, float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        public static float Angle(Vector2 v) { return Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg; }

        public static Vector2 RandomInCircle(float r) { return Random.insideUnitCircle * r; }

        public static T Pick<T>(IList<T> list) { return list[Random.Range(0, list.Count)]; }

        public static GameObject Spawn(string name, Vector3 pos, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent == null && ZoneController.Current != null) parent = ZoneController.Current.transform;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go;
        }

        public static SpriteRenderer AddSprite(GameObject go, Sprite s, int order = 0)
        {
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sortingOrder = order;
            if (Art.SpriteMat != null) sr.sharedMaterial = Art.SpriteMat;
            return sr;
        }

        public static SpriteRenderer AddChildSprite(Transform parent, string name, Sprite s, Vector3 localPos, int order = 0, bool additive = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sortingOrder = order;
            if (additive && Art.AdditiveMat != null) sr.sharedMaterial = Art.AdditiveMat;
            else if (Art.SpriteMat != null) sr.sharedMaterial = Art.SpriteMat;
            return sr;
        }

        public static string FormatTime(float seconds)
        {
            if (seconds < 0) seconds = 0;
            int m = (int)(seconds / 60f);
            int s = (int)(seconds % 60f);
            return m.ToString("00") + ":" + s.ToString("00");
        }

        public static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len = ab.sqrMagnitude;
            if (len < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
            return Vector2.Distance(p, a + ab * t);
        }
    }

    /// <summary>Y-sorting for top-down depth. Lower on screen = drawn in front.</summary>
    public class SortByY : MonoBehaviour
    {
        public List<SpriteRenderer> renderers = new List<SpriteRenderer>();
        public List<int> offsets = new List<int>();
        public float yOffset;

        public void Add(SpriteRenderer sr, int offset)
        {
            renderers.Add(sr);
            offsets.Add(offset);
        }

        void LateUpdate()
        {
            int baseOrder = Mathf.RoundToInt(-(transform.position.y + yOffset) * 20f);
            for (int i = 0; i < renderers.Count; i++)
                if (renderers[i] != null) renderers[i].sortingOrder = baseOrder + offsets[i];
        }
    }

    /// <summary>Minimal sprite-frame animator (8–12 FPS pixel animations, GDD 6.1).</summary>
    public class SpriteAnimator : MonoBehaviour
    {
        public SpriteRenderer target;
        public float fps = 8f;
        public bool loop = true;
        public bool destroyOnEnd;
        public System.Action onComplete;
        readonly Dictionary<string, Sprite[]> clips = new Dictionary<string, Sprite[]>();
        Sprite[] current;
        string currentName;
        float t;
        bool finished;

        public void AddClip(string name, Sprite[] frames)
        {
            if (frames != null && frames.Length > 0) clips[name] = frames;
        }

        public bool HasClip(string name) { return clips.ContainsKey(name); }

        public void Play(string name, bool restart = false)
        {
            if (!restart && currentName == name) return;
            Sprite[] frames;
            if (!clips.TryGetValue(name, out frames)) return;
            current = frames;
            currentName = name;
            t = 0f;
            finished = false;
            if (target != null) target.sprite = frames[0];
        }

        public void PlayFrames(Sprite[] frames, float framesPerSecond, bool loopClip)
        {
            if (frames == null || frames.Length == 0) return;
            current = frames;
            currentName = null;
            fps = framesPerSecond;
            loop = loopClip;
            t = 0;
            finished = false;
            if (target != null) target.sprite = frames[0];
        }

        void Update()
        {
            if (current == null || target == null || finished) return;
            t += Time.deltaTime * fps;
            int idx = (int)t;
            if (idx >= current.Length)
            {
                if (loop) { t -= current.Length; idx = (int)t % current.Length; }
                else
                {
                    finished = true;
                    if (onComplete != null) onComplete();
                    if (destroyOnEnd) Destroy(gameObject);
                    return;
                }
            }
            target.sprite = current[Mathf.Clamp(idx, 0, current.Length - 1)];
        }
    }

    /// <summary>Simple timed destruction with fade.</summary>
    public class FadeAndDie : MonoBehaviour
    {
        public float life = 1f;
        public float fadeTime = 0.3f;
        public Vector3 drift;
        public float grow;
        SpriteRenderer sr;
        float t;
        Color baseColor;

        void Start()
        {
            sr = GetComponent<SpriteRenderer>();
            if (sr != null) baseColor = sr.color;
        }

        void Update()
        {
            t += Time.deltaTime;
            transform.position += drift * Time.deltaTime;
            if (grow != 0) transform.localScale += Vector3.one * grow * Time.deltaTime;
            if (sr != null && t > life - fadeTime)
            {
                float a = Mathf.Clamp01((life - t) / Mathf.Max(0.01f, fadeTime));
                sr.color = baseColor.WithA(baseColor.a * a);
            }
            if (t >= life) Destroy(gameObject);
        }
    }
}
