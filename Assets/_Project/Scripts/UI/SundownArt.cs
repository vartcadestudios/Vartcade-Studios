using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TDTS.UI
{
    /// <summary>
    /// The sundown look shared by the Lobby and the Game table: palette, plus shapes and glows
    /// drawn in code at runtime, so the project needs no texture files (and no generated art).
    /// </summary>
    public static class SundownArt
    {
        // Night sky fading into a sundown glow
        public static readonly Color SkyTop = new Color32(0x0B, 0x0E, 0x1A, 255);
        public static readonly Color SkyMid = new Color32(0x1A, 0x1C, 0x33, 255);
        public static readonly Color SkyGlow = new Color32(0x6B, 0x33, 0x1E, 255);
        public static readonly Color SunColor = new Color32(0xF2, 0x8C, 0x3A, 255);

        public static readonly Color PanelColor = new Color32(0x12, 0x15, 0x22, 255);
        public static readonly Color ButtonColor = new Color32(0x2A, 0x31, 0x45, 255);
        public static readonly Color AccentColor = new Color32(0xE0, 0x7A, 0x2E, 255);
        public static readonly Color TextColor = new Color32(0xE8, 0xE4, 0xDA, 255);
        /// <summary>Pop-up reading surface and the secondary (hint) text that sits on it.</summary>
        public static readonly Color PanelSurface = new Color32(0x14, 0x12, 0x10, 238);
        public static readonly Color HintColor = new Color32(0xC9, 0xC2, 0xB2, 255);
        public const float PanelInset = 30f;
        public static readonly Color PanelEdge = new Color32(0xFF, 0xFF, 0xFF, 22);
        private static readonly Color CardBackEdge = new Color32(0x6B, 0x33, 0x1E, 255);
        private static readonly Color CardBackColor = new Color32(0x1A, 0x1C, 0x33, 255);

        private static Sprite roundedSprite;
        private static Sprite circleSprite;
        private static Texture2D glowTexture;
        private static Texture2D poolTexture;

        // ---------- Screens built in code (Main menu, Lobby, pop-ups) ----------

        /// <summary>
        /// The scene's main canvas: the root canvas drawn lowest. Overlays such as quick chat and the
        /// Rondo make their own higher-sorted canvases, so FindAnyObjectByType can return one of them.
        /// </summary>
        public static Canvas MainCanvas()
        {
            Canvas best = null;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                Canvas root = c.rootCanvas;
                if (best == null || root.sortingOrder < best.sortingOrder) best = root;
            }
            return best;
        }

        public static void EnsureCameraAndEventSystem()
        {
            if (Camera.main == null)
            {
                var cam = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = SkyTop;
                cam.orthographic = true;
            }

            if (Object.FindFirstObjectByType<AudioListener>() == null)
                Camera.main.gameObject.AddComponent<AudioListener>();

            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        /// <summary>A full-screen 1920x1080-scaled canvas with the sundown sky and a low sun behind it.</summary>
        public static Transform SkyCanvas(Transform parent)
        {
            var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Sky gradient, then a low sun sinking below the bottom edge
            var sky = NewRect("Sky", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var skyImage = sky.gameObject.AddComponent<RawImage>();
            skyImage.texture = SkyTexture();
            skyImage.raycastTarget = false;

            var sun = NewRect("Sun", go.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-700f, -760f), new Vector2(700f, 640f));
            var sunImage = sun.gameObject.AddComponent<RawImage>();
            sunImage.texture = GlowTexture();
            sunImage.color = new Color(SunColor.r, SunColor.g, SunColor.b, 0.55f);
            sunImage.raycastTarget = false;

            return go.transform;
        }

        /// <summary>A dark rounded card with a faint edge and a drop shadow, centred on its parent.</summary>
        /// <summary>
        /// Shrinks a centred pop-up panel so all of it shows on short screens (wide phones are about 978 reference
        /// pixels tall with the 1920 x 1080, half-and-half canvas scaler). Leaves 24 px above and below.
        /// </summary>
        public static void FitToHeight(RectTransform panel, RectTransform overlay, float panelHeight)
        {
            float room = overlay != null ? overlay.rect.height : 0f;
            if (room <= 1f || panelHeight <= 0f) return;
            float scale = Mathf.Min(1f, (room - 48f) / panelHeight);
            panel.localScale = new Vector3(scale, scale, 1f);
        }

        public static RectTransform NewPanel(string name, Transform parent, Vector2 offsetMin, Vector2 offsetMax)
        {
            var panel = NewRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), offsetMin, offsetMax);
            // Design feedback (Nov 26): the grey riveted plate (UI3/panel_frame, 9-sliced) frames every
            // settings / tutorial / profile style pop-up; the wooden panel if it's missing
            Sprite frame = ArtKit.Get("UI3/panel_frame");
            Image back = panel.gameObject.AddComponent<Image>();
            if (frame != null)
            {
                back.sprite = frame;
                back.type = Image.Type.Sliced;
                back.pixelsPerUnitMultiplier = 0.5f; // chunkier rivets and edges at panel size
                back.color = Color.white;
                // The streaky grey plate fights with text: a dark inset inside the rivets gives every
                // pop-up the same calm, high-contrast reading surface
                var inset = NewRect("Inset", panel, Vector2.zero, Vector2.one, new Vector2(PanelInset, PanelInset), new Vector2(-PanelInset, -PanelInset));
                Rounded(inset.gameObject.AddComponent<Image>(), PanelSurface, 14).raycastTarget = false;
                inset.SetAsFirstSibling();
            }
            else WoodPanel(back);
            var shadow = panel.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            shadow.effectDistance = new Vector2(0f, -10f);
            return panel;
        }

        /// <summary>A rounded button that fills its parent (or its layout slot), with a bold label.</summary>
        public static Button MakeButton(Transform parent, string text, Color color, UnityEngine.Events.UnityAction onClick, float size)
        {
            var rect = NewRect(text, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // Design feedback (Nov 26): every button is the wooden plate (UI3/btn_small), every way out the
            // dark plate (UI3/btn_quit), both 9-sliced; the colour only tints them a little (lit vs not)
            Sprite skin = ArtKit.Get(IsExit(text) ? "UI3/btn_quit" : "UI3/btn_small");
            Image background = rect.gameObject.AddComponent<Image>();
            if (skin != null) ArtKit.Skin(background, skin);
            else Plate(background, Color.white, 14);
            rect.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = Tints(skin != null ? Color.Lerp(Color.white, color, 0.35f) : color);
            button.onClick.AddListener(onClick);

            var label = NewText("Label", rect, size, FontStyles.Bold, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(skin != null ? 22f : 8f, skin != null ? 4f : 0f), new Vector2(skin != null ? -22f : -8f, 0f));
            label.text = text;
            if (skin != null) label.color = UITheme.Cream;
            // One line always ("Save name" used to wrap): shrink to fit instead
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = size;
            return button;
        }

        /// <summary>Buttons that close or leave something get the dark exit plate.</summary>
        public static bool IsExit(string text)
        {
            string t = text.ToLowerInvariant();
            foreach (string word in new[] { "done", "got it", "close", "quit", "main menu", "cancel", "leave", "exit", "sign out", "menu" })
                if (t.Contains(word)) return true;
            return false;
        }

        public static TextMeshProUGUI NewText(string name, Transform parent, float size, FontStyles style,
            TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var label = NewRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax).gameObject.AddComponent<TextMeshProUGUI>();
            SundownFonts.Use(label);
            label.fontSize = size;
            label.fontStyle = style;
            label.alignment = align;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>Turns an Image into a rounded panel. Bigger cornerScale = rounder corners.</summary>
        public static Image Rounded(Image image, Color color, float cornerScale = 24)
        {
            image.sprite = RoundedSprite();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 32f / cornerScale;
            image.color = color;
            return image;
        }

        private static Sprite plateSprite, woodSprite;
        private static bool kitLoaded;

        private static void LoadKit()
        {
            if (kitLoaded) return;
            kitLoaded = true;
            plateSprite = Resources.Load<Sprite>("UI/plate");
            woodSprite = Resources.Load<Sprite>("UI/panel_wood");
        }

        /// <summary>
        /// A bevelled button plate like the card frames: dark outline, light top edge, darker bottom lip.
        /// The sprite is light grey, so color tints it (and Button tints still work). Falls back to Rounded.
        /// </summary>
        public static Image Plate(Image image, Color color, float fallbackCorner = 14)
        {
            LoadKit();
            if (plateSprite == null) return Rounded(image, color, fallbackCorner);
            image.sprite = plateSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 2.4f; // corners about 22 px on screen
            image.color = color;
            return image;
        }

        /// <summary>A dark wooden panel in a steel frame with screwed corners (bunker look). Falls back to Rounded.</summary>
        public static Image WoodPanel(Image image, float fallbackCorner = 24)
        {
            LoadKit();
            if (woodSprite == null) return Rounded(image, PanelColor, fallbackCorner);
            image.sprite = woodSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1.2f;
            image.color = Color.white;
            return image;
        }

        /// <summary>Button colours for a white button graphic: hover lightens, press darkens, disabled fades.</summary>
        public static ColorBlock Tints(Color color)
        {
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = color;
            colors.highlightedColor = Color.Lerp(color, Color.white, 0.15f);
            colors.selectedColor = color;
            colors.pressedColor = Color.Lerp(color, Color.black, 0.2f);
            colors.disabledColor = new Color(color.r, color.g, color.b, 0.4f);
            colors.fadeDuration = 0.08f;
            return colors;
        }

        /// <summary>
        /// The back of a card, the same for every card: a sun setting behind a horizon in a rust frame.
        /// Purely decorative, so it never blocks taps.
        /// </summary>
        public static RectTransform CardBack(Transform parent, Vector2 size)
        {
            var card = NewRect("CardBack", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            card.sizeDelta = size;

            // The face-down card made from the design team's Night card style
            Sprite art = CardArt.FaceDown();
            if (art != null)
            {
                Image face = Decor(card.gameObject.AddComponent<Image>());
                face.sprite = art;
                face.preserveAspect = true;
                return card;
            }

            Decor(Rounded(card.gameObject.AddComponent<Image>(), CardBackEdge, 8));

            float edge = Mathf.Max(2f, size.x * 0.05f);
            var inner = NewRect("Inner", card, Vector2.zero, Vector2.one, new Vector2(edge, edge), new Vector2(-edge, -edge));
            Decor(Rounded(inner.gameObject.AddComponent<Image>(), CardBackColor, 6));

            float sun = Mathf.Min(size.x, size.y) * 0.42f;
            var disc = NewRect("Sun", inner, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            disc.sizeDelta = new Vector2(sun, sun);
            Image discImage = Decor(disc.gameObject.AddComponent<Image>());
            discImage.sprite = CircleSprite();
            discImage.color = SunColor;

            // Hide the lower half of the sun below the horizon
            var below = NewRect("Ground", inner, Vector2.zero, new Vector2(1f, 0.5f), new Vector2(edge, edge), new Vector2(-edge, 0f));
            Decor(below.gameObject.AddComponent<Image>()).color = CardBackColor;
            var line = NewRect("Horizon", inner, new Vector2(0.12f, 0.5f), new Vector2(0.88f, 0.5f), new Vector2(0f, -1f), new Vector2(0f, 1f));
            Decor(line.gameObject.AddComponent<Image>()).color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.8f);
            return card;
        }

        private static Image Decor(Image image)
        {
            image.raycastTarget = false;
            return image;
        }

        public static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        /// <summary>A white rounded square with 32px corners, 9-sliced so it stretches to any size.</summary>
        public static Sprite RoundedSprite()
        {
            if (roundedSprite != null) return roundedSprite;
            const int radius = 32, size = radius * 2 + 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius));
                float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius));
                float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            tex.Apply();
            roundedSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            return roundedSprite;
        }

        /// <summary>A white disc. With Image.Type.Filled + Radial360 it also cuts pie wedges.</summary>
        public static Sprite CircleSprite()
        {
            if (circleSprite != null) return circleSprite;
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(size / 2f - d)));
            }
            tex.Apply();
            circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return circleSprite;
        }

        /// <summary>The Lobby sky: sundown glow at the bottom, night at the top.</summary>
        public static Texture2D SkyTexture() => SkyTexture(SkyGlow, SkyMid, SkyTop);

        /// <summary>A vertical sky gradient, bottom colour to top colour through a middle band.</summary>
        public static Texture2D SkyTexture(Color bottom, Color middle, Color top)
        {
            var tex = new Texture2D(1, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 256; y++)
            {
                float t = y / 255f; // 0 = bottom
                Color c = t < 0.45f
                    ? Color.Lerp(bottom, middle, Mathf.SmoothStep(0f, 1f, t / 0.45f))
                    : Color.Lerp(middle, top, Mathf.SmoothStep(0f, 1f, (t - 0.45f) / 0.55f));
                tex.SetPixel(0, y, c);
            }
            tex.Apply();
            return tex;
        }

        /// <summary>A soft round glow: bright core fading out, used for the setting sun.</summary>
        public static Texture2D GlowTexture()
        {
            if (glowTexture != null) return glowTexture;
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                float core = d < 0.32f ? 1f : 0f;
                float halo = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(core * 0.9f + halo * 0.7f)));
            }
            tex.Apply();
            glowTexture = tex;
            return tex;
        }

        private static Texture2D vignetteTexture;

        /// <summary>Clear in the middle, darkening toward the edges and corners: tint it black over a full screen.</summary>
        public static Texture2D VignetteTexture()
        {
            if (vignetteTexture != null) return vignetteTexture;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 0.45f) / 0.95f))));
            }
            tex.Apply();
            vignetteTexture = tex;
            return tex;
        }

        /// <summary>A soft pool of light with no hard edge, like a flashlight on a table. Stretch it to an oval.</summary>
        public static Texture2D PoolTexture()
        {
            if (poolTexture != null) return poolTexture;
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - d))));
            }
            tex.Apply();
            poolTexture = tex;
            return tex;
        }
    }
}
