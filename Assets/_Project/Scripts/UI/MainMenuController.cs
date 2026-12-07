using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TDTS.Data;
using TDTS.Managers;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// The title screen, built from wireframe 01 (v0.1): the animated environment with the bunker
    /// hatch, the logo and tagline, Play online / Play vs bots / Tutorial, the Cards, Profile and
    /// Settings row, Quit on PC, an idle puppet by the hatch and the profile chip.
    /// Builds its own UI at runtime and hides the scene's older canvas.
    /// Attach to an empty "MainMenuController" GameObject in the MainMenu scene.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Scene Names")]
        [SerializeField] private string lobbySceneName = "Lobby";
        [SerializeField] private string gameSceneName = "Game";
        [SerializeField] private string cardGallerySceneName = "CardGallery";

        [Header("Old scene panels (hidden; kept so their buttons still compile)")]
        [SerializeField] private GameObject howToPlayPanel;
        [SerializeField] private GameObject settingsPanel;

        private const string TutorialSeenKey = "menu.tutorialSeen";
        private static bool logoDropped; // the logo bounces in on first load only

        private Transform canvas;
        private RectTransform logo;
        private RectTransform profileChip;
        private GameObject newTag;
        private float logoStart;
        private bool art;              // the v3 street, paper buttons, mirror and shop (Resources/StreetV3, UI3)
        private RectTransform mirror;

        private void Start()
        {
            TDTS.Audio.Music.Play(TDTS.Audio.MusicTrack.Menu);
            HideSceneCanvas();
            EnsureCameraAndEventSystem();
            canvas = PlainCanvas(transform);
            art = StreetBackdrop.Available && ArtKit.Has("UI3/btn_play");
            if (art)
            {
                var street = StreetBackdrop.Create(canvas);
                if (Application.platform == RuntimePlatform.Android)
                    street.gameObject.AddComponent<RectMask2D>();
                backdropChildren = canvas.childCount; // everything after this is UI the HIDE UI button can hide
            }
            else
            {
                MenuBackground background = MenuBackground.Create(canvas);
                Puppet.Create(background.Foreground, new Vector2(0.945f, 0.105f), 1, 300f);
            }
            BuildLogo();
            BuildButtons();
            RefreshProfile();
            BuildFooter();
            if (art) ArtKit.Full(canvas, "ScreenFrame", ArtKit.Get("UI3/screen_frame")); // wooden frame + slight vignette, on top
            if (art) BuildHideUiToggle();
            logoStart = Time.unscaledTime;
        }

        // ---------- Hide UI ----------

        private int backdropChildren = -1;
        private bool uiHidden;
        private RectTransform hideToggle;
        private GameObject eyeSlash;
        private readonly List<GameObject> hiddenByToggle = new List<GameObject>();

        // A small round eye button in the top-left corner: hides every piece of UI so only the living
        // street shows. The eye gets a slash while the UI is hidden.
        private void BuildHideUiToggle()
        {
            const float size = 46f;
            hideToggle = NewRect("HideUi", canvas, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -60f - size), new Vector2(64f + size, -60f));
            Image disc = hideToggle.gameObject.AddComponent<Image>();
            disc.sprite = CircleSprite();
            disc.color = new Color(0.1f, 0.06f, 0.04f, 0.78f);
            var rim = hideToggle.gameObject.AddComponent<Outline>();
            rim.effectColor = new Color(UITheme.Gold.r, UITheme.Gold.g, UITheme.Gold.b, 0.8f);
            rim.effectDistance = new Vector2(1.5f, -1.5f);
            var button = hideToggle.gameObject.AddComponent<Button>();
            button.targetGraphic = disc;
            button.colors = Tints(Color.white);
            button.onClick.AddListener(ToggleUi);
            hideToggle.gameObject.AddComponent<MenuButtonFx>();

            // The eye: a cream almond (squashed circle), a dark iris ring and a cream pupil
            Image Dot(string name, float w, float h, Color color)
            {
                var r = NewRect(name, hideToggle, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                r.sizeDelta = new Vector2(w, h);
                Image img = r.gameObject.AddComponent<Image>();
                img.sprite = CircleSprite();
                img.color = color;
                img.raycastTarget = false;
                return img;
            }
            Dot("Eye", 30f, 18f, UITheme.Cream);
            Dot("Iris", 14f, 14f, new Color(0.1f, 0.06f, 0.04f, 1f));
            Dot("Pupil", 6f, 6f, UITheme.Cream);

            var slash = NewRect("Slash", hideToggle, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            slash.sizeDelta = new Vector2(36f, 4f);
            slash.localEulerAngles = new Vector3(0f, 0f, -40f);
            Image bar = slash.gameObject.AddComponent<Image>();
            bar.color = UITheme.Cream;
            bar.raycastTarget = false;
            var barEdge = slash.gameObject.AddComponent<Outline>();
            barEdge.effectColor = new Color(0.1f, 0.06f, 0.04f, 1f);
            barEdge.effectDistance = new Vector2(1.5f, -1.5f);
            eyeSlash = slash.gameObject;
            eyeSlash.SetActive(false);
        }

        private bool uiAnimating;
        private const float UiSlide = 160f;     // how far each piece travels off screen-side
        private const float UiCloseTime = 0.32f, UiOpenTime = 0.42f, UiStagger = 0.035f;

        private void ToggleUi()
        {
            if (uiAnimating) return;
            uiHidden = !uiHidden;
            eyeSlash.SetActive(uiHidden);
            hideToggle.SetAsLastSibling();
            StartCoroutine(PopEye());
            if (uiHidden)
            {
                hiddenByToggle.Clear();
                for (int i = Mathf.Max(0, backdropChildren); i < canvas.childCount; i++)
                {
                    GameObject child = canvas.GetChild(i).gameObject;
                    if (child == hideToggle.gameObject || !child.activeSelf) continue;
                    hiddenByToggle.Add(child);
                }
                StartCoroutine(AnimateUi(false));
            }
            else StartCoroutine(AnimateUi(true));
        }

        // Each piece slides toward its nearest side of the screen and fades; full-screen pieces (the frame) only fade.
        // Pieces leave one after another and come back in the same order, settling with a small overshoot.
        private System.Collections.IEnumerator AnimateUi(bool opening)
        {
            uiAnimating = true;
            var pieces = new List<(GameObject go, RectTransform rect, CanvasGroup group, Vector2 home, Vector2 away)>();
            float canvasWidth = ((RectTransform)canvas).rect.width;
            foreach (GameObject child in hiddenByToggle)
            {
                if (child == null) continue;
                if (opening) child.SetActive(true);
                var rect = (RectTransform)child.transform;
                var group = child.GetComponent<CanvasGroup>();
                if (group == null) group = child.AddComponent<CanvasGroup>(); // Unity null: ?? would not catch it
                Vector3 centre = canvas.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
                bool fullScreen = rect.rect.width >= canvasWidth * 0.9f;
                float side = fullScreen ? 0f : Mathf.Sign(centre.x);
                pieces.Add((child, rect, group, rect.anchoredPosition, rect.anchoredPosition + new Vector2(side * UiSlide, 0f)));
            }

            float duration = opening ? UiOpenTime : UiCloseTime;
            float total = duration + UiStagger * Mathf.Max(0, pieces.Count - 1);
            for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (p.rect == null) continue;
                    float k = Mathf.Clamp01((t - i * UiStagger) / duration);
                    float shown = opening ? EaseOutBack(k) : 1f - k * k; // 1 = home, 0 = away
                    p.rect.anchoredPosition = Vector2.LerpUnclamped(p.away, p.home, shown);
                    p.group.alpha = Mathf.Clamp01(opening ? k * 1.6f : 1f - k * 1.3f);
                }
                yield return null;
            }

            foreach (var p in pieces)
            {
                if (p.rect == null) continue;
                p.rect.anchoredPosition = p.home;
                p.group.alpha = 1f;
                if (!opening) p.go.SetActive(false);
            }
            if (opening) hiddenByToggle.Clear();
            uiAnimating = false;
        }

        private static float EaseOutBack(float k)
        {
            const float c = 1.4f;
            float x = k - 1f;
            return 1f + (c + 1f) * x * x * x + c * x * x;
        }

        // The eye button gives a quick squash-and-pop when pressed
        private System.Collections.IEnumerator PopEye()
        {
            for (float t = 0f; t < 0.22f; t += Time.unscaledDeltaTime)
            {
                float k = t / 0.22f;
                hideToggle.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(k * Mathf.PI) * (1f - k));
                yield return null;
            }
            hideToggle.localScale = Vector3.one;
        }

        // Logo drops in with a small bounce, first load only
        private void Update()
        {
            if (logo == null || logoDropped) return;
            float t = (Time.unscaledTime - logoStart) / 0.7f;
            if (t >= 1f)
            {
                logo.anchoredPosition = Vector2.zero;
                logoDropped = true;
                return;
            }
            float bounce = 1f - Mathf.Pow(1f - t, 3f) * Mathf.Cos(t * Mathf.PI * 2.5f);
            logo.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(160f, 0f, bounce));
        }

        public void OnPlayOnlinePressed() => OpenLobby(false);

        private void OpenLobby(bool lan)
        {
            LobbyV3.OpenInLanMode = lan;
            SceneManager.LoadScene(lobbySceneName);
        }

        public void OnPlayBotsPressed() => SceneManager.LoadScene(gameSceneName);

        // Kept for the old scene buttons
        public void OnPlayPressed() => OnPlayOnlinePressed();

        public void OnTutorialPressed()
        {
            // The guided game (W15) is still to come; until then the tutorial opens How to play
            PlayerPrefs.SetInt(TutorialSeenKey, 1);
            PlayerPrefs.Save();
            if (newTag != null) newTag.SetActive(false);
            MenuScreens.HowToPlay(canvas);
        }

        public void OnHowToPlayPressed() => MenuScreens.HowToPlay(canvas);

        public void OnCardsPressed() => SceneManager.LoadScene(cardGallerySceneName);

        public void OnSettingsPressed() => MenuScreens.Settings(canvas);

        /// <summary>The team and what the game was made with (CreditsScreen).</summary>
        public void OnCreditsPressed() => CreditsScreen.Open(canvas);

        public void OnProfilePressed() => MenuScreens.Profile(canvas, RefreshProfile); // a reset shows straight away

        private void RefreshProfile()
        {
            if (art) BuildMirror();
            else BuildProfileChip();
        }

        public void OnQuitPressed()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void ClosePanel(GameObject panel)
        {
            if (panel != null)
                panel.SetActive(false);
        }

        // ---------- Building ----------

        private void HideSceneCanvas()
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                if (root != gameObject && root.GetComponent<Canvas>() != null) root.SetActive(false);
        }

        private static Transform PlainCanvas(Transform parent)
        {
            var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            if (AndroidCanvasFit.Apply(scaler))
                return Board.Create(go.transform, UITheme.Charcoal, "MenuBoard");
            return go.transform;
        }

        // 01-3: TEN DAYS in cream, TO SUNDOWN in gold, hard charcoal shadow, then the tagline
        private void BuildLogo()
        {
            var holder = NewRect("LogoArea", canvas, new Vector2(0f, 1f), new Vector2(0.6f, 1f), new Vector2(120f, -440f), new Vector2(0f, -120f));
            logo = NewRect("Logo", holder, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (logoDropped) logo.anchoredPosition = Vector2.zero;

            var title = SundownFonts.Poster(NewText("Title", logo, 150, FontStyles.Normal, TextAlignmentOptions.TopLeft,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            title.text = $"TEN DAYS\n<color={UITheme.GoldHex}><size=82%>TO SUNDOWN</size></color>";
            title.lineSpacing = -4f;
            title.enableAutoSizing = true;
            title.fontSizeMax = 150f;
            title.fontSizeMin = 88f;
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = UITheme.Charcoal;
            shadow.effectDistance = new Vector2(6f, -6f);

            var tagline = NewText("Tagline", logo, 32, FontStyles.Italic, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, -60f), new Vector2(0f, 0f));
            tagline.text = ""; // design feedback (Nov 26): no tagline under the logo
            tagline.color = UITheme.Cream;
            tagline.characterSpacing = 2f;
        }

        // 01-4 to 01-7: the buttons sit in the left half so thumbs reach them on phones
        private void BuildButtons()
        {
            float left = art ? 106f : 120f, width = art ? 520f : 492f;
            float y = art ? -470f : -510f;
            float gap = art ? 12f : 24f;

            RectTransform Slot(float height)
            {
                var slot = NewRect("Slot", canvas, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, y - height), new Vector2(left + width, y));
                y -= height + gap;
                return slot;
            }

            // v3: paper buttons with a bevel, brass rivets and a cut edge (UI3/btn_*); the art is taller than the flat buttons
            // Design feedback (Nov 26): every button is the wooden plate (btn_small, 9-sliced)
            RectTransform multiplayer = Slot(art ? 116f : 92f);
            RectTransform online = NewRect("Online", multiplayer, Vector2.zero, new Vector2(0.58f, 1f), Vector2.zero, new Vector2(-8f, 0f));
            RectTransform lan = NewRect("LAN", multiplayer, new Vector2(0.58f, 0f), Vector2.one, new Vector2(8f, 0f), Vector2.zero);
            Chunky(online, "PLAY ONLINE", UITheme.Brick, UITheme.Cream, 32, OnPlayOnlinePressed, sprite: Skin("btn_small"));
            Chunky(lan, "PLAY LAN", UITheme.Brick, UITheme.Cream, 32, () => OpenLobby(true), sprite: Skin("btn_small"));
            Chunky(Slot(art ? 104f : 80f), "PLAY VS BOTS", UITheme.Cream, UITheme.Cream, 38, OnPlayBotsPressed, sprite: Skin("btn_small"));
            Button tutorial = Chunky(Slot(art ? 104f : 80f), "TUTORIAL", UITheme.Gold, UITheme.Cream, 38, OnTutorialPressed, sprite: Skin("btn_small"));

            // NEW tag until the tutorial has been opened once
            var tag = NewRect("New", tutorial.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-122f, -20f), new Vector2(-28f, 20f));
            Rounded(tag.gameObject.AddComponent<Image>(), UITheme.Charcoal, 6).raycastTarget = false;
            var tagText = SundownFonts.UseTitle(NewText("Label", tag, 22, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            tagText.text = "NEW";
            tagText.color = UITheme.Gold;
            tagText.characterSpacing = 8f;
            newTag = tag.gameObject;
            newTag.SetActive(PlayerPrefs.GetInt(TutorialSeenKey, 0) == 0);

            // Secondary row: Cards, Profile, Settings
            RectTransform row = Slot(art ? 92f : 68f);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 18f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            foreach ((string text, UnityEngine.Events.UnityAction action) in new (string, UnityEngine.Events.UnityAction)[]
                     {
                         ("CARDS", OnCardsPressed), ("PROFILE", OnProfilePressed), ("SETTINGS", OnSettingsPressed),
                     })
            {
                var cell = NewRect(text, row, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                Chunky(cell, text, UITheme.Charcoal, UITheme.Cream, 28, action, sprite: Skin("btn_small"));
            }

            // Last row: CREDITS, and QUIT beside it on PC builds; the pair stays centred under the row above
            RectTransform lastRow = Slot(art ? 86f : 58f);
            bool pc = !Application.isMobilePlatform;
            float creditsW = art ? 236f : 200f, quitW = art ? 212f : 180f, between = 18f;
            float pairW = creditsW + (pc ? between + quitW : 0f);
            float startX = left + (width - pairW) / 2f;
            RectTransform creditsSlot = NewRect("CreditsSlot", canvas, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(startX, lastRow.offsetMin.y), new Vector2(startX + creditsW, lastRow.offsetMax.y));
            Chunky(creditsSlot, "CREDITS", UITheme.Charcoal, UITheme.Cream, 26, OnCreditsPressed, sprite: Skin("btn_small"));
            if (pc)
            {
                RectTransform quitSlot = lastRow;
                quitSlot.offsetMin = new Vector2(startX + creditsW + between, quitSlot.offsetMin.y);
                quitSlot.offsetMax = new Vector2(startX + pairW, quitSlot.offsetMax.y);
                Button quit = Chunky(quitSlot, "QUIT", new Color(0f, 0f, 0f, 0.25f), UITheme.Cream, 26, OnQuitPressed, shadowed: false, sprite: Skin("btn_quit"));
                if (!art)
                {
                    var outline = quit.gameObject.AddComponent<Outline>();
                    outline.effectColor = UITheme.WithAlpha(UITheme.Cream, 0.5f);
                    outline.effectDistance = new Vector2(2f, -2f);
                }
            }
        }

        /// <summary>A flat poster button: Anton label, a hard charcoal shadow under it, hover tilt and press-down.</summary>
        private Sprite Skin(string name) => art ? ArtKit.Get("UI3/" + name) : null;

        private static Button Chunky(RectTransform slot, string text, Color fill, Color textColor, float size,
            UnityEngine.Events.UnityAction onClick, bool shadowed = true, Sprite sprite = null)
        {
            if (shadowed && sprite == null)
            {
                var shadow = NewRect("Shadow", slot, Vector2.zero, Vector2.one, new Vector2(0f, -6f), new Vector2(0f, -6f));
                Rounded(shadow.gameObject.AddComponent<Image>(), UITheme.WithAlpha(UITheme.Charcoal, 0.9f), 8).raycastTarget = false;
            }

            var face = NewRect(text, slot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image background = face.gameObject.AddComponent<Image>();
            if (sprite != null) ArtKit.Skin(background, sprite); // the drawn button keeps its own colours
            else Plate(background, Color.white, 8);
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = Tints(sprite != null ? Color.white : fill);
            colors.highlightedColor = sprite != null ? Color.white : fill; // the tilt and scale show hover; keep the colour true
            button.colors = colors;
            button.onClick.AddListener(onClick);
            face.gameObject.AddComponent<MenuButtonFx>();

            // The drawn buttons have a lip at the bottom and rivets at the ends, so the label sits a little higher and further in
            var label = SundownFonts.UseTitle(NewText("Label", face, size, FontStyles.Normal, TextAlignmentOptions.Left,
                Vector2.zero, Vector2.one, sprite != null ? new Vector2(46f, 10f) : new Vector2(30f, 0f), sprite != null ? new Vector2(-36f, -4f) : new Vector2(-20f, 0f)));
            if (slot.rect.width < 200f || text.Length <= 8 && size <= 30) label.alignment = TextAlignmentOptions.Center;
            label.text = text;
            label.color = textColor;
            label.characterSpacing = 4f;
            label.textWrappingMode = TextWrappingModes.NoWrap; // "SETTINGS" stays on one line
            label.enableAutoSizing = true;
            label.fontSizeMin = 16f;
            label.fontSizeMax = size;
            if (sprite != null) PaintSignLetters(label, IsQuiet(text));
            return button;
        }

        // ---------- Button lettering ----------

        // Painted-sign letters for the menu buttons: a warm gold gradient, a dark brown outline and a soft
        // drop shadow, so the labels read on the wooden plates without being flat white
        private static readonly Color SignTop = new Color32(0xFF, 0xEC, 0xB8, 255);
        private static readonly Color SignBottom = new Color32(0xF5, 0xA6, 0x3C, 255);
        private static readonly Color QuietTop = new Color32(0xF2, 0xEA, 0xDA, 255);
        private static readonly Color QuietBottom = new Color32(0xC2, 0xB6, 0xA2, 255);
        private static readonly Color SignInk = new Color32(0x2A, 0x14, 0x0A, 255);
        private static readonly Dictionary<Material, Material> signMaterials = new Dictionary<Material, Material>();

        private static bool IsQuiet(string text) => text == "QUIT";

        private static void PaintSignLetters(TextMeshProUGUI label, bool quiet)
        {
            label.color = Color.white; // the gradient carries the colour
            label.enableVertexGradient = true;
            Color top = quiet ? QuietTop : SignTop, bottom = quiet ? QuietBottom : SignBottom;
            label.colorGradient = new VertexGradient(top, top, bottom, bottom);

            Material source = label.fontSharedMaterial;
            if (source == null) return;
            if (!signMaterials.TryGetValue(source, out Material sign) || sign == null)
            {
                sign = new Material(source) { name = source.name + " (Sign)" };
                sign.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.16f);
                sign.SetColor(ShaderUtilities.ID_OutlineColor, SignInk);
                sign.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                sign.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.55f));
                sign.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.35f);
                sign.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
                sign.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.25f);
                signMaterials[source] = sign;
            }
            label.fontSharedMaterial = sign;
        }

        // 01-9: name, wins and streak; tap to open the profile
        private void BuildProfileChip()
        {
            if (profileChip != null) Destroy(profileChip.gameObject);
            PlayerProfile profile = PlayerProfile.Current;
            string name = MenuScreens.ProfileName;

            profileChip = NewRect("ProfileChip", canvas, Vector2.one, Vector2.one, new Vector2(-470f, -150f), new Vector2(-60f, -60f));
            Image background = Rounded(profileChip.gameObject.AddComponent<Image>(), Color.white, 45);
            var button = profileChip.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = Tints(UITheme.WithAlpha(UITheme.Charcoal, 0.85f));
            button.onClick.AddListener(OnProfilePressed);
            var edge = profileChip.gameObject.AddComponent<Outline>();
            edge.effectColor = UITheme.WithAlpha(UITheme.Cream, 0.18f);

            RectTransform avatar = MenuScreens.Avatar(profileChip, name, 62f);
            avatar.anchorMin = avatar.anchorMax = new Vector2(0f, 0.5f);
            avatar.anchoredPosition = new Vector2(16f + 31f, 0f);

            var title = NewText("Name", profileChip, 28, FontStyles.Bold, TextAlignmentOptions.BottomLeft,
                new Vector2(0f, 0.5f), Vector2.one, new Vector2(94f, 0f), new Vector2(-20f, -6f));
            title.text = name;
            title.color = UITheme.Cream;

            var stats = NewText("Stats", profileChip, 20, FontStyles.Normal, TextAlignmentOptions.TopLeft,
                Vector2.zero, new Vector2(1f, 0.5f), new Vector2(94f, 6f), new Vector2(-20f, -2f));
            stats.text = profile.gamesPlayed == 0 ? "View profile" : $"{profile.wins} wins  ·  streak {profile.currentStreak}";
            stats.color = UITheme.WithAlpha(UITheme.Cream, 0.7f);
        }

        // ---------- v3: the avatar in a vanity mirror, the name plaque and the locked shop ----------

        /// <summary>
        /// Top right: your puppet looks back out of a carved vanity mirror (UI3/mirror_*); the name plaque under it
        /// opens the profile; below that the TINDAHAN stall opens DRESS UP (the shop), showing your CANS.
        /// </summary>
        private void BuildMirror()
        {
            if (mirror != null) Destroy(mirror.gameObject);
            PlayerProfile profile = PlayerProfile.Current;
            mirror = NewRect("MirrorCorner", canvas, Vector2.one, Vector2.one, new Vector2(-610f, -1048f), new Vector2(-90f, -22f));

            // The mirror is 520 x 720; its glass is an ellipse 400 x 510 centred 410 px from the top
            var frame = NewRect("Mirror", mirror, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -720f), Vector2.zero);
            var back = ArtKit.Full(frame, "Glass", ArtKit.Get("UI3/mirror_back"));
            back.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            Wardrobe.Look wear = Wardrobe.Current;
            Puppet you = Puppet.Create(back.transform, new Vector2(0.5f, (720f - 665f) / 720f), 1, 470f, false, false, PlayerLook.Saved, wear);
            if (you != null)
            {
                foreach (Graphic g in you.GetComponentsInChildren<Graphic>()) g.color = Color.Lerp(g.color, new Color(0.75f, 0.85f, 0.88f, g.color.a), 0.12f);
            }
            ArtKit.Full(frame, "Reflection", ArtKit.Get("UI3/mirror_glass"));
            ArtKit.Full(frame, "Frame", Wardrobe.FrameSprite(wear.frame));

            // Name plaque, hanging on the bottom of the frame; tap for the profile
            var plaque = NewRect("Plaque", mirror, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-180f, -730f), new Vector2(180f, -604f));
            Image plate = plaque.gameObject.AddComponent<Image>();
            plate.sprite = ArtKit.Get("UI3/plaque");
            var button = plaque.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            button.colors = Tints(Color.white);
            button.onClick.AddListener(OnProfilePressed);
            plaque.gameObject.AddComponent<MenuButtonFx>();
            var plaqueName = SundownFonts.UseTitle(NewText("Name", plaque, 32, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 0.5f), Vector2.one, new Vector2(40f, -8f), new Vector2(-40f, -14f)));
            plaqueName.text = MenuScreens.ProfileName.ToUpperInvariant();
            plaqueName.color = UITheme.Charcoal;
            plaqueName.enableAutoSizing = true;
            plaqueName.fontSizeMin = 18f;
            plaqueName.fontSizeMax = 32f;
            var stats = NewText("Stats", plaque, 16, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 0.2f), new Vector2(1f, 0.5f), new Vector2(40f, 0f), new Vector2(-40f, -6f));
            stats.text = profile.gamesPlayed == 0 ? "View profile" : $"{profile.wins} wins  ·  streak {profile.currentStreak}";
            stats.color = new Color32(0x5A, 0x4A, 0x3A, 255);

            // The shop: a little sari-sari stall; tap it to DRESS UP. Your CANS hang on a tag.
            var shop = NewRect("Shop", mirror, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-210f, 0f), new Vector2(210f, 258f));
            Image stall = shop.gameObject.AddComponent<Image>();
            stall.sprite = ArtKit.Get("UI3/shop_open") ?? ArtKit.Get("UI3/shop"); // open for business: goods on the shelves
            var open = shop.gameObject.AddComponent<Button>();
            open.targetGraphic = stall;
            open.colors = Tints(Color.white);
            open.onClick.AddListener(OnShopPressed);
            shop.gameObject.AddComponent<MenuButtonFx>();
            // The DRESS UP button sits in the open counter window, the middle of the bottom row (shop_open: x 187-428,
            // y 236-335 of 620 x 380)
            var counter = NewRect("DressUp", shop, new Vector2(184f / 620f, 50f / 380f), new Vector2(431f / 620f, 104f / 380f), Vector2.zero, Vector2.zero);
            Chunky(counter, "DRESS UP", UITheme.Brick, UITheme.Cream, 26, OnShopPressed, sprite: Skin("btn_small"));
            Tag(shop, "Sign", "TINDAHAN", new Vector2(0.5f, 1f), new Vector2(-90f, -2f), new Vector2(90f, 40f), UITheme.Cream, UITheme.Charcoal, 28, -2f);
            Tag(shop, "Open", "OPEN", new Vector2(1f, 1f), new Vector2(-70f, -96f), new Vector2(16f, -56f), new Color32(0x3E, 0x7A, 0x34, 255), UITheme.Cream, 26, 12f);
            // CANS: 1 per Supply card you held at Sundown, +10 for a bunker seat
            // hung off the stall's left side, so it covers none of the goods
            Tag(shop, "Cans", $"{Wardrobe.Cans}<size=50%> CANS</size>", new Vector2(0f, 0f), new Vector2(-100f, 146f), new Vector2(24f, 196f), UITheme.Gold, UITheme.Charcoal, 26, -6f);
            // Design feedback (Nov 26): the caption sits on the red awning (the stall's roof)
            // Inside the stall: in the open counter window, under the bunting and above the DRESS UP button,
            // on the dark wood so it reads cleanly and leaves the roof clear
            var note = NewText("Note", shop, 15, FontStyles.Bold, TextAlignmentOptions.Center,
                new Vector2(190f / 620f, 106f / 380f), new Vector2(425f / 620f, 133f / 380f), Vector2.zero, Vector2.zero);
            note.text = "Bring cans home from every game";
            note.color = UITheme.Cream;
            note.enableAutoSizing = true;
            note.fontSizeMin = 10f;
            note.fontSizeMax = 15f;
            note.textWrappingMode = TextWrappingModes.NoWrap;
            note.raycastTarget = false;
        }

        /// <summary>Opens DRESS UP over the menu; the mirror shows the new look when you come back.</summary>
        private void OnShopPressed()
        {
            DressUpScreen.Open(canvas, BuildMirror);
        }

        private static void Tag(Transform parent, string name, string text, Vector2 anchor, Vector2 min, Vector2 max,
            Color fill, Color ink, float size, float tilt)
        {
            var rect = NewRect(name, parent, anchor, anchor, min, max);
            rect.localEulerAngles = new Vector3(0f, 0f, tilt);
            var shadow = NewRect("Shadow", rect, Vector2.zero, Vector2.one, new Vector2(4f, -6f), new Vector2(4f, -6f));
            Rounded(shadow.gameObject.AddComponent<Image>(), new Color(0f, 0f, 0f, 0.35f), 6).raycastTarget = false;
            var face = NewRect("Face", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Rounded(face.gameObject.AddComponent<Image>(), fill, 6).raycastTarget = false;
            var edge = face.gameObject.AddComponent<Outline>();
            edge.effectColor = UITheme.Charcoal;
            edge.effectDistance = new Vector2(2f, -2f);
            var label = SundownFonts.UseTitle(NewText("Label", face, size, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            label.text = text;
            label.color = ink;
        }

        private void BuildFooter()
        {
            // Design feedback (Nov 26): bottom left
            var footer = NewText("Footer", canvas, 20, FontStyles.Normal, TextAlignmentOptions.BottomLeft,
                Vector2.zero, Vector2.zero, new Vector2(40f, 28f), new Vector2(520f, 64f));
            footer.text = $"v{Application.version}  ·  Vartcade Studio";
            footer.color = UITheme.WithAlpha(UITheme.Cream, 0.45f);
        }
    }
}
