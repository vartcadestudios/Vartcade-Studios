using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TDTS.Data;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// Wireframes 03-10 and 06: hover a card on PC (or long-press it for 0.35 s on a phone) to see what
    /// it does. Built to board 03's tooltip: 250 wide, padding 12 14, cream, 3 px charcoal border,
    /// radius 10; a red caps line (MORNING CARD · FRONT), the name in Anton 22, the effect in Roboto 13,
    /// then what its back means at Sundown (or that it's hidden) in grey 12. One tooltip at a time.
    /// </summary>
    public class CardTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        private const float LongPressSeconds = 0.35f;

        private Func<CardData> getCard;
        private Func<bool> backKnown;
        private float pressedAt = -1f;
        private bool touch;

        private static RectTransform tip;
        private static TextMeshProUGUI eyebrow, title, body, back;
        private static CardTooltip owner;

        public static CardTooltip Attach(GameObject target, Func<CardData> getCard, Func<bool> backKnown)
        {
            var tooltip = target.Ensure<CardTooltip>();
            tooltip.getCard = getCard;
            tooltip.backKnown = backKnown;
            return tooltip;
        }

        public void OnPointerEnter(PointerEventData e)
        {
            touch = e is UnityEngine.InputSystem.UI.ExtendedPointerEventData x && x.pointerType == UnityEngine.InputSystem.UI.UIPointerType.Touch;
            if (!touch) Show();
        }

        public void OnPointerExit(PointerEventData e) => Hide();
        public void OnPointerDown(PointerEventData e) => pressedAt = Time.unscaledTime;

        public void OnPointerUp(PointerEventData e)
        {
            pressedAt = -1f;
            if (touch) Hide();
        }

        private void Update()
        {
            if (touch && pressedAt >= 0f && Time.unscaledTime - pressedAt >= LongPressSeconds && owner != this) Show();
            if (owner == this && tip != null) Place();
        }

        private void OnDisable() => Hide();

        private void Show()
        {
            CardData card = getCard?.Invoke();
            if (card == null) return;
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            EnsureTip(canvas.rootCanvas.transform);
            (string e, string n, string b, string k) = Describe(card, backKnown != null && backKnown());
            eyebrow.text = e;
            title.text = n;
            body.text = b;
            back.text = k;
            tip.gameObject.SetActive(true);
            tip.SetAsLastSibling();
            owner = this;
            LayoutRebuilder.ForceRebuildLayoutImmediate(tip);
            Place();
        }

        private void Hide()
        {
            if (owner != this) return;
            owner = null;
            if (tip != null) tip.gameObject.SetActive(false);
        }

        // Up and to the right of the card, like the board; kept on screen
        private void Place()
        {
            var me = (RectTransform)transform;
            var parent = (RectTransform)tip.parent;
            var corners = new Vector3[4];
            me.GetWorldCorners(corners);
            Vector3 topRight = corners[2];
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, RectTransformUtility.WorldToScreenPoint(null, topRight), null, out Vector2 local);
            Vector2 size = tip.rect.size;
            Rect area = parent.rect;
            float x = Mathf.Clamp(local.x + 12f, area.xMin + 12f, area.xMax - size.x - 12f);
            float y = Mathf.Clamp(local.y + size.y * 0.4f, area.yMin + size.y + 12f, area.yMax - 12f);
            tip.anchoredPosition = new Vector2(x, y);
        }

        private static void EnsureTip(Transform canvas)
        {
            if (tip != null && tip.parent == canvas) return;
            if (tip != null) Destroy(tip.gameObject);

            float s = Board.S;
            tip = NewRect("CardTooltip", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            tip.pivot = new Vector2(0f, 1f);
            tip.sizeDelta = new Vector2(250f * s, 0f);
            Rounded(tip.gameObject.AddComponent<Image>(), UITheme.Cream, 10f * s).raycastTarget = false;
            var edge = tip.gameObject.AddComponent<Outline>();
            edge.effectColor = UITheme.Charcoal;
            edge.effectDistance = new Vector2(3f * s * 0.7f, -3f * s * 0.7f);
            var drop = tip.gameObject.AddComponent<Shadow>();
            drop.effectColor = new Color(0f, 0f, 0f, 0.45f);
            drop.effectDistance = new Vector2(0f, -8f * s);

            var layout = tip.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset((int)(14f * s), (int)(14f * s), (int)(12f * s), (int)(12f * s));
            layout.spacing = 6f * s;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fit = tip.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            eyebrow = Line(tip, 11f, UITheme.Brick, BoardFont.Body, true, 1f);
            title = Line(tip, 22f, UITheme.Charcoal, BoardFont.Title, false, 0f);
            body = Line(tip, 13f, UITheme.Charcoal, BoardFont.Body, false, 0f);
            body.lineSpacing = 8f;
            back = Line(tip, 12f, Board.Hex("#6B5F55"), BoardFont.Body, false, 0f);
            tip.gameObject.SetActive(false);
        }

        private static TextMeshProUGUI Line(Transform parent, float size, Color color, BoardFont font, bool bold, float spacing)
        {
            var label = NewRect("Line", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<TextMeshProUGUI>();
            if (font == BoardFont.Title) SundownFonts.UseTitle(label); else SundownFonts.Use(label);
            label.fontSize = size * Board.S;
            label.fontStyle = bold && font != BoardFont.Title ? FontStyles.Bold : FontStyles.Normal;
            label.color = color;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            if (spacing != 0f) label.characterSpacing = spacing / size * 100f;
            return label;
        }

        /// <summary>The four lines: kind or type, name, one-line effect, and what its back means if you know it.</summary>
        public static (string eyebrow, string name, string body, string back) Describe(CardData card, bool knowBack)
        {
            string eyebrow, name, body;
            if (card.HasMorningFront)
            {
                eyebrow = card.frontUsed ? "MORNING CARD · USED" : "MORNING CARD · FRONT";
                name = card.FrontName.ToUpperInvariant();
                body = MorningEffect(card.morningAction) + " Works once; the card stays in your hand marked USED.";
            }
            else
            {
                eyebrow = $"SUPPLY · {TableHud.KindNames[card.frontSupply].ToUpperInvariant()} FRONT";
                name = card.FrontName.ToUpperInvariant();
                body = "Only the back counts at Sundown. A Supply front can hide Trash, a Night card, or even the Bunker Key.";
            }
            string back = knowBack ? "Back: " + BackEffect(card) : "Back: hidden. Counts at Sundown.";
            return (eyebrow, name, body, back);
        }

        private static string MorningEffect(MorningActionType action) => action switch
        {
            MorningActionType.SwapDeck => "Swap your whole hand with another player's.",
            MorningActionType.ReverseTurn => "Turn order flips direction.",
            MorningActionType.SkipNextPlayer => "The next player loses their Day action.",
            MorningActionType.EveryonePlusOne => "Everyone draws a card, starting with you.",
            _ => "Every hand passes to the next player in turn order.",
        };

        private static string BackEffect(CardData card) => card.back switch
        {
            BackType.Supply => $"real {TableHud.KindNames[card.backSupply]}. Counts toward your 3 kinds.",
            BackType.BunkerKey => "the Bunker Key. Hold it at Sundown and a seat is yours.",
            BackType.NightAction => card.nightAction switch
            {
                NightActionType.Flashlight => "Flashlight. At Night, see every back in one hand (yours too). One use.",
                NightActionType.TargetedNightSkip => "Night Skip. At Night, the player you pick loses their next Night turn.",
                _ => "Day Skip. At Night, the player you pick loses their next Day turn.",
            },
            _ => "Trash. Worth nothing at Sundown.",
        };
    }
}
