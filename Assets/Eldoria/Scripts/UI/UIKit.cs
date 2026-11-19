using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Eldoria
{
    public static class UIPointer
    {
        static readonly System.Collections.Generic.List<RaycastResult> hits = new System.Collections.Generic.List<RaycastResult>();
        static int frame = -1;
        static bool cached;

        /// <summary>True only when the pointer is over an interactive UI control (buttons, sliders, fields, scroll views).</summary>
        public static bool OverUI
        {
            get
            {
                if (frame == Time.frameCount) return cached;
                frame = Time.frameCount;
                cached = false;
                var es = EventSystem.current;
                if (es == null) return false;
                var ped = new PointerEventData(es) { position = InputMap.MouseScreen() };
                hits.Clear();
                es.RaycastAll(ped, hits);
                foreach (var h in hits)
                {
                    if (h.gameObject == null) continue;
                    if (h.gameObject.GetComponentInParent<Selectable>() != null || h.gameObject.GetComponentInParent<ScrollRect>() != null) { cached = true; break; }
                }
                return cached;
            }
        }
    }

    /// <summary>Tiny uGUI construction kit so every screen is built in code (no prefabs needed).</summary>
    public static class UIK
    {
        static Font font;
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static readonly Color Btn = Pal.Hex("2E2F3D");
        public static readonly Color BtnHover = Pal.Hex("44465A");
        public static readonly Color BtnPress = Pal.Hex("5B3A2A");
        public static readonly Color Border = Pal.Hex("6A4A36");

        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(RectTransform rt, float l = 0, float r = 0, float t = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// <summary>Anchor + pivot at the same normalized point, positioned by offset with fixed size.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image Img(Transform parent, string name, Color c, Sprite s = null, bool raycast = false)
        {
            var rt = Node(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.sprite = s;
            img.raycastTarget = raycast;
            if (s != null) img.preserveAspect = true;
            return img;
        }

        public static Image Panel(Transform parent, string name, Color bg, bool border = true)
        {
            var img = Img(parent, name, bg, null, true);
            if (border)
            {
                var o = img.gameObject.AddComponent<Outline>();
                o.effectColor = Border;
                o.effectDistance = new Vector2(2, -2);
            }
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color c, TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Node(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.fontStyle = style;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(1, -1);
            return t;
        }

        public static Button Button(Transform parent, string text, System.Action onClick, int fontSize = 18)
        {
            var img = Img(parent, "Button", Btn, null, true);
            var o = img.gameObject.AddComponent<Outline>();
            o.effectColor = Border;
            o.effectDistance = new Vector2(1, -1);
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.35f, 1.3f, 1.25f);
            cb.pressedColor = new Color(1.6f, 1.2f, 0.9f);
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            cb.colorMultiplier = 1.5f;
            b.colors = cb;
            b.targetGraphic = img;
            var t = Label(img.transform, text, fontSize, Color.white, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform, 4, 4, 2, 2);
            b.onClick.AddListener(() =>
            {
                if (Game.I != null) Game.I.audio.Play("sfx_ui_click", 0.45f, SfxBus.UI, 0.04f);
                if (onClick != null) onClick();
            });
            return b;
        }

        public static void SetButtonText(Button b, string text)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        /// <summary>Simple horizontal fill bar (HP / Ember / XP / Poise).</summary>
        public static Image Bar(Transform parent, string name, Color bg, Color fill, out RectTransform root)
        {
            var b = Img(parent, name, bg);
            root = b.rectTransform;
            var o = b.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.9f);
            o.effectDistance = new Vector2(1, -1);
            var f = Img(b.transform, "Fill", fill);
            Stretch(f.rectTransform, 1, 1, 1, 1);
            f.rectTransform.pivot = new Vector2(0, 0.5f);
            return f;
        }

        public static void SetFill(Image fill, float frac)
        {
            frac = Mathf.Clamp01(frac);
            var rt = fill.rectTransform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(frac, 1);
            rt.offsetMin = new Vector2(1, 1);
            rt.offsetMax = new Vector2(frac > 0 ? -1 : 0, -1);
        }

        public static InputField Input(Transform parent, string placeholder, int fontSize = 18)
        {
            var bg = Img(parent, "Input", Pal.Hex("1A1B23"), null, true);
            var o = bg.gameObject.AddComponent<Outline>();
            o.effectColor = Border;
            var field = bg.gameObject.AddComponent<InputField>();
            var text = Label(bg.transform, "", fontSize, Color.white, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform, 8, 8, 2, 2);
            text.supportRichText = false;
            var ph = Label(bg.transform, placeholder, fontSize, Pal.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            Stretch(ph.rectTransform, 8, 8, 2, 2);
            field.textComponent = text;
            field.placeholder = ph;
            field.targetGraphic = bg;
            field.lineType = InputField.LineType.SingleLine;
            field.caretColor = Pal.Ember;
            field.customCaretColor = true;
            return field;
        }

        public static Slider Slider(Transform parent, float min, float max, float value, System.Action<float> onChange)
        {
            var root = Node(parent, "Slider");
            var bg = Img(root, "Background", Pal.Hex("1A1B23"), null, true);
            Stretch(bg.rectTransform, 0, 0, 7, 7);
            var fillArea = Node(root, "Fill Area");
            Stretch(fillArea, 0, 10, 7, 7);
            var fill = Img(fillArea, "Fill", Pal.Ember);
            fill.rectTransform.sizeDelta = new Vector2(10, 0);
            var handleArea = Node(root, "Handle Area");
            Stretch(handleArea, 6, 6, 0, 0);
            var handle = Img(handleArea, "Handle", Pal.Gold, null, true);
            handle.rectTransform.sizeDelta = new Vector2(12, 0);
            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = min;
            s.maxValue = max;
            s.value = value;
            s.onValueChanged.AddListener(v => { if (onChange != null) onChange(v); });
            return s;
        }

        public static Toggle Toggle(Transform parent, string label, bool value, System.Action<bool> onChange)
        {
            var root = Node(parent, "Toggle");
            var box = Img(root, "Box", Pal.Hex("1A1B23"), null, true);
            Place(box.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(22, 22));
            var o = box.gameObject.AddComponent<Outline>(); o.effectColor = Border;
            var check = Img(box.transform, "Check", Pal.Ember);
            Stretch(check.rectTransform, 4, 4, 4, 4);
            var t = Label(root, label, 17, Color.white);
            Stretch(t.rectTransform, 32, 0, 0, 0);
            var tg = root.gameObject.AddComponent<Toggle>();
            tg.targetGraphic = box;
            tg.graphic = check;
            tg.isOn = value;
            tg.onValueChanged.AddListener(v => { if (onChange != null) onChange(v); });
            return tg;
        }

        /// <summary>Vertical scroll list; returns the content transform (with a VerticalLayoutGroup).</summary>
        public static RectTransform Scroll(Transform parent, string name, out ScrollRect scroll, float spacing = 4f)
        {
            var bg = Img(parent, name, new Color(0, 0, 0, 0.25f), null, true);
            var view = Node(bg.transform, "Viewport");
            Stretch(view, 4, 4, 4, 4);
            view.gameObject.AddComponent<RectMask2D>();
            var viewImg = view.gameObject.AddComponent<Image>();
            viewImg.color = new Color(0, 0, 0, 0.01f);
            var content = Node(view, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0, 0);
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = spacing;
            vl.childControlHeight = true;
            vl.childControlWidth = true;
            vl.childForceExpandHeight = false;
            vl.childForceExpandWidth = true;
            vl.padding = new RectOffset(2, 2, 2, 2);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = bg.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            return content;
        }

        public static LayoutElement Size(Component c, float minH, float prefH = -1, float minW = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.minHeight = minH;
            le.preferredHeight = prefH > 0 ? prefH : minH;
            if (minW > 0) { le.minWidth = minW; le.preferredWidth = minW; }
            return le;
        }

        public static HorizontalLayoutGroup HRow(Transform parent, string name, float height, float spacing = 6f)
        {
            var rt = Node(parent, name);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childControlHeight = true;
            h.childControlWidth = true;
            h.childForceExpandHeight = true;
            h.childForceExpandWidth = true;
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height; le.preferredHeight = height;
            return h;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.Destroy(t.GetChild(i).gameObject);
        }

        public static string Col(string text, Color c) { return "<color=" + Pal.Tag(c) + ">" + text + "</color>"; }
    }
}
