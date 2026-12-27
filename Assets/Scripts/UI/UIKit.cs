using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace IntoTheAbyss.UI
{
    /// <summary>
    /// Small helpers that build the menus out of code (uGUI): riveted metal plates, labels, buttons, fields, sliders.
    /// The art lives in Assets/Resources/UI (made by ArtSource/UI/make_ui.py).
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Ink = new Color(0.11f, 0.12f, 0.12f);
        public static readonly Color Pale = new Color(0.86f, 0.9f, 0.91f);
        public static readonly Color Muted = new Color(0.6f, 0.68f, 0.7f);
        public static readonly Color Gold = new Color(0.97f, 0.73f, 0.16f);
        public static readonly Color Danger = new Color(1f, 0.45f, 0.38f);

        static Font font;
        public static Font Font
        {
            get
            {
                if (font) return font;
                foreach (var n in new[] { "Bahnschrift SemiBold Condensed", "Bahnschrift SemiBold", "Bahnschrift", "Impact", "Arial Black", "Arial" })
                {
                    try
                    {
                        var f = Font.CreateDynamicFontFromOSFont(n, 32);
                        if (f) { font = f; break; }
                    }
                    catch (Exception) { }
                }
                if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static Sprite Sprite(string name) => Resources.Load<Sprite>("UI/" + name);

        // ---------------------------------------------------------------- canvas
        public static Canvas Canvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            return c;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current || UnityEngine.Object.FindFirstObjectByType<EventSystem>()) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            UnityEngine.Object.DontDestroyOnLoad(es);
        }

        // ---------------------------------------------------------------- layout
        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>A rect placed from the top-left corner of its parent (x right, y down).</summary>
        public static RectTransform TopLeft(Transform parent, string name, float x, float y, float w, float h)
            => Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h), new Vector2(0, 1));

        public static RectTransform Stretch(Transform parent, string name, float inset = 0f)
        {
            var rt = Rect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        public static Image Image(RectTransform rt, Sprite sprite, Color? colour = null, bool sliced = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = colour ?? Color.white;
            img.type = sliced ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.preserveAspect = !sliced && sprite;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(Transform parent, string text, float x, float y, float w, float h, int size, Color colour, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = TopLeft(parent, "Label", x, y, w, h);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font; t.fontSize = size; t.color = colour; t.alignment = align; t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            return t;
        }

        /// <summary>A dark riveted panel.</summary>
        public static RectTransform Panel(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = TopLeft(parent, name, x, y, w, h);
            var img = Image(rt, Sprite("panel"), new Color(1, 1, 1, 0.96f), true);
            img.raycastTarget = true;
            return rt;
        }

        // ---------------------------------------------------------------- buttons
        /// <summary>A riveted metal plate button with a label; it turns yellow under the mouse (or when <paramref name="yellow"/>).</summary>
        public static PlateButton Button(Transform parent, string label, float x, float y, float w, float h, Action onClick, bool yellow = false, int fontSize = 30, string icon = null)
        {
            var rt = TopLeft(parent, "Button " + label, x, y, w, h);
            var img = Image(rt, Sprite(yellow ? "plate_yellow" : "plate_grey"), null, true);
            img.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { UISound.Click(); onClick?.Invoke(); });
            var pb = rt.gameObject.AddComponent<PlateButton>();
            pb.image = img; pb.button = b; pb.alwaysYellow = yellow;
            float left = 16f;
            if (!string.IsNullOrEmpty(icon))
            {
                var ir = Rect(rt, "Icon", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18 + h * 0.22f, 0), new Vector2(h * 0.44f, h * 0.44f), new Vector2(0, 0.5f));
                pb.icon = Image(ir, Sprite("icon_" + icon), Ink);
                left = 30 + h * 0.5f;
            }
            pb.label = Label(rt, label, left, 0, w - left - 12, h, fontSize, Ink, string.IsNullOrEmpty(icon) ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            if (string.IsNullOrEmpty(icon)) pb.label.rectTransform.sizeDelta = new Vector2(w - 2 * left, h);
            return pb;
        }

        /// <summary>A main menu button: the whole plate (icon and text) is a picture, grey or yellow.</summary>
        public static PlateButton PictureButton(Transform parent, string kind, float x, float y, float w, float h, Action onClick)
        {
            var rt = TopLeft(parent, "Menu " + kind, x, y, w, h);
            var img = Image(rt, Sprite($"btn_{kind}_grey"));
            img.preserveAspect = false;
            img.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { UISound.Click(); onClick?.Invoke(); });
            var pb = rt.gameObject.AddComponent<PlateButton>();
            pb.image = img; pb.button = b;
            pb.greySprite = Sprite($"btn_{kind}_grey");
            pb.yellowSprite = Sprite($"btn_{kind}_yellow");
            return pb;
        }

        // ---------------------------------------------------------------- inputs
        public static InputField Field(Transform parent, string value, float x, float y, float w, float h, int limit = 16, Action<string> onChange = null)
        {
            var rt = TopLeft(parent, "Field", x, y, w, h);
            var img = Image(rt, Sprite("field"), null, true);
            img.raycastTarget = true;
            var text = Label(rt, "", 14, 0, w - 28, h, 26, Pale);
            text.supportRichText = false;
            var f = rt.gameObject.AddComponent<InputField>();
            f.textComponent = text;
            f.characterLimit = limit;
            f.text = value;
            f.caretColor = Gold;
            f.selectionColor = new Color(0.97f, 0.73f, 0.16f, 0.35f);
            f.customCaretColor = true;
            if (onChange != null) f.onValueChanged.AddListener(v => onChange(v));
            return f;
        }

        public static Slider Slider(Transform parent, float x, float y, float w, float min, float max, float value, Action<float> onChange)
        {
            var rt = TopLeft(parent, "Slider", x, y, w, 30);
            var bg = Rect(rt, "Track", new Vector2(0, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(0, 10));
            Image(bg, Sprite("field"), null, true);
            var fillArea = Rect(rt, "Fill Area", new Vector2(0, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(-16, 10));
            var fill = Rect(fillArea, "Fill", new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, Vector2.zero);
            fill.sizeDelta = new Vector2(10, 0);
            Image(fill, null, Gold);
            var handleArea = Rect(rt, "Handle Area", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24, 0));
            var handle = Rect(handleArea, "Handle", new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(24, 4));
            var hi = Image(handle, Sprite("plate_yellow"), null, true);
            hi.raycastTarget = true;
            var s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill; s.handleRect = handle; s.targetGraphic = hi;
            s.minValue = min; s.maxValue = max; s.value = value;
            s.onValueChanged.AddListener(v => onChange(v));
            return s;
        }

        /// <summary>A coloured square (diver colour choice).</summary>
        public static Button Swatch(Transform parent, Color c, float x, float y, float size, Action onClick, out Image frame)
        {
            var rt = TopLeft(parent, "Swatch", x, y, size, size);
            frame = Image(rt, Sprite("plate_dark"), null, true);
            frame.raycastTarget = true;
            var inner = Stretch(rt, "Colour", 7);
            Image(inner, null, c);
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { UISound.Click(); onClick?.Invoke(); });
            return b;
        }
    }

    /// <summary>Grey plate that lights up yellow under the mouse; can be disabled (dimmed).</summary>
    public class PlateButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image image, icon;
        public Text label;
        public Button button;
        public Sprite greySprite, yellowSprite;
        public bool alwaysYellow;
        /// <summary>Lit without the mouse (the main menu keeps the last one lit, like the reference).</summary>
        public bool selected;
        public Action onHover;
        bool hover, interactable = true;

        public bool Interactable
        {
            get => interactable;
            set { interactable = value; if (button) button.interactable = value; Refresh(); }
        }

        public void SetLabel(string s) { if (label) label.text = s; }

        void OnEnable() { hover = false; Refresh(); }

        public void OnPointerEnter(PointerEventData e)
        {
            if (!interactable) return;
            hover = true; Refresh();
            UISound.Hover();
            onHover?.Invoke();
        }

        public void OnPointerExit(PointerEventData e) { hover = false; Refresh(); }

        public void Refresh()
        {
            if (!image) return;
            bool lit = interactable && (hover || selected || alwaysYellow);
            if (greySprite) image.sprite = lit ? yellowSprite : greySprite;
            else image.sprite = UIKit.Sprite(lit ? "plate_yellow" : "plate_grey");
            image.color = interactable ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.8f);
            if (label) label.color = interactable ? UIKit.Ink : new Color(0.15f, 0.15f, 0.15f, 0.7f);
        }

        float baseX = float.NaN;

        void Update()
        {
            var rt = (RectTransform)transform;
            bool lit = interactable && (hover || selected);
            float want = interactable && hover ? 1.02f : 1f;
            rt.localScale = Vector3.one * Mathf.MoveTowards(rt.localScale.x, want, Time.unscaledDeltaTime * 0.4f);
            if (!greySprite) return;
            // the lit main menu plate slides out a little
            if (float.IsNaN(baseX)) baseX = rt.anchoredPosition.x;
            var p = rt.anchoredPosition;
            rt.anchoredPosition = new Vector2(Mathf.MoveTowards(p.x, baseX + (lit ? 14f : 0f), Time.unscaledDeltaTime * 140f), p.y);
        }
    }

    /// <summary>Menu clicks: a short synthetic tick (no sound files needed).</summary>
    public static class UISound
    {
        static AudioClip tick, soft;
        static AudioSource src;

        static AudioSource Src()
        {
            if (src) return src;
            var go = new GameObject("UI Sound");
            UnityEngine.Object.DontDestroyOnLoad(go);
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 0f; src.ignoreListenerPause = true;
            return src;
        }

        static AudioClip Make(float freq, float len, float vol)
        {
            int rate = 44100, n = (int)(rate * len);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Exp(-t * 40f);
                data[i] = vol * env * (Mathf.Sin(t * freq * Mathf.PI * 2f) * 0.7f + Mathf.Sin(t * freq * 2.7f * Mathf.PI * 2f) * 0.3f);
            }
            var c = AudioClip.Create("ui", n, 1, rate, false);
            c.SetData(data, 0);
            return c;
        }

        public static void Click() { tick ??= Make(520f, 0.12f, 0.5f); Src().PlayOneShot(tick); }
        public static void Hover() { soft ??= Make(900f, 0.05f, 0.12f); Src().PlayOneShot(soft); }
    }
}
