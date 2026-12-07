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
    /// Wireframe boards 03 / 04 / 05: the game table as a room in the bunker, built to the boards' exact
    /// numbers (html/03_Table_Day.html) on a 1280 x 720 board scaled to 1920 x 1080:
    /// - 03-1 Wall with plank lines, the window (its sky darkens a step each Day; moon at Night), the
    ///   supply shelf, and the hanging lamp with its pool of light.
    /// - 03-2 Opponents seated behind the far edge of the table at scale 1.15, the table (a trapezoid)
    ///   covering their lower bodies, its dark edge, and the dashed oval in the middle.
    /// - 03-3 Each opponent's "Name · N cards" tag and their cards lying face-up on the table.
    /// - 03-4 The draw pile (three stacked backs) and the Rondo dial with their labels.
    /// - 04-1 At Night the lamp goes out and the room turns teal; 05-2 the active seat gets a spotlight.
    /// It also places the scene's table pieces where the board has them. BoardController adds it first.
    /// </summary>
    public class TableRoom : MonoBehaviour
    {
        public static TableRoom Current { get; private set; }

        // Seats by "seats after you" (1 = left, 2 = across, 3 = right): board puppet box left/top, big body or thin
        // Seated around the table (design feedback, Nov 25): one on each side, the big one at the head under the lamp
        private static readonly (float left, float top, bool big)[] SeatBox = { (0, 0, false), (123f, 341f, false), (578f, 168f, true), (1063f, 341f, false) };
        // Their "Name · N cards" tags
        // Each player's cards lie on the table right in front of them
        public static readonly Vector2[] TagAt = { Vector2.zero, new Vector2(238f, 432f), new Vector2(599f, 340f), new Vector2(988f, 432f) };

        private IGameView view;
        private RectTransform board, seats, seatsFront, spotlight, lampGlow;
        private RawImage windowSky;
        private RectTransform windowSun;
        private Image windowMoon, nightTint, fill;
        private Image[] bulb;
        private RawImage tableEdge, tableFill, nightVignette, moonlight;
        private RectTransform waitVignette;
        private bool paintedNight;
        private TextMeshProUGUI pileLabel;
        private int skyDay = -1;
        private bool skyNight;
        private float night;

        private static readonly Color Dark = Board.Hex("#120E0C");
        private static readonly Color LampColor = Board.Hex("#F2B45A");

        public RectTransform BoardRect => board;

        // ---------- The design team's painted v3 room (Resources/RoomV3) ----------

        /// <summary>The v3 painted room is in the project; otherwise the code-drawn room is used.</summary>
        public static bool ArtRoom => ArtKit.Has("RoomV3/room_day1");

        // Art guide v3: seats across the back at x 520 / 960 / 1400 of 1920, puppets 400 tall, feet behind the
        // table edge (y 650). In board px (1280 x 720): x 347 / 640 / 933, edge 433.
        private static readonly float[] ArtSeatX = { 0f, 520f, 960f, 1400f };
        private const float ArtTableEdge = 650f, ArtPuppetHeight = 400f;
        // Their cards lie at the table's far edge in front of them; the name tag sits on their chest (art guide p.6)
        private static readonly Vector2[] ArtTagAt = { Vector2.zero, new Vector2(263f, 417f), new Vector2(556f, 417f), new Vector2(849f, 417f) }; // rows centred under each seat
        private static Vector2 Tag(int seat) => ArtRoom ? ArtTagAt[seat] : TagAt[seat];
        /// <summary>Where the Rondo wheel sits (board px): on the wall panel, or on the table's right in the painted room.</summary>
        // Design feedback (Nov 26): in the painted room it replaces the portrait in the frame on the right wall
        public static Vector2 RondoPlace => ArtRoom ? new Vector2(1008f, 98f) : RondoSpot;
        public static float RondoPlaceSize => ArtRoom ? 154f : RondoSize;
        private static readonly Color LampLight = new Color32(0xFF, 0xD5, 0x8A, 255);

        // ---------- Where opponents sit (up to 5) ----------

        /// <summary>
        /// A place at the table as the lobby's waiting room shows it (6-player Option B): up to 3 along the back,
        /// with 4 or 5 the first and last move to the table's ends. In a game the back row spreads out instead
        /// (GameSeatX), because the END TURN column and the Rondo frame sit where the end seats would be.
        /// </summary>
        public enum Spot { BackLeft, BackMid, BackRight, LeftEnd, RightEnd }

        /// <summary>Six players at most, so five opponents.</summary>
        public const int MaxOpponents = 5;

        /// <summary>The spot for the opponent this many seats after you, going round to your left.</summary>
        public static Spot SpotFor(int seatsAfterYou, int opponents)
        {
            int s = Mathf.Clamp(seatsAfterYou, 1, MaxOpponents);
            if (opponents <= 3) return s == 1 ? Spot.BackLeft : s == 2 ? Spot.BackMid : Spot.BackRight;
            if (opponents == 4) return s == 1 ? Spot.LeftEnd : s == 2 ? Spot.BackLeft : s == 3 ? Spot.BackRight : Spot.RightEnd;
            return s == 1 ? Spot.LeftEnd : s == 2 ? Spot.BackLeft : s == 3 ? Spot.BackMid : s == 4 ? Spot.BackRight : Spot.RightEnd;
        }

        /// <summary>Opponents in the current game (3 before a game is known).</summary>
        public static int Opponents => GameView.Current?.Players == null ? 3 : Mathf.Clamp(GameView.Current.Players.Count - 1, 1, MaxOpponents);

        private static bool IsEnd(Spot s) => s == Spot.LeftEnd || s == Spot.RightEnd;

        /// <summary>
        /// Where a seat's cut-out stands in the lobby's waiting room, in 1920 x 1080 reference pixels: centre x,
        /// feet y (from the top), height, and whether it faces right.
        /// </summary>
        public static void SpotPose(Spot spot, out float x, out float feet, out float height, out bool faceRight)
        {
            switch (spot)
            {
                case Spot.BackLeft: x = ArtSeatX[1]; break;
                case Spot.BackMid: x = ArtSeatX[2]; break;
                case Spot.BackRight: x = ArtSeatX[3]; break;
                case Spot.LeftEnd: x = 290f; break;
                default: x = 1630f; break;
            }
            feet = IsEnd(spot) ? 900f : ArtTableEdge + 70f;
            height = IsEnd(spot) ? 430f : ArtPuppetHeight;
            faceRight = spot == Spot.BackLeft || spot == Spot.LeftEnd;
        }

        // In a game with 4 or 5 opponents everyone sits along the back, a little smaller, clear of the END TURN
        // column (board x 1086+) and the Rondo frame on the right wall (board 1008-1162, down to y 252)
        private static readonly float[] Row4 = { 0f, 330f, 720f, 1110f, 1500f };
        private static readonly float[] Row5 = { 0f, 270f, 570f, 870f, 1170f, 1470f };

        /// <summary>Centre x (1920 px) of the opponent this many seats after you, for this many opponents.</summary>
        public static float GameSeatX(int seatsAfterYou, int opponents)
        {
            int s = Mathf.Clamp(seatsAfterYou, 1, Mathf.Clamp(opponents, 3, MaxOpponents));
            return opponents >= 5 ? Row5[s] : opponents == 4 ? Row4[s] : ArtSeatX[Mathf.Min(s, 3)];
        }

        private static float GamePuppetHeight(int opponents) => opponents >= 4 ? 340f : ArtPuppetHeight;

        private Image baseNow, baseNext, artTable, artTableNight, artLamp, artLampNight;
        private RectTransform fan, spider, artLight;
        private bool lampSwingRight;
        private TextMeshProUGUI calendarDays, clockDays;
        private string baseShown = "";
        private float baseFade = 1f;

        /// <summary>Centre-placed rect in the 1920 x 1080 art frame (used by RoomDetails).</summary>
        public static RectTransform Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(x / 1920f, 1f - y / 1080f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        /// <summary>Where the Rondo wheel hangs on the wall (top-left, board px) and how big it is.</summary>
        // Its panel mirrors the window across the lamp: 166 x 176 from (247, 70)
        public static readonly Vector2 RondoSpot = new Vector2(270f, 86f);
        public const float RondoSize = 120f;

        private void Awake()
        {
            Current = this;
            Canvas canvas = TDTS.UI.SundownArt.MainCanvas();
            if (canvas == null) { enabled = false; return; }
            Transform root = canvas.rootCanvas.transform;
            AndroidCanvasFit.Apply(root.GetComponent<CanvasScaler>());
            BuildRoom(root);
            // The painted room has its own props drawn in; the code room gets the clickable ones
            if (ArtRoom) gameObject.AddComponent<RoomProps>().BuildArt(board); // hot spots over the painted props
            else gameObject.AddComponent<RoomProps>().Build(board); // the story in the room: radio, map, notes to find
            gameObject.AddComponent<RoomLife>().Build(board);  // the lamp sways, dust drifts, birds fly past
            gameObject.AddComponent<RondoOverlay>(); // board 07: the Rondo spin and result
            gameObject.AddComponent<TableInput>();   // drag, trade picker, focus view, Night pause
            QuickChat.Ensure();                      // Tab opens the quick-chat wheel from the start
            LayOutTable(root);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Start() => view = GameView.Current;

        // ---------- The room ----------

        private void BuildRoom(Transform canvas)
        {
            board = Board.Create(canvas, Board.Hex("#241C1A"), "TableBoard");
            Transform fillT = board.parent.Find("TableBoardFill");
            fillT.SetAsFirstSibling();
            fill = fillT.GetComponent<Image>();
            board.SetSiblingIndex(1);
            if (ArtRoom)
            {
                BuildArtRoom();
                return;
            }

            // Wall planks: repeating-linear-gradient(90deg, rgba(255,255,255,.025) 0 80px, rgba(0,0,0,.08) 80px 82px), top 330
            for (float x = 80f; x < 1280f; x += 82f)
                Plain(board, "Plank", x, 0f, 2f, 330f, new Color(0f, 0f, 0f, 0.08f));

            BuildWindow();

            // Shelf 120,60 150x190 (+3 border), two boards, three supplies
            // A low shelf under the calendar holds the small things (RoomProps puts them on it)
            Board.Box(board, "Shelf", 40f, 200f, 150f, 124f, Board.Hex("#2E2420"), 4f, Dark, 3f);
            Plain(board, "Board", 47f, 250f, 136f, 5f, Dark);

            // Lamp: pool of light 490,40 300x300, cord 638,0 3x70, shade 610,68 60x26 (+3 border), bulb 630,90 20x16
            lampGlow = Board.Rect(board, "LampGlow", 490f, 40f, 300f, 300f);
            var glow = lampGlow.gameObject.AddComponent<RawImage>();
            glow.texture = PoolTexture();
            glow.color = UITheme.WithAlpha(LampColor, 0.30f);
            glow.raycastTarget = false;

            seats = Board.Rect(board, "Seats", 0f, 0f, 1280f, 720f);
            seatsFront = Board.Rect(board, "SeatedPlayers", 0f, 0f, 1280f, 720f);
            spotlight = Board.Rect(board, "Spotlight", 0f, 0f, 300f, 420f);
            var spot = spotlight.gameObject.AddComponent<RawImage>();
            spot.texture = PoolTexture();
            spot.color = new Color(1f, 0.85f, 0.55f, 0f);
            spot.raycastTarget = false;

            // An oval table (design feedback, Nov 25): the players at the ends sit behind its rounded ends,
            // which hide their lower half, like the one at the head. 1120 x 430 from (80, 330), 10 px rim.
            tableEdge = Board.Rect(board, "TableRim", 80f, 330f, 1120f, 430f).gameObject.AddComponent<RawImage>();
            tableEdge.texture = Board.Polygon(EllipsePoints(0.5f, 0.5f), Color.white, 1120, 430);
            tableEdge.raycastTarget = false;
            tableFill = Board.Rect(board, "Table", 90f, 340f, 1100f, 410f).gameObject.AddComponent<RawImage>();
            tableFill.texture = Board.Polygon(EllipsePoints(0.5f, 0.5f), Color.white, 1100, 410);
            tableFill.raycastTarget = false;
            DashedOval(board, 430f, 420f, 420f, 170f, new Color(244f / 255f, 233f / 255f, 216f / 255f, 0.18f));

            // Lamp in front of the wall and the table
            Plain(board, "Cord", 638f, 0f, 3f, 70f, Dark);
            Board.Box(board, "Shade", 610f, 68f, 66f, 32f, Board.Hex("#2D3A3E"), 30f, Dark, 3f, 4f);
            bulb = Board.Box(board, "Bulb", 630f, 90f, 20f, 16f, Board.Hex("#FFD27A"), 0f, radiusBottom: 10f).GetComponentsInChildren<Image>();

            // 03-4: draw pile at 520,400 (backs at 0,0 / 4,-4 / 8,-8) and its label; the Rondo label
            for (int i = 0; i < 3; i++)
            {
                RectTransform back = Board.Rect(board, "PileCard", 603f + 4f * i, 448f - 4f * i, 74f, 104f);
                CardFace.DrawBack(back, null, 74f, 104f);
                back.pivot = new Vector2(0.5f, 0.5f);
                back.anchoredPosition += new Vector2(37f * Board.S, -52f * Board.S);
                back.localEulerAngles = new Vector3(0f, 0f, (i - 1) * 3f); // a slightly messy stack
            }
            pileLabel = Board.Text(board, "PileLabel", "Draw pile", 575f, 556f, 130f, 14f, 12f, UITheme.Cream, bold: true, align: TextAlignmentOptions.Top);
            // The Rondo has its own panel on the wall (RoomProps), not a spot on the table

            // 04-1: rgba(20,50,60,.45) over everything, a vignette (ellipse at 50% 85%, clear to 30%, .55 at the
            // edge) and moonlight on the middle seat (560,215 220x200, rgba(215,235,240,.28))
            nightTint = Plain(board, "NightTint", 0f, 0f, 1280f, 720f, new Color(20f / 255f, 50f / 255f, 60f / 255f, 0f));
            nightVignette = Board.Rect(board, "NightVignette", 640f - 905f, 612f - 865f, 1810f, 1730f).gameObject.AddComponent<RawImage>();
            nightVignette.texture = VignetteTexture(0.3f);
            nightVignette.color = new Color(0f, 0f, 0f, 0f);
            nightVignette.raycastTarget = false;
            moonlight = Board.Rect(board, "Moonlight", 560f, 215f, 220f, 200f).gameObject.AddComponent<RawImage>();
            moonlight.texture = PoolTexture();
            moonlight.color = new Color(215f / 255f, 235f / 255f, 240f / 255f, 0f);
            moonlight.raycastTarget = false;

            // 05-2: radial-gradient(ellipse 260px 300px at the active seat, clear to rgba(0,0,0,.62)), with the
            // rest of the room at .62
            waitVignette = Board.Rect(board, "WaitVignette", 0f, 0f, 1280f, 720f);
            var waitGroup = waitVignette.gameObject.AddComponent<CanvasGroup>();
            waitGroup.alpha = 0f;
            waitGroup.blocksRaycasts = false;
            var hole = Board.Rect(waitVignette, "Hole", 0f, 0f, 520f, 600f).gameObject.AddComponent<RawImage>();
            hole.texture = VignetteTexture(0f);
            hole.color = new Color(0f, 0f, 0f, 0.3f); // design feedback (Nov 26): less fading
            hole.raycastTarget = false;
            for (int i = 0; i < 4; i++) Plain(waitVignette, "Side", 0f, 0f, 1f, 1f, new Color(0f, 0f, 0f, 0.3f));
        }

        /// <summary>
        /// The v3 room (art guide pages 6-10): one painted backdrop per stage (Day 1-3 stocked, 4-7 thinning,
        /// 8+ near Sundown, Night, and one per Rondo result) that cross-fade, with the moving bits as their own
        /// sprites: the table, the lamp (swings), the fan blades (spin) and the spider (bobs on its thread).
        /// The calendar and the red clock painted on the wall show the real days left.
        /// </summary>
        private void BuildArtRoom()
        {
            baseNow = ArtKit.Full(board, "Backdrop", ArtKit.Get("RoomV3/room_day1"));
            baseNext = ArtKit.Full(board, "BackdropNext", null, new Color(1f, 1f, 1f, 0f));
            baseShown = "day1";

            calendarDays = SundownFonts.UseTitle(NewText("CalendarDays", board, 66, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero));
            Place(calendarDays.rectTransform, 728f, 300f, 120f, 84f);
            calendarDays.color = new Color32(0x5A, 0x24, 0x20, 255);
            clockDays = SundownFonts.UseTitle(NewText("ClockDays", board, 34, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero));
            Place(clockDays.rectTransform, 1232f, 408f, 60f, 40f);
            clockDays.color = new Color32(0xFF, 0x4A, 0x3A, 255);

            fan = ArtKit.Box(board, "FanBlades", ArtKit.Get("RoomV3/room_fan"), RoomArtLayout.Fan, new Vector2(1800f, 454f)).rectTransform;
            spider = ArtKit.Box(board, "Spider", ArtKit.Get("RoomV3/room_spider"), RoomArtLayout.Spider).rectTransform;

            // The lamp's pool lights the wall behind the players
            artLight = NewRect("LampLight", board, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            artLight.pivot = new Vector2(0.5f, 1f);
            artLight.sizeDelta = new Vector2(900f, 620f);
            artLight.anchoredPosition = new Vector2(0f, -250f);
            var light = artLight.gameObject.AddComponent<RawImage>();
            light.texture = PoolTexture();
            light.color = UITheme.WithAlpha(LampLight, 0.12f);
            light.raycastTarget = false;

            seats = Board.Rect(board, "Seats", 0f, 0f, 1280f, 720f);
            seatsFront = Board.Rect(board, "SeatedPlayers", 0f, 0f, 1280f, 720f);
            spotlight = Board.Rect(board, "Spotlight", 0f, 0f, 300f, 420f);
            var spot = spotlight.gameObject.AddComponent<RawImage>();
            spot.texture = PoolTexture();
            spot.color = new Color(1f, 0.85f, 0.55f, 0f);
            spot.raycastTarget = false;

            artTable = ArtKit.Box(board, "Table", ArtKit.Get("RoomV3/room_table"), RoomArtLayout.Table);
            artTableNight = ArtKit.Box(board, "TableNight", ArtKit.Get("RoomV3/room_table_night"), RoomArtLayout.TableNight);
            artTableNight.color = new Color(1f, 1f, 1f, 0f);
            PlaceMat(board);

            var hook = new Vector2(960f, 96f);
            artLamp = ArtKit.Box(board, "Lamp", ArtKit.Get("RoomV3/room_lamp"), RoomArtLayout.Lamp, hook);
            artLampNight = ArtKit.Box(board, "LampNight", ArtKit.Get("RoomV3/room_lamp_night"), RoomArtLayout.LampNight, hook);
            artLampNight.color = new Color(1f, 1f, 1f, 0f);

            // The draw pile, on the left of the table (art guide p.6); the Rondo wheel sits on the right
            for (int i = 0; i < 3; i++)
            {
                RectTransform back = Board.Rect(board, "PileCard", 455f + 4f * i, 450f - 4f * i, 74f, 104f); // between the left and middle rows
                CardFace.DrawBack(back, null, 74f, 104f);
                back.pivot = new Vector2(0.5f, 0.5f);
                back.anchoredPosition += new Vector2(37f * Board.S, -52f * Board.S);
                back.localEulerAngles = new Vector3(0f, 0f, (i - 1) * 3f);
            }
            pileLabel = Board.Text(board, "PileLabel", "Draw pile", 444f, 562f, 100f, 14f, 12f, UITheme.Cream, bold: true, align: TextAlignmentOptions.Top);

            ScreenOverlays.Create(board, true); // OV10 warm, OV7 paper, OV3 dusk, OV8 night (under the HUD)
            nightTint = Plain(board, "NightTint", 0f, 0f, 1280f, 720f, new Color32(0x0A, 0x22, 0x2B, 0));

            waitVignette = Board.Rect(board, "WaitVignette", 0f, 0f, 1280f, 720f);
            var waitGroup = waitVignette.gameObject.AddComponent<CanvasGroup>();
            waitGroup.alpha = 0f;
            waitGroup.blocksRaycasts = false;
            var hole = Board.Rect(waitVignette, "Hole", 0f, 0f, 520f, 600f).gameObject.AddComponent<RawImage>();
            hole.texture = VignetteTexture(0f);
            hole.color = new Color(0f, 0f, 0f, 0.22f);
            hole.raycastTarget = false;
            for (int i = 0; i < 4; i++) Plain(waitVignette, "Side", 0f, 0f, 1f, 1f, new Color(0f, 0f, 0f, 0.22f));
        }

        /// <summary>Which painted backdrop fits now: Night, today's Rondo result, or the shelf stage for the days left.</summary>
        private static string BackdropFor(IGameView v)
        {
            if (v.EyesClosed) return "night";
            if (v.TodaysRondo.HasValue)
            {
                switch (v.TodaysRondo.Value)
                {
                    case RondoResult.Purge: return "purge";
                    case RondoResult.TradingOnly: return "trading_only";
                    case RondoResult.HungerDisaster: return "hunger";
                    case RondoResult.Tornado: return "tornado";
                    case RondoResult.DoomsdayClock: return "doomsday";
                    case RondoResult.Blackout: return "blackout";
                    case RondoResult.Outbreak: return "outbreak";
                    case RondoResult.PeacefulDay: return "peaceful";
                }
            }
            int left = v.SundownDay - v.CurrentDay + 1;
            return left > 7 ? "day1" : left > 3 ? "day5" : "day9";
        }

        private void UpdateArtRoom()
        {
            bool still = GameSettings.ReduceMotion;
            night = Mathf.MoveTowards(night, view.EyesClosed ? 1f : 0f, Time.deltaTime / 1.2f);

            // Cross-fade to a new backdrop
            string want = BackdropFor(view);
            if (want != baseShown && baseFade >= 1f)
            {
                Sprite next = ArtKit.Get("RoomV3/room_" + want);
                if (next != null)
                {
                    baseNext.sprite = next;
                    baseFade = 0f;
                    baseShown = want;
                }
            }
            if (baseFade < 1f)
            {
                baseFade = still ? 1f : Mathf.MoveTowards(baseFade, 1f, Time.deltaTime / 1.2f);
                baseNext.color = new Color(1f, 1f, 1f, baseFade);
                if (baseFade >= 1f)
                {
                    baseNow.sprite = baseNext.sprite;
                    baseNext.color = new Color(1f, 1f, 1f, 0f);
                }
            }

            int left = Mathf.Max(0, view.SundownDay - view.CurrentDay + 1);
            calendarDays.text = left.ToString();
            clockDays.text = left.ToString("00");

            // A01/A02: the lamp swings slowly and flickers now and then
            float swing = still ? 0f : Mathf.Sin(Time.time * 0.8f) * 1.6f;
            // Now and then the lamp's chain creaks at the end of a swing
            bool swingingRight = Mathf.Cos(Time.time * 0.8f) > 0f;
            if (!still && swingingRight != lampSwingRight && Random.value < 0.3f) TDTS.Audio.Sfx.Play("lamp_creak", 0.35f, 0.1f);
            lampSwingRight = swingingRight;
            float flicker = still ? 1f : (Mathf.PerlinNoise(Time.time * 2.2f, 0.4f) > 0.86f ? 0.55f : 1f);
            artLamp.rectTransform.localEulerAngles = artLampNight.rectTransform.localEulerAngles = new Vector3(0f, 0f, swing);
            artLamp.color = new Color(flicker, flicker, flicker, 1f - night);
            artLampNight.color = new Color(1f, 1f, 1f, night);
            artLight.localEulerAngles = new Vector3(0f, 0f, swing);
            artLight.GetComponent<RawImage>().color = UITheme.WithAlpha(LampLight, 0.12f * (1f - night) * flicker);
            artTable.color = new Color(1f, 1f, 1f, 1f - night);
            artTableNight.color = new Color(1f, 1f, 1f, night);
            if (!still) fan.localEulerAngles = new Vector3(0f, 0f, fan.localEulerAngles.z - 420f * Time.deltaTime);
            spider.anchoredPosition = new Vector2(0f, still ? 0f : -Mathf.Abs(Mathf.Sin(Time.time * 0.35f)) * 22f);
            // The painted Night backdrop is already dark, so only a touch of tint
            nightTint.color = new Color(nightTint.color.r, nightTint.color.g, nightTint.color.b, 0.12f * night);
        }

        private string pileTopShown = "";

        /// <summary>
        /// Design feedback (Nov 26): the top of the draw pile shows the next Day's card (the design team's
        /// Day cards) instead of a plain back; on the last Day it's the face-down back again.
        /// </summary>
        private void UpdatePileTop()
        {
            int next = view.CurrentDay + 1;
            string key = next <= view.SundownDay ? next.ToString() : "back";
            if (key == pileTopShown) return;
            pileTopShown = key;
            RectTransform top = null;
            foreach (Transform t in board) if (t.name == "PileCard") top = (RectTransform)t;
            if (top == null) return;
            Sprite day = next <= view.SundownDay ? CardArt.Phase(next, false) : null;
            if (day != null) CardFace.DrawPicture(top, day, 74f, 104f);
            else
            {
                for (int i = top.childCount - 1; i >= 0; i--) Destroy(top.GetChild(i).gameObject);
                CardFace.DrawBack(top, null, 74f, 104f);
            }
        }

        /// <summary>An ellipse filling its box, as polygon points (0..1, top down).</summary>
        private static Vector2[] EllipsePoints(float rx, float ry)
        {
            var points = new Vector2[96];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.PI * 2f / points.Length;
                points[i] = new Vector2(0.5f + Mathf.Cos(a) * rx, 0.5f + Mathf.Sin(a) * ry);
            }
            return points;
        }

        /// <summary>Clear in the middle, black at the ellipse's edge and beyond (alpha set by the image colour).</summary>
        private static Texture2D VignetteTexture(float inner)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((d - inner) / (1f - inner))));
            }
            tex.Apply();
            return tex;
        }

        /// <summary>Moves the 05-2 spotlight hole to (cx, cy) on the board and fills the rest around it.</summary>
        private void PlaceWaitVignette(float cx, float cy)
        {
            Board.At((RectTransform)waitVignette.Find("Hole"), cx - 260f, cy - 300f, 520f, 600f);
            float l = cx - 260f, r = cx + 260f, t = cy - 300f, b = cy + 300f;
            int i = 0;
            foreach (Transform side in waitVignette)
            {
                if (side.name != "Side") continue;
                var rect = (RectTransform)side;
                switch (i++)
                {
                    case 0: Board.At(rect, -10f, -10f, l + 10f, 740f); break;            // left
                    case 1: Board.At(rect, r, -10f, 1290f - r, 740f); break;              // right
                    case 2: Board.At(rect, l, -10f, r - l, Mathf.Max(0f, t + 10f)); break; // above
                    default: Board.At(rect, l, b, r - l, Mathf.Max(0f, 730f - b)); break; // below
                }
            }
        }

        private void BuildWindow()
        {
            // 820,70 240x150, border 8 #3A2C24, radius 4
            RectTransform frame = Board.Box(board, "Window", 820f, 70f, 256f, 166f, Board.Hex("#3B2A4A"), 4f, Board.Hex("#3A2C24"), 8f);
            var glass = Board.Rect(frame, "Glass", 8f, 8f, 240f, 150f);
            glass.gameObject.AddComponent<RectMask2D>();
            windowSky = Board.Rect(glass, "Sky", 0f, 0f, 240f, 150f).gameObject.AddComponent<RawImage>();
            windowSky.raycastTarget = false;
            var sunGlow = Board.Glow(glass, "SunGlow", 90f, 62f, 54f, 54f, 30f, 0f, UITheme.WithAlpha(UITheme.Sun, 0.8f));
            windowSun = Board.Ellipse(glass, "Sun", 90f, 62f, 54f, 54f, UITheme.Sun);
            sunGlow.transform.SetParent(windowSun, true);
            windowMoon = Board.Ellipse(glass, "Moon", 50f, 26f, 34f, 34f, UITheme.Cream).GetComponent<Image>();
            var hills = Board.Rect(glass, "Hills", 0f, 116f, 240f, 34f).gameObject.AddComponent<RawImage>();
            hills.texture = Board.Polygon(new[] { new Vector2(0f, .6f), new Vector2(.12f, .4f), new Vector2(.22f, .55f), new Vector2(.35f, .2f), new Vector2(.46f, .5f),
                new Vector2(.6f, .35f), new Vector2(.72f, .6f), new Vector2(.85f, .3f), new Vector2(1f, .5f), new Vector2(1f, 1f), new Vector2(0f, 1f) }, Dark, 480, 68);
            hills.raycastTarget = false;
            Plain(glass, "Bar", 116f, 0f, 8f, 150f, Board.Hex("#3A2C24"));
        }

        /// <summary>border-radius: 50% with border: 3px dashed, as short dashes along the ellipse.</summary>
        private static void DashedOval(Transform parent, float left, float top, float w, float h, Color color)
        {
            var oval = Board.Rect(parent, "Oval", left, top, w, h);
            const int dashes = 46;
            for (int i = 0; i < dashes; i++)
            {
                float a = i * Mathf.PI * 2f / dashes;
                Vector2 p = new Vector2(Mathf.Cos(a) * (w - 3f) / 2f, Mathf.Sin(a) * (h - 3f) / 2f);
                Vector2 tangent = new Vector2(-Mathf.Sin(a) * w, Mathf.Cos(a) * h).normalized;
                var dash = NewRect("Dash", oval, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                dash.sizeDelta = new Vector2(9f * Board.S, 3f * Board.S);
                dash.anchoredPosition = p * Board.S;
                dash.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg);
                Image image = dash.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }
        }

        private static Image Plain(Transform parent, string name, float left, float top, float w, float h, Color color)
        {
            Image image = Board.Rect(parent, name, left, top, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // ---------- Seats ----------

        /// <summary>Seats a puppet for the opponent this many seats after you, at the board's spot and scale 1.15.</summary>
        public Puppet SeatPuppet(int seatsAfterYou, int seatNumber) => SeatPuppet(seatsAfterYou, seatNumber, -1, null);

        /// <summary>
        /// As above, as their chosen character (PlayerLook, 0-5; -1 = the seat's) dressed in their shop look
        /// (null = the default top). With 4 or 5 opponents everyone sits along the back (GameSeatX).
        /// </summary>
        public Puppet SeatPuppet(int seatsAfterYou, int seatNumber, int look, Wardrobe.Look wear)
        {
            int opponents = Opponents;
            if (ArtRoom || opponents > 3)
            {
                // Across the back, feet just behind the table edge; the left side faces right, the sides turn in
                float x = GameSeatX(seatsAfterYou, opponents);
                Vector2 feet = new Vector2(x / 1920f, 1f - (ArtTableEdge + 70f) / 1080f);
                Puppet drawn = Puppet.Create(seatsFront, feet, seatNumber, GamePuppetHeight(opponents), seatNumber % 2 == 0, x < 900f, look, wear);
                if (Mathf.Abs(x - 960f) > 120f) drawn.Turn(1f);
                return drawn;
            }
            var s = SeatBox[Mathf.Clamp(seatsAfterYou, 1, 3)];
            float w = s.big ? 124f : 94f, h = s.big ? 148f : 140f;
            Vector2 foot = new Vector2((s.left + w / 2f) / 1280f, 1f - (s.top + h * 1.15f) / 720f);
            return Puppet.Create(seatsFront, foot, seatNumber, h * 1.15f * Board.S, s.big, false, look, wear); // in front of the stools
        }

        /// <summary>
        /// Your table mat from the shop lies over the banig in the middle of the table (as you see it; everyone sees
        /// their own). The free banig is already in the table art, so nothing is drawn for it.
        /// </summary>
        private static void PlaceMat(Transform room)
        {
            string mat = Wardrobe.Current.mat;
            if (mat == Wardrobe.DefaultMat) return;
            Sprite sprite = Wardrobe.MatSprite(mat);
            if (sprite == null) return;
            Image image = ArtKit.Box(room, "TableMat", sprite, 635, 700, 650, 262);
            image.color = new Color(0.93f, 0.9f, 0.86f, 1f); // in the room's light
        }

        // ---------- Live state ----------

        private void Update()
        {
            if (view == null) { view = GameView.Current; if (view == null) return; }
            if (ArtRoom)
            {
                UpdateArtRoom();
                pileLabel.text = $"Draw pile · {view.DeckCount}";
                UpdatePileTop();
                UpdateWaitSpot();
                return;
            }

            // 04-1: the lamp goes out over 1.2 s and the room turns to its Night colours
            night = Mathf.MoveTowards(night, view.EyesClosed ? 1f : 0f, Time.deltaTime / 1.2f);
            lampGlow.GetComponent<RawImage>().color = UITheme.WithAlpha(LampColor, 0.30f * (1f - night));
            nightTint.color = new Color(nightTint.color.r, nightTint.color.g, nightTint.color.b, 0.45f * night);
            nightVignette.color = new Color(0f, 0f, 0f, 0.55f * night);
            moonlight.color = new Color(moonlight.color.r, moonlight.color.g, moonlight.color.b, 0.28f * night);
            bool isNight = night > 0.5f;
            if (isNight != paintedNight)
            {
                paintedNight = isNight;
                fill.color = Board.Hex(isNight ? "#1B1E26" : "#241C1A");
                tableFill.color = Board.Hex(isNight ? "#20262B" : "#3E2A1F"); // board 04
                tableEdge.color = Board.Hex(isNight ? "#151A1E" : "#2A1C15");
                foreach (Image b in bulb) b.color = Board.Hex(isNight ? "#3A3A3A" : "#FFD27A");
            }
            pileLabel.text = $"Draw pile · {view.DeckCount}";
            UpdatePileTop();

            if (view.CurrentDay != skyDay || view.EyesClosed != skyNight) PaintWindow(view.CurrentDay, view.SundownDay, view.EyesClosed);

            UpdateWaitSpot();
        }

        /// <summary>05-2: someone else's Day turn: the room darkens except around their seat.</summary>
        private void UpdateWaitSpot()
        {
            int seat = SeatOf(view.ActivePlayer);
            bool spot = seat > 0 && !view.IsLocalTurn && view.CurrentState == GameState.DayPhase && !view.EyesClosed;
            if (spot)
            {
                if (ArtRoom || Opponents > 3) PlaceWaitVignette(GameSeatX(seat, Opponents) / Board.S, 300f);
                else
                {
                    var s = SeatBox[seat];
                    PlaceWaitVignette(s.left + (s.big ? 62f : 47f), s.top + 125f);
                }
            }
            var group = waitVignette.GetComponent<CanvasGroup>();
            group.alpha = Mathf.MoveTowards(group.alpha, spot ? 1f : 0f, Time.deltaTime * 3f);
        }

        private int SeatOf(PlayerData player)
        {
            if (player == null || view == null) return 0;
            for (int i = 1; i <= MaxOpponents; i++) if (view.GetPlayerAfterLocal(i) == player) return i;
            return 0;
        }

        /// <summary>The board's window: linear-gradient(#3B2A4A, #6B331E 55%, #F28C3A) on Day 1, darker each Day.</summary>
        private void PaintWindow(int day, int sundown, bool isNight)
        {
            skyDay = day;
            skyNight = isNight;
            float t = Mathf.Clamp01((day - 1f) / Mathf.Max(1f, sundown - 1f));
            Color Dim(string hex) => Color.Lerp(Board.Hex(hex), Board.Hex("#07070C"), t * 0.85f);
            // Board 04: night sky linear-gradient(#0B0E1A, #10203A), moon at 140,18 (26 px, #D7E3E6)
            windowSky.texture = isNight
                ? Board.Gradient((0f, Board.Hex("#0B0E1A")), (1f, Board.Hex("#10203A")))
                : Board.Gradient((0f, Dim("#3B2A4A")), (0.55f, Dim("#6B331E")), (1f, Dim("#F28C3A")));
            windowSun.gameObject.SetActive(!isNight);
            Board.At(windowSun, 90f, 62f + t * 50f, 54f, 54f);
            windowMoon.gameObject.SetActive(isNight);
            Board.At(windowMoon.rectTransform, 140f, 18f, 26f, 26f);
            windowMoon.color = Board.Hex("#D7E3E6");
        }

        // ---------- The scene's pieces, where the board has them ----------

        private void LayOutTable(Transform canvas)
        {
            Transform tableArea = canvas.Find("TableArea");
            if (tableArea != null)
            {
                Stretch((RectTransform)tableArea);
                DisableLayout(tableArea);
                // Each zone covers its tag and its cards on the table, so a tap opens the close-up
                PlaceZone(tableArea.Find("PlayerLeft"), 1);
                PlaceZone(tableArea.Find("PlayerTop"), 2);
                PlaceZone(tableArea.Find("PlayerRight"), 3);

                // The scene has zones for 3 opponents; seats 4 and 5 (5-6 player games) are copies of the
                // right one. This runs in Awake, before any zone's Start, so the copies build themselves.
                // Each zone moves to its place once it knows how many are playing (PlaceZone(zone, seat, opponents)).
                Transform right = tableArea.Find("PlayerRight");
                if (right != null && right.GetComponent<PlayerZoneController>() != null)
                {
                    for (int s = 4; s <= MaxOpponents; s++)
                    {
                        if (tableArea.Find($"PlayerSeat{s}") != null) continue;
                        GameObject extra = Instantiate(right.gameObject, right.parent);
                        extra.name = $"PlayerSeat{s}";
                        extra.GetComponent<PlayerZoneController>().SetSeat(s);
                    }
                }

                Transform cluster = tableArea.Find("CenterCluster");
                if (cluster != null)
                {
                    Stretch((RectTransform)cluster);
                    DisableLayout(cluster);
                    // The pile keeps its tap-to-draw; its look is drawn by the room
                    Transform pile = cluster.Find("DrawPile");
                    if (pile != null)
                    {
                        if (ArtRoom) PlaceOnBoard((RectTransform)pile, 452f, 442f, 90f, 114f);
                        else PlaceOnBoard((RectTransform)pile, 600f, 440f, 90f, 114f);
                        foreach (Graphic g in pile.GetComponentsInChildren<Graphic>(true))
                            if (g.transform != pile) g.gameObject.SetActive(false);
                        Image hit = pile.GetComponent<Image>();
                        if (hit != null) hit.color = new Color(0f, 0f, 0f, 0f);
                        HoverGlow.Add(pile.gameObject, spread: 0.3f); // click the deck to draw; it glows when hovered
                    }
                    // The Rondo dial (212 px with its rim) hangs on the wall in its own steel panel, 150 px across
                    Transform wheel = cluster.Find("RondoWheel");
                    if (wheel != null)
                    {
                        PlaceOnBoard((RectTransform)wheel, RondoPlace.x, RondoPlace.y, RondoPlaceSize, RondoPlaceSize);
                        wheel.localScale = Vector3.one * (RondoPlaceSize * Board.S / 212f);
                        ((RectTransform)wheel).sizeDelta = Vector2.one * 212f;
                    }
                    // The board has no running log on the table; the banners and the morning recap tell the story
                    Transform log = cluster.Find("PlaySpace");
                    if (log != null) log.gameObject.SetActive(false);
                }
            }

            // 03-9: your hand along the bottom (cards 104 x 146, the fan centred under the table)
            Transform handArea = canvas.Find("HandArea");
            if (handArea != null)
            {
                DisableLayout(handArea);
                PlaceOnBoard((RectTransform)handArea, 300f, 548f, 680f, 172f);
                foreach (string hidden in new[] { "HandLabel", "Divider" })
                {
                    Transform t = handArea.Find(hidden);
                    if (t != null) t.gameObject.SetActive(false);
                }
                Transform row = handArea.Find("HandRow");
                if (row != null) Stretch((RectTransform)row);
            }

            // 03-12: the action buttons stand in a column, right 24, bottom 24, 170 x 66, gap 10.
            // Their rows live inside HandArea, so they move up to the canvas first.
            Transform trade = FindDeep(canvas, "TradeButton"), steal = FindDeep(canvas, "StealButton");
            foreach (Transform buttonRow in new[] { trade?.parent, steal?.parent })
            {
                if (buttonRow == null) continue;
                buttonRow.SetParent(board, false);
                PlaceOnBoard((RectTransform)buttonRow, 1280f - 24f - 170f, 380f, 170f, 316f);
                var horizontal = buttonRow.GetComponent<HorizontalLayoutGroup>();
                if (horizontal != null) DestroyImmediate(horizontal);
                var column = buttonRow.gameObject.Ensure<VerticalLayoutGroup>();
                column.spacing = 10f * Board.S;
                column.childAlignment = TextAnchor.LowerRight;
                column.childControlWidth = column.childControlHeight = true;
                column.childForceExpandWidth = column.childForceExpandHeight = false;
                foreach (Transform button in buttonRow)
                {
                    var size = button.gameObject.Ensure<LayoutElement>();
                    size.preferredHeight = 66f * Board.S;
                    size.preferredWidth = 170f * Board.S;
                    size.flexibleWidth = 0f;
                }
            }
        }

        private void PlaceZone(Transform zone, int seat)
        {
            if (zone == null) return;
            Vector2 tag = Tag(seat);
            PlaceOnBoard((RectTransform)zone, tag.x - 16f, tag.y - 4f, 200f, 104f);
        }

        /// <summary>
        /// Puts an opponent's zone (tag + their cards) in front of their seat for this many opponents. Up to 3 it's
        /// the board's spot; with 4 or 5 the zones follow the spread-out back row, 200 board px apart.
        /// </summary>
        public void PlaceZone(Transform zone, int seat, int opponents)
        {
            if (zone == null) return;
            if (opponents <= 3) { PlaceZone(zone, Mathf.Clamp(seat, 1, 3)); return; }
            float centre = GameSeatX(seat, opponents) / Board.S;
            PlaceOnBoard((RectTransform)zone, centre - 100f, 413f, 200f, 104f);
        }

        /// <summary>Puts a scene piece at board px (left, top, width, height) on the board.</summary>
        public void PlaceOnBoard(RectTransform rect, float left, float top, float w, float h)
        {
            Vector2 boardSize = board.sizeDelta;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(w * Board.S, h * Board.S);
            // The board and every parent used here (the canvas, TableArea, CenterCluster) share the same centre
            rect.anchoredPosition = new Vector2((left + w / 2f) * Board.S - boardSize.x / 2f, boardSize.y / 2f - (top + h / 2f) * Board.S);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void DisableLayout(Transform t)
        {
            var group = t.GetComponent<LayoutGroup>();
            if (group != null) group.enabled = false;
            var fitter = t.GetComponent<ContentSizeFitter>();
            if (fitter != null) fitter.enabled = false;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform child in root)
            {
                if (child.name == name) return child;
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
