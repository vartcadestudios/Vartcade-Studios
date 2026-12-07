using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TDTS.Networking;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// The online lobby, built to wireframe board 02 (html/02_Lobby.html) number for number:
    /// the waiting room with the join code card, the table info box, six seat cards (puppet, HOST /
    /// BOT badge, name, READY), empty dashed seats, Leave, the empty-seat rule, Start game and the
    /// flavour line. Before you're seated it shows the Play online card from board 01-4:
    /// your name, Host a game, or Join with a code. Seats nobody takes are played by bots.
    /// </summary>
    public class LobbyController : MonoBehaviour
    {
        [SerializeField] private string mainMenuSceneName = "MainMenu";
        [SerializeField] private string offlineGameSceneName = "Game";

        private static readonly Color Ink = Board.Hex("#13191D");
        private static readonly Color Muted = Board.Hex("#B9AFA3");
        private static readonly Color Slate = Board.Hex("#2B2F33");
        private static readonly Color Ready = Board.Hex("#3E6B3A");
        private static readonly Color DashColor = Board.Hex("#6A6058");

        private SessionManager sessions;
        private bool busy;

        private RectTransform board, joinView, roomView, seatsRoot;
        private TMP_InputField nameField, codeField;
        private TextMeshProUGUI roleLabel, codeText, tableTitle, readyText, statusText, flavorText;
        private RectTransform tableBox;
        private Button startButton;
        private GameObject waitingForHost;
        private bool markedReady;
        private readonly List<Button> joinButtons = new List<Button>();
        private string seatsShown = "";

        private void Start()
        {
            TDTS.Audio.Music.Play(TDTS.Audio.MusicTrack.Menu);
            // With the v3.4 art present (Resources/Lobby) the corkboard of public tables and the waiting room at
            // the table take over (LobbyV3); this board-02 layout stays as the fallback
            if (LobbyV3.Available)
            {
                gameObject.AddComponent<LobbyV3>().Init(mainMenuSceneName);
                enabled = false;
                return;
            }

            sessions = SessionManager.GetOrCreate();
            sessions.OnSessionChanged += Refresh;
            sessions.OnStatus += ShowStatus;

            EnsureCameraAndEventSystem();
            Transform canvas = PlainCanvas(transform);
            board = Board.Create(canvas, Board.Hex("#121420"), "LobbyBoard");
            BuildRoom();
            BuildJoinView();
            BuildRoomView();
            statusText = Board.Text(board, "Status", "Pick a public table, press Quick play, or type the code a friend gives you.", 0f, 696f, 1280f, 16f, 12f, Muted,
                align: TextAlignmentOptions.Top);
            Refresh();
        }

        private void OnDestroy()
        {
            if (sessions == null) return;
            sessions.OnSessionChanged -= Refresh;
            sessions.OnStatus -= ShowStatus;
        }

        // ---------- Buttons ----------

        private async void Host()
        {
            if (busy) return;
            SetBusy(true);
            await sessions.HostAsync(nameField.text);
            SetBusy(false);
        }

        private async void HostPublic()
        {
            if (busy) return;
            SetBusy(true);
            await sessions.HostAsync(nameField.text, isPublic: true);
            SetBusy(false);
        }

        private async void QuickPlay()
        {
            if (busy) return;
            SetBusy(true);
            await sessions.QuickPlayAsync(nameField.text);
            SetBusy(false);
        }

        private async void JoinPublic(string sessionId)
        {
            if (busy) return;
            SetBusy(true);
            await sessions.JoinPublicAsync(sessionId, nameField.text);
            SetBusy(false);
            if (!sessions.InSession) RefreshTables(false); // it may have filled up or started
        }

        private async void Join()
        {
            if (busy) return;
            SetBusy(true);
            await sessions.JoinAsync(codeField.text.Replace(" ", ""), nameField.text);
            SetBusy(false);
        }

        private async void Leave()
        {
            if (busy) return;
            SetBusy(true);
            await sessions.LeaveAsync();
            SetBusy(false);
        }

        private async void BackToMenu()
        {
            if (sessions.InSession) await sessions.LeaveAsync();
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void PlayOffline()
        {
            if (sessions.InSession) return;
            SessionManager.SavedPlayerName = nameField.text;
            SceneManager.LoadScene(offlineGameSceneName);
        }

        private void CopyCode()
        {
            GUIUtility.systemCopyBuffer = sessions.JoinCode;
            ShowStatus($"Copied {sessions.JoinCode}.");
        }

        private void SetBusy(bool value)
        {
            busy = value;
            joinButtons.RemoveAll(b => b == null); // the public list rebuilds its JOIN buttons
            foreach (Button b in joinButtons) b.interactable = !value;
        }

        private void ShowStatus(string message)
        {
            if (statusText != null) statusText.text = message;
        }

        // ---------- Room (board 02 background) ----------

        private void BuildRoom()
        {
            var bg = NewRect("Background", board, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
            bg.texture = Board.Gradient((0f, Board.Hex("#121420")), (0.6f, Board.Hex("#1E1A22")), (1f, Board.Hex("#2A1E1A")));
            bg.raycastTarget = false;
            // repeating-linear-gradient(90deg, rgba(255,255,255,.02) 0 120px, rgba(0,0,0,.1) 120px 123px)
            for (float x = 120f; x < 1280f; x += 123f)
                Board.Rect(board, "Plank", x, 0f, 3f, 720f).gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.1f);
            // Floor: bottom 170 high, #17110F, 6 px #0E0A0B top border
            Board.Rect(board, "FloorEdge", 0f, 544f, 1280f, 6f).gameObject.AddComponent<Image>().color = Board.Hex("#0E0A0B");
            Board.Rect(board, "Floor", 0f, 550f, 1280f, 170f).gameObject.AddComponent<Image>().color = Board.Hex("#17110F");
            foreach (Image i in board.GetComponentsInChildren<Image>()) i.raycastTarget = false;
        }

        // ---------- Before you're seated: board 01-4's Play online card ----------

        private void BuildJoinView()
        {
            joinView = Board.Rect(board, "JoinView", 0f, 0f, 1280f, 720f);
            Board.Text(joinView, "Eyebrow", "ONLINE GAME", 40f, 30f, 400f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
            Board.Text(joinView, "Title", "PLAY ONLINE", 40f, 47f, 600f, 44f, 44f, UITheme.Cream, BoardFont.Title, letterSpacing: 1f);
            joinButtons.Add(Board.Poster(joinView, "‹ MENU", 1240f - 120f, 40f, 120f, 44f, Slate, UITheme.Cream, 18f, -1f, BackToMenu, shadow: false));

            // Left: the Play online card (name, quick play, host, join by code, offline)
            RectTransform card = Board.Box(joinView, "Card", 80f, 140f, 420f, 430f, UITheme.Cream, 10f, Ink, 4f);
            Board.Text(card, "NameLabel", "YOUR NAME", 24f, 20f, 300f, 14f, 11f, UITheme.Brick, bold: true, letterSpacing: 1f);
            nameField = Input(card, 24f, 38f, 372f, 40f, "Type your name", 16);
            nameField.text = SessionManager.SavedPlayerName;
            joinButtons.Add(Board.Poster(card, "QUICK PLAY", 24f, 92f, 372f, 56f, UITheme.Brick, UITheme.Cream, 26f, -1f, QuickPlay));
            joinButtons.Add(Board.Poster(card, "HOST PUBLIC TABLE", 24f, 160f, 372f, 44f, UITheme.TealDark, UITheme.Cream, 20f, -1f, HostPublic));
            joinButtons.Add(Board.Poster(card, "HOST PRIVATE (CODE ONLY)", 24f, 212f, 372f, 38f, Slate, UITheme.Cream, 16f, -1f, Host, shadow: false));

            Board.Rect(card, "Line", 24f, 274f, 150f, 2f).gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.15f);
            Board.Text(card, "Or", "OR", 174f, 267f, 72f, 14f, 11f, Board.Hex("#6B5F55"), bold: true, align: TextAlignmentOptions.Top);
            Board.Rect(card, "Line", 246f, 274f, 150f, 2f).gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.15f);

            Board.Text(card, "CodeLabel", "JOIN WITH A CODE", 24f, 290f, 300f, 14f, 11f, UITheme.Brick, bold: true, letterSpacing: 1f);
            codeField = Input(card, 24f, 308f, 250f, 52f, "ABC 123", 7);
            codeField.characterValidation = TMP_InputField.CharacterValidation.None;
            codeField.textComponent.font = SundownFonts.Title;
            codeField.textComponent.fontSize = 30f * Board.S;
            codeField.textComponent.characterSpacing = 20f;
            codeField.onValueChanged.AddListener(v => { string up = v.ToUpperInvariant(); if (up != v) codeField.text = up; });
            codeField.onSubmit.AddListener(_ => Join());
            joinButtons.Add(Board.Poster(card, "JOIN", 286f, 308f, 110f, 52f, UITheme.TealDark, UITheme.Cream, 24f, -1f, Join));

            joinButtons.Add(Board.Chip(card, "Play offline with bots", 24f, 380f, 372f, 30f, Slate, UITheme.Cream, 12f, PlayOffline));

            // Right: open public tables, refreshed every few seconds
            RectTransform list = Board.Box(joinView, "PublicTables", 540f, 140f, 660f, 430f, Board.Hex("#1A1E24"), 10f, Board.Hex("#4A4A4A"), 2f);
            Board.Text(list, "Label", "PUBLIC TABLES", 22f, 18f, 300f, 22f, 22f, UITheme.Gold, BoardFont.Title, letterSpacing: 1.5f);
            listCount = Board.Text(list, "Count", "", 22f, 44f, 400f, 14f, 12f, Muted);
            joinButtons.Add(Board.Chip(list, "Refresh", 660f - 22f - 100f, 18f, 100f, 30f, Slate, UITheme.Cream, 13f, () => RefreshTables(true)));
            tableRows = Board.Rect(list, "Rows", 0f, 70f, 660f, 360f);
        }

        // ---------- Public tables ----------

        private RectTransform tableRows;
        private TextMeshProUGUI listCount;
        private float nextListAt;
        private bool listing;

        private void Update()
        {
            // Keep the list fresh while you're choosing a table
            if (joinView != null && joinView.gameObject.activeSelf && !busy && !listing && Time.unscaledTime >= nextListAt)
                RefreshTables(false);
        }

        private async void RefreshTables(bool asked)
        {
            if (listing || busy) return;
            listing = true;
            nextListAt = Time.unscaledTime + 6f;
            if (asked && listCount != null) listCount.text = "Looking for tables...";
            List<SessionManager.PublicTable> tables = await sessions.ListPublicTablesAsync();
            listing = false;
            if (tableRows == null || sessions.InSession) return;

            for (int i = tableRows.childCount - 1; i >= 0; i--) Destroy(tableRows.GetChild(i).gameObject);
            listCount.text = tables.Count == 0 ? "" : tables.Count == 1 ? "1 open table" : $"{tables.Count} open tables";
            if (tables.Count == 0)
            {
                var empty = Board.Text(tableRows, "Empty", "No open public tables right now.\nHost one, or press Quick play: it opens one if nobody else has.",
                    22f, 40f, 616f, 60f, 15f, Muted, align: TextAlignmentOptions.Top);
                empty.textWrappingMode = TextWrappingModes.Normal;
                return;
            }
            for (int i = 0; i < Mathf.Min(6, tables.Count); i++)
            {
                SessionManager.PublicTable t = tables[i];
                RectTransform row = Board.Box(tableRows, "Table", 16f, i * 58f, 628f, 50f, UITheme.Cream, 8f, Ink, 2f);
                Board.Text(row, "Name", t.name, 16f, 7f, 400f, 22f, 18f, Ink, BoardFont.Title, letterSpacing: 0.5f);
                Board.Text(row, "Seats", $"{t.players} of {t.maxPlayers} seats taken  ·  empty seats play as bots", 16f, 30f, 420f, 14f, 11f, Board.Hex("#6B5F55"));
                string id = t.id;
                joinButtons.Add(Board.Poster(row, "JOIN", 628f - 12f - 96f, 7f, 96f, 36f, UITheme.Brick, UITheme.Cream, 18f, -1f, () => JoinPublic(id)));
                Motion.SlideIn(row, 0.3f, i * 0.04f, 30f);
            }
        }

        private static TMP_InputField Input(Transform parent, float left, float top, float width, float height, string hint, int maxLength)
        {
            RectTransform box = Board.Box(parent, "Input", left, top, width, height, Color.white, 6f, Ink, 2f);
            Image background = box.GetComponent<Image>();
            background.raycastTarget = true;
            var area = NewRect("Text Area", box, Vector2.zero, Vector2.one, new Vector2(14f * Board.S, 4f), new Vector2(-14f * Board.S, -4f));
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = NewText("Placeholder", area, 16f * Board.S, FontStyles.Italic, TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            placeholder.text = hint;
            placeholder.color = new Color(0f, 0f, 0f, 0.35f);
            var text = NewText("Text", area, 16f * Board.S, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            text.color = Ink;
            var field = box.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = background;
            field.transition = Selectable.Transition.None;
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = maxLength;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.caretColor = UITheme.Brick;
            field.customCaretColor = true;
            field.selectionColor = UITheme.WithAlpha(UITheme.Gold, 0.45f);
            return field;
        }

        // ---------- Seated: board 02, the waiting room ----------

        private void BuildRoomView()
        {
            roomView = Board.Rect(board, "RoomView", 0f, 0f, 1280f, 720f);

            // 02 header: left 40, top 30
            roleLabel = Board.Text(roomView, "Role", "ONLINE GAME · HOST", 40f, 30f, 400f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
            Board.Text(roomView, "Title", "WAITING ROOM", 40f, 47f, 400f, 44f, 44f, UITheme.Cream, BoardFont.Title, letterSpacing: 1f);

            // 02-1 Join code card: left 440, top 40, 400 wide, padding 16 20, cream, 4 px border, radius 10
            RectTransform card = Board.Box(roomView, "JoinCode", 440f, 40f, 400f, 105f, UITheme.Cream, 10f, Ink, 4f);
            Board.Text(card, "Label", "JOIN CODE", 24f, 20f, 200f, 14f, 11f, UITheme.Brick, bold: true, letterSpacing: 1f);
            codeText = Board.Text(card, "Code", "", 24f, 30f, 300f, 60f, 48f, Ink, BoardFont.Title, letterSpacing: 8f);
            Board.Chip(card, "Copy", 400f - 4f - 20f - 61f, (105f - 33f) / 2f, 61f, 33f, Ink, UITheme.Cream, 13f, CopyCode);

            // 02-2 This table: right 40, top 40, padding 14 18, 2 px gold border, radius 10
            tableBox = Board.Rect(roomView, "TableInfoHolder", 0f, 0f, 1280f, 720f);

            // 02-3 to 02-5 seat cards: six columns from left 90, 190 apart, top 300
            seatsRoot = Board.Rect(roomView, "Seats", 0f, 0f, 1280f, 720f);

            // 02-8 flavour line: top 520, centred, Special Elite 17, cream at 80%
            flavorText = Board.Text(roomView, "Flavor", "", 0f, 520f, 1280f, 22f, 17f, UITheme.WithAlpha(UITheme.Cream, 0.8f), BoardFont.Flavor,
                align: TextAlignmentOptions.Top);

            // 02-6 bottom left: Leave, then the empty-seat rule
            joinButtons.Add(Board.Poster(roomView, "LEAVE", 40f, 624.4f, 84f, 48f, Board.Hex("#1A1412"), UITheme.Cream, 18f, -1f, Leave,
                border: DashColor, shadow: false));
            RectTransform rule = Board.Box(roomView, "EmptySeats", 138f, 616.8f, 222f, 63.2f, Board.Hex("#18141A"), 8f, Board.Hex("#4A4A4A"), 2f);
            Board.Text(rule, "Label", "EMPTY SEATS AT START", 16f, 12f, 200f, 14f, 11f, Muted, bold: true, letterSpacing: 1f);
            RectTransform fill = Board.Box(rule, "Fill", 16f, 29.2f, 96f, 22f, UITheme.Gold, 4f);
            Board.Text(fill, "Label", "Fill with bots", 0f, 0f, 96f, 22f, 12f, Ink, bold: true, align: TextAlignmentOptions.Center);
            RectTransform empty = Board.Box(rule, "LeaveEmpty", 120f, 29.2f, 90f, 22f, Slate, 4f);
            Board.Text(empty, "Label", "Leave empty", 0f, 0f, 90f, 22f, 12f, UITheme.WithAlpha(UITheme.Cream, 0.45f), bold: true, align: TextAlignmentOptions.Center);

            // 02-7 bottom right: who's ready, then Start game (host) or a waiting note (guests)
            readyText = Board.Text(roomView, "Ready", "", 600f, 630f, 378f, 36f, 13f, Muted, align: TextAlignmentOptions.TopRight);
            startButton = Board.Poster(roomView, "START GAME", 992f, 616f, 248f, 64f, UITheme.Brick, UITheme.Cream, 30f, -1f, () => sessions.StartGame());
            waitingForHost = Board.Text(roomView, "WaitingForHost", "Waiting for the host to start...", 992f, 636f, 248f, 24f, 16f,
                UITheme.Cream, BoardFont.Flavor, align: TextAlignmentOptions.TopRight).gameObject;
        }

        private void LateUpdate()
        {
            if (flavorText != null && roomView != null && roomView.gameObject.activeSelf)
                flavorText.text = FlavorLines[(int)(Time.unscaledTime / 6f) % FlavorLines.Length];
        }

        private static readonly string[] FlavorLines =
        {
            "\"Only some of you are getting in. Smile anyway.\"",
            "\"Pack light. The bunker has a strict two-guest policy.\"",
            "\"Trust is a renewable resource. Supplies are not.\"",
            "\"Somebody at this table is lying. Possibly you.\"",
            "\"Water, food, medicine, fun. Pick three. Steal the fourth.\"",
        };

        // ---------- Refresh ----------

        private void Refresh()
        {
            if (joinView == null) return;
            bool seated = sessions.InSession;
            joinView.gameObject.SetActive(!seated);
            roomView.gameObject.SetActive(seated);
            if (!seated) return;

            List<SessionManager.SeatInfo> seats = sessions.GetSeats();
            // This layout has no READY button: a guest is ready as soon as they sit down (the host waits for READY)
            if (!sessions.IsHost && !markedReady && seats.Exists(s => s.isYou && !s.ready))
            {
                markedReady = true;
                _ = sessions.SetReadyAsync(true);
            }
            roleLabel.text = sessions.IsHost ? "ONLINE GAME · HOST" : "ONLINE GAME · GUEST";
            string code = sessions.JoinCode ?? "";
            codeText.text = code.Length == 6 ? code.Substring(0, 3) + " " + code.Substring(3) : code;

            int tableSize = Mathf.Max(seats.Count, SessionManager.MinPlayers);
            BuildTableInfo($"{tableSize} PLAYERS · {TDTS.Managers.GameManager.BunkerSeatsFor(tableSize)} BUNKER SEATS");

            int bots = Mathf.Max(0, SessionManager.MinPlayers - seats.Count);
            int readyCount = seats.FindAll(s => s.isHost || (s.ready &&
                (!sessions.IsHost || sessions.TryGetApprovedClient(s.playerId, out _)))).Count;
            readyText.text = $"{readyCount} of {seats.Count} ready" +
                (bots > 0 ? $"\n{bots} bot{(bots == 1 ? "" : "s")} will fill the empty seats" : "");
            startButton.gameObject.SetActive(sessions.IsHost);
            startButton.interactable = sessions.CanStartGame;
            waitingForHost.SetActive(!sessions.IsHost);

            var key = new System.Text.StringBuilder();
            foreach (var s in seats) key.Append(s.name).Append(s.isHost).Append(s.isYou).Append('|');
            if (key.ToString() == seatsShown) return;
            seatsShown = key.ToString();
            for (int i = seatsRoot.childCount - 1; i >= 0; i--) Destroy(seatsRoot.GetChild(i).gameObject);
            for (int i = 0; i < SessionManager.MaxPlayers; i++)
            {
                float left = 90f + i * 190f;
                if (i < seats.Count) Seat(left, i, seats[i].isYou ? "You" : seats[i].name, seats[i].isHost ? "HOST" : null);
                else if (i < SessionManager.MinPlayers) Seat(left, i, "Bot", "BOT");
                else EmptySeat(left, i);
            }
        }

        /// <summary>02-2: the table info box, sized to its widest line and pinned 40 px from the right.</summary>
        private void BuildTableInfo(string title)
        {
            if (tableTitle != null && tableTitle.text == title) return;
            for (int i = tableBox.childCount - 1; i >= 0; i--) Destroy(tableBox.GetChild(i).gameObject);
            float width = Board.Measure(tableBox, title, 26f, BoardFont.Title) + 36f + 4f;
            RectTransform box = Board.Box(tableBox, "TableInfo", 1280f - 40f - width, 40f, width, 98.8f, Board.Hex("#131820"), 10f, UITheme.Gold, 2f);
            Board.Text(box, "Label", "THIS TABLE", 20f, 16f, width, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
            tableTitle = Board.Text(box, "Title", title, 20f, 35.2f, width, 30f, 26f, UITheme.Cream, BoardFont.Title);
            Board.Text(box, "Hint", "5 or 6 players = 3 seats", 20f, 67.2f, width, 16f, 12f, Muted);
        }

        /// <summary>02-3 / 02-4: a taken seat. Card 150 (+3 border), radius 12, gold border, puppet at 20,22 scale .85.</summary>
        private void Seat(float left, int index, string name, string badge)
        {
            RectTransform card = Board.Box(seatsRoot, $"Seat{index + 1}", left, 300f, 156f, 156f, Board.Hex("#2A2730"), 12f, UITheme.Gold, 3f);
            var glow = Board.Glow(card, "Glow", 43f, 20f, 70f, 50f, 20f, 10f, UITheme.WithAlpha(Board.Hex("#3A3640"), 0.9f));
            glow.transform.SetSiblingIndex(1);
            var window = Board.Rect(card, "Window", 3f, 3f, 150f, 150f);
            window.gameObject.AddComponent<RectMask2D>();
            bool big = index % 2 == 0;
            float w = big ? 124f : 94f, h = big ? 148f : 140f;
            Puppet.Create(window, new Vector2((20f + w / 2f) / 150f, 1f - (22f + h * 0.85f) / 150f), index + 1, h * 0.85f * Board.S, big);

            if (badge == "HOST")
            {
                RectTransform tag = Board.Box(card, "Host", 156f - 3f - 8f - 42f, 11f, 42f, 16f, UITheme.Gold, 4f);
                Board.Text(tag, "Label", "HOST", 0f, 0f, 42f, 16f, 10f, Ink, bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Center);
            }
            else if (badge == "BOT")
            {
                RectTransform tag = Board.Box(card, "Bot", 11f, 11f, 36f, 16f, UITheme.TealDark, 4f);
                Board.Text(tag, "Label", "BOT", 0f, 0f, 36f, 16f, 10f, UITheme.Cream, bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Center);
            }

            Board.Text(seatsRoot, "Name", name, left - 20f, 464f, 196f, 16f, 14f, UITheme.Cream, bold: true, align: TextAlignmentOptions.Top);
            RectTransform ready = Board.Box(seatsRoot, "Ready", left + 3f, 486f, 150f, 24f, Ready, 6f);
            Board.Text(ready, "Label", "READY", 0f, 0f, 150f, 24f, 12f, UITheme.Cream, bold: true, align: TextAlignmentOptions.Center);
        }

        /// <summary>02-5: an empty seat. Dashed #6A6058 outline, the seat number in Anton and "+ Add bot".</summary>
        private void EmptySeat(float left, int index)
        {
            Board.Dashed(seatsRoot, $"Seat{index + 1}", left, 300f, 156f, 156f, DashColor);
            Board.Text(seatsRoot, "Number", (index + 1).ToString("00"), left, 344f, 156f, 30f, 26f, Muted, BoardFont.Title, align: TextAlignmentOptions.Top);
            Board.Text(seatsRoot, "Waiting", "Waiting for player", left, 382f, 156f, 16f, 12f, Muted, align: TextAlignmentOptions.Top);
            Board.Chip(seatsRoot, "+ Add bot", left + 3f, 464f, 150f, 32f, Slate, UITheme.Cream, 12f,
                () => ShowStatus("Bots fill the empty seats up to 4 players for now."), 6f, Board.Hex("#555555"), 2f);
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
            return go.transform;
        }
    }
}
