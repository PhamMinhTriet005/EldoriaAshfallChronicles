using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria
{
    /// <summary>World-anchored UI: nameplates with HP bars and elite affix tags, floating damage numbers and 3s chat bubbles.</summary>
    public class WorldUI : MonoBehaviour
    {
        UIRoot ui;
        RectTransform rt;

        class Plate { public RectTransform root; public Text name, sub; public Image fill; public RectTransform bar; public bool seen; }
        class Number { public Text t; public Vector3 world; public float life, max; public Vector2 vel; }
        class Bubble { public RectTransform root; public Text t; public Unit unit; public float life; }

        readonly Dictionary<Unit, Plate> plates = new Dictionary<Unit, Plate>();
        readonly List<Number> numbers = new List<Number>();
        readonly List<Number> pool = new List<Number>();
        readonly List<Bubble> bubbles = new List<Bubble>();

        public void Init(UIRoot u)
        {
            ui = u;
            rt = (RectTransform)transform;
            EventBus.DamageNumber += OnNumber;
            EventBus.ChatBubble += OnBubble;
        }

        public void Clear()
        {
            foreach (var p in plates.Values) if (p.root != null) Destroy(p.root.gameObject);
            plates.Clear();
            foreach (var b in bubbles) if (b.root != null) Destroy(b.root.gameObject);
            bubbles.Clear();
            foreach (var n in numbers) { n.t.gameObject.SetActive(false); pool.Add(n); }
            numbers.Clear();
        }

        bool ToLocal(Vector3 world, out Vector2 local)
        {
            local = Vector2.zero;
            var cam = CameraRig.I != null ? CameraRig.I.cam : Camera.main;
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z < 0 || sp.x < -100 || sp.x > Screen.width + 100 || sp.y < -100 || sp.y > Screen.height + 100) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, sp, null, out local);
        }

        Plate MakePlate(Unit u)
        {
            var p = new Plate();
            p.root = UIK.Node(rt, "Plate_" + u.displayName);
            p.root.anchorMin = p.root.anchorMax = new Vector2(0.5f, 0.5f);
            p.root.sizeDelta = new Vector2(200, 40);
            p.name = UIK.Label(p.root, "", 15, u.nameColor, TextAnchor.LowerCenter, FontStyle.Bold);
            UIK.Place(p.name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(320, 20));
            p.sub = UIK.Label(p.root, "", 12, Pal.TextDim, TextAnchor.LowerCenter);
            UIK.Place(p.sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 26), new Vector2(360, 18));
            RectTransform bar;
            p.fill = UIK.Bar(p.root, "HP", new Color(0, 0, 0, 0.7f), u.team == Team.Players ? Pal.Heal : Pal.Red, out bar);
            UIK.Place(bar, new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(64, 7));
            p.bar = bar;
            return p;
        }

        void LateUpdate()
        {
            if (Game.I == null || Game.I.screen != GameScreen.InWorld) { if (plates.Count > 0) Clear(); return; }
            foreach (var p in plates.Values) p.seen = false;
            var me = Game.I.player;
            foreach (var u in Unit.All)
            {
                if (u == null || (!u.showName && !u.showHpBar)) continue;
                if (u.isBoss) continue;
                bool isMe = u == me;
                float top = u.body != null ? u.body.bounds.max.y + 0.15f : u.Pos.y + 1.2f;
                Vector2 local;
                if (!ToLocal(new Vector3(u.Pos.x, top, 0), out local)) continue;
                Plate p;
                if (!plates.TryGetValue(u, out p)) { p = MakePlate(u); plates[u] = p; }
                p.seen = true;
                p.root.gameObject.SetActive(true);
                p.root.anchoredPosition = local + new Vector2(0, 8);
                bool hostile = me != null && me.IsHostileTo(u);
                string nm = u.displayName;
                if (u.team == Team.Players && u.pvpFlagged && ZoneController.PvPAllowed) nm = "<color=#D91E36>[PvP]</color> " + nm;
                p.name.text = isMe ? "" : nm;
                p.name.color = hostile && u.team == Team.Players ? Pal.Red : u.nameColor;
                p.sub.text = isMe ? "" : u.subtitle;
                p.sub.color = u.subtitle.StartsWith("Corrupted") ? Pal.Gold : Pal.TextDim;
                bool showBar = u.showHpBar && !u.isDead && (u.team == Team.Monsters || u.HPFrac < 0.999f || isMe);
                p.bar.gameObject.SetActive(showBar);
                if (showBar) UIK.SetFill(p.fill, u.HPFrac);
                if (u.isDead) p.name.color = Pal.TextDim;
            }
            var remove = new List<Unit>();
            foreach (var kv in plates)
            {
                if (kv.Key == null) { if (kv.Value.root != null) Destroy(kv.Value.root.gameObject); remove.Add(kv.Key); continue; }
                if (!kv.Value.seen && kv.Value.root != null) kv.Value.root.gameObject.SetActive(false);
            }
            foreach (var k in remove) plates.Remove(k);
            // purge entries whose Unit object was destroyed (Unity null)
            var dead = new List<Unit>();
            foreach (var k in plates.Keys) if (k == null) dead.Add(k);
            foreach (var k in dead) { if (plates[k].root != null) Destroy(plates[k].root.gameObject); plates.Remove(k); }

            // damage numbers
            float dt = Time.unscaledDeltaTime;
            for (int i = numbers.Count - 1; i >= 0; i--)
            {
                var n = numbers[i];
                n.life -= dt;
                n.world += (Vector3)(n.vel * dt);
                n.vel.y -= dt * 1.5f;
                Vector2 local;
                if (n.life <= 0f || !ToLocal(n.world, out local))
                {
                    n.t.gameObject.SetActive(false);
                    numbers.RemoveAt(i);
                    pool.Add(n);
                    continue;
                }
                n.t.rectTransform.anchoredPosition = local;
                var c = n.t.color; c.a = Mathf.Clamp01(n.life / (n.max * 0.4f)); n.t.color = c;
            }

            // chat bubbles
            for (int i = bubbles.Count - 1; i >= 0; i--)
            {
                var b = bubbles[i];
                b.life -= dt;
                Vector2 local;
                if (b.life <= 0f || b.unit == null || !ToLocal(new Vector3(b.unit.Pos.x, b.unit.Pos.y + 2.2f, 0), out local))
                {
                    if (b.life <= 0f || b.unit == null) { Destroy(b.root.gameObject); bubbles.RemoveAt(i); }
                    else b.root.gameObject.SetActive(false);
                    continue;
                }
                b.root.gameObject.SetActive(true);
                b.root.anchoredPosition = local + new Vector2(0, 30);
            }
        }

        void OnNumber(Vector3 world, string text, Color c, bool big)
        {
            Number n;
            if (pool.Count > 0) { n = pool[pool.Count - 1]; pool.RemoveAt(pool.Count - 1); }
            else
            {
                n = new Number();
                n.t = UIK.Label(rt, "", 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                n.t.rectTransform.anchorMin = n.t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                n.t.rectTransform.sizeDelta = new Vector2(260, 30);
                var o = n.t.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0, 0, 0, 0.9f);
            }
            if (numbers.Count > 80) return;
            n.t.gameObject.SetActive(true);
            n.t.text = text;
            n.t.color = c;
            n.t.fontSize = big ? 26 : 19;
            n.world = world;
            n.max = n.life = big ? 1.1f : 0.85f;
            n.vel = new Vector2(Random.Range(-0.6f, 0.6f), 2.4f);
            numbers.Add(n);
        }

        void OnBubble(Unit u, string text)
        {
            foreach (var old in bubbles) if (old.unit == u) old.life = 0f;
            var b = new Bubble();
            b.unit = u;
            b.life = 3f; // 3-second floating chat bubble (GDD 2.4)
            var bg = UIK.Img(rt, "Bubble", new Color(0.05f, 0.05f, 0.08f, 0.85f));
            b.root = bg.rectTransform;
            b.root.anchorMin = b.root.anchorMax = new Vector2(0.5f, 0.5f);
            int len = Mathf.Clamp(text.Length, 4, 46);
            b.root.sizeDelta = new Vector2(len * 9 + 24, text.Length > 46 ? 52 : 30);
            var o = bg.gameObject.AddComponent<Outline>(); o.effectColor = Pal.PanelBorder;
            b.t = UIK.Label(b.root, text, 15, Color.white, TextAnchor.MiddleCenter);
            UIK.Stretch(b.t.rectTransform, 8, 8, 2, 2);
            bubbles.Add(b);
        }
    }
}
