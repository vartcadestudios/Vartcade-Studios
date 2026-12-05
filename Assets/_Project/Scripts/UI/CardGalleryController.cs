using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TDTS.Data;

namespace TDTS.UI
{
    /// <summary>
    /// The whole deck, sorted so it reads at a glance (design feedback, Nov 26: "the layout looks messy").
    /// One card per type with a count badge and a little stack behind it, in labelled rows:
    /// Fronts: Morning actions, then the four Supply kinds. Backs: real Supply, Trash, then Night actions and
    /// the Key. Switching sides (or a new shuffle) deals the cards in again. Hover a card to lift it.
    /// Builds its own UI at runtime: drop it on an empty GameObject and press Play.
    /// </summary>
    public class CardGalleryController : MonoBehaviour
    {
        [SerializeField] private DeckRecipe deckRecipe = new DeckRecipe();
        [SerializeField] private CardSpread cardSpread = new CardSpread();

        private static readonly Color PageColor = new Color32(0x15, 0x17, 0x1C, 255);

        private RectTransform board, rows;
        private TextMeshProUGUI summary;
        private List<CardData> deck = new List<CardData>();
        private bool backs;

        private void Start()
        {
            SundownArt.EnsureCameraAndEventSystem();
            Transform canvas = BuildCanvas();
            board = Board.Create(canvas, PageColor, "GalleryBoard");
            Sprite room = ArtKit.Get("RoomV3/room_night");
            if (room != null) ArtKit.Full(board, "Backdrop", room, new Color(0.55f, 0.55f, 0.6f, 1f));
            Board.Rect(board, "Shade", 0f, 0f, 1280f, 720f).gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
            BuildHeader();
            rows = Board.Rect(board, "Rows", 0f, 0f, 1280f, 720f);
            Deal();
        }

        /// <summary>A fresh deck (new random front/back pairing), shown again.</summary>
        private void Deal()
        {
            var removed = new List<CardData>();
            deck = cardSpread.use
                ? cardSpread.Build(deckRecipe.morningFronts, new System.Random(), removed)
                : DeckBuilder.BuildDrawPile(deckRecipe, new System.Random(), removed);
            summary.text =
                $"{deck.Count} cards.  Fronts: {deck.Count(c => c.front == FrontType.Supply)} Supply, {deck.Count(c => c.HasMorningFront)} Morning.  " +
                $"Backs: {deck.Count(c => c.IsRealSupply)} Supply, {deck.Count(c => c.back == BackType.Trash)} Trash, " +
                $"{deck.Count(c => c.HasNightBack)} Night, {deck.Count(c => c.IsKey)} Key.";
            Show();
        }

        private void Show()
        {
            for (int i = rows.childCount - 1; i >= 0; i--) Destroy(rows.GetChild(i).gameObject);
            var sections = backs
                ? new[]
                {
                    ("REAL SUPPLY", deck.Where(c => c.back == BackType.Supply)),
                    ("TRASH", deck.Where(c => c.back == BackType.Trash)),
                    ("NIGHT ACTIONS AND THE KEY", deck.Where(c => c.back == BackType.NightAction || c.IsKey)),
                }
                : new[]
                {
                    ("MORNING ACTIONS", deck.Where(c => c.HasMorningFront)),
                    ("SUPPLY", deck.Where(c => c.front == FrontType.Supply)),
                };

            // Cards shrink a little when there are three rows, so everything fits on one screen
            float h = Mathf.Min(147f, 606f / sections.Length - 72f), w = h * 0.709f;
            float top = 104f;
            int dealt = 0;
            // Headings and names live on their own layer above the cards, so a hovered (lifted,
            // enlarged) card never covers text
            RectTransform cardLayer = Board.Rect(rows, "Cards", 0f, 0f, 1280f, 720f);
            RectTransform labels = Board.Rect(rows, "Labels", 0f, 0f, 1280f, 720f);
            foreach (var (title, cards) in sections)
            {
                // One card per type, with how many there are
                var types = cards.GroupBy(c => backs ? BackKey(c) : FrontKey(c)).OrderBy(g => g.Key).ToList();
                Board.Text(labels, "Section", title, 60f, top, 600f, 18f, 16f, UITheme.Gold, BoardFont.Title, letterSpacing: 2f);
                Board.Rect(labels, "Rule", 60f, top + 22f, 1160f, 1.5f).gameObject.AddComponent<Image>().color = UITheme.WithAlpha(UITheme.Gold, 0.35f);
                float step = w + 34f;
                float left = 640f - (types.Count * step - 34f) / 2f;
                for (int i = 0; i < types.Count; i++)
                {
                    CardData sample = types[i].First();
                    int count = types[i].Count();
                    RectTransform slot = Board.Rect(cardLayer, "Type", left + i * step, top + 32f, w, h);
                    // A little stack behind when there's more than one
                    for (int k = Mathf.Min(2, count - 1); k >= 1; k--)
                    {
                        RectTransform under = Board.Rect(slot, "Under", k * 4f, k * 3f, w, h);
                        CardFace.Draw(under, sample, w, h, false, backs);
                        under.localEulerAngles = new Vector3(0f, 0f, -k * 2.5f);
                        under.gameObject.AddComponent<CanvasGroup>().alpha = 0.7f;
                    }
                    RectTransform face = Board.Rect(slot, "Face", 0f, 0f, w, h);
                    CardFace.Draw(face, sample, w, h, false, backs);
                    RectTransform badge = Board.Ellipse(slot, "Count", w - 22f, -10f, 32f, 32f, UITheme.Gold, UITheme.Charcoal, 2f);
                    Board.Text(badge, "N", $"×{count}", 0f, 0f, 32f, 32f, 13f, UITheme.Charcoal, BoardFont.Title, align: TextAlignmentOptions.Center);
                    Board.Text(labels, "Name", backs ? sample.BackName : sample.FrontName, left + i * step - 10f, top + 36f + h, w + 20f, 16f, 12f,
                        UITheme.Cream, bold: true, align: TextAlignmentOptions.Top);

                    Image hit = slot.gameObject.AddComponent<Image>();
                    hit.color = new Color(0f, 0f, 0f, 0f);
                    HoverGlow.Add(slot.gameObject, 1.12f, 12f);
                    Motion.DropIn(slot, 0.45f, dealt++ * 0.035f, 60f); // dealt in one after another
                }
                top += 32f + h + 40f;
            }
            labels.SetAsLastSibling();
        }

        private static string FrontKey(CardData c) =>
            c.HasMorningFront ? "0" + (int)c.morningAction : "1" + (int)c.frontSupply;

        private static string BackKey(CardData c) => c.back switch
        {
            BackType.Supply => "0" + (int)c.backSupply,
            BackType.Trash => "1" + CardArt.Back(c)?.name, // group by the art shown, so each tile matches its count
            BackType.BunkerKey => "3" + (int)c.frontSupply,
            _ => "2" + (int)c.nightAction,
        };

        // ---------- UI construction ----------

        private void BuildHeader()
        {
            Board.Text(board, "Title", "CARD GALLERY", 60f, 26f, 500f, 44f, 40f, UITheme.Cream, BoardFont.Title, letterSpacing: 2f, shadow: new Vector2(3f, 3f));
            summary = Board.Text(board, "Summary", "", 62f, 72f, 760f, 16f, 13f, new Color32(0xB8, 0xBC, 0xC4, 255));

            RectTransform buttons = Board.Rect(board, "Buttons", 760f, 28f, 460f, 40f);
            var row = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;
            SundownArt.MakeButton(buttons, "Fronts", UITheme.Gold, () => { backs = false; Show(); }, 20);
            SundownArt.MakeButton(buttons, "Backs", UITheme.Teal, () => { backs = true; Show(); }, 20);
            SundownArt.MakeButton(buttons, "Shuffle", UITheme.Brick, Deal, 20);
            SundownArt.MakeButton(buttons, "Menu", UITheme.Charcoal, () => UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu"), 20);
        }

        private Transform BuildCanvas()
        {
            var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return go.transform;
        }
    }
}
