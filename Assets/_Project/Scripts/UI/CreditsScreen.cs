using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using TDTS.Managers;
using UnityEngine.UI;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// Credits, opened from the main menu's CREDITS button: the VARTCADE STUDIO team as polaroids (their "Meet the"
    /// cards, Resources/Credits), then the game, what it was made with (engine, soundfont, fonts and their licences),
    /// and the group photo. It rolls slowly like film credits until you scroll it yourself; Esc or DONE closes it.
    /// </summary>
    public class CreditsScreen : MonoBehaviour
    {
        /// <summary>One person in the credits. Photo is a sprite in Resources/Credits ("" draws a paper card with initials).</summary>
        private struct Member
        {
            public string role, name, photo;
            public Member(string role, string name, string photo) { this.role = role; this.name = name; this.photo = photo; }
        }

        // Order: the studio head, the heads of each team, then everyone else (titles as on the team's own cards)
        private static readonly Member[] Team =
        {
            new Member("STUDIO HEAD", "Ephraim Palma", "palma"),
            new Member("HEAD DEVELOPER", "Lemuel Chua", "chua"),
            new Member("HEAD DESIGNER", "Rex Jean Villa", "villa"),
            new Member("HEAD GUILDER", "Kennyron Vargas", "vargas"),
            new Member("GAME DEVELOPER", "Jairus Carl Esteban", "esteban"),
            new Member("GAME DESIGNER", "Andrea Marie Barros", "barros"),
            new Member("GAME ARTIST", "Rico Lyndon Cuevas", "cuevas"),
            new Member("GUILD", "Raissel Hombre Velasco", ""),
            new Member("DEVLOGS & GUILD", "Klarence Geriz Dalagan Cabrera", "anonymous"), // an anonymous profile picture until there is a photo
        };

        private const string MadeWith =
            "<size=120%><b>TEN DAYS TO SUNDOWN</b></size>\n" +
            "<color=#6A5A48>a game by VARTCADE STUDIO · BSIT 3-4</color>\n\n" +
            "<color=#B53B32>STUDIO HEAD</color>\n" +
            "Ephraim Palma\n\n" +
            "<color=#B53B32>DEVELOPMENT</color>\n" +
            "Lemuel Chua <color=#6A5A48>(Head Developer)</color> · Jairus Carl Esteban <color=#6A5A48>(Game Developer)</color>\n\n" +
            "<color=#B53B32>DESIGN</color>\n" +
            "Rex Jean Villa <color=#6A5A48>(Head Designer)</color> · Andrea Marie Barros <color=#6A5A48>(Game Designer)</color>\n\n" +
            "<color=#B53B32>ILLUSTRATIONS</color>\n" +
            "Andrea Marie Barros · Rex Jean Villa · Rico Lyndon Cuevas <color=#6A5A48>(Game Artist)</color>\n\n" +
            "<color=#B53B32>GUILD & DEVLOGS</color>\n" +
            "Kennyron Vargas <color=#6A5A48>(Head Guilder)</color>\n" +
            "Klarence Geriz Dalagan Cabrera <color=#6A5A48>(Devlogs & Guild)</color>\n" +
            "Raissel Hombre Velasco <color=#6A5A48>(Guild)</color>\n\n" +
            "<color=#B53B32>ONLINE</color>\n" +
            "Unity Multiplayer Services and Relay\n\n" +
            "<color=#B53B32>MUSIC</color>\n" +
            "Played on the GeneralUser GS soundfont by S. Christian Collins\n\n" +
            "<color=#B53B32>FONTS</color>\n" +
            "Anton (SIL Open Font License) · Roboto (Apache License 2.0) · Special Elite (Apache License 2.0)";

        // At the very end: every tool the team used (Dec 1)
        private const string Tools =
            "<color=#B53B32>TOOLS WE USED</color>\n" +
            "CapCut · Unity · Krita · Procreate · ibisPaint · Claude · GitHub";

        private const float CardW = 330f, CardH = 440f, PhotoSize = 300f, RowGap = 40f;
        private static readonly float[] Tilts = { -2.5f, 1.8f, -1.2f, 2.6f, 1.4f, -2.2f, 2.4f, -1.6f };

        private RectTransform overlay;
        private ScrollRect scroll;
        private Action onClose;
        private bool userScrolled;
        private float autoValue = 1f;
        private float openedAt;
        private readonly System.Collections.Generic.List<RectTransform> cards = new System.Collections.Generic.List<RectTransform>();

        /// <summary>Opens the credits over the canvas. onClose runs when it closes.</summary>
        public static GameObject Open(Transform canvas, Action onClose = null)
        {
            RectTransform overlay = MenuScreens.Overlay("Credits", canvas);
            var screen = overlay.gameObject.AddComponent<CreditsScreen>();
            screen.overlay = overlay;
            screen.onClose = onClose;
            screen.openedAt = Time.unscaledTime;
            screen.Build();
            return overlay.gameObject;
        }

        private void Build()
        {
            // A framed cork board made for this screen (UI3/credits_board, 1680 x 1000, so nothing is stretched); the
            // grey pop-up panel only if the art is missing
            RectTransform panel;
            Sprite boardArt = ArtKit.Get("UI3/credits_board");
            if (boardArt != null)
            {
                panel = NewRect("Board", overlay, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-840f, -500f), new Vector2(840f, 500f));
                Image board = panel.gameObject.AddComponent<Image>();
                board.sprite = boardArt;
                var boardShadow = panel.gameObject.AddComponent<Shadow>();
                boardShadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
                boardShadow.effectDistance = new Vector2(0f, -12f);
            }
            else panel = NewPanel("Panel", overlay, new Vector2(-840f, -500f), new Vector2(840f, 500f));
            FitToHeight(panel, overlay, 1000f); // all of it shows on wide phones

            var title = SundownFonts.Poster(NewText("Title", panel, 64, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 1f), Vector2.one, new Vector2(60f, -118f), new Vector2(-60f, -30f)));
            title.text = "CREDITS";
            var studio = SundownFonts.UseTitle(NewText("Studio", panel, 24, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 1f), Vector2.one, new Vector2(60f, -160f), new Vector2(-60f, -116f)));
            studio.text = "VARTCADE STUDIO  ·  VIBE  ||  ART  ||  ARCADE";
            studio.characterSpacing = 6f;
            studio.color = UITheme.Gold;

            // The scrolling roll: the cork shows through; a brass scrollbar on the right
            var viewport = NewRect("Viewport", panel, Vector2.zero, Vector2.one, new Vector2(64f, 112f), new Vector2(-104f, -186f));
            viewport.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // catches drags; invisible
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = NewRect("Content", viewport, new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);

            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            viewport.gameObject.AddComponent<ScrollWatcher>().owner = this;
            BuildScrollbar(panel);

            float width = 1680f - 64f - 104f; // the viewport's width
            float y = 30f;

            // The team: 4 polaroids a row
            Heading(content, "THE TEAM", ref y);
            const int columns = 4;
            float gap = (width - columns * CardW) / (columns + 1);
            for (int i = 0; i < Team.Length; i++)
            {
                int col = i % columns, row = i / columns;
                int rowCount = Mathf.Min(columns, Team.Length - row * columns);
                float x = width / 2f + (col - (rowCount - 1) / 2f) * (CardW + gap);
                float top = y + row * (CardH + RowGap);
                cards.Add(Polaroid(content, Team[i], x, top, Tilts[i % Tilts.Length]));
            }
            y += Mathf.Ceil(Team.Length / (float)columns) * (CardH + RowGap) + 20f;

            // The game and what it was made with
            Note(content, y, 1180f, 1.2f);
            var made = NewText("MadeWith", content, 28, FontStyles.Normal, TextAlignmentOptions.Top,
                new Vector2(0f, 1f), Vector2.one, new Vector2(150f, -(y + 1160f)), new Vector2(-150f, -(y + 30f)));
            made.text = MadeWith;
            made.color = UITheme.Charcoal;
            made.lineSpacing = 6f;
            made.enableAutoSizing = true; // long lines shrink a little rather than run off the paper
            made.fontSizeMin = 22f;
            made.fontSizeMax = 28f;
            y += 1220f;

            // The group photo, then the sign-off
            Sprite group = ArtKit.Get("Credits/team");
            if (group != null)
            {
                var photo = NewRect("TeamPhoto", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-330f, -(y + 660f)), new Vector2(330f, -y));
                var frame = photo.gameObject.AddComponent<Image>();
                Rounded(frame, UITheme.Cream, 6);
                frame.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(6f, -8f);
                var image = NewRect("Photo", photo, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f)).gameObject.AddComponent<Image>();
                image.sprite = group;
                image.preserveAspect = true;
                image.raycastTarget = false;
                photo.localEulerAngles = new Vector3(0f, 0f, -1.5f);
                Pin(photo, 10f);
                y += 700f;
            }
            Note(content, y, 150f, -0.8f);
            var tools = NewText("Tools", content, 30, FontStyles.Normal, TextAlignmentOptions.Top,
                new Vector2(0f, 1f), Vector2.one, new Vector2(150f, -(y + 140f)), new Vector2(-150f, -(y + 26f)));
            tools.text = Tools;
            tools.color = UITheme.Charcoal;
            tools.lineSpacing = 8f;
            y += 180f;

            var thanks = SundownFonts.Poster(NewText("Thanks", content, 54, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -(y + 90f)), new Vector2(0f, -y)));
            thanks.text = "THANK YOU FOR PLAYING";
            y += 160f;
            content.sizeDelta = new Vector2(0f, y);

            var done = NewRect("Done", panel, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-300f, 30f), new Vector2(-60f, 96f));
            MakeButton(done, "Done", AccentColor, Close, 26);

            StartCoroutine(PopIn());
        }

        /// <summary>A section heading on a dark tag pinned to the cork.</summary>
        private static void Heading(RectTransform content, string text, ref float y)
        {
            var tag = NewRect(text, content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-170f, -(y + 58f)), new Vector2(170f, -y));
            Rounded(tag.gameObject.AddComponent<Image>(), UITheme.Charcoal, 8).raycastTarget = false;
            var edge = tag.gameObject.AddComponent<Outline>();
            edge.effectColor = UITheme.Gold;
            edge.effectDistance = new Vector2(2f, -2f);
            tag.localEulerAngles = new Vector3(0f, 0f, 1.2f);
            var label = SundownFonts.UseTitle(NewText("Label", tag, 36, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -2f)));
            label.text = text;
            label.characterSpacing = 8f;
            label.color = UITheme.Gold;
            Pin(tag, 6f, 0.07f); // at the tag's left end, clear of the words
            y += 84f;
        }

        /// <summary>A sheet of paper pinned to the cork behind a block of text (UI3/note_paper, 9-sliced).</summary>
        private static void Note(RectTransform content, float top, float height, float tilt)
        {
            var sheet = NewRect("Note", content, new Vector2(0f, 1f), Vector2.one, new Vector2(110f, -(top + height)), new Vector2(-110f, -top));
            Image paper = sheet.gameObject.AddComponent<Image>();
            Sprite art = ArtKit.Get("UI3/note_paper");
            if (art != null) { paper.sprite = art; paper.type = Image.Type.Sliced; }
            else Rounded(paper, UITheme.Cream, 6);
            paper.raycastTarget = false;
            var shadow = sheet.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.4f);
            shadow.effectDistance = new Vector2(5f, -7f);
            sheet.localEulerAngles = new Vector3(0f, 0f, tilt);
            Pin(sheet, 4f);
        }

        /// <summary>A red push-pin at the top middle of something pinned to the board.</summary>
        private static void Pin(RectTransform target, float down, float across = 0.5f)
        {
            Sprite art = ArtKit.Get("UI3/pin");
            if (art == null) return;
            var pin = NewRect("Pin", target, new Vector2(across, 1f), new Vector2(across, 1f), new Vector2(-24f, -down - 40f), new Vector2(24f, -down + 8f));
            Image image = pin.gameObject.AddComponent<Image>();
            image.sprite = art;
            image.raycastTarget = false;
        }

        /// <summary>A brass scrollbar in a sunk wooden slot down the board's right side (UI3/scroll_track, scroll_handle).</summary>
        private void BuildScrollbar(RectTransform panel)
        {
            var barRect = NewRect("Scrollbar", panel, new Vector2(1f, 0f), Vector2.one, new Vector2(-94f, 118f), new Vector2(-58f, -192f));
            Image track = barRect.gameObject.AddComponent<Image>();
            Sprite trackArt = ArtKit.Get("UI3/scroll_track");
            if (trackArt != null) { track.sprite = trackArt; track.type = Image.Type.Sliced; }
            else Rounded(track, new Color32(0x3C, 0x24, 0x16, 255), 12);
            var area = NewRect("SlidingArea", barRect, Vector2.zero, Vector2.one, new Vector2(0f, 4f), new Vector2(0f, -4f));
            var handle = NewRect("Handle", area, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image knob = handle.gameObject.AddComponent<Image>();
            Sprite knobArt = ArtKit.Get("UI3/scroll_handle");
            if (knobArt != null) { knob.sprite = knobArt; knob.type = Image.Type.Sliced; }
            else Rounded(knob, UITheme.Gold, 12);
            var bar = barRect.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle;
            bar.targetGraphic = knob;
            bar.direction = Scrollbar.Direction.BottomToTop;
            ColorBlock tint = bar.colors;
            tint.highlightedColor = new Color(1f, 0.93f, 0.78f);
            tint.pressedColor = new Color(0.85f, 0.75f, 0.6f);
            bar.colors = tint;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        /// <summary>A polaroid: their card photo (or a paper card with initials), role in brick, name in charcoal.</summary>
        private static RectTransform Polaroid(RectTransform content, Member m, float centreX, float top, float tilt)
        {
            var card = NewRect(m.name, content, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
            card.sizeDelta = new Vector2(CardW, CardH);
            card.anchoredPosition = new Vector2(centreX, -(top + CardH / 2f));
            card.localEulerAngles = new Vector3(0f, 0f, tilt);
            Image paper = card.gameObject.AddComponent<Image>();
            Rounded(paper, UITheme.Cream, 4);
            var shadow = card.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            shadow.effectDistance = new Vector2(5f, -7f);
            Pin(card, 2f);

            float inset = (CardW - PhotoSize) / 2f;
            var window = NewRect("Photo", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-PhotoSize / 2f, -inset - PhotoSize), new Vector2(PhotoSize / 2f, -inset));
            Image photo = window.gameObject.AddComponent<Image>();
            photo.raycastTarget = false;
            Sprite sprite = string.IsNullOrEmpty(m.photo) ? null : ArtKit.Get("Credits/" + m.photo);
            if (sprite != null)
            {
                photo.sprite = sprite;
                photo.preserveAspect = true;
            }
            else
            {
                // No photo yet: a dark paper square with their initials, like the other cards' style
                photo.color = UITheme.Charcoal;
                var initials = SundownFonts.Poster(NewText("Initials", window, 120, FontStyles.Normal, TextAlignmentOptions.Center,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
                initials.text = Initials(m.name);
            }

            var role = SundownFonts.UseTitle(NewText("Role", card, 26, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 66f), new Vector2(-12f, 104f)));
            role.text = m.role;
            role.color = UITheme.Brick;
            role.characterSpacing = 3f;
            var name = NewText("Name", card, 24, FontStyles.Bold, TextAlignmentOptions.Top,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 6f), new Vector2(-12f, 66f));
            name.text = m.name;
            name.color = UITheme.Charcoal;
            name.enableAutoSizing = true;
            name.fontSizeMin = 16f;
            name.fontSizeMax = 24f;
            return card;
        }

        private static string Initials(string name)
        {
            string[] parts = name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            return (parts[0].Substring(0, 1) + (parts.Length > 1 ? parts[parts.Length - 1].Substring(0, 1) : "")).ToUpperInvariant();
        }

        /// <summary>The polaroids drop onto the board one after another (all at once with Reduce motion).</summary>
        private IEnumerator PopIn()
        {
            if (GameSettings.ReduceMotion) yield break;
            foreach (RectTransform c in cards) c.localScale = Vector3.zero;
            for (int i = 0; i < cards.Count; i++)
            {
                RectTransform card = cards[i];
                StartCoroutine(Pop(card));
                TDTS.Audio.Sfx.Play("paper_rustle", 0.25f, 0.15f);
                yield return new WaitForSecondsRealtime(0.09f);
            }
        }

        private static IEnumerator Pop(RectTransform card)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.35f)
            {
                if (card == null) yield break;
                const float c = 1.7f;
                float k = 1f + (c + 1f) * Mathf.Pow(t - 1f, 3f) + c * Mathf.Pow(t - 1f, 2f); // overshoot, then settle
                card.localScale = Vector3.one * k;
                yield return null;
            }
            if (card != null) card.localScale = Vector3.one;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { Close(); return; }
            if (scroll == null || userScrolled || GameSettings.ReduceMotion) return;
            // A slow roll (about 40 px a second), starting once the cards have landed
            if (Time.unscaledTime - openedAt < 2.5f) return;
            // Moved by hand (the scrollbar, a drag, the wheel)? Then the roll stops and leaves it there
            if (Mathf.Abs(scroll.verticalNormalizedPosition - autoValue) > 0.003f) { userScrolled = true; return; }
            float range = Mathf.Max(1f, scroll.content.rect.height - scroll.viewport.rect.height);
            autoValue = Mathf.Max(0f, autoValue - 40f * Time.unscaledDeltaTime / range);
            scroll.verticalNormalizedPosition = autoValue;
        }

        private void Close()
        {
            if (overlay == null) return;
            Destroy(overlay.gameObject);
            onClose?.Invoke();
        }

        /// <summary>Any scroll or drag on the roll stops the automatic roll, so the player can read at their own pace.</summary>
        private class ScrollWatcher : MonoBehaviour, IScrollHandler, IBeginDragHandler
        {
            public CreditsScreen owner;
            public void OnScroll(PointerEventData e) { if (owner != null) owner.userScrolled = true; }
            public void OnBeginDrag(PointerEventData e) { if (owner != null) owner.userScrolled = true; }
        }
    }
}
