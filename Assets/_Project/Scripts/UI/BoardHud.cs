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
    /// The HUD of wireframe board 03 (html/03_Table_Day.html), at its exact board positions:
    /// - 03-5 Day box (20,16): DAY n, "of 10", the DAY / NIGHT tag, and a dot per Day (gold up to today;
    ///   Days cut by the Doomsday Clock turn dark red).
    /// - 03-6 Bunker box and Pause (right 20, top 16).
    /// - 03-7 YOUR KINDS panel (20,140, 190 wide): only cards you've peeked count.
    /// - 03-11 Your portrait (24,560) with the YOU tag; eyes closed at Night unless it's your turn.
    /// - 03-8 The turn timer ring (812,124) on your turn. D-Q1 is open, so the ring only shows time; it
    ///   doesn't end your turn.
    /// - 03-12 The "Actions left" pill above the action column.
    /// TableHud adds this in the room layout.
    /// </summary>
    public class BoardHud : MonoBehaviour
    {
        private const float DayTurnSeconds = 30f, NightTurnSeconds = 20f;

        private IGameView view;
        private RectTransform board, dayBox, bunkerBox, kinds, actionsPill, timer;
        private TextMeshProUGUI dayTitle, ofLabel, phaseTag, kindsCount, timerText;
        private Image phaseTagBg, kindsFill, timerRing;
        private readonly List<Image> dots = new List<Image>();
        private readonly Dictionary<SupplyKind, (CanvasGroup row, TextMeshProUGUI mark)> kindRows = new Dictionary<SupplyKind, (CanvasGroup, TextMeshProUGUI)>();
        private Puppet portraitPuppet;

        /// <summary>Your portrait's character (bottom left): your quick-chat bubbles and faces show on it.</summary>
        public static Puppet LocalPortrait { get; private set; }
        private RectTransform portrait;
        private string hudShown = "", kindsShown = "", pillShown = "";
        private int timerTurn = -1;
        private float timerStart;

        private static readonly Color Panel = Board.Hex("#141A1E");
        private static readonly Color Muted = Board.Hex("#B9AFA3");

        private void Start()
        {
            view = GameView.Current;
            if (view == null || TableRoom.Current == null) { enabled = false; return; }
            Canvas canvas = GetComponentInParent<Canvas>();
            // An overlay board above the table pieces, but below pop-ups made later
            board = Board.Rect(canvas.rootCanvas.transform, "HudBoard", 0f, 0f, 1280f, 720f);
            board.anchorMin = board.anchorMax = new Vector2(0.5f, 0.5f);
            board.pivot = new Vector2(0.5f, 0.5f);
            board.anchoredPosition = Vector2.zero;

            BuildDayBox();
            BuildBunker();
            BuildKinds();
            BuildPortrait();
            BuildTimer();
            // Keep the bunker box and timer hidden in the room layout.
            bunkerBox.gameObject.SetActive(false);
            if (TableRoom.ArtRoom)
            {
                calendarPage.gameObject.SetActive(false);
                kinds.anchoredPosition = new Vector2(20f * Board.S, -16f * Board.S); // Supply box takes the corner
            }
            timer.gameObject.SetActive(false);
            actionsPill = Board.Rect(board, "ActionsLeft", 0f, 0f, 10f, 10f);
            BuildWaiting();
            BuildEmotes();
            BuildTradePrompt();
            BuildNightHelp();
            view.OnLocalPeek += ShowPeek;
        }

        private void OnDestroy()
        {
            if (view != null) view.OnLocalPeek -= ShowPeek;
        }

        // ---------- 05-1 Whose turn banner, 05-3 turn order ----------

        private RectTransform waitBanner, turnOrder;
        private TextMeshProUGUI waitTitle, waitClock, waitStatus, waitNext;
        private RectTransform waitFill;
        private int waitTurn = -1;
        private float waitStart;
        private string orderShown = "";

        private void BuildWaiting()
        {
            // 400,24, 480 wide, padding 12 18, charcoal .95, 3 px orange border, radius 12
            waitBanner = Board.Box(board, "WaitBanner", 400f, 24f, 480f, 100.8f, Board.Hex("#12171B"), 12f, UITheme.Orange, 3f);
            waitTitle = Board.Text(waitBanner, "Title", "", 21f, 13f, 340f, 34f, 30f, UITheme.Cream, BoardFont.Title, letterSpacing: 1f);
            waitClock = Board.Text(waitBanner, "Clock", "0:30", 340f, 19f, 119f, 26f, 22f, UITheme.Gold, bold: true, align: TextAlignmentOptions.TopRight);
            Board.Box(waitBanner, "Bar", 21f, 53f, 438f, 8f, Board.Hex("#333333"), 4f);
            waitFill = Board.Box(waitBanner, "Fill", 21f, 53f, 438f, 8f, UITheme.Orange, 4f);
            waitStatus = Board.Text(waitBanner, "Status", "", 21f, 69f, 260f, 18f, 14f, UITheme.Cream);
            waitStatus.overflowMode = TextOverflowModes.Ellipsis;
            waitNext = Board.Text(waitBanner, "Next", "", 220f, 70f, 239f, 16f, 12f, Muted, align: TextAlignmentOptions.TopRight);
            // 1060,140, 200 wide, padding 12, charcoal .92, 2 px #4A4A4A, radius 10
            turnOrder = Board.Rect(board, "TurnOrder", 0f, 0f, 1280f, 720f);
        }

        private void RefreshWaiting()
        {
            bool offered = view.HasPendingTrade && view.TradeTo == view.LocalPlayer;
            bool show = !view.IsLocalTurn && view.ActivePlayer != null && view.CurrentState == GameState.DayPhase && !view.EyesClosed && !offered;
            waitBanner.gameObject.SetActive(show);
            turnOrder.gameObject.SetActive(show);
            portrait.GetComponent<Image>().color = show ? Board.Hex("#4A4A4A") : UITheme.Gold; // 05-5: grey ring while waiting
            emotes.gameObject.SetActive(false); // design feedback (Nov 26): click your portrait for the emote wheel instead
            if (!show) return;

            PlayerData active = view.ActivePlayer;
            if (view.TurnNumber != waitTurn) { waitTurn = view.TurnNumber; waitStart = Time.unscaledTime; }
            float left = Mathf.Max(0f, DayTurnSeconds - (Time.unscaledTime - waitStart));
            waitTitle.text = $"{active.playerName.ToUpperInvariant()}'S TURN";
            waitClock.text = $"0:{Mathf.CeilToInt(left):00}";
            waitFill.sizeDelta = new Vector2(438f * Board.S * left / DayTurnSeconds, 8f * Board.S);
            var log = view.PlayLog;
            string last = log.Count > 0 ? System.Text.RegularExpressions.Regex.Replace(log[log.Count - 1], "<.*?>", "") : "";
            waitStatus.text = string.IsNullOrEmpty(last) || last.StartsWith("Day ") ? "Thinking..." : last;

            var order = new List<PlayerData>(view.PhaseTurnOrder);
            int at = order.IndexOf(active);
            string Name(PlayerData p) => p == view.LocalPlayer ? "You" : p.playerName;
            var next = new List<string>();
            for (int i = at + 1; i < order.Count && next.Count < 2; i++) next.Add(Name(order[i]));
            waitNext.text = next.Count == 0 ? "Last this phase" : "Next: " + string.Join(", then ", next);

            string key = $"{at}|{string.Join(",", order.ConvertAll(p => p.playerName))}";
            if (key == orderShown) return;
            orderShown = key;
            for (int i = turnOrder.childCount - 1; i >= 0; i--) Destroy(turnOrder.GetChild(i).gameObject);
            float height = 12f + 13.2f + order.Count * (13f + 8f) + 12f + 4f;
            RectTransform panel = Board.Box(turnOrder, "Panel", 1060f, 140f, 200f, height, Panel, 10f, Board.Hex("#4A4A4A"), 2f);
            Board.Text(panel, "Label", "TURN ORDER", 14f, 14f, 170f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
            for (int i = 0; i < order.Count; i++)
            {
                int seat = view.Players is IList<PlayerData> all ? all.IndexOf(order[i]) + 1 : i + 1;
                string line = $"{seat:00} {Name(order[i])}" + (i < at ? " (done)" : i == at ? " · now" : "");
                Board.Text(panel, "Line", line, 14f, 35f + i * 21f, 172f, 15f, 13f,
                    i < at ? Board.Hex("#8A8178") : i == at ? UITheme.Orange : UITheme.Cream, bold: i == at);
            }
        }

        // ---------- 05-5 Emotes ----------

        private RectTransform emotes;

        private void BuildEmotes()
        {
            // Dec 1: one CHAT button where the beta's four emote chips were; it opens the quick-chat wheel (Tab too)
            emotes = Board.Rect(board, "Emotes", 0f, 0f, 1280f, 720f);
            QuickChat.Ensure();
            float w = Board.Measure(emotes, "CHAT", 13f, bold: true) + 28f + 46f;
            Button chat = Board.Chip(emotes, "CHAT", 160f, 720f - 30f - 44f, w, 44f, Panel, UITheme.Cream, 13f, QuickChat.Toggle, 22f, UITheme.Gold, 2f);
            RectTransform key = Board.Box((RectTransform)chat.transform, "Key", w - 42f, 11f, 32f, 22f, UITheme.Cream, 4f);
            Board.Text(key, "Label", "TAB", 0f, 2f, 32f, 18f, 10f, UITheme.Charcoal, bold: true, align: TextAlignmentOptions.Top);
            HoverGlow.Add(chat.gameObject, spread: 0.2f);
        }

        // ---------- 05-6 Incoming trade ----------

        private RectTransform tradePrompt;
        private TextMeshProUGUI tradeText;

        private void BuildTradePrompt()
        {
            // right 24, bottom 30, 300 wide, padding 12 14, cream, 3 px charcoal border, radius 10
            tradePrompt = Board.Box(board, "IncomingTrade", 1280f - 24f - 300f, 720f - 30f - 128f, 300f, 128f, UITheme.Cream, 10f, UITheme.Charcoal, 3f);
            Board.Text(tradePrompt, "Label", "INCOMING TRADE", 17f, 15f, 260f, 14f, 11f, UITheme.Brick, bold: true, letterSpacing: 1f);
            tradeText = Board.Text(tradePrompt, "Text", "", 17f, 36f, 266f, 36f, 13f, UITheme.Charcoal);
            tradeText.textWrappingMode = TextWrappingModes.Normal;
            Board.Chip(tradePrompt, "ACCEPT", 17f, 73f, 129f, 44f, UITheme.Brick, UITheme.Cream, 18f, () => view.AnswerTradeForLocalPlayer(true), 6f, UITheme.Charcoal, 2f)
                .GetComponentInChildren<TextMeshProUGUI>().font = SundownFonts.Title;
            Board.Chip(tradePrompt, "REFUSE", 154f, 73f, 129f, 44f, Board.Hex("#2B2F33"), UITheme.Cream, 18f, () => view.AnswerTradeForLocalPlayer(false), 6f, UITheme.Charcoal, 2f)
                .GetComponentInChildren<TextMeshProUGUI>().font = SundownFonts.Title;
        }

        private void RefreshTradePrompt()
        {
            bool offered = view.HasPendingTrade && view.TradeTo == view.LocalPlayer;
            tradePrompt.gameObject.SetActive(false); // TableInput shows the big offer (design feedback)
            offered = false;
            if (!offered) return;
            var hand = view.LocalPlayer.hand;
            int wanted = view.TradeWantedIndex;
            string yours = wanted >= 0 && wanted < hand.Count ? hand[wanted].FrontName : "a card";
            string from = view.ActivePlayer != null ? view.ActivePlayer.playerName : "Someone";
            string theirs = GameManager.Instance?.PendingTrade?.card?.FrontName;
            tradeText.text = theirs != null
                ? $"{from} offers <b>{theirs}</b> for your <b>{yours}</b>.  <color=#6B5F55>({Mathf.CeilToInt(view.TradeSecondsLeft)}s)</color>"
                : $"{from} wants your <b>{yours}</b> for one of their cards.  <color=#6B5F55>({Mathf.CeilToInt(view.TradeSecondsLeft)}s)</color>";
        }

        // ---------- 04-3 Peek result, 04-5 the one-per-Night note ----------

        private RectTransform peekPanel, nightHelp;

        private void ShowPeek(int handIndex)
        {
            var hand = view.LocalPlayer?.hand;
            if (hand == null || handIndex < 0 || handIndex >= hand.Count) return;
            CardData card = hand[handIndex];
            if (peekPanel != null) Destroy(peekPanel.gameObject);

            // 470,150, 340 wide, padding 14 16, charcoal, 3 px teal border, radius 12
            peekPanel = Board.Box(board, "PeekResult", 470f, 150f, 340f, 154f, UITheme.Charcoal, 12f, UITheme.Teal, 3f);
            Color back = CardView.ColorFor(card, true);
            RectTransform thumb = Board.Box(peekPanel, "Thumb", 19f, 17f, 86f, 120f, back, 8f, UITheme.Cream, 2f);
            var name = Board.Text(thumb, "Back", card.BackName.ToUpperInvariant(), 0f, 0f, 86f, 120f, 22f, Board.Hex("#C9C2B8"), BoardFont.Title,
                align: TextAlignmentOptions.Center);
            name.enableAutoSizing = true;
            name.fontSizeMin = 10f;
            name.fontSizeMax = 22f * Board.S;
            name.rectTransform.localEulerAngles = new Vector3(0f, 0f, 10f);
            Board.Text(peekPanel, "Label", "YOU PEEKED · YOUR CARD", 119f, 30f, 210f, 14f, 11f, UITheme.Teal, bold: true, letterSpacing: 1f);
            var title = Board.Text(peekPanel, "Title", $"{card.FrontName.ToUpperInvariant()} (FRONT)\nIS {card.BackName.ToUpperInvariant()}", 119f, 50f, 205f, 52f, 24f,
                UITheme.Cream, BoardFont.Title);
            title.enableAutoSizing = true;
            title.fontSizeMin = 12f;
            title.fontSizeMax = 24f * Board.S;
            title.lineSpacing = 0f;
            Board.Text(peekPanel, "Note", "Only you see this. The card now shows an eye marker for you.", 119f, 106f, 205f, 34f, 12f, Muted)
                .textWrappingMode = TextWrappingModes.Normal;
            Destroy(peekPanel.gameObject, 3f);
        }

        private void BuildNightHelp()
        {
            // right 210, bottom 192, 190 wide, padding 8 10, cream, 2 px charcoal, radius 8, Roboto 12
            nightHelp = Board.Box(board, "OnePerNight", 1280f - 210f - 190f, 720f - 192f - 52.4f, 190f, 52.4f, UITheme.Cream, 8f, UITheme.Charcoal, 2f);
            Board.Text(nightHelp, "Text", "Only one Steal or Swap per Night. Using one locks the other.", 12f, 10f, 166f, 34f, 12f, UITheme.Charcoal)
                .textWrappingMode = TextWrappingModes.Normal;
        }

        private void Update()
        {
            if (view == null) return;
            bool sundown = view.CurrentState == GameState.Sundown;
            board.gameObject.SetActive(!sundown);
            if (sundown) return;

            RefreshDayBox();
            RefreshKinds();
            RefreshPill();
            RefreshTimer();
            RefreshWaiting();
            RefreshTradePrompt();
            nightHelp.gameObject.SetActive(false); // design feedback (Nov 26): one Night action now, and the note covered cards
            if (portraitPuppet != null) portraitPuppet.EyesClosed = view.EyesClosed && !view.IsLocalTurn;
            if (portraitPuppet != null) portraitPuppet.Active = view.IsLocalTurn && !view.EyesClosed;
            // Your turn: your portrait's gold ring breathes
            if (portrait != null)
            {
                float p = view.IsLocalTurn ? Motion.Pulse(3.2f, 0.04f) : 1f;
                portrait.localScale = new Vector3(p, p, 1f);
            }
        }

        // ---------- Day counter: a paper calendar (design feedback, Nov 25) ----------

        private RectTransform calendarDays;
        private TextMeshProUGUI calendarTitle, calendarTag;
        private Image calendarTagBg;
        private RectTransform calendarPage;
        private int calendarDayShown;
        private bool calendarNightShown;

        /// <summary>
        /// A small white page with a red binder band and rings, the days 1 to 10 in a 5 x 2 grid. Days that
        /// are over get a red X, today a gold ring, and days the Doomsday Clock cut are greyed out.
        /// Click it to open the full Day counter.
        /// </summary>
        private TextMeshProUGUI dialDay, dialLine;

        /// <summary>
        /// Art guide v3: the day/night porthole dial top-left, then DAY X OF 10 and the countdown. Click it for the
        /// full Day counter. Falls back to the paper calendar when the dial art isn't in the project.
        /// </summary>
        private bool BuildDial()
        {
            if (!DayNightDial.Available) return false;
            RectTransform holder = Board.Rect(board, "DialCorner", 14f, 8f, 340f, 140f);
            if (DayNightDial.Create(holder, new Vector2(0f, 1f), new Vector2(100f, -100f)) == null) return false;
            dialDay = Board.Text(holder, "Day", "DAY 1 OF 10", 140f, 30f, 200f, 34f, 28f, UITheme.Cream, BoardFont.Title, letterSpacing: 1f,
                shadow: new Vector2(2f, 2f));
            dialLine = Board.Text(holder, "Line", "", 141f, 66f, 200f, 18f, 13f, UITheme.WithAlpha(UITheme.Cream, 0.85f));
            Image hit = holder.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            holder.gameObject.AddComponent<Button>().onClick.AddListener(OpenDayCounter);
            return true;
        }

        private void BuildDayBox()
        {
            // Design feedback (Nov 26): the day/night dial is gone. In the painted room its own wall calendar
            // counts the Days (click it for the Day counter); the code room keeps the paper calendar.
            RectTransform page = Board.Rect(board, "Calendar", 20f, 12f, 150f, 124f);
            page.pivot = new Vector2(0.5f, 0.5f);
            page.anchoredPosition += new Vector2(75f * Board.S, -62f * Board.S);
            page.localEulerAngles = new Vector3(0f, 0f, 2f);
            calendarPage = page;
            var shadow = Board.Rect(page, "Shadow", -10f, -4f, 170f, 140f).gameObject.AddComponent<RawImage>();
            shadow.texture = PoolTexture();
            shadow.color = new Color(0f, 0f, 0f, 0.5f);
            shadow.raycastTarget = false;
            RectTransform paper = Board.Box(page, "Paper", 0f, 0f, 150f, 124f, Board.Hex("#FBF8F1"), 4f, UITheme.Charcoal, 2f);
            Board.Box(paper, "Band", 2f, 2f, 146f, 26f, UITheme.Brick, 3f, radiusBottom: 0f);
            Board.Ellipse(page, "Ring", 34f, -6f, 8f, 14f, UITheme.Charcoal);
            Board.Ellipse(page, "Ring", 108f, -6f, 8f, 14f, UITheme.Charcoal);
            calendarTitle = Board.Text(paper, "Day", "DAY 1", 10f, 5f, 90f, 20f, 16f, UITheme.Cream, BoardFont.Title, letterSpacing: 1f);
            RectTransform tag = Board.Box(paper, "Tag", 98f, 7f, 44f, 15f, UITheme.Orange, 3f);
            calendarTagBg = tag.GetComponent<Image>();
            calendarTag = Board.Text(tag, "Label", "DAY", 0f, 0f, 44f, 15f, 9f, UITheme.Charcoal, bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Center);
            calendarDays = Board.Rect(paper, "Days", 6f, 32f, 138f, 86f);

            Image hit = paper.GetComponent<Image>();
            hit.raycastTarget = true;
            paper.gameObject.AddComponent<Button>().onClick.AddListener(OpenDayCounter);
            HoverGlow.Add(page.gameObject, spread: 0.12f);
        }

        private void RefreshDayBox()
        {
            bool night = view.CurrentState == GameState.NightPhase;
            string key = $"{view.CurrentDay}|{view.SundownDay}|{night}|{view.CurrentDayRule}|{view.IsLocalTurn}";
            if (key == hudShown) return;
            hudShown = key;
            if (dialDay != null)
            {
                int daysLeft = view.SundownDay - view.CurrentDay;
                dialDay.text = $"DAY {view.CurrentDay} OF {view.SundownDay}";
                dialLine.text = (daysLeft <= 0 ? "Sundown tonight" : daysLeft == 1 ? "Sundown tomorrow" : $"Sundown in {daysLeft} days")
                                + (view.IsLocalTurn ? " · your turn" : "");
                return;
            }
            // A new Day: the day that just ended gets its X drawn on, then today's ring pops in
            bool newDay = calendarDayShown > 0 && view.CurrentDay > calendarDayShown;
            if ((calendarDayShown > 0 && night != calendarNightShown) || newDay) Motion.Punch(calendarPage, 0.12f, 0.45f);
            calendarDayShown = view.CurrentDay;
            calendarNightShown = night;
            calendarTitle.text = $"DAY {view.CurrentDay}";
            calendarTag.text = night ? "NIGHT" : view.CurrentDayRule == DayRule.Blackout ? "DARK" : "DAY";
            calendarTagBg.color = night ? UITheme.Teal : UITheme.Orange;
            calendarTag.color = night ? UITheme.Cream : UITheme.Charcoal;

            for (int i = calendarDays.childCount - 1; i >= 0; i--) Destroy(calendarDays.GetChild(i).gameObject);
            const float cw = 27.6f, ch = 43f;
            for (int i = 0; i < 10; i++)
            {
                int day = i + 1;
                float x = (i % 5) * cw, y = (i / 5) * ch;
                bool cut = day > view.SundownDay, past = day < view.CurrentDay, today = day == view.CurrentDay;
                if (cut) Board.Box(calendarDays, "Cut", x + 2f, y + 2f, cw - 4f, ch - 4f, Board.Hex("#C9C2B8"), 3f);
                if (today)
                {
                    RectTransform ring = Motion.Centre(Board.Ellipse(calendarDays, "Today", x + 1f, y + 5f, cw - 2f, cw - 2f, UITheme.Gold));
                    if (newDay) Motion.PopIn(ring, 0.4f, 0.7f, 0.2f);
                }
                Board.Text(calendarDays, "Number", day.ToString(), x, y + 9f, cw, 16f, 13f, cut ? Board.Hex("#8A8178") : UITheme.Charcoal,
                    bold: true, align: TextAlignmentOptions.Top);
                if (past)
                {
                    // A red X straight across the day
                    for (int k = -1; k <= 1; k += 2)
                    {
                        RectTransform bar = Board.Box(calendarDays, "X", x + cw / 2f - 11f, y + 15f, 22f, 3.5f, Board.Hex("#D62828"), 1.5f);
                        bar.pivot = new Vector2(0.5f, 0.5f);
                        bar.anchoredPosition += new Vector2(11f * Board.S, -1.75f * Board.S);
                        bar.localEulerAngles = new Vector3(0f, 0f, 45f * k);
                        if (newDay && day == view.CurrentDay - 1)
                        {
                            // Drawn on like a marker stroke, one line then the other
                            RectTransform stroke = bar;
                            Motion.Run(0.18f, t => stroke.localScale = new Vector3(Motion.OutCubic(t), 1f, 1f), stroke, k < 0 ? 0.15f : 0.4f);
                        }
                    }
                }
            }
        }

        /// <summary>The full Day counter (board 03-5's box, bigger): DAY n of 10, the phase, a dot per Day, Sundown in n days.</summary>
        public static BoardHud Current { get; private set; }
        private void OnEnable() => Current = this;

        public void OpenDayCounter()
        {
            RectTransform pop = Board.Rect(board.parent, "DayCounter", 0f, 0f, 1280f, 720f);
            pop.anchorMin = pop.anchorMax = new Vector2(0.5f, 0.5f);
            pop.pivot = new Vector2(0.5f, 0.5f);
            pop.anchoredPosition = Vector2.zero;
            pop.SetAsLastSibling();
            Image shade = Board.Rect(pop, "Shade", -400f, -200f, 2080f, 1120f).gameObject.AddComponent<Image>();
            shade.color = new Color(0f, 0f, 0f, 0.3f);
            shade.gameObject.AddComponent<Button>().onClick.AddListener(() => Destroy(pop.gameObject));

            bool night = view.CurrentState == GameState.NightPhase;
            Motion.FadeIn(shade.gameObject.AddComponent<CanvasGroup>(), 0.2f);
            RectTransform box = Board.Box(pop, "Box", 440f, 250f, 400f, 200f, Panel, 14f, night ? UITheme.Teal : UITheme.Orange, 3f);
            Motion.PopIn(Motion.Centre(box), 0.38f, 0f, 0.7f);
            Board.Text(box, "Day", $"DAY {view.CurrentDay}", 30f, 24f, 200f, 60f, 56f, UITheme.Cream, BoardFont.Title, letterSpacing: 1f);
            Board.Text(box, "Of", $"OF {view.SundownDay}", 190f, 52f, 80f, 18f, 14f, Muted, bold: true, letterSpacing: 1f);
            RectTransform tag = Board.Box(box, "Tag", 290f, 44f, 80f, 26f, night ? UITheme.Teal : UITheme.Orange, 5f);
            Board.Text(tag, "Label", night ? "NIGHT" : "DAY", 0f, 0f, 80f, 26f, 15f, night ? UITheme.Cream : UITheme.Charcoal, bold: true, letterSpacing: 1f,
                align: TextAlignmentOptions.Center);
            for (int i = 0; i < 10; i++)
            {
                int day = i + 1;
                Color fill = day > view.SundownDay ? UITheme.DarkRed : day <= view.CurrentDay ? UITheme.Gold : Panel;
                Motion.PopIn(Motion.Centre(Board.Ellipse(box, "Dot", 30f + i * 34f, 106f, 24f, 24f, fill, UITheme.Cream, 2f)), 0.3f, 0.12f + i * 0.04f, 0.2f);
            }
            int left = view.SundownDay - view.CurrentDay;
            Board.Text(box, "Left", left <= 0 ? "SUNDOWN TONIGHT" : left == 1 ? "SUNDOWN TOMORROW" : $"SUNDOWN IN {left} DAYS", 30f, 150f, 340f, 20f, 15f,
                left <= 1 ? UITheme.Brick : Muted, bold: true, letterSpacing: 2f);
        }

        // ---------- 03-6 Bunker box and Pause ----------

        private void BuildBunker()
        {
            int seats = Mathf.Max(2, view.BunkerCapacity);
            float icons = seats * 18f + (seats - 1) * 4f;
            float width = 2f + 14f + icons + 10f + 52f + 14f + 2f;
            float left = 1280f - 20f - 48f - 10f - width;
            bunkerBox = Board.Box(board, "Bunker", left, 16f, width, 48f, Panel, 10f, Board.Hex("#4A4A4A"), 2f);
            for (int i = 0; i < seats; i++)
                Board.Box(bunkerBox, "Seat", 14f + i * 22f, 10f, 18f, 24f, Panel, 9f, UITheme.Gold, 2f, 2f);
            Board.Text(bunkerBox, "Label", "BUNKER", 16f + icons + 10f, 10f, 60f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
            Board.Text(bunkerBox, "Seats", $"{seats} seats", 16f + icons + 10f, 26f, 60f, 15f, 13f, UITheme.Cream);

            RectTransform pause = Board.Box(board, "Pause", 1280f - 20f - 48f, 16f, 48f, 48f, Panel, 10f, Board.Hex("#4A4A4A"), 2f);
            Image face = pause.GetComponent<Image>();
            face.raycastTarget = true;
            Board.Box(pause, "Bar", 17f, 15f, 3f, 18f, UITheme.Cream, 1.5f);
            Board.Box(pause, "Bar", 28f, 15f, 3f, 18f, UITheme.Cream, 1.5f);
            Button button = pause.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(() => { if (PauseManager.Instance != null) PauseManager.Instance.TogglePause(); });
            pause.gameObject.SetActive(Application.platform == RuntimePlatform.Android);
        }

        // ---------- Real Supply: one box that opens into four (design feedback, Nov 25) ----------

        private readonly Dictionary<SupplyKind, Image> supplyBoxes = new Dictionary<SupplyKind, Image>();
        private Image supplyMain;
        private TextMeshProUGUI supplyCount;
        private RectTransform supplyKinds;
        private const int SupplyGoal = 3;

        /// <summary>
        /// One box: grey, green once you know you hold at least three real Supplies (only peeked cards count).
        /// Left-click it to open the four kind boxes beside it (one per kind, green for each kind you hold);
        /// click again to fold them away.
        /// </summary>
        private void BuildKinds()
        {
            kinds = Board.Rect(board, "Supply", 20f, 150f, 230f, 34f);
            RectTransform main = Board.Box(kinds, "Main", 0f, 0f, 64f, 34f, Board.Hex("#6B6B6B"), 6f, UITheme.Charcoal, 2f);
            supplyMain = main.Find("Fill").GetComponent<Image>();
            Board.Text(main, "Label", "SUPPLY", 0f, 3f, 64f, 12f, 9f, UITheme.Charcoal, bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Top);
            supplyCount = Board.Text(main, "Count", "0/3", 0f, 14f, 64f, 18f, 15f, UITheme.Charcoal, bold: true, align: TextAlignmentOptions.Top);
            Image hit = main.GetComponent<Image>();
            hit.raycastTarget = true;
            main.gameObject.AddComponent<Button>().onClick.AddListener(ToggleKinds);
            supplyMainBox = Motion.Centre(main);
            HoverGlow.Add(main.gameObject, spread: 0.3f);

            supplyKinds = Board.Rect(kinds, "Kinds", 72f, 0f, 160f, 34f);
            float x = 0f;
            foreach (SupplyKind kind in TableHud.KindNames.Keys)
            {
                RectTransform box = Board.Box(supplyKinds, kind.ToString(), x, 0f, 34f, 34f, Board.Hex("#6B6B6B"), 6f, UITheme.Charcoal, 2f);
                kindBoxes.Add(box);
                supplyBoxes[kind] = box.Find("Fill").GetComponent<Image>();
                Board.Text(box, "Mark", TableHud.KindSymbol(kind), 0f, 0f, 34f, 34f, 16f, UITheme.Charcoal, bold: true, align: TextAlignmentOptions.Center);
                box.GetComponent<Image>().raycastTarget = true;
                HoverGlow.Add(box.gameObject, spread: 0.3f);
                x += 40f;
            }
            foreach (RectTransform box in kindBoxes)
            {
                Motion.Centre(box);
                kindHome.Add(box.anchoredPosition);
            }
            supplyKinds.gameObject.SetActive(false);
        }

        private readonly List<RectTransform> kindBoxes = new List<RectTransform>();
        private readonly List<Vector2> kindHome = new List<Vector2>();
        private RectTransform supplyMainBox;
        private bool kindsOpen;
        private int supplyRealShown = -1;

        /// <summary>The four boxes cascade out of the main box one after another, and fold back into it.</summary>
        private void ToggleKinds()
        {
            kindsOpen = !kindsOpen;
            Motion.Punch(supplyMainBox, 0.1f, 0.25f);
            if (kindsOpen) supplyKinds.gameObject.SetActive(true);
            for (int i = 0; i < kindBoxes.Count; i++)
            {
                RectTransform box = kindBoxes[i];
                Vector2 home = kindHome[i];
                Vector2 tucked = new Vector2(-72f * Board.S - (home.x - kindHome[0].x), 0f) + home;
                CanvasGroup g = box.gameObject.Ensure<CanvasGroup>();
                bool opening = kindsOpen, last = i == kindBoxes.Count - 1;
                float delay = opening ? i * 0.06f : (kindBoxes.Count - 1 - i) * 0.04f;
                Motion.Run(opening ? 0.32f : 0.2f, t =>
                {
                    float e = opening ? Motion.OutBack(t) : 1f - Motion.OutCubic(t);
                    box.anchoredPosition = Vector2.LerpUnclamped(tucked, home, e);
                    box.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(e));
                    g.alpha = Mathf.Clamp01(e * 1.5f);
                }, box, delay, () =>
                {
                    if (!opening && last && !kindsOpen && supplyKinds != null) supplyKinds.gameObject.SetActive(false);
                });
            }
        }

        private void RefreshKinds()
        {
            var known = new HashSet<SupplyKind>();
            int real = 0;
            var hand = view.LocalPlayer?.hand;
            if (hand != null)
                foreach (CardData c in hand)
                    if (c.peeked && c.back == BackType.Supply) known.Add(c.backSupply);
            real = known.Count; // design feedback (Nov 26): only different kinds count
            string summary = real + "|" + string.Join(",", known);
            if (summary == kindsShown) return;
            kindsShown = summary;
            Color grey = Board.Hex("#6B6B6B"), green = Board.Hex("#3E9E4A");
            supplyMain.color = real >= SupplyGoal ? green : grey;
            if (supplyRealShown >= 0 && real != supplyRealShown) Motion.Punch(supplyMainBox, real >= SupplyGoal && supplyRealShown < SupplyGoal ? 0.3f : 0.15f, 0.45f);
            supplyRealShown = real;
            supplyCount.text = $"{real}/{SupplyGoal}";
            foreach (var pair in supplyBoxes)
                pair.Value.color = known.Contains(pair.Key) ? green : grey;
        }

        // ---------- 03-11 Portrait ----------

        private void BuildPortrait()
        {
            portrait = Board.Ellipse(board, "Portrait", 24f, 560f, 128f, 128f, Board.Hex("#26323A"), UITheme.Gold, 4f);
            var window = Board.Rect(portrait, "Window", 4f, 4f, 120f, 120f);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            window.gameObject.AddComponent<Image>().sprite = CircleSprite();
            int seat = Mathf.Clamp(PlayerProfile.Current.character, 1, 6); // the character you picked in your profile
            // Big body at (-2,18), scale .78, origin top centre
            Motion.Centre(portrait);
            // Design feedback (Nov 26): click your portrait for the emote wheel and quick chat
            portrait.GetComponent<Image>().raycastTarget = true;
            portrait.gameObject.AddComponent<Button>().onClick.AddListener(QuickChat.Toggle); // Dec 1: the quick-chat wheel (also Tab)
            HoverGlow.Add(portrait.gameObject, spread: 0.2f);
            LocalPortrait = portraitPuppet = Puppet.Create(window, new Vector2((-2f + 62f) / 120f, 1f - (18f + 148f * 0.78f) / 120f), seat, 148f * 0.78f * Board.S, true, false,
                PlayerLook.Saved, Wardrobe.Current); // your own character and clothes (the seat number alone picked the wrong one)
            portraitPuppet.HideNumber(); // the YOU tag says who it is
            RectTransform you = Board.Box(board, "You", 54f, 668f, 44f, 19.6f, UITheme.Gold, 4f);
            Board.Text(you, "Label", "YOU", 0f, 0f, 44f, 19.6f, 12f, UITheme.Charcoal, bold: true, align: TextAlignmentOptions.Center);
        }

        // ---------- 03-8 Timer ring ----------

        private void BuildTimer()
        {
            timer = Board.Ellipse(board, "Timer", 812f, 124f, 62f, 62f, Board.Hex("#2B2F33"));
            timerRing = Board.Ellipse(timer, "Ring", 0f, 0f, 62f, 62f, UITheme.Gold).GetComponent<Image>();
            timerRing.type = Image.Type.Filled;
            timerRing.fillMethod = Image.FillMethod.Radial360;
            timerRing.fillOrigin = (int)Image.Origin360.Top;
            timerRing.fillClockwise = true;
            RectTransform inner = Board.Ellipse(timer, "Inner", 8f, 8f, 46f, 46f, UITheme.Charcoal);
            timerText = Board.Text(inner, "Seconds", "30", 0f, 0f, 46f, 46f, 16f, UITheme.Cream, bold: true, align: TextAlignmentOptions.Center);
        }

        private void RefreshTimer()
        {
            bool mine = view.IsLocalTurn && (view.CurrentState == GameState.DayPhase || view.CurrentState == GameState.NightPhase);
            timer.gameObject.SetActive(mine);
            if (!mine) return;
            if (view.TurnNumber != timerTurn) { timerTurn = view.TurnNumber; timerStart = Time.unscaledTime; }
            float total = view.CurrentState == GameState.NightPhase ? NightTurnSeconds : DayTurnSeconds;
            float left = Mathf.Max(0f, total - (Time.unscaledTime - timerStart));
            timerRing.fillAmount = left / total;
            timerRing.color = left < 5f ? UITheme.Brick : UITheme.Gold;
            timerText.text = Mathf.CeilToInt(left).ToString();
        }

        // ---------- 03-12 Actions left ----------

        private void RefreshPill()
        {
            bool mine = view.IsLocalTurn && view.LimitActions;
            int n = mine ? view.ActionsLeft : 0;
            bool night = view.CurrentState == GameState.NightPhase;
            int buttons = night ? 4 : 3;
            string key = $"{mine}|{n}|{buttons}";
            if (key == pillShown) return;
            pillShown = key;
            for (int i = actionsPill.childCount - 1; i >= 0; i--) Destroy(actionsPill.GetChild(i).gameObject);
            if (!mine) return;

            float labelW = Board.Measure(actionsPill, "ACTIONS LEFT", 11f, bold: true, letterSpacing: 1f);
            int dotsShown = night ? 1 : n; // one Night action (peeks are free)
            float width = 12f + labelW + 8f + dotsShown * 16f + (dotsShown - 1) * 4f + 12f;
            float top = 720f - 24f - 28f; // no button column any more
            RectTransform pill = Board.Box(actionsPill, "Pill", 1280f - 24f - width, top, width, 28f, Panel, 14f);
            Motion.Punch(Motion.Centre(pill), 0.12f, 0.35f);
            Board.Text(pill, "Label", "ACTIONS LEFT", 12f, 8f, labelW + 4f, 14f, 11f, UITheme.Cream, bold: true, letterSpacing: 1f);
            for (int i = 0; i < n; i++)
                Board.Ellipse(pill, "Dot", 12f + labelW + 8f + i * 20f, 6f, 16f, 16f, night ? UITheme.Teal : UITheme.Gold, UITheme.Cream, 2f);
            // Board 04: at Night the used action shows as a grey dot first
            if (night)
                for (int i = 0; i < 1 - n; i++)
                    Board.Ellipse(pill, "Used", 12f + labelW + 8f + (n + i) * 20f, 6f, 16f, 16f, Board.Hex("#555555"), UITheme.Cream, 2f);
        }
    }
}
