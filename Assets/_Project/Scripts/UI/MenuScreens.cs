using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TDTS.Data;
using TDTS.Managers;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// Pop-up screens shared by the Main menu and the in-game menu: How to play, Settings and Profile.
    /// Each one dims what's behind it and closes itself with its own button.
    /// </summary>
    public static class MenuScreens
    {
        private static readonly Color FieldColor = new Color32(0x0C, 0x0F, 0x1A, 255);
        private static readonly Color MutedText = new Color32(0xC9, 0xC2, 0xB2, 255); // HintColor: readable on the dark inset

        // ---------- How to play ----------

        // Written from the rules as the game runs them (GameManager), not the printed rulebook
        private static readonly (string tab, string title, string body)[] Pages =
        {
            ("Goal", "Make it to the bunker",
                "The sun sets in <b>ten days</b>. When it does, the bunker has only <b>two seats</b> (three with 5 or 6 players).\n\n" +
                "Whoever holds the <color=#FAC775><b>Bunker Key</b></color> gets a seat, no matter what. " +
                "It hides on the <b>back</b> of an ordinary Supply card, so you may not know who has it... even if it's you.\n\n" +
                "The other seats go to players holding <b>3 different kinds</b> of real Supply (Food, Water, Medicine, Entertainment), most kinds first. " +
                "Everyone else is left outside when the light goes."),

            ("Your cards", "Every card has two faces",
                "You can always see the <b>front</b> of your own cards: Food, Water, Medicine, Entertainment, or an action.\n\n" +
                "The <b>back</b> is what really counts, and you can't see it until you <b>peek</b>. " +
                "A Food front might hide <b>real Supply</b>, worthless <b>Trash</b>... or the <b>Bunker Key</b>.\n\n" +
                "Peeked cards get a <color=#FFD54A><b>gold dot</b></color>. At Night, tap one to see its back again; by day it stays hidden. " +
                "Everyone can always see the <b>fronts</b> of everyone's cards; only backs are secret. " +
                "There's <b>no limit</b> to how many cards you can hold."),

            ("Day", "Day: eyes open, one action",
                "Players take turns in order. On your turn, do <b>one</b> of these:\n\n" +
                "<b>Trade</b>  Pick one of your cards, tap a player, then choose which of their cards you want. They accept or refuse.\n" +
                "<b>Scavenge</b>  Tap the draw pile to draw its top card.\n" +
                "<b>Play card</b>  Play a <b>Morning Action</b> card, like Swap Deck or Reverse Turn. Each one works once and is then discarded.\n\n" +
                "There's no passing: your turn ends once you've made your move."),

            ("Night", "Night: eyes closed, one action",
                "Everyone closes their eyes. <b>Peeking is free</b>: click any of your cards to turn it over and learn its back, as often as you like. " +
                "Then take <b>one</b> action: <b>Steal, Swap or play a Night card</b>. After it you have 10 seconds to look around, or press Enter.\n\n" +
                "<b>Steal</b>  Click a player, then <b>choose</b> which of their cards to take.\n" +
                "<b>Swap</b>  Drag one of your cards onto a player, then pick the card of theirs you take.\n" +
                "<b>Play card</b>  Play a <b>Night Action</b> you've peeked at, like the Flashlight.\n\n" +
                "Everyone else only hears that <i>someone did something in the dark</i>."),

            ("Rondo", "The Rondo",
                "From <b>Day 6</b>, the Rondo dial in the middle of the table spins every morning:\n\n" +
                "<b>Purge</b>  5 cards burn off the draw pile.\n" +
                "<b>Trading Only</b>  No Scavenge and no action cards today.\n" +
                "<b>Hunger Disaster</b>  Everyone loses a real Food.\n" +
                "<b>Outbreak</b>  Everyone loses a real Medicine or Entertainment.\n" +
                "<b>Tornado</b>  Every hand is shuffled together and dealt back out.\n" +
                "<b>Doomsday Clock</b>  Sundown comes a day sooner.\n" +
                "<b>Blackout</b>  Eyes stay closed all Day.\n" +
                "<b>Peaceful Day</b>  Nothing happens. Enjoy it."),

            ("Controls", "Playing on screen",
                "<b>Tap a player</b> to see their cards close up and target them for Trade, Steal, Swap or an action card. " +
                "Pick one of their cards and Trade, Steal or Swap right there.\n" +
                "<b>Tap one of your cards</b> to pick it. At Night, press <b>Peek</b> to look at its back. At Night, tapping a peeked card shows its back again.\n" +
                "<b>Tap the draw pile</b> to Scavenge.\n" +
                "The <b>log</b> in the middle tells you what just happened and how many actions you have left.\n\n" +
                "Press <b>Esc</b> any time for the menu, these rules and the settings.\n\n" +
                "<size=150%><color=#FF6A3D><b>TRUST NO ONE.</b></color></size>"),
        };

        // One picture per page (Resources paths); a page whose picture is missing just shows its text wide
        private static readonly string[] PagePictures =
        {
            "Cards/Backs/back_food_key",        // Goal: the Bunker Key hides on a back
            "Cards/Backs/back_water_supply",    // Your cards: a real Supply back
            "Cards/Days/day_01",                // Day
            "Cards/Days/night_01",              // Night
            "Wheel/wheel_face",                 // Rondo
            "RoomV3/room_day1",                 // Controls: the table
        };

        public static GameObject HowToPlay(Transform canvas, Action onClose = null)
        {
            RectTransform overlay = Overlay("HowToPlay", canvas);
            var panel = NewPanel("Panel", overlay, new Vector2(-620f, -410f), new Vector2(620f, 410f));

            // Header: the screen's name on the left, the game's one rule on the right
            var heading = SundownFonts.Poster(NewText("Heading", panel, 40, FontStyles.Normal, TextAlignmentOptions.Left,
                new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -104f), new Vector2(-56f, -44f)));
            heading.text = "HOW TO PLAY";
            heading.characterSpacing = 6f;
            heading.color = TextColor;

            var motto = SundownFonts.Poster(NewText("Motto", panel, 40, FontStyles.Normal, TextAlignmentOptions.Right,
                new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -104f), new Vector2(-56f, -44f)));
            motto.text = "TRUST NO ONE.";
            motto.characterSpacing = 6f;
            motto.color = new Color32(0xFF, 0x6A, 0x3D, 255);
            var mottoGlow = motto.gameObject.AddComponent<Shadow>();
            mottoGlow.effectColor = new Color(0.55f, 0.08f, 0.02f, 0.9f);
            mottoGlow.effectDistance = new Vector2(3f, -3f);

            var title = SundownFonts.Poster(NewText("Title", panel, 56, FontStyles.Normal, TextAlignmentOptions.Left,
                new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -250f), new Vector2(-56f, -176f)));

            var body = NewText("Body", panel, 28, FontStyles.Normal, TextAlignmentOptions.TopLeft,
                Vector2.zero, new Vector2(0.62f, 1f), new Vector2(56f, 132f), new Vector2(0f, -266f));

            // Design feedback (Nov 26): every page has a picture from the game's own art on the right
            var picture = NewRect("Picture", panel, new Vector2(0.65f, 0f), Vector2.one, new Vector2(0f, 130f), new Vector2(-56f, -186f));
            Image pictureImage = picture.gameObject.AddComponent<Image>();
            pictureImage.preserveAspect = true;
            pictureImage.raycastTarget = false;
            var pictureShadow = picture.gameObject.AddComponent<Shadow>();
            pictureShadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            pictureShadow.effectDistance = new Vector2(6f, -8f);
            body.color = TextColor;
            body.lineSpacing = 12f;
            body.enableAutoSizing = true;
            body.fontSizeMin = 18f;
            body.fontSizeMax = 28f;

            // Tabs across the top
            var tabs = NewRect("Tabs", panel, new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -168f), new Vector2(-56f, -112f));
            var row = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;

            var tabButtons = new List<Button>();
            int page = 0;
            void Show(int index)
            {
                page = Mathf.Clamp(index, 0, Pages.Length - 1);
                title.text = Pages[page].title;
                body.text = Pages[page].body;
                Sprite art = ArtKit.Get(PagePictures[page]);
                pictureImage.sprite = art;
                pictureImage.enabled = art != null;
                body.rectTransform.anchorMax = new Vector2(art != null ? 0.62f : 1f, 1f);
                body.rectTransform.offsetMax = new Vector2(art != null ? 0f : -56f, -266f);
                if (art != null) Motion.PopIn(picture, 0.3f, 0f, 0.85f);
                for (int i = 0; i < tabButtons.Count; i++)
                    tabButtons[i].colors = Tints(i == page ? AccentColor : ButtonColor);
            }
            for (int i = 0; i < Pages.Length; i++)
            {
                int index = i;
                tabButtons.Add(MakeButton(tabs, Pages[i].tab, ButtonColor, () => Show(index), 20));
            }

            var footer = NewRect("Footer", panel, Vector2.zero, new Vector2(1f, 0f), new Vector2(56f, 46f), new Vector2(-56f, 108f));
            var buttons = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            buttons.spacing = 14f;
            buttons.childControlWidth = buttons.childControlHeight = true;
            buttons.childForceExpandWidth = buttons.childForceExpandHeight = true;
            MakeButton(footer, "‹  Back", ButtonColor, () => Show(page - 1), 24);
            MakeButton(footer, "Next  ›", ButtonColor, () => Show(page + 1), 24);
            MakeButton(footer, "Got it", AccentColor, () => Close(overlay, onClose), 24);

            Show(0);
            return overlay.gameObject;
        }

        // ---------- Settings ----------

        public static GameObject Settings(Transform canvas, Action onClose = null)
        {
            RectTransform overlay = Overlay("Settings", canvas);
            var panel = NewPanel("Panel", overlay, new Vector2(-420f, -508f), new Vector2(420f, 508f));
            FitToHeight(panel, overlay, 1016f); // all of it shows on wide phones

            var title = SundownFonts.Poster(NewText("Title", panel, 56, FontStyles.Normal, TextAlignmentOptions.Left,
                new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -126f), new Vector2(-56f, -46f)));
            title.text = "SETTINGS";

            float y = -150f;
            RectTransform Row(string label, string hint)
            {
                var text = NewText(label, panel, 28, FontStyles.Bold, TextAlignmentOptions.Left,
                    new Vector2(0f, 1f), new Vector2(0.45f, 1f), new Vector2(56f, y - 70f), new Vector2(0f, y));
                text.text = $"{label}\n<size=72%><color=#C9C2B2>{hint}</color></size>";
                text.fontStyle = FontStyles.Normal;
                var control = NewRect(label + "Control", panel, new Vector2(0.45f, 1f), new Vector2(1f, 1f),
                    new Vector2(12f, y - 58f), new Vector2(-56f, y - 10f));
                y -= 96f;
                return control;
            }

            Slider volume = MakeSlider(Row("Volume", "Everything: sound and music"), GameSettings.Volume);
            volume.onValueChanged.AddListener(v => GameSettings.Volume = v);

            Slider music = MakeSlider(Row("Music", "Background music only"), GameSettings.MusicVolume);
            music.onValueChanged.AddListener(v => GameSettings.MusicVolume = v);

            Slider sound = MakeSlider(Row("Sound", "Effects and room ambience"), GameSettings.SoundVolume);
            sound.onValueChanged.AddListener(v => GameSettings.SoundVolume = v);

            Segmented(Row("Fullscreen", "Fill the whole screen"), new[] { "On", "Off" },
                GameSettings.Fullscreen ? 0 : 1, i => GameSettings.Fullscreen = i == 0);

            Segmented(Row("Bot speed", "How long bots think"), new[] { "Slow", "Normal", "Fast" },
                (int)GameSettings.Bots, i => GameSettings.Bots = (GameSettings.BotSpeed)i);

            Segmented(Row("Reduce motion", "Still backgrounds, no flicker"), new[] { "On", "Off" },
                GameSettings.ReduceMotion ? 0 : 1, i => GameSettings.ReduceMotion = i == 0);

            Segmented(Row("Screen filters", "Warm tint, paper, dusk and night"), new[] { "All", "Light", "Off" },
                (int)GameSettings.ScreenFilters, i => GameSettings.ScreenFilters = (GameSettings.Filters)i);

            Segmented(Row("Quick chat", "Other players' speech bubbles"), new[] { "Show", "Hide" },
                GameSettings.ShowChat ? 0 : 1, i => GameSettings.ShowChat = i == 0);

            var done = NewRect("Done", panel, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-296f, 36f), new Vector2(-56f, 100f));
            MakeButton(done, "Done", AccentColor, () => Close(overlay, onClose), 24);

            return overlay.gameObject;
        }

        // ---------- Profile ----------

        private static readonly Color TileColor = new Color32(0x1A, 0x1E, 0x2E, 255);
        private static readonly Color WinColor = new Color32(0x5F, 0xB8, 0x7A, 255);
        private static readonly Color LossColor = new Color32(0xD9, 0x5B, 0x5B, 255);
        private static readonly Color NoGameColor = new Color32(0x2A, 0x31, 0x45, 255);

        // Avatar colours, picked from your name so it stays the same game to game
        private static readonly Color[] AvatarColors =
        {
            new Color32(0xE0, 0x7A, 0x2E, 255), new Color32(0x4F, 0x8F, 0xD9, 255), new Color32(0x5F, 0xB8, 0x7A, 255),
            new Color32(0xB5, 0x6C, 0xD6, 255), new Color32(0xD9, 0x5B, 0x6A, 255), new Color32(0xD6, 0xB8, 0x4A, 255),
        };

        /// <summary>The name you play under (the one you type in the Lobby).</summary>
        public static string ProfileName
        {
            get
            {
                if (PlayerProfile.SignedIn) return PlayerProfile.Account;
                string name = Networking.SessionManager.SavedPlayerName;
                return string.IsNullOrWhiteSpace(name) ? "Guest" : name.Trim();
            }
        }

        public static Color AvatarColor(string name)
        {
            int hash = 0;
            foreach (char c in name) hash = hash * 31 + c;
            return AvatarColors[Mathf.Abs(hash) % AvatarColors.Length];
        }

        /// <summary>A round badge with your initial.</summary>
        public static RectTransform Avatar(Transform parent, string name, float size)
        {
            var avatar = NewRect("Avatar", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            avatar.sizeDelta = new Vector2(size, size);
            Image disc = avatar.gameObject.AddComponent<Image>();
            disc.sprite = CircleSprite();
            disc.color = AvatarColor(name);
            disc.raycastTarget = false;
            var initial = SundownFonts.UseTitle(NewText("Initial", avatar, size * 0.5f, FontStyles.Normal,
                TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            initial.text = name.Substring(0, 1).ToUpperInvariant();
            initial.color = PanelColor;
            return avatar;
        }

        /// <summary>
        /// Your profile (design feedback, Nov 26: editable, with sign in / sign out, new layout).
        /// Left: your character from the cast, with arrows to pick another. Right: your name (editable),
        /// who's signed in, the numbers and your last ten games. Records are kept per name on this device.
        /// </summary>
        public static GameObject Profile(Transform canvas, Action onClose = null)
        {
            PlayerProfile profile = PlayerProfile.Current;
            string name = ProfileName;

            RectTransform overlay = Overlay("Profile", canvas);
            var panel = NewPanel("Panel", overlay, new Vector2(-600f, -400f), new Vector2(600f, 400f));
            void Reopen() { Close(overlay, null); Profile(canvas, onClose); }

            // ----- Left: your character -----
            var stage = NewRect("Character", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(60f, -560f), new Vector2(400f, -60f));
            Rounded(stage.gameObject.AddComponent<Image>(), new Color(0f, 0f, 0f, 0.35f), 18).raycastTarget = false;
            stage.gameObject.AddComponent<RectMask2D>();
            int look = Mathf.Clamp(profile.character, 1, 6);
            Puppet.Create(stage, new Vector2(0.5f, 0.02f), look, 440f, look % 2 == 0);
            var lookLabel = NewText("LookLabel", stage, 20, FontStyles.Bold, TextAlignmentOptions.Center,
                new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -44f), new Vector2(0f, -10f));
            lookLabel.text = $"CHARACTER C{look}";
            lookLabel.characterSpacing = 8f;
            lookLabel.color = MutedText;

            var arrows = NewRect("Arrows", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(60f, -640f), new Vector2(400f, -576f));
            var arrowRow = arrows.gameObject.AddComponent<HorizontalLayoutGroup>();
            arrowRow.spacing = 12f;
            arrowRow.childControlWidth = arrowRow.childControlHeight = true;
            arrowRow.childForceExpandWidth = arrowRow.childForceExpandHeight = true;
            void Pick(int step)
            {
                profile.character = (look - 1 + step + 6) % 6 + 1;
                profile.SaveLook();
                Reopen();
            }
            MakeButton(arrows, "‹  Prev", ButtonColor, () => Pick(-1), 22);
            MakeButton(arrows, "Next  ›", ButtonColor, () => Pick(1), 22);

            // ----- Right: name, account, numbers -----
            const float left = 440f;
            var title = SundownFonts.Poster(NewText("Name", panel, 58, FontStyles.Normal, TextAlignmentOptions.BottomLeft,
                new Vector2(0f, 1f), Vector2.one, new Vector2(left, -126f), new Vector2(-60f, -50f)));
            title.text = name.ToUpperInvariant();
            title.enableAutoSizing = true;
            title.fontSizeMin = 30f;
            title.fontSizeMax = 58f;

            var account = NewText("Account", panel, 20, FontStyles.Normal, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), Vector2.one, new Vector2(left, -160f), new Vector2(-60f, -130f));
            account.text = PlayerProfile.SignedIn
                ? $"Signed in as <b>{PlayerProfile.Account}</b>" + (profile.gamesPlayed == 0 ? "  ·  no games yet" : $"  ·  playing since {profile.firstPlayed}")
                : "Playing as a guest. Sign in to keep your own record and look.";
            account.color = MutedText;

            // Edit the name, and sign in or out
            var nameRow = NewRect("NameRow", panel, new Vector2(0f, 1f), Vector2.one, new Vector2(left, -236f), new Vector2(-60f, -176f));
            TMP_InputField field = Input(nameRow, new Vector2(0f, 0f), new Vector2(0.56f, 1f), PlayerProfile.SignedIn ? "New name" : "Your name", 18);
            field.text = PlayerProfile.SignedIn ? PlayerProfile.Account : "";
            var nameButtons = NewRect("NameButtons", nameRow, new Vector2(0.58f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
            var nameButtonRow = nameButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            nameButtonRow.spacing = 10f;
            nameButtonRow.childControlWidth = nameButtonRow.childControlHeight = true;
            nameButtonRow.childForceExpandWidth = nameButtonRow.childForceExpandHeight = true;
            if (PlayerProfile.SignedIn)
            {
                MakeButton(nameButtons, "Save name", AccentColor, () =>
                {
                    if (!PlayerProfile.Rename(field.text)) { Motion.Shake((RectTransform)field.transform); return; }
                    Networking.SessionManager.SavedPlayerName = PlayerProfile.Account;
                    Reopen();
                }, 20);
                MakeButton(nameButtons, "Sign out", ButtonColor, () =>
                {
                    PlayerProfile.SignOut();
                    Reopen();
                }, 20);
            }
            else
            {
                MakeButton(nameButtons, "Sign in", AccentColor, () =>
                {
                    if (string.IsNullOrWhiteSpace(field.text)) { SignIn(canvas, Reopen); return; }
                    PlayerProfile.SignIn(field.text);
                    Networking.SessionManager.SavedPlayerName = PlayerProfile.Account;
                    Reopen();
                }, 20);
                MakeButton(nameButtons, "Accounts", ButtonColor, () => SignIn(canvas, Reopen), 20);
            }

            // The numbers, two rows of four
            var grid = NewRect("Stats", panel, new Vector2(0f, 1f), Vector2.one, new Vector2(left, -486f), new Vector2(-60f, -262f));
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(166f, 104f);
            layout.spacing = new Vector2(10f, 12f);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 4;

            Tile(grid, profile.gamesPlayed.ToString(), "GAMES", TextColor);
            Tile(grid, profile.wins.ToString(), "MADE IT INSIDE", WinColor);
            Tile(grid, profile.gamesPlayed == 0 ? "-" : $"{Mathf.RoundToInt(profile.WinRate * 100f)}%", "WIN RATE", TextColor);
            Tile(grid, profile.currentStreak.ToString(), "STREAK", AccentColor);
            Tile(grid, profile.longestStreak.ToString(), "BEST STREAK", AccentColor);
            Tile(grid, profile.keyWins.ToString(), "KEY WINS", new Color32(0xFA, 0xC7, 0x75, 255));
            Tile(grid, profile.bestSupply.ToString(), "MOST SUPPLY", TextColor);
            Tile(grid, profile.onlineGames.ToString(), "ONLINE", TextColor);

            // Last ten games, oldest on the left
            var caption = NewText("RecentLabel", panel, 18, FontStyles.Bold, TextAlignmentOptions.Left,
                new Vector2(0f, 1f), Vector2.one, new Vector2(left, -530f), new Vector2(-60f, -500f));
            caption.text = $"LAST {PlayerProfile.HistoryLength} GAMES   <color=#5FB87A>●</color> <size=80%>inside</size>   <color=#D95B5B>●</color> <size=80%>outside</size>";
            caption.characterSpacing = 6f;
            caption.color = MutedText;
            var dots = NewRect("Recent", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, -584f), new Vector2(left + 500f, -544f));
            for (int i = 0; i < PlayerProfile.HistoryLength; i++)
            {
                int index = i - (PlayerProfile.HistoryLength - profile.recent.Count);
                Color color = index < 0 ? NoGameColor : profile.recent[index] ? WinColor : LossColor;
                var dot = NewRect("Game", dots, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
                dot.sizeDelta = new Vector2(30f, 30f);
                dot.anchoredPosition = new Vector2(15f + i * 42f, 0f);
                Image image = dot.gameObject.AddComponent<Image>();
                image.sprite = CircleSprite();
                image.color = color;
                image.raycastTarget = false;
                Motion.PopIn(dot, 0.3f, 0.05f + i * 0.04f, 0.2f);
            }

            // Reset asks twice; Done closes
            var footer = NewRect("Footer", panel, Vector2.zero, new Vector2(1f, 0f), new Vector2(60f, 40f), new Vector2(-60f, 104f));
            var buttons = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            buttons.spacing = 14f;
            buttons.childControlWidth = buttons.childControlHeight = true;
            buttons.childForceExpandWidth = buttons.childForceExpandHeight = true;

            Button reset = null;
            bool armed = false;
            reset = MakeButton(footer, "Reset stats", ButtonColor, () =>
            {
                if (!armed)
                {
                    armed = true;
                    reset.GetComponentInChildren<TextMeshProUGUI>().text = "Tap again to erase";
                    reset.colors = Tints(LossColor);
                    return;
                }
                PlayerProfile.Reset();
                Reopen();
            }, 22);
            MakeButton(footer, "Done", AccentColor, () => Close(overlay, onClose), 24);

            Motion.PopIn(panel, 0.3f, 0f, 0.92f);
            return overlay.gameObject;
        }

        /// <summary>Pick a name that has played on this device, or type a new one.</summary>
        public static GameObject SignIn(Transform canvas, Action onDone)
        {
            RectTransform overlay = Overlay("SignIn", canvas);
            var panel = NewPanel("Panel", overlay, new Vector2(-400f, -330f), new Vector2(400f, 330f));

            var title = SundownFonts.Poster(NewText("Title", panel, 54, FontStyles.Normal, TextAlignmentOptions.Left,
                new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -116f), new Vector2(-56f, -40f)));
            title.text = "SIGN IN";
            var hint = NewText("Hint", panel, 20, FontStyles.Normal, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -150f), new Vector2(-56f, -118f));
            hint.text = "Who's playing? Each name keeps its own record and look on this device.";
            hint.color = MutedText;

            void Done(string who)
            {
                PlayerProfile.SignIn(who);
                Networking.SessionManager.SavedPlayerName = PlayerProfile.Account;
                Close(overlay, onDone);
            }

            var list = NewRect("Accounts", panel, new Vector2(0f, 1f), Vector2.one, new Vector2(56f, -400f), new Vector2(-56f, -170f));
            var column = list.gameObject.AddComponent<VerticalLayoutGroup>();
            column.spacing = 10f;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            List<string> names = PlayerProfile.Accounts();
            for (int i = 0; i < Mathf.Min(4, names.Count); i++)
            {
                string who = names[i];
                var slot = NewRect(who, list, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                slot.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
                MakeButton(slot, who, ButtonColor, () => Done(who), 22);
            }
            if (names.Count == 0)
            {
                var none = NewText("None", list, 20, FontStyles.Italic, TextAlignmentOptions.Left, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                none.text = "No one has signed in here yet.";
                none.color = MutedText;
            }

            var newRow = NewRect("NewRow", panel, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(56f, 130f), new Vector2(-56f, 190f));
            TMP_InputField field = Input(newRow, Vector2.zero, new Vector2(0.62f, 1f), "New name", 18);
            var go = NewRect("Go", newRow, new Vector2(0.65f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
            MakeButton(go, "Sign in", AccentColor, () =>
            {
                if (string.IsNullOrWhiteSpace(field.text)) { Motion.Shake((RectTransform)field.transform); return; }
                Done(field.text);
            }, 22);

            var footer = NewRect("Cancel", panel, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-276f, 40f), new Vector2(-56f, 100f));
            MakeButton(footer, "Cancel", ButtonColor, () => Close(overlay, null), 22);
            Motion.PopIn(panel, 0.3f, 0f, 0.92f);
            return overlay.gameObject;
        }

        /// <summary>A one-line text field filling the given anchors of parent.</summary>
        private static TMP_InputField Input(Transform parent, Vector2 anchorMin, Vector2 anchorMax, string hint, int maxLength)
        {
            var box = NewRect("Input", parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
            Image background = Rounded(box.gameObject.AddComponent<Image>(), new Color(0.95f, 0.92f, 0.85f, 1f), 10);
            var area = NewRect("Text Area", box, Vector2.zero, Vector2.one, new Vector2(16f, 4f), new Vector2(-16f, -4f));
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = NewText("Placeholder", area, 24, FontStyles.Italic, TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            placeholder.text = hint;
            placeholder.color = new Color(0f, 0f, 0f, 0.35f);
            var text = NewText("Text", area, 24, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            text.color = UITheme.Charcoal;
            var field = box.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = background;
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = maxLength;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.caretColor = UITheme.Brick;
            field.customCaretColor = true;
            return field;
        }

        private static void Tile(Transform grid, string value, string label, Color valueColor)
        {
            var tile = NewRect(label, grid, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Rounded(tile.gameObject.AddComponent<Image>(), TileColor, 16).raycastTarget = false;

            var number = SundownFonts.UseTitle(NewText("Value", tile, 52, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 0.36f), Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -6f)));
            number.text = value;
            number.color = valueColor;

            var caption = NewText("Label", tile, 15, FontStyles.Bold, TextAlignmentOptions.Center,
                Vector2.zero, new Vector2(1f, 0.36f), new Vector2(8f, 8f), new Vector2(-8f, 0f));
            caption.text = label;
            caption.characterSpacing = 8f;
            caption.color = MutedText;
        }

        // ---------- Pieces ----------

        /// <summary>A full-screen dimmer that blocks taps, holding a pop-up.</summary>
        public static RectTransform Overlay(string name, Transform canvas)
        {
            var overlay = NewRect(name, canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            overlay.SetAsLastSibling();
            overlay.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
            return overlay;
        }

        private static void Close(RectTransform overlay, Action onClose)
        {
            UnityEngine.Object.Destroy(overlay.gameObject);
            PlayerPrefs.Save();
            onClose?.Invoke();
        }

        /// <summary>A row of buttons where exactly one is lit, like On / Off.</summary>
        private static void Segmented(RectTransform parent, string[] options, int selected, Action<int> onPick)
        {
            var row = parent.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;

            var buttons = new Button[options.Length];
            void Light(int pick)
            {
                for (int i = 0; i < buttons.Length; i++) buttons[i].colors = Tints(i == pick ? AccentColor : ButtonColor);
            }
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                buttons[i] = MakeButton(parent, options[i], ButtonColor, () =>
                {
                    Light(index);
                    onPick(index);
                }, 22);
            }
            Light(selected);
        }

        private static Slider MakeSlider(RectTransform parent, float value)
        {
            var slider = parent.gameObject.AddComponent<Slider>();

            var track = NewRect("Track", parent, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -6f), new Vector2(0f, 6f));
            Rounded(track.gameObject.AddComponent<Image>(), FieldColor, 6);

            var fillArea = NewRect("FillArea", parent, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -6f), new Vector2(0f, 6f));
            var fill = NewRect("Fill", fillArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Rounded(fill.gameObject.AddComponent<Image>(), AccentColor, 6).raycastTarget = false;

            var handleArea = NewRect("HandleArea", parent, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(16f, -16f), new Vector2(-16f, 16f));
            var handle = NewRect("Handle", handleArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            handle.sizeDelta = new Vector2(32f, 0f);
            Image knob = handle.gameObject.AddComponent<Image>();
            knob.sprite = CircleSprite();
            knob.color = TextColor;

            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = knob;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(value);
            return slider;
        }
    }
}
