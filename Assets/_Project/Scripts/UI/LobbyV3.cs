using System;
using System.Collections.Generic;
using System.Text;
using TDTS.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// The v3.4 online lobby (design boards "Lobby 1" and "Lobby 2"):
    ///  - Open bunkers: public tables pinned to a corkboard over the street, 3 per page plus a notice for opening
    ///    your own (public or private). Each shows "Bunker ni (host)" and "3/6 players"; tap it to join.
    ///    Full and started tables are hidden. Join a private table by typing its code.
    ///  - Waiting room: you wait at the real table. Everyone who's joined sits in the spot they'll play from;
    ///    open spots say a bot plays them. Guests press READY; the host's START unlocks once everyone is ready.
    ///    CUSTOMIZE opens the mirror to pick your character; WARDROBE opens DRESS UP (the shop) for clothes.
    /// Built at runtime by <see cref="LobbyController"/> when the Lobby art (Resources/Lobby) is present.
    /// Positions are in the 1920 x 1080 reference frame, measured from the top-left.
    /// </summary>
    public class LobbyV3 : MonoBehaviour
    {
        private const float RefreshEvery = 6f; // the table list is rate-limited by the service
        private const int PerPage = 3;
        private static readonly Color Ink = new Color32(0x1E, 0x14, 0x11, 255);
        private static readonly Color InkSoft = new Color32(0x4A, 0x3A, 0x2E, 255);
        private static readonly Color Paper = new Color32(0xEF, 0xE4, 0xC8, 255);
        private static readonly Color ReadyGreen = new Color32(0x3E, 0x7A, 0x34, 255);

        private string mainMenuScene;
        private SessionManager sessions;
        private Transform canvas;
        private bool busy;
        private bool lanMode;
        internal static bool OpenInLanMode { get; set; }

        // Open bunkers
        private RectTransform browse, notes;
        private TMP_InputField nameField, codeField;
        private TextMeshProUGUI updatedText, pageText, emptyText;
        private Button prevButton, nextButton;
        private List<SessionManager.TableInfo> tables = new List<SessionManager.TableInfo>();
        private int page;
        private bool makePublic = true;
        private float nextRefresh;
        private DateTime lastRefresh;
        private bool refreshing;

        // Waiting room
        private RectTransform wait, seatLayer, tagLayer;
        private TextMeshProUGUI bannerTitle, bannerSub, codeCaption, codeText, waitLine, mainLabel;
        private Button mainButton;
        private Image mainImage;
        private string seatedSignature = "";

        // Customize
        private RectTransform customize, mirrorGlass;
        private TextMeshProUGUI lookText;
        private Puppet mirrorPuppet;
        private Image mirrorFrameImage;

        private TextMeshProUGUI statusText;

        public static bool Available => ArtKit.Has("Lobby/corkboard") && StreetBackdrop.Available;

        public void Init(string menuScene)
        {
            TDTS.Audio.Music.Play(TDTS.Audio.MusicTrack.Menu); // keeps playing if it already is
            mainMenuScene = menuScene;
            lanMode = OpenInLanMode;
            sessions = SessionManager.GetOrCreate();
            sessions.OnSessionChanged += Refresh;
            sessions.OnStatus += ShowStatus;

            EnsureCameraAndEventSystem();
            canvas = SkyCanvas(transform);
            BuildBrowse();
            BuildWait();
            BuildCustomize();
            statusText = Label(canvas, "Status", 20, false, TextAlignmentOptions.Center, 360, 1032, 1200, 34, UITheme.Cream);
            ArtKit.Full(canvas, "ScreenFrame", ArtKit.Get("UI3/screen_frame"));
            ShowStatus(sessions.LastStatus ?? (lanMode ? "" : "Pick a bunker to join, or open your own."));
            Refresh();
        }

        private void OnDestroy()
        {
            if (sessions == null) return;
            sessions.OnSessionChanged -= Refresh;
            sessions.OnStatus -= ShowStatus;
        }

        private void Update()
        {
            if (lanMode || browse == null || !browse.gameObject.activeSelf || busy || refreshing) return;
            if (Time.unscaledTime >= nextRefresh) RefreshTables();
            if (updatedText != null && lastRefresh != default)
            {
                int ago = (int)(DateTime.UtcNow - lastRefresh).TotalSeconds;
                updatedText.text = $"Updated {ago}s ago\n{tables.Count} open table{(tables.Count == 1 ? "" : "s")}";
            }
        }

        // ---------- Actions ----------

        private async void RefreshTables()
        {
            refreshing = true;
            nextRefresh = Time.unscaledTime + RefreshEvery;
            List<SessionManager.TableInfo> found = await sessions.FindOpenTablesAsync();
            if (this == null) return;
            tables = found;
            lastRefresh = DateTime.UtcNow;
            refreshing = false;
            page = Mathf.Clamp(page, 0, PageCount - 1);
            BuildNotes();
        }

        private async void OpenTable()
        {
            if (busy) return;
            SetBusy(true);
            TDTS.Audio.Sfx.Play("ui_pin", 0.7f); // your notice goes up on the board
            if (lanMode) sessions.HostLan(nameField.text);
            else await sessions.HostAsync(nameField.text, makePublic);
            SetBusy(false);
        }

        private async void JoinTable(SessionManager.TableInfo table)
        {
            if (busy) return;
            SetBusy(true);
            TDTS.Audio.Sfx.Play("ui_pin", 0.7f); // the pin comes out of the notice
            bool ok = await sessions.JoinTableAsync(table, nameField.text);
            SetBusy(false);
            if (!ok) RefreshTables(); // it filled up or started: take it off the board
        }

        private async void JoinByCode()
        {
            if (busy) return;
            SetBusy(true);
            if (lanMode) await sessions.JoinLanAsync(codeField.text, nameField.text);
            else await sessions.JoinAsync(codeField.text, nameField.text);
            SetBusy(false);
        }

        private async void Leave()
        {
            if (busy) return;
            SetBusy(true);
            await sessions.LeaveAsync();
            SetBusy(false);
            nextRefresh = 0f;
        }

        private async void BackToMenu()
        {
            if (busy) return;
            if (sessions.InSession) await sessions.LeaveAsync();
            SceneManager.LoadScene(mainMenuScene);
        }

        private async void MainPressed()
        {
            if (!sessions.InSession || busy) return;
            if (sessions.IsHost)
            {
                sessions.StartGame();
                return;
            }
            SessionManager.SeatInfo? me = Me();
            if (me == null) return;
            SetBusy(true);
            TDTS.Audio.Sfx.Play("ui_stamp", 0.7f); // a rubber stamp: READY
            await sessions.SetReadyAsync(!me.Value.ready);
            SetBusy(false);
        }

        private void CopyCode()
        {
            if (sessions.InLanSession && string.IsNullOrEmpty(sessions.JoinCode))
            {
                ShowStatus("Find the host's IPv4 address in its Wi-Fi settings.");
                return;
            }
            GUIUtility.systemCopyBuffer = sessions.JoinCode;
            ShowStatus($"Copied {sessions.JoinCode}.");
        }

        private void SetBusy(bool value)
        {
            busy = value;
            if (mainButton != null) mainButton.interactable = !value && MainInteractable();
        }

        private void ShowStatus(string message)
        {
            if (statusText != null) statusText.text = message;
        }

        private SessionManager.SeatInfo? Me()
        {
            foreach (SessionManager.SeatInfo s in sessions.GetSeats()) if (s.isYou) return s;
            return null;
        }

        // ---------- Refresh ----------

        private void Refresh()
        {
            if (browse == null) return;
            bool seated = sessions.InSession;
            TDTS.Audio.Sfx.Ambience(seated ? TDTS.Audio.Sfx.Bed.RoomDay : TDTS.Audio.Sfx.Bed.Street);
            browse.gameObject.SetActive(!seated);
            wait.gameObject.SetActive(seated);
            if (!seated)
            {
                customize.gameObject.SetActive(false);
                seatedSignature = "";
                return;
            }

            List<SessionManager.SeatInfo> seats = sessions.GetSeats();
            int you = Mathf.Max(0, seats.FindIndex(s => s.isYou));
            string host = seats.Find(s => s.isHost).name ?? "the host";

            bannerTitle.text = (string.IsNullOrEmpty(sessions.TableName) ? SessionManager.TablePrefix + host : sessions.TableName).ToUpperInvariant();
            string tableType = sessions.InLanSession ? "LAN" : sessions.IsPublic ? "PUBLIC" : "PRIVATE";
            bannerSub.text = $"{tableType} TABLE  ·  {seats.Count}/{SessionManager.MaxPlayers} PLAYERS  ·  "
                           + (sessions.IsHost ? "YOU ARE THE HOST" : "YOU'RE IN");
            string code = sessions.JoinCode ?? "";
            codeCaption.text = sessions.InLanSession ? "<b>HOST IP</b>" : "<b>INVITE CODE</b>";
            codeText.fontSize = sessions.InLanSession ? 25 : 46;
            codeText.characterSpacing = sessions.InLanSession ? 0f : 12f;
            codeText.text = sessions.InLanSession && string.IsNullOrEmpty(code) ? "See Wi-Fi settings" : code;

            SeatEveryone(seats, you);

            // The big button: START for the host (once everyone's ready), READY for guests
            int guests = seats.FindAll(s => !s.isHost).Count;
            int readyGuests = seats.FindAll(s => !s.isHost && s.ready &&
                (!sessions.IsHost || sessions.TryGetApprovedClient(s.playerId, out _))).Count;
            int bots = Mathf.Max(0, SessionManager.MinPlayers - seats.Count);
            string botsLine = bots > 0 ? $" {bots} open seat{(bots == 1 ? "" : "s")} will be played by bots." : "";
            if (sessions.IsHost)
            {
                ArtKit.Skin(mainImage, ArtKit.Get("UI3/btn_play"));
                bool all = sessions.CanStartGame;
                mainLabel.text = all ? "START GAME" : $"WAITING · {readyGuests}/{guests} READY";
                waitLine.text = all ? "Everyone's ready." + botsLine : "Waiting for everyone to press READY. You can customize meanwhile.";
            }
            else
            {
                bool ready = seats.Exists(s => s.isYou && s.ready);
                ArtKit.Skin(mainImage, ArtKit.Get(ready ? "UI3/btn_small" : "Lobby/btn_join"));
                mainLabel.text = ready ? "READY · TAP TO UNDO" : "I'M READY";
                waitLine.text = ready ? $"Waiting for {host} to start." + botsLine : "Press READY when you're set. You can customize while you wait.";
            }
            mainButton.interactable = !busy && MainInteractable();
        }

        private bool MainInteractable() => sessions != null && sessions.InSession && (!sessions.IsHost || sessions.CanStartGame);

        /// <summary>
        /// Everyone else sits where they'll play from, counted round to your left from you, on the 6-seat
        /// layout (ends behind the table corners). You're the camera, so you see the others, not yourself.
        /// </summary>
        private void SeatEveryone(List<SessionManager.SeatInfo> seats, int you)
        {
            var sig = new StringBuilder();
            foreach (SessionManager.SeatInfo s in seats) sig.Append(s.playerId).Append(':').Append(s.look).Append(':').Append(s.wear).Append(';');
            sig.Append(you);
            if (sig.ToString() != seatedSignature)
            {
                seatedSignature = sig.ToString();
                foreach (Transform child in seatLayer) Destroy(child.gameObject);
                for (int k = 1; k < seats.Count; k++)
                {
                    int index = (you + k) % seats.Count;
                    TableRoom.SpotPose(TableRoom.SpotFor(k, TableRoom.MaxOpponents), out float x, out float feet, out float height, out bool faceRight);
                    TableRoom.Spot spot = TableRoom.SpotFor(k, TableRoom.MaxOpponents);
                    Puppet p = Puppet.Create(seatLayer, new Vector2(x / 1920f, 1f - feet / 1080f), index + 1, height, (index + 1) % 2 == 0, faceRight, seats[index].look,
                        Wardrobe.Look.Parse(seats[index].wear));
                    if (spot != TableRoom.Spot.BackMid) p.Turn(1f);
                }
            }

            // Name tags (cheap, so always rebuilt): name, then HOST / READY / NOT READY; open spots after
            foreach (Transform child in tagLayer) Destroy(child.gameObject);
            for (int k = 1; k <= TableRoom.MaxOpponents; k++)
            {
                TableRoom.Spot spot = TableRoom.SpotFor(k, TableRoom.MaxOpponents);
                TableRoom.SpotPose(spot, out float x, out float feet, out float height, out _);
                float y = feet - height * 0.42f;
                if (k < seats.Count)
                {
                    SessionManager.SeatInfo s = seats[(you + k) % seats.Count];
                    string line = s.isHost ? "HOST" : s.ready ? "READY" : "NOT READY";
                    Color lineColor = s.isHost ? new Color32(0xB0, 0x6A, 0x10, 255) : s.ready ? ReadyGreen : InkSoft;
                    NameTag(x, y, s.name.ToUpperInvariant(), line, lineColor, false);
                }
                else NameTag(x, y, "OPEN SEAT", "A BOT PLAYS IF EMPTY", UITheme.Cream, true);
            }
        }

        private void NameTag(float x, float y, string name, string line, Color lineColor, bool open)
        {
            var tag = Px(tagLayer, "Tag " + name, x - 120f, y, 240f, 64f);
            Image face = Rounded(tag.gameObject.AddComponent<Image>(), open ? new Color(Paper.r, Paper.g, Paper.b, 0.3f) : Paper, 8);
            face.raycastTarget = false;
            var edge = tag.gameObject.AddComponent<Outline>();
            edge.effectColor = open ? new Color(1f, 1f, 1f, 0.5f) : Ink;
            edge.effectDistance = new Vector2(2f, -2f);
            var title = SundownFonts.UseTitle(NewText("Name", tag, 24, FontStyles.Normal, TextAlignmentOptions.Center,
                new Vector2(0f, 0.4f), Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -2f)));
            title.text = name;
            title.color = open ? UITheme.Cream : Ink;
            title.enableAutoSizing = true;
            title.fontSizeMin = 14f;
            title.fontSizeMax = 24f;
            var sub = NewText("Line", tag, 12, FontStyles.Bold, TextAlignmentOptions.Center,
                Vector2.zero, new Vector2(1f, 0.42f), new Vector2(6f, 4f), new Vector2(-6f, 0f));
            sub.text = line;
            sub.characterSpacing = 4f;
            sub.color = lineColor;
        }

        // ---------- Open bunkers ----------

        private int PageCount => Mathf.Max(1, Mathf.CeilToInt(tables.Count / (float)PerPage));

        private void BuildBrowse()
        {
            browse = NewRect("OpenBunkers", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            StreetBackdrop.Create(browse);
            ArtKit.Full(browse, "Shade", null, new Color(0.06f, 0.03f, 0.02f, 0.62f));

            var title = SundownFonts.Poster(Label(browse, "Title", 74, true, TextAlignmentOptions.TopLeft, 110, 40, 800, 90, UITheme.Gold));
            title.text = lanMode ? "PLAY LAN" : "PLAY ONLINE";
            Label(browse, "Subtitle", 21, false, TextAlignmentOptions.TopLeft, 112, 128, 700, 30, UITheme.Cream).text =
                lanMode ? "Connect both devices to the same Wi-Fi." : "Pick a bunker to join, or open your own.";
            PaperButton(browse, "UI3/btn_small", "‹ MENU", UITheme.Cream, 28, 1600, 50, 200, 90, BackToMenu);

            ArtKit.Box(browse, "Corkboard", ArtKit.Get("Lobby/corkboard"), 180, 196, 1560, 700);
            if (lanMode)
            {
                BuildLanControls();
                return;
            }
            ArtKit.Box(browse, "Sign", ArtKit.Get("Lobby/sign"), 550, 86, 820, 150);
            Label(browse, "SignText", 46, true, TextAlignmentOptions.Center, 550, 126, 820, 54, Ink).text = "OPEN BUNKERS";
            Label(browse, "SignSub", 17, false, TextAlignmentOptions.Center, 550, 180, 820, 24, InkSoft).text = "PUBLIC TABLES  ·  TAP ONE TO JOIN";

            notes = NewRect("Notices", browse, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            emptyText = Label(browse, "Empty", 28, true, TextAlignmentOptions.Center, 262, 430, 1050, 140, UITheme.Cream);
            emptyText.text = "NO OPEN BUNKERS RIGHT NOW\n<size=60%>Open one yourself, or join a friend's table with their code.</size>";
            prevButton = Arrow(browse, "‹", 130, 486, () => { page = Mathf.Max(0, page - 1); BuildNotes(); });
            nextButton = Arrow(browse, "›", 1716, 486, () => { page = Mathf.Min(PageCount - 1, page + 1); BuildNotes(); });
            pageText = Label(browse, "Page", 22, true, TextAlignmentOptions.Center, 760, 838, 400, 30, UITheme.Gold);

            // Bottom bar: name, join by code, refresh
            Label(browse, "NameLabel", 24, true, TextAlignmentOptions.MidlineRight, 70, 950, 100, 64, UITheme.Cream).text = "NAME";
            nameField = Field(browse, "Name", 186, 950, 330, 16, false);
            nameField.text = SessionManager.SavedPlayerName;
            Label(browse, "CodeLabel", 24, true, TextAlignmentOptions.MidlineRight, 560, 950, 180, 64, UITheme.Cream).text = "HAVE A CODE?";
            codeField = Field(browse, "Code", 756, 950, 220, 8, true);
            codeField.onSubmit.AddListener(_ => JoinByCode());
            PaperButton(browse, "UI3/btn_small", "JOIN", UITheme.Cream, 28, 992, 940, 190, 90, JoinByCode);
            PaperButton(browse, "UI3/btn_small", "REFRESH", UITheme.Cream, 26, 1300, 940, 230, 90, () => { if (!refreshing) RefreshTables(); });
            updatedText = Label(browse, "Updated", 16, false, TextAlignmentOptions.MidlineLeft, 1546, 946, 260, 76, UITheme.Cream);
        }

        private void BuildLanControls()
        {
            Label(browse, "LanInstructions", 29, false, TextAlignmentOptions.Center, 450, 330, 1020, 64, UITheme.Cream).text =
                "Host a table, or enter the host's Wi-Fi IP address.";
            Label(browse, "NameLabel", 24, true, TextAlignmentOptions.MidlineRight, 460, 453, 190, 64, UITheme.Cream).text = "NAME";
            nameField = Field(browse, "Name", 680, 453, 560, 16, false);
            nameField.text = SessionManager.SavedPlayerName;
            Label(browse, "AddressLabel", 24, true, TextAlignmentOptions.MidlineRight, 460, 545, 190, 64, UITheme.Cream).text = "HOST IP";
            codeField = Field(browse, "Address", 680, 545, 560, 15, false);
            ((TMP_Text)codeField.placeholder).text = "192.168.1.25";
            codeField.keyboardType = TouchScreenKeyboardType.NumbersAndPunctuation;
            codeField.onSubmit.AddListener(_ => JoinByCode());
            PaperButton(browse, "UI3/btn_small", "HOST LAN", UITheme.Cream, 30, 680, 665, 260, 90, OpenTable);
            PaperButton(browse, "UI3/btn_small", "JOIN LAN", UITheme.Cream, 30, 980, 665, 260, 90, JoinByCode);
        }

        private void BuildNotes()
        {
            if (notes == null) return;
            foreach (Transform child in notes) Destroy(child.gameObject);
            float[] xs = { 262f, 618f, 974f, 1330f };
            float[] ys = { 288f, 300f, 284f, 296f };
            float[] tilt = { 2.5f, -1.8f, 1.2f, -2.4f };
            int start = page * PerPage;
            for (int i = 0; i < PerPage && start + i < tables.Count; i++)
                TableNotice(tables[start + i], xs[i], ys[i], tilt[i], (start + i) % 3 + 1);
            OwnNotice(xs[3], ys[3], tilt[3]);

            emptyText.gameObject.SetActive(tables.Count == 0 && lastRefresh != default);
            prevButton.gameObject.SetActive(page > 0);
            nextButton.gameObject.SetActive(page < PageCount - 1);
            pageText.text = PageCount > 1 ? $"PAGE {page + 1} OF {PageCount}" : "";
        }

        /// <summary>A pinned notice for one open table. The whole notice is a button: tap the host's bunker to join.</summary>
        private void TableNotice(SessionManager.TableInfo table, float x, float y, float tilt, int paper)
        {
            RectTransform note = Notice($"Lobby/notice_{paper}", x, y, tilt);
            var tap = note.gameObject.AddComponent<Button>();
            tap.targetGraphic = note.GetComponent<Image>();
            tap.colors = Tints(Color.white);
            tap.onClick.AddListener(() => JoinTable(table));

            var title = SundownFonts.UseTitle(In(note, "Title", 34, TextAlignmentOptions.TopLeft, 34, 62, 262, 84, Ink));
            title.text = table.name.ToUpperInvariant();
            title.enableAutoSizing = true;
            title.fontSizeMin = 22f;
            title.fontSizeMax = 34f;
            In(note, "Host", 17, TextAlignmentOptions.TopLeft, 36, 150, 262, 24, InkSoft).text =
                string.IsNullOrEmpty(table.host) ? "Public table" : $"Host: <b>{table.host}</b>";

            // Seats: filled ink circles for who's in, faint ones for what's open
            for (int s = 0; s < table.maxPlayers && s < SessionManager.MaxPlayers; s++)
            {
                var dot = NewRect($"Seat{s + 1}", note, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(36f + s * 42f, -218f), new Vector2(72f + s * 42f, -182f));
                Image disc = dot.gameObject.AddComponent<Image>();
                disc.sprite = CircleSprite();
                disc.color = s < table.players ? Ink : new Color(Ink.r, Ink.g, Ink.b, 0.18f);
                disc.raycastTarget = false;
            }
            var count = SundownFonts.UseTitle(In(note, "Players", 30, TextAlignmentOptions.TopLeft, 36, 226, 262, 40, Ink));
            count.text = $"{table.players}/{table.maxPlayers} PLAYERS";
            In(note, "Opened", 16, TextAlignmentOptions.TopLeft, 36, 268, 262, 24, InkSoft).text = "Opened " + Ago(table.created);

            PaperButton(note, "Lobby/btn_join", "JOIN", new Color32(0xF4, 0xEC, 0xD2, 255), 32, 15, 316, 300, 96, () => JoinTable(table), local: true);
        }

        /// <summary>The last notice: open your own table, public (on this board) or private (code only).</summary>
        private void OwnNotice(float x, float y, float tilt)
        {
            RectTransform note = Notice("Lobby/notice_new", x, y, tilt);
            SundownFonts.UseTitle(In(note, "Title", 34, TextAlignmentOptions.TopLeft, 34, 62, 262, 44, Ink)).text = "OPEN A TABLE";
            In(note, "Sub", 17, TextAlignmentOptions.TopLeft, 36, 108, 262, 24, InkSoft).text = "It's named Bunker ni (your name).";

            Button pub = Toggle(note, "PUBLIC", 36, 150, () => { makePublic = true; BuildNotes(); }, makePublic);
            Button priv = Toggle(note, "PRIVATE", 172, 150, () => { makePublic = false; BuildNotes(); }, !makePublic);
            In(note, "Explain", 16, TextAlignmentOptions.TopLeft, 36, 214, 262, 90, InkSoft).text = makePublic
                ? "Public: it goes on this board for anyone to join. Friends can still use the code."
                : "Private: only people you give the code to can join.";
            PaperButton(note, "UI3/btn_tutorial", "OPEN TABLE", Ink, 30, 15, 316, 300, 96, OpenTable, local: true);
        }

        private RectTransform Notice(string sprite, float x, float y, float tilt)
        {
            RectTransform note = Px(notes, "Notice", x, y, 330f, 440f);
            note.localEulerAngles = new Vector3(0f, 0f, tilt);
            Image paper = note.gameObject.AddComponent<Image>();
            paper.sprite = ArtKit.Get(sprite);
            note.gameObject.AddComponent<MenuButtonFx>();
            return note;
        }

        private Button Toggle(RectTransform note, string text, float x, float y, UnityEngine.Events.UnityAction onClick, bool on)
        {
            var rect = NewRect(text, note, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y - 50f), new Vector2(x + 124f, -y));
            Image bg = Rounded(rect.gameObject.AddComponent<Image>(), on ? Ink : new Color(Ink.r, Ink.g, Ink.b, 0.08f), 20);
            var b = rect.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.colors = Tints(Color.white);
            b.onClick.AddListener(onClick);
            var label = SundownFonts.UseTitle(NewText("Label", rect, 22, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            label.text = text;
            label.color = on ? Paper : Ink;
            return b;
        }

        private static Button Arrow(Transform parent, string glyph, float x, float y, UnityEngine.Events.UnityAction onClick)
        {
            var rect = Px(parent, "Arrow" + glyph, x, y, 74f, 110f);
            Image bg = Rounded(rect.gameObject.AddComponent<Image>(), new Color32(0x5B, 0x3D, 0x2C, 255), 14);
            var edge = rect.gameObject.AddComponent<Outline>();
            edge.effectColor = Ink;
            edge.effectDistance = new Vector2(3f, -3f);
            var b = rect.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.colors = Tints(Color.white);
            b.onClick.AddListener(onClick);
            rect.gameObject.AddComponent<MenuButtonFx>();
            var label = SundownFonts.UseTitle(NewText("Glyph", rect, 70, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            label.text = glyph;
            label.color = UITheme.Gold;
            return b;
        }

        private static string Ago(DateTime created)
        {
            if (created == default) return "a moment ago";
            DateTime utc = created.Kind == DateTimeKind.Local ? created.ToUniversalTime() : created;
            double minutes = (DateTime.UtcNow - utc).TotalMinutes;
            if (minutes < 1) return "just now";
            if (minutes < 60) return $"{(int)minutes} min ago";
            return $"{(int)(minutes / 60)} h ago";
        }

        // ---------- Waiting room ----------

        private void BuildWait()
        {
            wait = NewRect("WaitingRoom", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            ArtKit.Full(wait, "Room", ArtKit.Get("RoomV3/room_day1"));
            ArtKit.Box(wait, "Spider", ArtKit.Get("RoomV3/room_spider"), RoomArtLayout.Spider);
            ArtKit.Box(wait, "Fan", ArtKit.Get("RoomV3/room_fan"), RoomArtLayout.Fan);
            seatLayer = NewRect("Seats", wait, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero); // behind the table
            ArtKit.Box(wait, "Table", ArtKit.Get("RoomV3/room_table"), RoomArtLayout.Table);
            ArtKit.Box(wait, "Lamp", ArtKit.Get("RoomV3/room_lamp"), RoomArtLayout.Lamp);
            ScreenOverlays.Create(wait, false);
            tagLayer = NewRect("NameTags", wait, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            ArtKit.Box(wait, "Banner", ArtKit.Get("Lobby/sign"), 550, 26, 820, 150);
            bannerTitle = Label(wait, "BannerTitle", 46, true, TextAlignmentOptions.Center, 560, 64, 800, 56, Ink);
            bannerTitle.enableAutoSizing = true;
            bannerTitle.fontSizeMin = 26f;
            bannerTitle.fontSizeMax = 46f;
            bannerSub = Label(wait, "BannerSub", 17, false, TextAlignmentOptions.Center, 560, 120, 800, 24, InkSoft);

            ArtKit.Box(wait, "CodeTag", ArtKit.Get("Lobby/code_tag"), 70, 60, 360, 120);
            codeCaption = Label(wait, "CodeCaption", 14, false, TextAlignmentOptions.TopLeft, 154, 82, 260, 20, Ink);
            codeText = Label(wait, "Code", 46, true, TextAlignmentOptions.TopLeft, 154, 102, 270, 56, Ink);
            codeText.characterSpacing = 12f;
            PaperButton(wait, "UI3/btn_small", "COPY", UITheme.Cream, 28, 1600, 50, 200, 90, CopyCode);

            waitLine = Label(wait, "WaitLine", 22, false, TextAlignmentOptions.Center, 360, 870, 1200, 34, UITheme.Cream);
            PaperButton(wait, "UI3/btn_bots", "CUSTOMIZE", Ink, 30, 110, 940, 300, 96, () => ShowCustomize(true));
            PaperButton(wait, "UI3/btn_quit", "LEAVE", UITheme.Cream, 32, 560, 940, 260, 96, Leave);
            mainButton = PaperButton(wait, "UI3/btn_play", "START GAME", UITheme.Cream, 44, 860, 920, 560, 120, MainPressed);
            mainImage = mainButton.GetComponent<Image>();
            mainLabel = mainButton.GetComponentInChildren<TextMeshProUGUI>();
        }

        // ---------- Customize: the mirror ----------

        private void BuildCustomize()
        {
            customize = NewRect("Customize", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image dim = customize.gameObject.AddComponent<Image>();
            dim.color = new Color(0.04f, 0.02f, 0.02f, 0.78f); // also blocks clicks to the room behind

            var title = SundownFonts.Poster(Label(customize, "Title", 64, true, TextAlignmentOptions.Top, 560, 40, 800, 80, UITheme.Gold));
            title.text = "CUSTOMIZE";

            // The same carved mirror as the main menu: 520 x 720, glass ellipse centred 410 px from its top
            RectTransform frame = Px(customize, "Mirror", 700, 130, 520, 720);
            Image back = ArtKit.Full(frame, "Glass", ArtKit.Get("UI3/mirror_back"));
            back.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            mirrorGlass = (RectTransform)back.transform;
            ArtKit.Full(frame, "Reflection", ArtKit.Get("UI3/mirror_glass"));
            mirrorFrameImage = ArtKit.Full(frame, "Frame", Wardrobe.FrameSprite(Wardrobe.Current.frame));

            Arrow(customize, "‹", 560, 420, () => PickLook(-1));
            Arrow(customize, "›", 1286, 420, () => PickLook(+1));
            lookText = Label(customize, "Look", 30, true, TextAlignmentOptions.Center, 660, 856, 600, 40, UITheme.Cream);

            // Clothing: the shop (DRESS UP) opens on top; what you save is shared with the table
            Label(customize, "OutfitLabel", 24, true, TextAlignmentOptions.TopLeft, 1330, 300, 420, 34, UITheme.Gold).text = "CLOTHES";
            Label(customize, "OutfitNote", 18, false, TextAlignmentOptions.TopLeft, 1330, 344, 380, 90, UITheme.Cream).text =
                "Outfits, accessories, mirror frames and table mats. Pay in cans you bring home from each game.";
            PaperButton(customize, "UI3/btn_small", "WARDROBE", new Color32(0xF4, 0xEC, 0xD2, 255), 32, 1330, 450, 300, 96,
                () => DressUpScreen.Open(canvas, ShowLook));

            PaperButton(customize, "Lobby/btn_join", "DONE", new Color32(0xF4, 0xEC, 0xD2, 255), 36, 810, 930, 300, 96, () => ShowCustomize(false));
            customize.gameObject.SetActive(false);
        }

        private void ShowCustomize(bool show)
        {
            customize.gameObject.SetActive(show);
            if (show) ShowLook();
        }

        private async void PickLook(int step)
        {
            int current = PlayerLook.Saved < 0 ? 0 : PlayerLook.Saved;
            PlayerLook.Saved = (current + step + PlayerLook.Count) % PlayerLook.Count;
            ShowLook();
            if (sessions.InSession) await sessions.SetLookAsync(PlayerLook.Saved);
        }

        private void ShowLook()
        {
            if (mirrorPuppet != null) Destroy(mirrorPuppet.gameObject);
            int look = PlayerLook.Saved < 0 ? 0 : PlayerLook.Saved;
            Wardrobe.Look wear = Wardrobe.Current;
            mirrorPuppet = Puppet.Create(mirrorGlass, new Vector2(0.5f, (720f - 665f) / 720f), 1, 470f, false, false, look, wear);
            if (mirrorFrameImage != null) mirrorFrameImage.sprite = Wardrobe.FrameSprite(wear.frame);
            lookText.text = $"CHARACTER {look + 1} OF {PlayerLook.Count}";
        }

        // ---------- Small builders (reference-pixel boxes) ----------

        private static RectTransform Px(Transform parent, string name, float x, float y, float w, float h)
            => NewRect(name, parent, new Vector2(x / 1920f, 1f - (y + h) / 1080f), new Vector2((x + w) / 1920f, 1f - y / 1080f), Vector2.zero, Vector2.zero);

        private static TextMeshProUGUI Label(Transform parent, string name, float size, bool title, TextAlignmentOptions align,
            float x, float y, float w, float h, Color color)
        {
            RectTransform box = Px(parent, name, x, y, w, h);
            var text = NewText("Text", box, size, FontStyles.Normal, align, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (title) SundownFonts.UseTitle(text);
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>Text inside a notice, in the notice's own 330 x 440 pixels from its top-left.</summary>
        private static TextMeshProUGUI In(RectTransform note, string name, float size, TextAlignmentOptions align, float x, float y, float w, float h, Color color)
        {
            var text = NewText(name, note, size, FontStyles.Normal, align, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -y - h), new Vector2(x + w, -y));
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>A drawn paper/wood button (UI3 or Lobby sprite) with an Anton label, like the main menu's.</summary>
        private static Button PaperButton(Transform parent, string sprite, string text, Color textColor, float size,
            float x, float y, float w, float h, UnityEngine.Events.UnityAction onClick, bool local = false)
        {
            RectTransform face = local
                ? NewRect(text, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y - h), new Vector2(x + w, -y))
                : Px(parent, text, x, y, w, h);
            Image background = face.gameObject.AddComponent<Image>();
            ArtKit.Skin(background, ArtKit.Get(sprite));
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = Tints(Color.white);
            colors.highlightedColor = Color.white;
            colors.disabledColor = new Color(0.7f, 0.7f, 0.7f, 0.8f);
            button.colors = colors;
            button.onClick.AddListener(onClick);
            face.gameObject.AddComponent<MenuButtonFx>();
            var label = SundownFonts.UseTitle(NewText("Label", face, size, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(30f, 10f), new Vector2(-30f, -4f)));
            label.text = text;
            label.color = textColor;
            label.characterSpacing = 3f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = size;
            return button;
        }

        private static TMP_InputField Field(Transform parent, string name, float x, float y, float w, int maxLength, bool code)
        {
            RectTransform root = Px(parent, name, x, y, w, 64f);
            Image bg = Rounded(root.gameObject.AddComponent<Image>(), Color.white, 10);
            var edge = root.gameObject.AddComponent<Outline>();
            edge.effectColor = Ink;
            edge.effectDistance = new Vector2(3f, -3f);
            var area = NewRect("Text Area", root, Vector2.zero, Vector2.one, new Vector2(18f, 6f), new Vector2(-18f, -6f));
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = NewText("Placeholder", area, 24, FontStyles.Italic, TextAlignmentOptions.MidlineLeft,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            placeholder.text = code ? "CODE" : "Your name";
            placeholder.color = new Color(Ink.r, Ink.g, Ink.b, 0.4f);
            var text = NewText("Text", area, code ? 30 : 26, code ? FontStyles.Bold | FontStyles.UpperCase : FontStyles.Normal,
                TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            text.color = Ink;
            if (code) text.characterSpacing = 10f;
            var field = root.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = bg;
            field.colors = Tints(Paper);
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = maxLength;
            field.lineType = TMP_InputField.LineType.SingleLine;
            if (code) field.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
            field.caretColor = Ink;
            field.customCaretColor = true;
            return field;
        }
    }
}
