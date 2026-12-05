using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// Builds screens straight from the wireframe boards (Docs/Wireframes/v0.1/html). The boards are
    /// 1280 x 720 with absolutely placed boxes; here every number from them is used as-is and scaled by
    /// 1.5 onto a fixed 1920 x 1080 board in the middle of the screen. Boxes get the same borders,
    /// corner radii and hard drop shadows as the HTML, so screens match the boards exactly.
    /// </summary>
    public static class Board
    {
        public const float S = 1.5f; // board px (1280 x 720) to reference px (1920 x 1080)

        /// <summary>A 1920 x 1080 board centred on the canvas, with a fill behind it for wider screens.</summary>
        public static RectTransform Create(Transform canvas, Color behind, string name = "Board")
        {
            var back = NewRect(name + "Fill", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image fill = back.gameObject.AddComponent<Image>();
            fill.color = behind;
            fill.raycastTarget = false;

            var board = NewRect(name, canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            board.sizeDelta = new Vector2(1280f * S, 720f * S);
            return board;
        }

        /// <summary>Places a rect at board px (left, top, width, height) inside its parent's top-left corner.</summary>
        public static RectTransform At(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left * S, -top * S);
            rect.sizeDelta = new Vector2(width * S, height * S);
            return rect;
        }

        public static RectTransform Rect(Transform parent, string name, float left, float top, float width, float height) =>
            At(NewRect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero), left, top, width, height);

        /// <summary>
        /// A CSS-style box: fill, border (drawn as an outer layer), corner radius (top and bottom can
        /// differ), and an optional hard shadow offset like "box-shadow: 0 4px 0 #13191D".
        /// Returns the box; children placed in it use its top-left corner.
        /// </summary>
        public static RectTransform Box(Transform parent, string name, float left, float top, float width, float height, Color fill,
            float radius = 0f, Color? border = null, float borderWidth = 0f, float radiusBottom = -1f, Vector2? shadow = null, Color? shadowColor = null)
        {
            if (radiusBottom < 0f) radiusBottom = radius;
            if (shadow.HasValue)
            {
                var s = Rect(parent, name + "Shadow", left + shadow.Value.x, top + shadow.Value.y, width, height);
                Shape(s, shadowColor ?? UITheme.Charcoal, radius, radiusBottom, width, height);
            }
            var box = Rect(parent, name, left, top, width, height);
            if (border.HasValue && borderWidth > 0f)
            {
                Shape(box, border.Value, radius, radiusBottom, width, height);
                var inner = At(NewRect("Fill", box, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero), borderWidth, borderWidth, width - 2 * borderWidth, height - 2 * borderWidth);
                Shape(inner, fill, Mathf.Max(0f, radius - borderWidth), Mathf.Max(0f, radiusBottom - borderWidth), width - 2 * borderWidth, height - 2 * borderWidth);
            }
            else
            {
                Shape(box, fill, radius, radiusBottom, width, height);
            }
            return box;
        }

        /// <summary>A plain ellipse (border-radius: 50%), with an optional border.</summary>
        public static RectTransform Ellipse(Transform parent, string name, float left, float top, float width, float height, Color fill,
            Color? border = null, float borderWidth = 0f)
        {
            var e = Rect(parent, name, left, top, width, height);
            Image outer = e.gameObject.AddComponent<Image>();
            outer.sprite = CircleSprite();
            outer.raycastTarget = false;
            if (border.HasValue && borderWidth > 0f)
            {
                outer.color = border.Value;
                var inner = At(NewRect("Fill", e, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero), borderWidth, borderWidth, width - 2 * borderWidth, height - 2 * borderWidth);
                Image fillImage = inner.gameObject.AddComponent<Image>();
                fillImage.sprite = CircleSprite();
                fillImage.color = fill;
                fillImage.raycastTarget = false;
            }
            else outer.color = fill;
            return e;
        }

        /// <summary>Fills a rect with a rounded shape; different top and bottom radii are drawn as two overlapping halves.</summary>
        private static void Shape(RectTransform rect, Color color, float radiusTop, float radiusBottom, float width, float height)
        {
            float max = Mathf.Min(width, height) / 2f;
            radiusTop = Mathf.Min(radiusTop, max);
            radiusBottom = Mathf.Min(radiusBottom, max);
            if (Mathf.Approximately(radiusTop, radiusBottom))
            {
                Fill(rect, color, radiusTop);
                return;
            }
            // The rounder corners cover the whole box; the other half is redrawn with its own corners
            bool topRounder = radiusTop > radiusBottom;
            var whole = NewRect("Whole", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Fill(whole, color, topRounder ? radiusTop : radiusBottom);
            var half = topRounder
                ? NewRect("BottomHalf", rect, Vector2.zero, new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero)
                : NewRect("TopHalf", rect, new Vector2(0f, 0.5f), Vector2.one, Vector2.zero, Vector2.zero);
            Fill(half, color, topRounder ? radiusBottom : radiusTop);
        }

        private static void Fill(RectTransform rect, Color color, float radius)
        {
            Image image = rect.gameObject.Ensure<Image>();
            if (radius > 0.01f) Rounded(image, color, radius * S);
            else image.color = color;
            image.raycastTarget = false;
        }

        /// <summary>Text placed like the HTML: font size in board px, letter spacing in px, optional hard text shadow.</summary>
        public static TextMeshProUGUI Text(Transform parent, string name, string text, float left, float top, float width, float height,
            float size, Color color, BoardFont font = BoardFont.Body, bool bold = false, float letterSpacing = 0f,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft, Vector2? shadow = null)
        {
            var rect = Rect(parent, name, left, top, width, height);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            switch (font)
            {
                case BoardFont.Title: SundownFonts.UseTitle(label); break;
                case BoardFont.Flavor: SundownFonts.UseFlavor(label); break;
                default: SundownFonts.Use(label); break;
            }
            label.text = text;
            label.fontSize = size * S;
            label.fontStyle = bold && font != BoardFont.Title ? FontStyles.Bold : FontStyles.Normal;
            label.color = color;
            label.alignment = align;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSizeMax = size * S;
            label.fontSizeMin = size * S * 0.85f;
            label.enableAutoSizing = true;
            // Anton's full line metrics exceed the compact heading boxes, even when its glyphs fit.
            label.overflowMode = font == BoardFont.Title ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            // CSS letter-spacing is in px; TMP's is in 1/100 em
            if (letterSpacing != 0f) label.characterSpacing = letterSpacing / size * 100f;
            if (shadow.HasValue)
            {
                var s = label.gameObject.AddComponent<Shadow>();
                s.effectColor = UITheme.Charcoal;
                s.effectDistance = new Vector2(shadow.Value.x * S, -shadow.Value.y * S);
            }
            return label;
        }

        /// <summary>
        /// A texture filled with a polygon (CSS clip-path: polygon), points as fractions of the box,
        /// x left to right and y top to bottom.
        /// </summary>
        public static Texture2D Polygon(Vector2[] points, Color color, int width = 1024, int height = 128)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[width * height];
            var clear = new Color(color.r, color.g, color.b, 0f);
            for (int y = 0; y < height; y++)
            {
                float py = 1f - (y + 0.5f) / height; // texture rows go bottom-up
                for (int x = 0; x < width; x++)
                {
                    float px = (x + 0.5f) / width;
                    pixels[y * width + x] = Inside(points, px, py) ? color : clear;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static bool Inside(Vector2[] poly, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > y) != (poly[j].y > y) &&
                    x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>A vertical CSS linear-gradient(180deg, ...) as a texture: stops are (position 0..1 from the top, colour).</summary>
        public static Texture2D Gradient(params (float at, Color color)[] stops)
        {
            var tex = new Texture2D(1, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int row = 0; row < 256; row++)
            {
                float t = 1f - row / 255f; // row 0 is the bottom of the texture
                Color c = stops[0].color;
                if (t >= stops[stops.Length - 1].at) c = stops[stops.Length - 1].color;
                else
                {
                    for (int i = 0; i < stops.Length - 1; i++)
                        if (t >= stops[i].at && t <= stops[i + 1].at)
                            c = Color.Lerp(stops[i].color, stops[i + 1].color, Mathf.InverseLerp(stops[i].at, stops[i + 1].at, t));
                }
                tex.SetPixel(0, row, c);
            }
            tex.Apply();
            return tex;
        }

        /// <summary>A soft glow like CSS box-shadow 0 0 blur spread, around a box at board px.</summary>
        public static RawImage Glow(Transform parent, string name, float left, float top, float width, float height, float blur, float spread, Color color)
        {
            float grow = blur + spread;
            var rect = Rect(parent, name, left - grow, top - grow, width + 2 * grow, height + 2 * grow);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = PoolTexture();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// The boards' .btn: Anton label (letter-spacing 1), 3 px border, radius 6, hard shadow 0 4px 0
        /// charcoal, hover tilt and press-down. padLeft &lt; 0 centres the label.
        /// </summary>
        public static Button Poster(Transform parent, string text, float left, float top, float width, float height,
            Color fill, Color ink, float size, float padLeft, UnityEngine.Events.UnityAction onClick, Color? border = null, bool shadow = true)
        {
            RectTransform face = Box(parent, text, left, top, width, height, fill, 6f, border ?? UITheme.Charcoal, 3f,
                shadow: shadow ? new Vector2(0f, 4f) : (Vector2?)null);
            face.pivot = new Vector2(0.5f, 0.5f);
            face.anchoredPosition += new Vector2(width / 2f * S, -height / 2f * S);

            Image hit = face.gameObject.Ensure<Image>();
            hit.raycastTarget = true;
            var button = face.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hit;
            button.onClick.AddListener(onClick);
            face.gameObject.AddComponent<MenuButtonFx>();

            bool centred = padLeft < 0f;
            Text(face, "Label", text, centred ? 0f : padLeft, 0f, centred ? width : width - padLeft, height, size, ink, BoardFont.Title,
                letterSpacing: 1f, align: centred ? TextAlignmentOptions.Center : TextAlignmentOptions.Left);
            return button;
        }

        /// <summary>A small flat button: radius, fill, optional border, Roboto bold label (like the boards' Copy / + Add bot).</summary>
        public static Button Chip(Transform parent, string text, float left, float top, float width, float height, Color fill, Color ink,
            float size, UnityEngine.Events.UnityAction onClick, float radius = 6f, Color? border = null, float borderWidth = 0f)
        {
            RectTransform box = Box(parent, text, left, top, width, height, fill, radius, border, borderWidth);
            Image hit = box.gameObject.Ensure<Image>();
            hit.raycastTarget = true;
            var button = box.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = hit;
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            button.colors = colors;
            if (onClick != null) button.onClick.AddListener(onClick);
            Text(box, "Label", text, 0f, 0f, width, height, size, ink, bold: true, align: TextAlignmentOptions.Center);
            return button;
        }

        /// <summary>A dashed outline (border: 3px dashed), drawn as short bars around a box.</summary>
        public static RectTransform Dashed(Transform parent, string name, float left, float top, float width, float height, Color color, float thickness = 3f)
        {
            var box = Rect(parent, name, left, top, width, height);
            const float dash = 9f, gap = 6f;
            for (float x = 0f; x < width; x += dash + gap)
            {
                float w = Mathf.Min(dash, width - x);
                Rect(box, "D", x, 0f, w, thickness).gameObject.AddComponent<Image>().color = color;
                Rect(box, "D", x, height - thickness, w, thickness).gameObject.AddComponent<Image>().color = color;
            }
            for (float y = 0f; y < height; y += dash + gap)
            {
                float h = Mathf.Min(dash, height - y);
                Rect(box, "D", 0f, y, thickness, h).gameObject.AddComponent<Image>().color = color;
                Rect(box, "D", width - thickness, y, thickness, h).gameObject.AddComponent<Image>().color = color;
            }
            foreach (Image i in box.GetComponentsInChildren<Image>()) i.raycastTarget = false;
            return box;
        }

        /// <summary>Preferred width of a line of text in board px.</summary>
        public static float Measure(Transform parent, string text, float size, BoardFont font = BoardFont.Body, bool bold = false, float letterSpacing = 0f)
        {
            var probe = Text(parent, "Measure", text, 0f, 0f, 1000f, 50f, size, Color.clear, font, bold, letterSpacing);
            float width = probe.GetPreferredValues(text).x / S;
            Object.Destroy(probe.gameObject);
            return width;
        }

        public static Color Hex(string hex, float alpha = 1f)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            c.a = alpha;
            return c;
        }
    }

    public enum BoardFont { Body, Title, Flavor }
}
