using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TDTS.Data;
using TDTS.Managers;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// The table interactions from the design feedback (Nov 25), on the wireframe board:
    /// - Trade picker: after you drop a Supply on an opponent, their cards appear; pick one and confirm.
    /// - Trade offer: the player you offered to sees it big (60% of the screen): your card, the card you
    ///   want, Accept or Refuse.
    /// - Focus view: click an opponent to look at them: the table blurs (40%) and their cards line up
    ///   beside them. At Night, click one of their cards to steal it. A Flashlight opens the same view
    ///   with the backs it lit.
    /// - End turn: skip during Trading Only, or end the pause after your last Night action.
    /// TableRoom adds this in the room layout.
    /// </summary>
    public class TableInput : MonoBehaviour
    {
        public static TableInput Current { get; private set; }

        private IGameView view;
        private Transform canvas;
        private RectTransform overlay, offerPopup, skipButton;
        private TextMeshProUGUI skipLabel;
        private Image skipFill;
        private int pauseTurn = -1;
        private float pauseStart;
        private string offerShown = "";

        private void Awake() => Current = this;
        private void OnDestroy()
        {
            if (Current == this) Current = null;
            if (view != null) view.OnRefused -= Refused;
        }

        private void Start()
        {
            view = GameView.Current;
            Canvas c = TDTS.UI.SundownArt.MainCanvas();
            if (view == null || c == null) { enabled = false; return; }
            view.OnRefused += Refused;
            canvas = c.rootCanvas.transform;
            BuildSkipButton();
        }

        private void Update()
        {
            if (view == null) return;
            if (overlay != null && overlay.name == "TradePicker" &&
                (view.TurnNumber != tradePickerTurn || view.HasPendingTrade)) Close();
            RefreshOffer();
            RefreshSkip();
            if (overlay != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        }

        // ---------- Shared overlay with a blurred table ----------

        /// <summary>Design feedback (Nov 26): the blur behind pop-ups was distracting, so it's off; only a light dim stays.</summary>
        private const bool BlurTable = false;

        // ---------- Refusals: shake, and after 5 in a row say why ----------

        private int refusals;
        private int refusalTurn = -1, refusalActions = -1;
        private RectTransform errorToast;

        /// <summary>
        /// Design feedback (Nov 26): a move that isn't allowed shakes your hand; after 5 refusals in a row
        /// (without a move going through) the reason shows in a red banner, so nobody is left guessing.
        /// </summary>
        public void Refused(string reason)
        {
            if (view == null) return;
            if (refusalTurn != view.TurnNumber || refusalActions != view.ActionsLeft) refusals = 0;
            refusalTurn = view.TurnNumber;
            refusalActions = view.ActionsLeft;
            refusals++;
            HandController hand = FindAnyObjectByType<HandController>();
            if (hand != null) Motion.Shake((RectTransform)hand.transform, 10f, 0.35f);
            if (refusals >= 5) ShowError(string.IsNullOrEmpty(reason) ? "That move isn't allowed right now." : reason);
        }

        private void ShowError(string reason)
        {
            if (errorToast != null) Destroy(errorToast.gameObject);
            errorToast = Board.Rect(canvas, "ErrorToast", 0f, 0f, 1280f, 720f);
            errorToast.anchorMin = errorToast.anchorMax = new Vector2(0.5f, 0.5f);
            errorToast.pivot = new Vector2(0.5f, 0.5f);
            errorToast.anchoredPosition = Vector2.zero;
            errorToast.SetAsLastSibling();
            errorToast.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            RectTransform box = Board.Box(errorToast, "Box", 340f, 96f, 600f, 76f, UITheme.Brick, 8f, UITheme.Charcoal, 3f, shadow: new Vector2(0f, 5f));
            Board.Text(box, "Title", "NOT ALLOWED", 20f, 10f, 560f, 20f, 16f, UITheme.Cream, BoardFont.Title, letterSpacing: 1.5f);
            var text = Board.Text(box, "Reason", reason, 20f, 34f, 560f, 36f, 14f, UITheme.Cream);
            text.textWrappingMode = TextWrappingModes.Normal;
            Motion.PopIn(Motion.Centre(box), 0.3f, 0f, 0.8f);
            Motion.Shake(box, 8f, 0.4f);
            RectTransform toast = errorToast;
            Motion.Run(0.4f, t => { if (toast != null) toast.GetComponent<CanvasGroup>().alpha = 1f - t; }, toast, 4f,
                () => { if (toast != null) Destroy(toast.gameObject); });
            refusals = 0;
        }

        private RectTransform BoardOverlay(string name)
        {
            Close();
            overlay = Board.Rect(canvas, name, 0f, 0f, 1280f, 720f);
            overlay.anchorMin = overlay.anchorMax = new Vector2(0.5f, 0.5f);
            overlay.pivot = new Vector2(0.5f, 0.5f);
            overlay.anchoredPosition = Vector2.zero;
            overlay.SetAsLastSibling();
            var blur = Board.Rect(overlay, "Blur", -400f, -200f, 2080f, 1120f).gameObject.AddComponent<RawImage>();
            blur.color = new Color(1f, 1f, 1f, 0f);
            if (BlurTable) StartCoroutine(BlurBehind(blur));
            else
            {
                Destroy(blur.gameObject);
                var fade = overlay.gameObject.Ensure<CanvasGroup>();
                RectTransform shown = overlay;
                Motion.Run(0.2f, t => { fade.alpha = Motion.OutCubic(t); shown.localScale = Vector3.one * Mathf.Lerp(1.03f, 1f, Motion.OutCubic(t)); }, shown);
            }
            var shade = Board.Rect(overlay, "Shade", -400f, -200f, 2080f, 1120f).gameObject.AddComponent<Image>();
            shade.color = new Color(0.04f, 0.03f, 0.03f, 0.25f); // design feedback (Nov 26): light dim, no blur
            shade.gameObject.AddComponent<Button>().onClick.AddListener(Close); // tap outside to close
            return overlay;
        }

        /// <summary>
        /// "40% blur": grabs the screen as it is, shrinks it to a tenth and stretches it back, which
        /// softens everything behind the overlay.
        /// </summary>
        private IEnumerator BlurBehind(RawImage target)
        {
            RectTransform mine = overlay;
            var group = overlay.gameObject.Ensure<CanvasGroup>();
            group.alpha = 0f;
            yield return new WaitForEndOfFrame();
            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            var small = RenderTexture.GetTemporary(Mathf.Max(8, shot.width / 10), Mathf.Max(8, shot.height / 10), 0);
            small.filterMode = FilterMode.Bilinear;
            Graphics.Blit(shot, small);
            var soft = new Texture2D(small.width, small.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            RenderTexture.active = small;
            soft.ReadPixels(new Rect(0, 0, small.width, small.height), 0, 0);
            soft.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(small);
            Destroy(shot);
            if (target == null) { Destroy(soft); yield break; }
            target.texture = soft;
            // The blur image covers the whole screen, whatever its shape
            RectTransform r = target.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.SetParent(overlay.parent, false);
            r.SetSiblingIndex(overlay.GetSiblingIndex());
            r.offsetMin = r.offsetMax = Vector2.zero;
            target.color = new Color(1f, 1f, 1f, 0f);
            target.gameObject.AddComponent<DestroyWith>().owner = overlay.gameObject;
            // The blur and the view fade in together; the view settles from a touch bigger
            Motion.Run(0.25f, t =>
            {
                float e = Motion.OutCubic(t);
                if (target != null) target.color = new Color(1f, 1f, 1f, e);
                group.alpha = e;
                mine.localScale = Vector3.one * Mathf.Lerp(1.04f, 1f, e);
            }, mine);
        }

        private class DestroyWith : MonoBehaviour
        {
            public GameObject owner;
            private void Update() { if (owner == null) Destroy(gameObject); }
        }

        public void Close()
        {
            if (overlay != null) Destroy(overlay.gameObject);
            overlay = null;
        }

        // ---------- Focus on an opponent (and Steal, and Flashlight) ----------

        /// <summary>
        /// Click an opponent: their puppet big on the left, their cards in a row beside them. Dropping one of
        /// your cards on them at Night opens the same view with swapIndex set: click the card you take for it.
        /// </summary>
        public void OpenFocus(PlayerData target, List<CardData> lit = null, int swapIndex = -1)
        {
            if (target == null || view == null) return;
            bool flashlight = lit != null;
            bool swap = !flashlight && swapIndex >= 0 && view.LocalPlayer != null && swapIndex < view.LocalPlayer.hand.Count;
            RectTransform o = BoardOverlay("FocusView");

            int seat = 1;
            for (int i = 0; i < view.Players.Count; i++) if (view.Players[i] == target) seat = i + 1;
            bool big = seat % 2 == 1;
            Puppet p = Puppet.Create(o, new Vector2(250f / 1280f, 1f - 520f / 720f), seat, (big ? 148f : 140f) * 2f * Board.S, big);
            Motion.SlideIn((RectTransform)p.transform, 0.4f, 0.05f, -60f);
            p.EyesClosed = view.EyesClosed && !flashlight;
            RectTransform tag = Board.Box(o, "Name", 150f, 528f, 200f, 30f, UITheme.Charcoal, 4f);
            Board.Text(tag, "Label", target == view.LocalPlayer ? "Your hand" : target.playerName, 0f, 0f, 200f, 30f, 16f, UITheme.Cream, bold: true,
                align: TextAlignmentOptions.Center);

            bool canSteal = !flashlight && view.IsLocalTurn && view.CurrentState == GameState.NightPhase && !view.StoleOrSwappedThisTurn
                            && view.ActionsLeft > 0 && target != view.LocalPlayer;
            swap &= canSteal;
            string hint = flashlight ? "FLASHLIGHT · every back in this hand, only you see it"
                : swap ? "CLICK THE CARD YOU WANT · yours goes to them"
                : canSteal ? "CLICK A CARD TO STEAL IT"
                : view.CurrentState == GameState.DayPhase ? "FRONTS ARE PUBLIC · drag a Supply onto them to trade"
                : "FRONTS ARE PUBLIC · backs stay hidden";
            Board.Text(o, "Hint", hint, 420f, 150f, 820f, 18f, 14f, flashlight ? UITheme.Teal : UITheme.Gold, bold: true, letterSpacing: 1f);

            IReadOnlyList<CardData> cards = flashlight ? (IReadOnlyList<CardData>)lit : target.hand;
            int n = cards.Count;
            float step = Mathf.Min(124f, 820f / Mathf.Max(1, n));
            for (int i = 0; i < n; i++)
            {
                RectTransform card = CardFace.Front(o, cards[i], 420f + i * step, 190f, 112f, 158f);
                card.localEulerAngles = new Vector3(0f, 0f, Tilt(i, n));
                Motion.DropIn(card, 0.45f, 0.08f + i * 0.06f, 50f); // the cards are dealt out one by one
                if (flashlight)
                {
                    var face = (RectTransform)card;
                    CardFace.Draw(face, cards[i], 112f, 158f, false, true);
                }
                if (canSteal)
                {
                    int victim = i;
                    Image hit = card.gameObject.AddComponent<Image>();
                    hit.color = new Color(0f, 0f, 0f, 0f);
                    card.gameObject.AddComponent<Button>().onClick.AddListener(() =>
                    {
                        if (swap)
                        {
                            Pick(view, swapIndex, target);
                            view.SwapForLocalPlayer(victim);
                        }
                        else
                        {
                            Pick(view, -1, target);
                            view.StealForLocalPlayer(victim);
                        }
                        Close();
                    });
                    HoverGlow.Add(card.gameObject, 1.08f, 10f);
                }
            }
            if (swap)
            {
                // The card you're giving, under their name
                Board.Text(o, "YouGive", "YOU GIVE", 420f, 380f, 140f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
                RectTransform give = CardFace.Front(o, view.LocalPlayer.hand[swapIndex], 420f, 400f, 96f, 134f, true);
                give.localEulerAngles = new Vector3(0f, 0f, 3f);
                Motion.SlideIn(give, 0.35f, 0.2f, -40f);
            }
            Board.Poster(o, swap ? "CANCEL" : "CLOSE", 1280f - 40f - 130f, 620f, 130f, 48f, Board.Hex("#2B2F33"), UITheme.Cream, 20f, -1f, Close);
        }

        /// <summary>
        /// Sets the picked card and target. SelectCard / SelectTarget toggle (picking the same one again
        /// clears it), so only call them when the pick changes. A null target clears it, which for a
        /// Flashlight means your own hand.
        /// </summary>
        public static void Pick(IGameView v, int cardIndex, PlayerData target)
        {
            if (cardIndex >= 0 && v.SelectedCardIndex != cardIndex) v.SelectCard(cardIndex);
            if (target == null) { if (v.SelectedTarget != null) v.SelectTarget(v.SelectedTarget); }
            else if (v.SelectedTarget != target) v.SelectTarget(target);
        }

        /// <summary>A little lean on every card, never two the same way: cards lying flat look stiff.</summary>
        public static float Tilt(int i, int n) => -((i - (n - 1) / 2f) * 4f) + ((i * 37) % 7 - 3) * 0.8f;

        // ---------- Trade picker ----------

        private int tradeMine = -1, tradeWanted = -1, tradePickerTurn;
        private PlayerData tradeWith;
        private bool tradeFirstDraw;

        /// <summary>You dropped your card on them: pick the card of theirs you want, then confirm.</summary>
        public void OpenTradePicker(int myIndex, PlayerData target)
        {
            var hand = view.LocalPlayer?.hand;
            if (hand == null || myIndex >= hand.Count || target == null) return;
            tradeMine = myIndex;
            tradePickerTurn = view.TurnNumber;
            tradeWith = target;
            tradeWanted = -1;
            tradeFirstDraw = true;
            DrawTradePicker();
            tradeFirstDraw = false;
        }

        private void DrawTradePicker()
        {
            RectTransform o = BoardOverlay("TradePicker");
            CardData mine = view.LocalPlayer.hand[tradeMine];
            Board.Text(o, "Title", $"TRADE WITH {tradeWith.playerName.ToUpperInvariant()}", 120f, 60f, 1040f, 50f, 44f, UITheme.Cream, BoardFont.Title,
                letterSpacing: 1f, align: TextAlignmentOptions.Top);
            Board.Text(o, "Hint", "Pick the card of theirs you want. Fronts only: the backs stay a mystery.", 120f, 118f, 1040f, 20f, 15f, Board.Hex("#B9AFA3"),
                align: TextAlignmentOptions.Top);

            Board.Text(o, "YouGive", "YOU GIVE", 120f, 186f, 140f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Top);
            RectTransform give = CardFace.Front(o, mine, 124f, 208f, 132f, 186f, true);
            give.localEulerAngles = new Vector3(0f, 0f, 3f);
            if (tradeFirstDraw) Motion.SlideIn(give, 0.35f, 0.05f, -40f);
            Board.Text(o, "Arrow", "→", 270f, 270f, 60f, 60f, 48f, UITheme.Gold, bold: true, align: TextAlignmentOptions.Center);

            var theirs = tradeWith.hand;
            int n = theirs.Count;
            float step = Mathf.Min(140f, 820f / Mathf.Max(1, n));
            Board.Text(o, "YouWant", "YOU WANT", 350f, 186f, 140f, 14f, 11f, UITheme.Gold, bold: true, letterSpacing: 1f);
            for (int i = 0; i < n; i++)
            {
                int pick = i;
                RectTransform card = CardFace.Front(o, theirs[i], 350f + i * step, 208f, 124f, 174f, i == tradeWanted);
                card.localEulerAngles = new Vector3(0f, 0f, Tilt(i, n));
                if (tradeFirstDraw) Motion.DropIn(card, 0.45f, 0.1f + i * 0.06f, 50f);
                Image hit = card.gameObject.AddComponent<Image>();
                hit.color = new Color(0f, 0f, 0f, 0f);
                card.gameObject.AddComponent<Button>().onClick.AddListener(() => { tradeWanted = pick; DrawTradePicker(); });
                HoverGlow.Add(card.gameObject, 1.06f, 8f);
            }

            Button confirm = Board.Poster(o, tradeWanted >= 0 ? "CONFIRM TRADE" : "PICK A CARD", 640f - 10f - 220f, 560f, 220f, 56f,
                UITheme.Brick, UITheme.Cream, 24f, -1f, ConfirmTrade);
            confirm.interactable = tradeWanted >= 0;
            if (tradeWanted < 0) confirm.GetComponentInChildren<TextMeshProUGUI>().alpha = 0.5f;
            Board.Poster(o, "CANCEL", 640f + 10f, 560f, 160f, 56f, Board.Hex("#2B2F33"), UITheme.Cream, 24f, -1f, Close);
        }

        private void ConfirmTrade()
        {
            if (tradeWanted < 0 || tradeWith == null) return;
            Pick(view, tradeMine, tradeWith);
            view.TradeSelectedForLocalPlayer(tradeWanted);
            Close();
        }

        // ---------- The offer, big, on the screen of the player it was made to ----------

        private void RefreshOffer()
        {
            bool offered = view.HasPendingTrade && view.TradeTo == view.LocalPlayer;
            string key = offered ? $"{view.TradeWantedIndex}|{view.ActivePlayer?.playerName}" : "";
            if (!offered)
            {
                if (offerPopup != null) Destroy(offerPopup.gameObject);
                offerPopup = null;
                offerShown = "";
                return;
            }
            if (key != offerShown || offerPopup == null) BuildOffer();
            offerShown = key;
            var timer = offerPopup.Find("Card/Fill/Timer")?.GetComponent<TextMeshProUGUI>() ?? offerPopup.GetComponentInChildren<TimerTag>()?.label;
            if (timer != null) timer.text = $"{Mathf.CeilToInt(view.TradeSecondsLeft)}s";
        }

        private class TimerTag : MonoBehaviour { public TextMeshProUGUI label; }

        /// <summary>60% of the screen (768 x 432 board px): their card, the arrow, your card they want, Accept / Refuse.</summary>
        private void BuildOffer()
        {
            if (offerPopup != null) Destroy(offerPopup.gameObject);
            offerPopup = Board.Rect(canvas, "TradeOffer", 0f, 0f, 1280f, 720f);
            offerPopup.anchorMin = offerPopup.anchorMax = new Vector2(0.5f, 0.5f);
            offerPopup.pivot = new Vector2(0.5f, 0.5f);
            offerPopup.anchoredPosition = Vector2.zero;
            offerPopup.SetAsLastSibling();
            var offerShade = Board.Rect(offerPopup, "Shade", -400f, -200f, 2080f, 1120f).gameObject;
            offerShade.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);
            Motion.FadeIn(offerShade.AddComponent<CanvasGroup>(), 0.2f);

            RectTransform card = Board.Box(offerPopup, "Card", 256f, 144f, 768f, 432f, UITheme.Cream, 12f, UITheme.Charcoal, 4f, shadow: new Vector2(0f, 8f));
            string from = view.ActivePlayer != null ? view.ActivePlayer.playerName : "Someone";
            Board.Text(card, "Label", "TRADE OFFER", 30f, 24f, 300f, 16f, 13f, UITheme.Brick, bold: true, letterSpacing: 1f);
            Board.Text(card, "Title", $"{from.ToUpperInvariant()} WANTS TO TRADE", 30f, 44f, 600f, 44f, 38f, UITheme.Charcoal, BoardFont.Title, letterSpacing: 1f);
            var timer = Board.Text(card, "Timer", "", 640f, 30f, 100f, 30f, 22f, UITheme.Brick, bold: true, align: TextAlignmentOptions.TopRight);
            card.gameObject.AddComponent<TimerTag>().label = timer;
            Motion.PopIn(Motion.Centre(card), 0.45f, 0.05f, 0.55f); // the offer bursts onto the screen

            CardData theirs = view.OfferedCard;
            var hand = view.LocalPlayer.hand;
            int wanted = view.TradeWantedIndex;
            CardData yours = wanted >= 0 && wanted < hand.Count ? hand[wanted] : null;

            Board.Text(card, "TheyGive", "THEY GIVE YOU", 120f, 104f, 200f, 14f, 12f, Board.Hex("#6B5F55"), bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Top);
            if (theirs != null) CardFace.Front(card, theirs, 150f, 126f, 140f, 196f).localEulerAngles = new Vector3(0f, 0f, 4f);
            else
            {
                RectTransform back = Board.Rect(card, "Hidden", 150f, 126f, 140f, 196f);
                CardFace.DrawBack(back, null, 140f, 196f);
            }
            Board.Text(card, "Arrow", "<>", 334f, 190f, 100f, 70f, 48f, UITheme.Gold, bold: true, align: TextAlignmentOptions.Center);
            Board.Text(card, "TheyWant", "FOR YOUR", 448f, 104f, 200f, 14f, 12f, Board.Hex("#6B5F55"), bold: true, letterSpacing: 1f, align: TextAlignmentOptions.Top);
            if (yours != null) CardFace.Front(card, yours, 478f, 126f, 140f, 196f, true).localEulerAngles = new Vector3(0f, 0f, -4f);

            Board.Poster(card, "ACCEPT", 384f - 10f - 200f, 352f, 200f, 56f, UITheme.Brick, UITheme.Cream, 26f, -1f, () => view.AnswerTradeForLocalPlayer(true));
            Board.Poster(card, "REFUSE", 384f + 10f, 352f, 200f, 56f, Board.Hex("#2B2F33"), UITheme.Cream, 26f, -1f, () => view.AnswerTradeForLocalPlayer(false));
        }

        // ---------- End turn ----------

        private void BuildSkipButton()
        {
            skipButton = Board.Box(canvas, "EndTurn", 0f, 0f, 260f, 38f, Board.Hex("#2B2F33"), 19f, Board.Hex("#4A4A4A"), 2f);
            skipButton.anchorMin = skipButton.anchorMax = new Vector2(0.5f, 1f);
            skipButton.pivot = new Vector2(0.5f, 1f);
            skipButton.anchoredPosition = new Vector2(0f, -12f * Board.S);
            skipFill = Board.Box(skipButton, "Progress", 2f, 2f, 256f, 34f, UITheme.TealDark, 17f).GetComponent<Image>();
            skipLabel = Board.Text(skipButton, "Label", "", 0f, 0f, 260f, 38f, 13f, UITheme.Cream, bold: true, align: TextAlignmentOptions.Center);
            Image hit = skipButton.GetComponent<Image>();
            hit.raycastTarget = true;
            skipButton.gameObject.AddComponent<Button>().onClick.AddListener(SkipTurn);
            HoverGlow.Add(skipButton.gameObject);
            skipButton.gameObject.SetActive(false);
        }

        private bool LocalNight => view.IsLocalTurn && view.CurrentState == GameState.NightPhase;
        private bool Paused => LocalNight && view.ActionsLeft <= 0;
        private bool LocalTradingOnly => view.IsLocalTurn && view.CurrentState == GameState.DayPhase
            && view.CurrentDayRule == DayRule.TradingOnly;

        private void RefreshSkip()
        {
            bool show = LocalNight || LocalTradingOnly;
            skipButton.gameObject.SetActive(show);
            if (!show) return;
            if (LocalTradingOnly)
            {
                skipLabel.text = view.HasPendingTrade ? "CANCEL OFFER AND SKIP" : "SKIP TURN";
                skipLabel.alpha = 1f;
                skipButton.localScale = Vector3.one;
                skipFill.color = Color.clear;
            }
            else if (Paused)
            {
                if (pauseTurn != view.TurnNumber) { pauseTurn = view.TurnNumber; pauseStart = Time.unscaledTime; }
                float left = GameManager.Instance != null && GameManager.Instance.InNightPause
                    ? GameManager.Instance.NightPauseSecondsLeft
                    : view is TDTS.Networking.ClientGameView remote ? remote.NightPauseSecondsLeft
                    : Mathf.Max(0f, GameManager.NightPauseSeconds - (Time.unscaledTime - pauseStart));
                skipLabel.text = $"END TURN ({Mathf.CeilToInt(left)})  ·  PRESS ENTER";
                skipLabel.alpha = 1f;
                skipFill.rectTransform.sizeDelta = new Vector2(256f * Board.S * left / GameManager.NightPauseSeconds, 34f * Board.S);
                skipFill.color = UITheme.TealDark;
                float pulse = Motion.Pulse(5f, 0.05f);
                skipButton.localScale = new Vector3(pulse, pulse, 1f); // breathes while it waits for you
            }
            else
            {
                skipLabel.text = "END TURN  ·  PRESS ENTER";
                skipLabel.alpha = 0.4f;
                skipButton.localScale = Vector3.one;
                skipFill.color = new Color(0f, 0f, 0f, 0f);
            }
            if (overlay == null && Keyboard.current != null
                && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame))
                SkipTurn();
        }

        private void SkipTurn()
        {
            if ((LocalTradingOnly || Paused) && PauseManager.Instance?.IsPaused != true)
                view.PassForLocalPlayer();
        }
    }
}
