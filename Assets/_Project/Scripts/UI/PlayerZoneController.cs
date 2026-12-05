using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TDTS.Data;
using TDTS.Managers;

namespace TDTS.UI
{
    /// <summary>
    /// An opponent's zone on the board: name, card count and the fronts of their cards, which
    /// everyone can always see (only backs are secret). Tap anywhere on the panel to target them
    /// and open a close-up of their cards you can Trade, Steal or Swap from.
    /// </summary>
    public class PlayerZoneController : MonoBehaviour
    {
        [Tooltip("Seats after you in turn order (1-5). Where that is at the table depends on how many are playing: see TableRoom.GameSeatX.")]
        [SerializeField] private int seatsAfterYou = 1;
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private Color selectedColor = new Color32(0xE8, 0x82, 0x3A, 255);
        [SerializeField] private Color activeColor = new Color32(0x3C, 0x7A, 0x4E, 255);

        private const float MaxCardHeight = 96f, CardGap = 6f;
        private const int MaxRows = 4;

        private Image background;
        private Color normalColor;
        private RectTransform fanArea, fan;
        private bool sideways;
        private string shownHand = "";
        private RectTransform puppetWindow;
        private Puppet puppet;
        private int puppetSeat;
        private int placedFor, puppetFor; // how many opponents the zone and the puppet were placed for

        /// <summary>Used for the extra zones (seats 4 and 5) that TableRoom copies from the scene's right zone.</summary>
        public void SetSeat(int seatsAfter) => seatsAfterYou = seatsAfter;

        private void Start()
        {
            background = GetComponent<Image>();
            if (background != null) normalColor = background.color;
            BuildFan();

            Button button = GetComponent<Button>();
            if (button == null) button = gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(OnClicked);
            if (TableRoom.Current != null) HoverGlow.Add(gameObject, spread: 0.2f); // glows white on hover and as a drop target

            if (GameView.Current == null) return;
            GameView.Current.OnHandsChanged += Refresh;
            GameView.Current.OnTargetChanged += Refresh;
            GameView.Current.OnTurnChanged += Refresh;
            GameView.Current.OnStateChanged += HandleStateChanged;
            Refresh();
        }

        private void OnDestroy()
        {
            if (GameView.Current == null) return;
            GameView.Current.OnTurnChanged -= Refresh;
            GameView.Current.OnHandsChanged -= Refresh;
            GameView.Current.OnTargetChanged -= Refresh;
            GameView.Current.OnStateChanged -= HandleStateChanged;
        }

        private void HandleStateChanged(GameState previous, GameState next) => Refresh();

        private PlayerData GetPlayer() => GameView.Current.GetPlayerAfterLocal(seatsAfterYou);

        /// <summary>Their character at the table (null without the room).</summary>
        public Puppet Seated => puppet;

        /// <summary>The opponent sitting at this zone.</summary>
        public PlayerData Player => GameView.Current?.GetPlayerAfterLocal(seatsAfterYou);

        /// <summary>Glows while a card you're dragging can be dropped on this player.</summary>
        public void Glow(bool on)
        {
            HoverGlow glow = GetComponent<HoverGlow>();
            if (glow != null) glow.Highlight = on;
            HoverGlow puppetGlow = puppet != null ? puppet.GetComponent<HoverGlow>() : null;
            if (puppetGlow != null) puppetGlow.Highlight = on;
        }

        /// <summary>Same as tapping their cards: the close-up of this player (used when their character is clicked).</summary>
        public void Open() => OnClicked();

        /// <summary>
        /// Tapping anywhere on their panel picks them as your target and opens a close-up of their
        /// cards. With no cards there's nothing to show, so the tap just picks (or un-picks) them.
        /// </summary>
        private void OnClicked()
        {
            PlayerData p = GetPlayer();
            if (p == null) return;
            // Design feedback: click an opponent to focus on them (and steal there at Night)
            if (TableInput.Current != null)
            {
                if (GameView.Current.SelectedTarget != p) GameView.Current.SelectTarget(p);
                TableInput.Current.OpenFocus(p);
                return;
            }
            if (GameView.Current.HandCount(p) == 0)
            {
                GameView.Current.SelectTarget(p);
                return;
            }
            Transform canvas = GetComponentInParent<Canvas>().rootCanvas.transform;
            CardPicker.OpenCloseUp(canvas, GameView.Current, p);
        }

        private void Refresh()
        {
            PlayerData p = GetPlayer();
            if (p == null)
            {
                label.text = "";
                LayOutCards(null);
                // An empty seat in a smaller game: nothing at the table
                if (TableRoom.Current != null)
                {
                    if (background != null) background.color = Color.clear;
                    if (puppet != null) { Destroy(puppet.gameObject); puppet = null; puppetSeat = 0; }
                }
                return;
            }

            var players = GameView.Current.Players;
            PlaceAtSpot(players.Count - 1);
            int turn = 0;
            for (int i = 0; i < players.Count; i++)
                if (players[i] == p) turn = i + 1;

            bool active = GameView.Current.ActivePlayer == p;
            string status = active ? "<b>Taking their turn...</b>" : $"Turn {turn} of {players.Count}";
            int count = GameView.Current.HandCount(p);
            string cards = count == 1 ? "1 card" : $"{count} cards";
            // Bot seats show their strategy, e.g. "(Aggressive bot)"
            string botTag = BotController.Current != null ? BotController.Current.TagFor(p) : "";
            label.text = $"<b>{p.playerName}</b><size=60%>{botTag}</size>\n<size=65%>{cards}  ·  {status}</size>";
            ShowPuppet(turn);

            // Wireframe 03-2/03-3: the board's "Name · N cards" tag with their cards lying on the table
            if (TableRoom.Current != null)
            {
                label.text = "";
                DrawBoardSpot(p.playerName + " · " + cards, p.hand, active, GameView.Current.SelectedTarget == p);
                if (background != null) background.color = new Color(0f, 0f, 0f, 0f);
                return;
            }
            LayOutCards(p.hand);

            // Your pick for Trade / Steal wins over the "their turn" colour
            if (background != null)
                background.color = GameView.Current.SelectedTarget == p ? Glass(selectedColor)
                    : active ? Glass(UITheme.Orange) // the active player's name plate turns orange (wireframe 05-2)
                    : normalColor;
        }

        private RectTransform boardSpot;
        private string boardSpotShown = "";
        private int spotCount = -1;
        private bool spotActive;

        /// <summary>
        /// Board 03: tag at (16,4) inside this zone (padding 3 10, radius 4, charcoal, bold 12; orange on
        /// their turn), their cards from (4,32), 30 px apart, 46 x 64, fanned 5 degrees apart.
        /// </summary>
        private void DrawBoardSpot(string tagText, IReadOnlyList<CardData> hand, bool active, bool picked)
        {
            var key = new System.Text.StringBuilder($"{tagText}|{active}|{picked}");
            foreach (CardData c in hand) key.Append('|').Append(c.FrontName).Append(c.frontUsed);
            if (key.ToString() == boardSpotShown) return;
            boardSpotShown = key.ToString();

            if (boardSpot != null) Destroy(boardSpot.gameObject);
            boardSpot = Board.Rect(transform, "BoardSpot", 0f, 0f, 200f, 104f);
            Motion.Centre(boardSpot);
            // Their pile of cards bounces when it grows or shrinks; their turn starting pops the tag
            bool changed = spotCount >= 0 && hand.Count != spotCount, turnStarts = active && !spotActive && spotCount >= 0;
            // Their puppet reacts: a hop for a card gained, a flinch for one lost
            if (changed && puppet != null && TableRoom.Current != null)
            {
                if (hand.Count > spotCount) puppet.Hop();
                else puppet.Flinch();
            }
            spotCount = hand.Count;
            spotActive = active;
            if (changed || turnStarts) Motion.Punch(Motion.Centre(boardSpot), changed ? 0.16f : 0.1f, 0.45f);
            boardSpot.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false; // taps go to the zone

            // Design feedback (Nov 26): a tight row that never spills off the table, however many cards they hold:
            // at most 186 px wide, centred under their seat, the cards closing up as the hand grows
            int n = hand.Count;
            float step = n > 1 ? Mathf.Min(30f, (186f - 46f) / (n - 1)) : 0f;
            float start = (200f - (46f + (n - 1) * step)) / 2f;
            for (int i = 0; i < n; i++)
            {
                RectTransform card = CardFace.Front(boardSpot, hand[i], start + i * step, 32f, 46f, 64f, picked);
                // A slight lean, never quite the same way twice (flat cards look stiff)
                card.localEulerAngles = new Vector3(0f, 0f, -((i - (n - 1) / 2f) * Mathf.Min(3f, 18f / Mathf.Max(1, n))) + ((i * 37 + n) % 5 - 2) * 0.6f);
            }

            float width = Board.Measure(boardSpot, tagText, 12f, BoardFont.Body, bold: true) + 20f;
            RectTransform tag = Board.Box(boardSpot, "Tag", 16f, 4f, width, 21.6f, active ? UITheme.Orange : UITheme.Charcoal, 4f);
            Board.Text(tag, "Label", tagText, 0f, 0f, width, 21.6f, 12f, active ? UITheme.Charcoal : UITheme.Cream, bold: true,
                align: TextAlignmentOptions.Center);
        }

        /// <summary>Their puppet, numbered by their seat in the turn order.</summary>
        private void ShowPuppet(int seat)
        {
            if (seat == puppetSeat && (TableRoom.Current == null || placedFor == puppetFor)) return;
            if (puppet != null) Destroy(puppet.gameObject);
            puppetSeat = seat;
            puppetFor = placedFor;
            // Seated behind the table in the room (wireframe 03-2); a small bust if there's no room
            if (TableRoom.Current != null)
            {
                PlayerData who = GetPlayer();
                puppet = TableRoom.Current.SeatPuppet(seatsAfterYou, seat, who != null ? PlayerLook.For(who.playerName) : -1,
                    who != null ? PlayerLook.WearFor(who.playerName) : null);
                PuppetTarget.Attach(puppet, this); // the character itself can be clicked and dropped on, not just its cards
                // The number on their suit matches their name ("Bot 2" wears 02), so the tag and the puppet agree
                var digits = System.Text.RegularExpressions.Regex.Match(GetPlayer()?.playerName ?? "", @"(\d+)\s*$");
                if (digits.Success) puppet.SetNumber(int.Parse(digits.Groups[1].Value));
                return;
            }
            if (puppetWindow == null) return;
            puppet = Puppet.Create(puppetWindow, new Vector2(0.5f, 0f), seat, 130f);
            ((RectTransform)puppet.transform).anchoredPosition = new Vector2(0f, -64f);
        }

        // Everyone's eyes are closed at Night (wireframe 04-2)
        private void Update()
        {
            if (puppet == null || GameView.Current == null) return;
            IGameView v = GameView.Current;
            puppet.EyesClosed = v.EyesClosed;
            // Board 05-2: the active player thinks ("...") while you wait
            puppet.Thinking = TableRoom.Current != null && v.ActivePlayer == GetPlayer() && !v.IsLocalTurn && v.CurrentState == GameState.DayPhase && !v.EyesClosed;
            if (TableRoom.Current == null) return;

            // Their turn: they bob and think. Everyone else watches whoever is playing (you: they look down at you)
            PlayerData me = GetPlayer();
            puppet.Active = v.ActivePlayer == me && !v.EyesClosed;
            if (v.ActivePlayer == null || v.ActivePlayer == me) puppet.LookTarget = null;
            else if (v.IsLocalTurn) puppet.LookTarget = TableRoom.Current.BoardRect.TransformPoint(new Vector3(0f, -TableRoom.Current.BoardRect.rect.height * 0.45f, 0f));
            else
            {
                foreach (PlayerZoneController zone in FindObjectsByType<PlayerZoneController>(FindObjectsSortMode.None))
                    if (zone.GetPlayer() == v.ActivePlayer && zone.puppet != null)
                        puppet.LookTarget = zone.puppet.transform.TransformPoint(((RectTransform)zone.puppet.transform).rect.center + new Vector2(0f, 60f));
            }

            // Their cards on the table sway a little, never quite still
            if (boardSpot != null && !GameSettings.ReduceMotion)
                boardSpot.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(Time.unscaledTime * 0.9f + spotPhase) * 1.2f);
        }

        private float spotPhaseValue = -1f;
        private float spotPhase => spotPhaseValue >= 0f ? spotPhaseValue : (spotPhaseValue = Random.Range(0f, 6.28f));

        /// <summary>
        /// Moves this zone to its place at the table for this many opponents (the board's spots up to 3, a
        /// spread-out back row for 4 or 5). The puppet follows on the next ShowPuppet.
        /// </summary>
        private void PlaceAtSpot(int opponents)
        {
            if (TableRoom.Current == null || opponents == placedFor) return;
            placedFor = opponents;
            TableRoom.Current.PlaceZone(transform, seatsAfterYou, opponents);
            shownHand = "";      // the card area changed size
            boardSpotShown = ""; // redraw their cards on the table
        }

        // Highlights stay a little see-through, like the panel itself
        private Color Glass(Color c) => new Color(c.r, c.g, c.b, Mathf.Max(normalColor.a, 0.8f));

        // ---------- Their cards, face up ----------

        /// <summary>
        /// The label moves to the top of the panel; their cards sit face up below it, upright so
        /// you can read them. The narrow side panels stack them in rows.
        /// </summary>
        private void BuildFan()
        {
            var zone = (RectTransform)transform;
            bool left = zone.anchorMax.x <= 0.01f, right = zone.anchorMin.x >= 0.99f;
            sideways = left || right;
            float split = sideways ? 0.62f : 0.45f;

            RectTransform text = label.rectTransform;
            text.anchorMin = new Vector2(0f, split);
            text.anchorMax = Vector2.one;
            text.offsetMin = new Vector2(TableRoom.Current != null ? 10f : 84f, 0f); // room for a bust when there's no room
            text.offsetMax = new Vector2(-10f, -8f);

            // Wireframe 03-2: without the room, a small puppet bust in a round window
            if (TableRoom.Current == null) puppetWindow = SundownArt.NewRect("PuppetWindow", transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -76f), new Vector2(74f, -12f));
            if (puppetWindow != null)
            {
                Image window = puppetWindow.gameObject.AddComponent<Image>();
                window.sprite = SundownArt.CircleSprite();
                window.color = UITheme.SkyMid;
                window.raycastTarget = false;
                puppetWindow.gameObject.AddComponent<Mask>();
            }
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 32f;

            fanArea = SundownArt.NewRect("HandArea", transform, Vector2.zero, new Vector2(1f, split), new Vector2(12f, 10f), new Vector2(-12f, 0f));
            fan = SundownArt.NewRect("Hand", fanArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var group = fan.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false; // taps go to the panel, which opens the close-up
        }

        /// <summary>
        /// Lays out their cards face up. Tries 1 to 4 rows and keeps whichever leaves the most of
        /// each card showing; when they still don't fit, cards in a row overlap from the left,
        /// so each card's name (top-left) stays readable.
        /// </summary>
        private void LayOutCards(IReadOnlyList<CardData> hand)
        {
            int count = hand?.Count ?? 0;
            Rect area = fanArea.rect;

            // Only rebuild when the cards or the room for them changed
            var key = new System.Text.StringBuilder($"{area.width:0}x{area.height:0}");
            for (int i = 0; i < count; i++) key.Append('|').Append(hand[i].FrontName);
            if (key.ToString() == shownHand) return;
            shownHand = key.ToString();

            for (int i = fan.childCount - 1; i >= 0; i--) Destroy(fan.GetChild(i).gameObject);
            if (count == 0) return;

            int bestRows = 1;
            float bestScore = float.MinValue;
            for (int r = 1; r <= Mathf.Min(MaxRows, count); r++)
            {
                Layout(r, count, area, out Vector2 size, out float step, out _);
                float visible = Mathf.Min(size.x, step > 0f ? step : size.x);
                float score = visible + size.y * 0.25f;
                if (score > bestScore) { bestScore = score; bestRows = r; }
            }

            Layout(bestRows, count, area, out Vector2 card, out float across, out int perRow);
            int rows = Mathf.CeilToInt(count / (float)perRow);
            float totalHeight = rows * card.y + (rows - 1) * CardGap;
            for (int i = 0; i < count; i++)
            {
                int row = i / perRow, col = i % perRow;
                int inRow = Mathf.Min(perRow, count - row * perRow);
                float rowWidth = card.x + (inRow - 1) * across;
                RectTransform front = CardView.Front(fan, card, hand[i]);
                front.anchoredPosition = new Vector2(-rowWidth / 2f + card.x / 2f + col * across,
                    totalHeight / 2f - card.y / 2f - row * (card.y + CardGap));
            }
        }

        /// <summary>Card size, step between cards and cards per row when using this many rows.</summary>
        private static void Layout(int rows, int count, Rect area, out Vector2 size, out float step, out int perRow)
        {
            perRow = Mathf.CeilToInt(count / (float)rows);
            float height = Mathf.Min(MaxCardHeight, (area.height - (rows - 1) * CardGap) / rows);
            size = new Vector2(height * 0.7f, height);
            step = perRow > 1 ? Mathf.Min(size.x + CardGap, (area.width - size.x) / (perRow - 1)) : 0f;
        }
    }
}
