using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TDTS.Audio;
using TDTS.Data;
using TDTS.Managers;
using TDTS.Networking;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// The ending (design board V3_Ending, approved Nov 30). When the state machine reaches Sundown it plays,
    /// without an abrupt cut:
    ///   1  SUNDOWN slams in over the table (red sky, shake)                          sfx night_gong
    ///   2  THE COUNT: every hand flips card by card, player by player; Supply, Trash and the four
    ///      Supply kinds tick up under each player                                     sfx card_flip / rondo_tick
    ///   3  a Bunker Key gets its own moment: the card flies to the middle, gold rays, flash, shake,
    ///      a BUNKER KEY! stamp and sparkles, then it goes back                       sfx key_reveal
    ///   4  verdict stamps, in seat order (SEAT 1, SEAT 2, BUNKER FULL, 2 OF 3 KINDS)  sfx ui_stamp
    ///   5  the hatch shuts (two doors slam together)                                  sfx hatch_shut
    ///   6  inside the bunker: the winners in their outfits, a side list of who didn't make it and why,
    ///      and the CANS you bring home counted up                                     sfx can_tick
    /// SKIP speeds the count up. Results come from GameManager.DecideSurvivors (the host's verdict and reasons);
    /// online, the host turns every hand over at Sundown (NetworkGameBridge), so everyone can watch the count.
    /// Built in code on the 1920 x 1080 reference frame; the scene's old panel stays hidden.
    /// </summary>
    public class GameOverController : MonoBehaviour
    {
        [Header("Old scene UI (hidden; the screen is built in code)")]
        [SerializeField] private GameObject gameOverPanel;
        [SerializeField] private TextMeshProUGUI resultText;

        [Header("Scene Names")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        [SerializeField] private float delaySeconds = 1.2f; // let the last move land first

        private static readonly Color Ink = new Color32(0x1E, 0x14, 0x11, 255);
        private static readonly Color Paper = new Color32(0xEF, 0xE4, 0xC8, 255);
        private static readonly Color Yellow = new Color32(0xF4, 0xD6, 0x5A, 255);
        private static readonly Color StampGreen = new Color32(0x2F, 0x7A, 0x34, 255);
        private static readonly Color StampRed = new Color32(0xB0, 0x2A, 0x22, 255);
        private static readonly Color StampGold = new Color32(0x8A, 0x5A, 0x00, 255);
        private static readonly Color PipOff = new Color32(0xD5, 0xC9, 0xAD, 255);
        // The four Supply kinds, in the colours of their card backs
        private static readonly Color[] KindColors =
        {
            new Color32(0x8A, 0x4F, 0xB0, 255), new Color32(0x2F, 0x78, 0xC8, 255), new Color32(0x3A, 0xA5, 0x6A, 255), new Color32(0xD2, 0x4A, 0x4A, 255),
        };
        private static readonly string[] KindNames = { "FOOD", "WATER", "MEDS", "FUN" };

        private void Start()
        {
            if (gameOverPanel != null) gameOverPanel.SetActive(false);
            if (resultText != null) resultText.gameObject.SetActive(false);
            if (GameView.Current != null)
                GameView.Current.OnStateChanged += HandleStateChanged;
        }

        private void OnDestroy()
        {
            if (GameView.Current != null)
                GameView.Current.OnStateChanged -= HandleStateChanged;
        }

        private void HandleStateChanged(GameState previous, GameState next)
        {
            if (next != GameState.Sundown || recorded) return;
            RecordResult();
            StartCoroutine(Play());
        }

        // ---------- Your profile and your cans ----------

        private bool recorded;
        private bool newBestStreak;
        private int cansSupply, cansSeat;

        /// <summary>
        /// Adds this game to your profile and banks your CANS straight away, before the ending plays, so leaving
        /// early still counts it. Uses the host's verdict; your own hand is turned over at Sundown.
        /// </summary>
        private void RecordResult()
        {
            PlayerData me = GameView.Current?.LocalPlayer;
            if (me == null) return;
            recorded = true;

            bool heldKey = me.HoldsKey || (me.resultReason ?? "").Contains("Bunker Key");
            int supply = me.RealSupplyCount;
            newBestStreak = PlayerProfile.Current.Record(me.isSeated, heldKey, supply, NetworkGameBridge.IsOnline);

            cansSupply = supply * Wardrobe.CansPerSupply;
            cansSeat = me.isSeated ? Wardrobe.CansForSeat : 0;
            Wardrobe.Earn(cansSupply + cansSeat);
        }

        private string StreakLine()
        {
            PlayerProfile profile = PlayerProfile.Current;
            if (!recorded) return "";
            if (newBestStreak && profile.longestStreak > 1) return $"{profile.longestStreak} wins in a row. New best streak!";
            if (profile.currentStreak > 1) return $"{profile.currentStreak} wins in a row";
            return "";
        }

        public async void OnBackToMenuPressed()
        {
            Time.timeScale = 1f;
            if (SessionManager.Instance != null && SessionManager.Instance.InSession)
                await SessionManager.Instance.LeaveAsync();
            if (this != null) SceneManager.LoadScene(mainMenuSceneName);
        }

        private void OnPlayAgainPressed() => SceneManager.LoadScene(SceneManager.GetActiveScene().name);

        // ---------- Timing ----------

        private float speed = 1f; // SKIP makes the count run fast
        private RectTransform root;

        private IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime * speed) yield return null;
        }

        /// <summary>Runs step(0..1) over the given seconds (scaled by SKIP), always ending on step(1).</summary>
        private IEnumerator Over(float seconds, Action<float> step, bool skippable = true)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime * (skippable ? speed : 1f) / Mathf.Max(0.0001f, seconds))
            {
                step(t);
                yield return null;
            }
            step(1f);
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
        private static float Back(float t) { const float c = 1.9f; return 1f + (c + 1f) * Mathf.Pow(t - 1f, 3f) + c * Mathf.Pow(t - 1f, 2f); }

        private IEnumerator Shake(RectTransform target, float seconds, float strength)
        {
            Vector2 home = target.anchoredPosition;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / seconds;
                target.anchoredPosition = home + UnityEngine.Random.insideUnitCircle * strength * k;
                yield return null;
            }
            target.anchoredPosition = home;
        }

        // ---------- The ending ----------

        private class Column
        {
            public PlayerData player;
            public int seat;
            public bool you;
            public RectTransform rect;
            public CanvasGroup group;
            public readonly List<RectTransform> cards = new List<RectTransform>();
            public TextMeshProUGUI supply, trash, kinds;
            public Image[] pips;
            public int supplyCount, trashCount;
            public float stampTop; // px below the column's top where the verdict stamp goes
            public readonly HashSet<int> kindsSeen = new HashSet<int>();
        }

        private IEnumerator Play()
        {
            yield return new WaitForSecondsRealtime(delaySeconds);

            IGameView view = GameView.Current;
            if (view == null) yield break;
            var players = view.Players.ToList();
            PlayerData me = view.LocalPlayer;

            var ending = new GameObject("EndingCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(ending, gameObject.scene);
            var canvas = ending.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 600; // above the Rondo wheel and quick chat during the final count
            var scaler = ending.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            root = NewRect("Ending", ending.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var blocker = root.gameObject.AddComponent<Image>();
            blocker.color = new Color(0f, 0f, 0f, 0.001f); // swallows taps on the table underneath

            yield return SundownTitle();
            List<Column> columns = BuildCount(players, me, out RectTransform countLayer);
            yield return Count(columns, countLayer);
            yield return Verdicts(columns);
            yield return Wait(1.0f);
            yield return Hatch(players, me, view, countLayer);
        }

        // ---------- 1 SUNDOWN ----------

        private IEnumerator SundownTitle()
        {
            var layer = NewRect("Sundown", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var sky = layer.gameObject.AddComponent<RawImage>();
            sky.texture = SkyTexture(new Color32(0xF0, 0x8A, 0x3A, 255), new Color32(0xA8, 0x32, 0x1F, 255), new Color32(0x2A, 0x10, 0x20, 255));
            sky.color = new Color(1f, 1f, 1f, 0f);
            sky.raycastTarget = false;
            var shade = Vignette(layer, 0f);

            var title = SundownFonts.Poster(Label(layer, "Title", 220, true, TextAlignmentOptions.Center, 0, 300, 1920, 260, Yellow));
            title.text = "SUNDOWN";
            title.characterSpacing = 8f;
            var sub = Label(layer, "Sub", 42, true, TextAlignmentOptions.Center, 0, 590, 1920, 60, UITheme.Cream);
            sub.text = "THE HATCH CLOSES. COUNT YOUR CARDS.";
            sub.characterSpacing = 6f;
            sub.alpha = 0f;

            Sfx.Play("night_gong", 0.9f, 0f);
            RectTransform t = title.rectTransform;
            t.localScale = Vector3.one * 2.6f;
            title.alpha = 0f;
            StartCoroutine(Over(0.9f, k => { sky.color = new Color(0.85f, 0.85f, 0.85f, 0.8f * k); shade.color = new Color(1f, 1f, 1f, k); }, false));
            yield return Over(0.32f, k =>
            {
                title.alpha = k;
                t.localScale = Vector3.one * Mathf.Lerp(2.6f, 1f, EaseOut(k));
                t.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(-6f, -2f, k));
            }, false);
            StartCoroutine(Shake(layer, 0.35f, 16f));
            yield return Over(0.5f, k => sub.alpha = k, false);
            yield return new WaitForSecondsRealtime(1.2f);
            StartCoroutine(FadeOut(layer, 0.4f));
        }

        private IEnumerator FadeOut(RectTransform layer, float seconds)
        {
            CanvasGroup group = Group(layer.gameObject);
            yield return Over(seconds, k => group.alpha = 1f - k, false);
            Destroy(layer.gameObject);
        }

        // ---------- 2 THE COUNT ----------

        private List<Column> BuildCount(List<PlayerData> players, PlayerData me, out RectTransform layer)
        {
            layer = NewRect("Count", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Group(layer.gameObject).alpha = 0f; // Count() fades it in
            Image felt = layer.gameObject.AddComponent<Image>();
            felt.color = new Color(0.07f, 0.045f, 0.03f, 0.86f); // the table, dimmed, under the count
            felt.raycastTarget = false;
            Vignette(layer, 1f);

            var header = SundownFonts.Poster(Label(layer, "Header", 60, true, TextAlignmentOptions.Top, 0, 30, 1920, 74, Yellow));
            header.text = "THE COUNT";
            var sub = Label(layer, "Sub", 22, false, TextAlignmentOptions.Top, 0, 104, 1920, 30, UITheme.Cream);
            sub.text = $"Every hand, card by card. You need 3 kinds of Supply, or the Bunker Key. The bunker has {GameView.Current?.BunkerCapacity ?? 2} seats.";

            // Columns share the width; with 5 or 6 players everything shrinks to fit
            int n = Mathf.Max(1, players.Count);
            float colW = Mathf.Min(440f, 1840f / n);
            float s = colW / 440f;
            float left = (1920f - colW * n) / 2f;
            var columns = new List<Column>();
            for (int i = 0; i < players.Count; i++)
            {
                var col = new Column { player = players[i], seat = i + 1, you = players[i] == me };
                col.rect = Px(layer, players[i].playerName, left + i * colW, 150, colW, 860);
                col.group = col.rect.gameObject.AddComponent<CanvasGroup>();
                BuildColumn(col, s);
                columns.Add(col);
            }

            // SKIP: speeds the count up (the key's moment and the verdicts still play)
            Button skip = PaperButton(layer, "UI3/btn_small", "SKIP ›", 26, 1690, 980, 200, 78, () => speed = 6f);
            skip.gameObject.name = "Skip";
            return columns;
        }

        private void BuildColumn(Column col, float s)
        {
            float w = col.rect.rect.width > 0f ? col.rect.rect.width : 440f * s;
            RectTransform r = col.rect;

            // Their portrait in their own mirror frame from the shop, so everyone sees the frame they picked (Dec 1)
            float face = 200f * s;
            RectTransform portrait = FramedPortrait(r, col.player, col.seat, face * 1.08f, 8f * s);
            portrait.anchorMin = portrait.anchorMax = new Vector2(0.5f, 1f);

            var plaque = NewRect("Name", r, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-150f * s, -face - 70f * s), new Vector2(150f * s, -face + 8f * s));
            Image plate = plaque.gameObject.AddComponent<Image>();
            plate.sprite = ArtKit.Get("UI3/plaque");
            if (plate.sprite == null) Rounded(plate, Paper, 10);
            plate.raycastTarget = false;
            var name = SundownFonts.UseTitle(NewText("Label", plaque, 28f * s, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(20f * s, 4f), new Vector2(-20f * s, -4f)));
            name.text = col.player.playerName.ToUpperInvariant() + (col.you ? " · YOU" : "");
            name.color = Ink;
            name.enableAutoSizing = true;
            name.fontSizeMin = 12f;
            name.fontSizeMax = 28f * s;

            // The hand, face down in a fan
            int count = col.player.hand.Count;
            float cardW = 128f * s, cardH = cardW / CardArt.Aspect;
            float step = count <= 1 ? 0f : Mathf.Min(66f * s, (w - 20f * s - cardW) / (count - 1));
            float span = cardW + step * (count - 1);
            float handTop = face + 100f * s;
            for (int c = 0; c < count; c++)
            {
                var card = NewRect($"Card{c}", r, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
                card.sizeDelta = new Vector2(cardW, cardH);
                card.pivot = new Vector2(0.5f, 0f);
                card.anchoredPosition = new Vector2(-span / 2f + cardW / 2f + step * c, -handTop - cardH);
                card.localEulerAngles = new Vector3(0f, 0f, (count - 1) * 2.5f - c * 5f);
                Image image = card.gameObject.AddComponent<Image>();
                image.sprite = CardArt.FaceDown();
                if (image.sprite == null) Rounded(image, UITheme.DarkRed, 10);
                image.raycastTarget = false;
                var edge = card.gameObject.AddComponent<Shadow>();
                edge.effectColor = new Color(0f, 0f, 0f, 0.45f);
                edge.effectDistance = new Vector2(4f, -6f);
                col.cards.Add(card);
            }

            // The tally: SUPPLY, TRASH, KINDS and the four kind pips
            float tallyTop = handTop + cardH + 30f * s;
            var tally = NewRect("Tally", r, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-200f * s, -tallyTop - 150f * s), new Vector2(200f * s, -tallyTop));
            Rounded(tally.gameObject.AddComponent<Image>(), Paper, 10).raycastTarget = false;
            var outline = tally.gameObject.AddComponent<Outline>();
            outline.effectColor = Ink;
            outline.effectDistance = new Vector2(2f, -2f);
            col.stampTop = tallyTop + 150f * s + 26f * s;
            col.supply = TallyRow(tally, "SUPPLY", 0f, 8f * s, s);
            col.trash = TallyRow(tally, "TRASH", 0.52f, 8f * s, s);
            col.kinds = TallyRow(tally, "KINDS", 0f, 54f * s, s);
            col.pips = new Image[4];
            float pipW = (400f * s - 32f * s - 24f * s) / 4f;
            for (int k = 0; k < 4; k++)
            {
                var pip = NewRect(KindNames[k], tally, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(16f * s + k * (pipW + 8f * s), -138f * s), new Vector2(16f * s + k * (pipW + 8f * s) + pipW, -104f * s));
                col.pips[k] = Rounded(pip.gameObject.AddComponent<Image>(), PipOff, 16);
                col.pips[k].raycastTarget = false;
                var label = SundownFonts.UseTitle(NewText("Label", pip, 17f * s, FontStyles.Normal, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
                label.text = KindNames[k];
                label.color = new Color32(0x8A, 0x7E, 0x66, 255);
            }
        }

        private static TextMeshProUGUI TallyRow(RectTransform tally, string title, float x, float y, float s)
        {
            var label = SundownFonts.UseTitle(NewText(title, tally, 26f * s, FontStyles.Normal, TextAlignmentOptions.MidlineLeft,
                new Vector2(x, 1f), new Vector2(x + 0.48f, 1f), new Vector2(16f * s, -y - 40f * s), new Vector2(0f, -y)));
            label.text = title;
            label.color = Ink;
            var number = SundownFonts.UseTitle(NewText(title + "Count", tally, 40f * s, FontStyles.Normal, TextAlignmentOptions.MidlineRight,
                new Vector2(x, 1f), new Vector2(x + 0.48f, 1f), new Vector2(0f, -y - 44f * s), new Vector2(-12f * s, -y + 2f)));
            number.text = "0";
            number.color = Ink;
            return number;
        }

        private IEnumerator Count(List<Column> columns, RectTransform layer)
        {
            // Fade the table in, then flip; long games flip faster so the whole count stays near 12 seconds
            CanvasGroup group = Group(layer.gameObject);
            yield return Over(0.4f, k => group.alpha = k, false);
            int total = columns.Sum(c => c.cards.Count);
            float perCard = Mathf.Clamp(12f / Mathf.Max(1, total), 0.2f, 0.5f);

            foreach (Column col in columns)
            {
                for (int c = 0; c < col.cards.Count; c++)
                {
                    CardData card = col.player.hand[c];
                    yield return Flip(col.cards[c], card, perCard);
                    Tally(col, card);
                    if (card.IsKey) yield return KeyReveal(col.cards[c], layer);
                }
                yield return Wait(0.25f);
            }
            speed = 1f;
            Transform skip = layer.Find("Skip");
            if (skip != null) skip.gameObject.SetActive(false);
        }

        /// <summary>One card: it lifts, turns edge-on, shows its back, and settles.</summary>
        private IEnumerator Flip(RectTransform card, CardData data, float seconds)
        {
            Image image = card.GetComponent<Image>();
            Vector2 home = card.anchoredPosition;
            Vector3 angle = card.localEulerAngles;
            Sfx.Play("card_flip", 0.7f);
            yield return Over(seconds * 0.4f, k =>
            {
                card.anchoredPosition = home + new Vector2(0f, 36f * EaseOut(k));
                card.localScale = new Vector3(1f - k, 1.06f, 1f);
            });
            Sprite back = CardArt.Back(data);
            if (back != null) image.sprite = back;
            else { image.sprite = null; Rounded(image, CardView.ColorFor(data, true), 10); }
            yield return Over(seconds * 0.35f, k => card.localScale = new Vector3(k, 1.06f, 1f));
            yield return Over(seconds * 0.25f, k =>
            {
                card.anchoredPosition = home + new Vector2(0f, 36f * (1f - k));
                card.localScale = new Vector3(1f, Mathf.Lerp(1.06f, 1f, k), 1f);
            });
            card.localEulerAngles = angle;
        }

        private void Tally(Column col, CardData card)
        {
            if (card.IsRealSupply)
            {
                col.supplyCount++;
                Pop(col.supply, col.supplyCount);
                int kind = (int)card.backSupply;
                if (col.kindsSeen.Add(kind))
                {
                    Pop(col.kinds, col.kindsSeen.Count);
                    Image pip = col.pips[kind];
                    pip.color = KindColors[kind];
                    pip.GetComponentInChildren<TextMeshProUGUI>().color = Color.white;
                    StartCoroutine(Over(0.25f, k => pip.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.5f, 1f, k)));
                }
                Sfx.Play("rondo_tick", 0.5f);
            }
            else if (card.back == BackType.Trash)
            {
                col.trashCount++;
                Pop(col.trash, col.trashCount);
                Sfx.Play("card_play", 0.4f);
            }
        }

        private void Pop(TextMeshProUGUI number, int value)
        {
            number.text = value.ToString();
            StartCoroutine(Over(0.25f, k => number.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.7f, 1f, EaseOut(k))));
        }

        // ---------- 3 The Bunker Key ----------

        private IEnumerator KeyReveal(RectTransform card, RectTransform layer)
        {
            float was = speed;
            speed = 1f; // the key always gets its full moment

            var fx = NewRect("KeyMoment", layer, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image dim = fx.gameObject.AddComponent<Image>();
            dim.color = new Color(0.04f, 0.02f, 0.01f, 0f);
            dim.raycastTarget = false;

            // Halo and slowly turning rays behind the card
            RawImage halo = Glow(fx, "Halo", 900f, new Color(1f, 0.85f, 0.45f, 0f));
            RectTransform rays = Rays(fx, 1500f, 18);
            CanvasGroup raysGroup = rays.gameObject.AddComponent<CanvasGroup>();
            raysGroup.alpha = 0f;

            // The card itself moves into the effect layer, so it sits above the dimmer
            Transform homeParent = card.parent;
            int homeIndex = card.GetSiblingIndex();
            Vector3 world = card.position;
            Vector3 homeAngle = card.localEulerAngles;
            Vector2 homeAnchor = card.anchoredPosition;
            card.SetParent(fx, true);
            Vector3 start = card.localPosition;
            Vector3 target = CenterOf(fx) - new Vector3(0f, card.rect.height * 2.7f / 2f, 0f); // the card turns about its bottom edge

            Sfx.Play("key_reveal", 1f, 0f);
            StartCoroutine(Over(0.3f, k => dim.color = new Color(0.04f, 0.02f, 0.01f, 0.62f * k)));
            yield return Over(0.45f, k =>
            {
                float e = Back(k);
                card.localPosition = Vector3.LerpUnclamped(start, target, e);
                card.localScale = Vector3.one * Mathf.LerpUnclamped(1f, 2.7f, e);
                card.localEulerAngles = new Vector3(0f, 0f, Mathf.LerpAngle(homeAngle.z, 0f, k));
                halo.color = new Color(1f, 0.85f, 0.45f, 0.9f * k);
                raysGroup.alpha = k;
                halo.rectTransform.localScale = rays.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, EaseOut(k));
            });

            // Flash, shake, stamp, sparkles
            Image flash = NewRect("Flash", fx, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            flash.color = new Color(1f, 0.97f, 0.88f, 0.85f);
            flash.raycastTarget = false;
            StartCoroutine(Over(0.4f, k => flash.color = new Color(1f, 0.97f, 0.88f, 0.85f * (1f - k))));
            StartCoroutine(Shake(root, 0.4f, 18f));
            Vector3 burst = CenterOf(fx);
            for (int i = 0; i < 16; i++) StartCoroutine(Sparkle(fx, burst, i));

            TextMeshProUGUI stamp = KeyStamp(fx);
            RectTransform st = stamp.rectTransform.parent as RectTransform;
            yield return Over(0.22f, k =>
            {
                st.localScale = Vector3.one * Mathf.Lerp(3f, 1f, EaseOut(k));
                st.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(-12f, -4f, k));
                stamp.alpha = k;
            });
            Sfx.Play("ui_stamp", 1f, 0f);

            for (float t = 0f; t < 2.1f; t += Time.unscaledDeltaTime)
            {
                rays.localEulerAngles = new Vector3(0f, 0f, -t * 25f);
                yield return null;
            }

            // Back to the hand
            yield return Over(0.4f, k =>
            {
                float e = EaseOut(k);
                card.localPosition = Vector3.Lerp(target, start, e);
                card.localScale = Vector3.one * Mathf.Lerp(2.7f, 1f, e);
                halo.color = new Color(1f, 0.85f, 0.45f, 0.9f * (1f - k));
                raysGroup.alpha = 1f - k;
                stamp.alpha = 1f - k;
                dim.color = new Color(0.04f, 0.02f, 0.01f, 0.62f * (1f - k));
            });
            card.SetParent(homeParent, true);
            card.SetSiblingIndex(homeIndex);
            card.anchoredPosition = homeAnchor;
            card.localEulerAngles = homeAngle;
            card.localScale = Vector3.one;
            Destroy(fx.gameObject);
            speed = was;
        }

        private static Vector3 CenterOf(RectTransform layer)
        {
            Rect r = layer.rect;
            return new Vector3(r.center.x, r.center.y + r.height * 0.04f, 0f);
        }

        private static RawImage Glow(RectTransform parent, string name, float size, Color color)
        {
            var rect = NewRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = new Vector2(0f, 1080f * 0.04f);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = PoolTexture();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Gold rays: thin wedges round the middle, fading out toward their tips.</summary>
        private static RectTransform Rays(RectTransform parent, float size, int count)
        {
            var hub = NewRect("Rays", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            hub.anchoredPosition = new Vector2(0f, 1080f * 0.04f);
            Texture2D ray = RayTexture();
            for (int i = 0; i < count; i++)
            {
                var r = NewRect("Ray", hub, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                r.pivot = new Vector2(0.5f, 0f);
                r.sizeDelta = new Vector2(size * 0.12f, size * 0.5f);
                r.localEulerAngles = new Vector3(0f, 0f, i * 360f / count);
                var image = r.gameObject.AddComponent<RawImage>();
                image.texture = ray;
                image.color = new Color(1f, 0.84f, 0.35f, 0.6f);
                image.raycastTarget = false;
            }
            return hub;
        }

        private static Texture2D rayTexture;

        private static Texture2D RayTexture()
        {
            if (rayTexture != null) return rayTexture;
            const int w = 32, h = 128;
            rayTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = y / (float)(h - 1);
                    float half = Mathf.Lerp(0.05f, 0.5f, v);                 // a wedge: narrow at the hub
                    float inside = 1f - Mathf.Clamp01((Mathf.Abs(x / (float)(w - 1) - 0.5f) - half + 0.06f) / 0.06f);
                    float fade = Mathf.Clamp01(v / 0.15f) * (1f - Mathf.Clamp01((v - 0.55f) / 0.45f));
                    rayTexture.SetPixel(x, y, new Color(1f, 1f, 1f, inside * fade));
                }
            rayTexture.Apply();
            return rayTexture;
        }

        private IEnumerator Sparkle(RectTransform parent, Vector3 from, int i)
        {
            yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(0f, 0.45f));
            var star = NewRect("Spark", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            star.sizeDelta = new Vector2(30f, 30f);
            star.localPosition = from;
            var text = NewText("Star", star, 40f, FontStyles.Normal, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, new Vector2(-20f, -20f), new Vector2(20f, 20f));
            text.text = "+"; // rotating glint in the game's body font
            text.color = new Color(1f, 0.9f, 0.5f, 1f);
            float angle = i / 16f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.2f, 0.2f);
            float reach = UnityEngine.Random.Range(300f, 520f);
            Vector3 to = from + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * reach;
            yield return Over(1.4f, k =>
            {
                star.localPosition = Vector3.Lerp(from, to, EaseOut(k)) + new Vector3(0f, -60f * k * k, 0f);
                star.localEulerAngles = new Vector3(0f, 0f, 260f * k);
                star.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.3f, Mathf.Sin(k * Mathf.PI));
                text.alpha = 1f - Mathf.Clamp01((k - 0.7f) / 0.3f);
            }, false);
            Destroy(star.gameObject);
        }

        private static TextMeshProUGUI KeyStamp(RectTransform parent)
        {
            var box = Px(parent, "KeyStamp", 660, 840, 600, 130);
            Image fill = box.gameObject.AddComponent<Image>();
            fill.color = Yellow;
            fill.raycastTarget = false;
            var edge = box.gameObject.AddComponent<Outline>();
            edge.effectColor = Ink;
            edge.effectDistance = new Vector2(6f, -6f);
            var drop = box.gameObject.AddComponent<Shadow>();
            drop.effectColor = new Color(0f, 0f, 0f, 0.5f);
            drop.effectDistance = new Vector2(12f, -14f);
            var text = SundownFonts.UseTitle(NewText("Text", box, 96f, FontStyles.Normal, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, 6f)));
            text.text = "BUNKER KEY!";
            text.characterSpacing = 6f;
            text.color = new Color32(0xB9, 0x1C, 0x14, 255);
            text.alpha = 0f;
            return text;
        }

        // ---------- 4 Verdicts ----------

        private IEnumerator Verdicts(List<Column> columns)
        {
            yield return Wait(0.4f);
            // Seat order: the Key holder, then the other seats, then everyone left outside
            var order = columns.Where(c => c.player.isSeated).OrderByDescending(c => c.player.HoldsKey)
                .Concat(columns.Where(c => !c.player.isSeated)).ToList();
            int seatNo = 0;
            foreach (Column col in order)
            {
                bool seated = col.player.isSeated;
                if (seated) seatNo++;
                (string word, string why, Color color) = Verdict(col.player, seatNo);
                yield return Stamp(col, word, why, color, seated && col.player.HoldsKey);
                if (!seated)
                    StartCoroutine(Over(0.4f, k => col.group.alpha = Mathf.Lerp(1f, 0.55f, k), false));
                yield return new WaitForSecondsRealtime(0.55f);
            }
        }

        private static (string, string, Color) Verdict(PlayerData p, int seatNo)
        {
            string reason = p.resultReason ?? "";
            if (p.isSeated)
                return ($"SEAT {seatNo}", p.HoldsKey || reason.Contains("Key") ? "held the Bunker Key" : $"{p.SupplyKinds} kinds of Supply", p.HoldsKey ? StampGold : StampGreen);
            if (reason.Contains("tied")) return ("TIED", "tied for the last seat", StampRed);
            if (reason.Contains("full")) return ("BUNKER FULL", $"{p.SupplyKinds} kinds, but the seats were taken", StampRed);
            return ($"{p.SupplyKinds} OF 3 KINDS", "not enough Supply", StampRed);
        }

        private IEnumerator Stamp(Column col, string word, string why, Color color, bool key)
        {
            float s = col.rect.rect.width / 440f;
            var box = NewRect("Verdict", col.rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-190f * s, -col.stampTop - 110f * s), new Vector2(190f * s, -col.stampTop));
            Image fill = Rounded(box.gameObject.AddComponent<Image>(), key ? new Color32(0xF8, 0xE7, 0xA4, 255) : new Color(0.94f, 0.89f, 0.78f, 0.95f), 10);
            fill.raycastTarget = false;
            var edge = box.gameObject.AddComponent<Outline>();
            edge.effectColor = key ? new Color32(0xC8, 0x92, 0x0A, 255) : color;
            edge.effectDistance = new Vector2(5f, -5f);
            var big = SundownFonts.UseTitle(NewText("Word", box, 46f * s, FontStyles.Normal, TextAlignmentOptions.Center, new Vector2(0f, 0.38f), Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -4f)));
            big.text = word;
            big.color = color;
            big.enableAutoSizing = true;
            big.fontSizeMin = 18f;
            big.fontSizeMax = 46f * s;
            var small = NewText("Why", box, 15f * s, FontStyles.Bold, TextAlignmentOptions.Center, Vector2.zero, new Vector2(1f, 0.38f), new Vector2(8f, 4f), new Vector2(-8f, 0f));
            small.text = why;
            small.color = color;
            small.enableAutoSizing = true;
            small.fontSizeMin = 10f;
            small.fontSizeMax = 15f * s;

            var group = box.gameObject.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true; // stays crisp when the column fades for players left outside
            yield return Over(0.22f, k =>
            {
                group.alpha = k;
                box.localScale = Vector3.one * Mathf.Lerp(2.4f, 1f, EaseOut(k));
                box.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(-14f, -6f, k));
            }, false);
            Sfx.Play("ui_stamp", 0.9f);
        }

        // ---------- 5 The hatch, 6 inside the bunker ----------

        private IEnumerator Hatch(List<PlayerData> players, PlayerData me, IGameView view, RectTransform countLayer)
        {
            // Two steel doors slide together over the count, clang, then open on the bunker
            RectTransform top = Door(true), bottom = Door(false);
            Sfx.Play("paper_whoosh", 0.6f, 0f);
            yield return Over(0.55f, k =>
            {
                float e = k * k;
                top.anchoredPosition = new Vector2(0f, Mathf.Lerp(560f, 0f, e));
                bottom.anchoredPosition = new Vector2(0f, Mathf.Lerp(-560f, 0f, e));
            }, false);
            Sfx.Play("hatch_shut", 1f, 0f);
            StartCoroutine(Shake(root, 0.35f, 14f));
            var words = Label(root, "HatchWords", 64, true, TextAlignmentOptions.Center, 0, 500, 1920, 80, UITheme.Cream);
            words.text = "THE HATCH SHUTS";
            words.characterSpacing = 4f;
            yield return new WaitForSecondsRealtime(1.1f);

            Destroy(countLayer.gameObject);
            RectTransform bunker = Bunker(players, me, view);
            top.SetAsLastSibling();
            bottom.SetAsLastSibling();
            Destroy(words.transform.parent.gameObject);
            yield return Over(0.7f, k =>
            {
                float e = EaseOut(k);
                top.anchoredPosition = new Vector2(0f, Mathf.Lerp(0f, 600f, e));
                bottom.anchoredPosition = new Vector2(0f, Mathf.Lerp(0f, -600f, e));
            }, false);
            Destroy(top.gameObject);
            Destroy(bottom.gameObject);
            yield return Reveal(bunker);
        }

        private RectTransform Door(bool upper)
        {
            var door = NewRect(upper ? "DoorTop" : "DoorBottom", root, upper ? new Vector2(0f, 0.5f) : Vector2.zero, upper ? Vector2.one : new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);
            door.anchoredPosition = new Vector2(0f, upper ? 560f : -560f);
            door.gameObject.AddComponent<Image>().color = new Color32(0x2C, 0x30, 0x32, 255);
            door.GetComponent<Image>().raycastTarget = false; // decoration only: never swallow clicks meant for the results
            // a lip of lighter steel where the two doors meet, and a row of rivets
            var lip = NewRect("Lip", door, upper ? Vector2.zero : new Vector2(0f, 1f), upper ? new Vector2(1f, 0f) : Vector2.one,
                upper ? Vector2.zero : new Vector2(0f, -18f), upper ? new Vector2(0f, 18f) : Vector2.zero);
            lip.gameObject.AddComponent<Image>().color = new Color32(0x5A, 0x60, 0x62, 255);
            lip.GetComponent<Image>().raycastTarget = false;
            for (int i = 0; i < 16; i++)
            {
                var rivet = NewRect("Rivet", door, new Vector2((i + 0.5f) / 16f, upper ? 0f : 1f), new Vector2((i + 0.5f) / 16f, upper ? 0f : 1f), Vector2.zero, Vector2.zero);
                rivet.sizeDelta = new Vector2(14f, 14f);
                rivet.anchoredPosition = new Vector2(0f, upper ? 40f : -40f);
                Image dot = rivet.gameObject.AddComponent<Image>();
                dot.sprite = CircleSprite();
                dot.color = new Color32(0x7A, 0x80, 0x82, 255);
                dot.raycastTarget = false;
            }
            return door;
        }

        private class BunkerParts
        {
            public readonly List<(RectTransform rect, float delay, Vector2 from)> pops = new List<(RectTransform, float, Vector2)>();
            public TextMeshProUGUI cans;
            public int cansTotal;
        }

        private BunkerParts parts;

        private RectTransform Bunker(List<PlayerData> players, PlayerData me, IGameView view)
        {
            parts = new BunkerParts();
            var layer = NewRect("Bunker", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // The concrete bunker behind the hatch (R-A redone in the v3 style; src/bunker.py)
            Sprite room = ArtKit.Get("RoomV3/bunker_inside") ?? ArtKit.Get("RoomV3/room_peaceful");
            Image bg = ArtKit.Full(layer, "Room", room);
            if (room == null) bg.color = new Color32(0x24, 0x1C, 0x1A, 255);
            RawImage glow = Glow(layer, "LampGlow", 1300f, new Color(1f, 0.83f, 0.55f, 0.4f));
            glow.rectTransform.anchoredPosition = new Vector2(0f, 80f);
            Vignette(layer, 0.55f);

            var winners = players.Where(p => p.isSeated).OrderByDescending(p => p.HoldsKey).ToList();
            var losers = players.Where(p => !p.isSeated).ToList();

            // The sign
            RectTransform sign = Px(layer, "Sign", 510, 22, 900, 164);
            Image signImage = sign.gameObject.AddComponent<Image>();
            signImage.sprite = ArtKit.Get("Lobby/sign");
            if (signImage.sprite == null) Rounded(signImage, Paper, 12);
            signImage.raycastTarget = false;
            var signText = SundownFonts.UseTitle(NewText("Title", sign, 60, FontStyles.Normal, TextAlignmentOptions.Center, new Vector2(0f, 0.35f), new Vector2(1f, 0.85f), Vector2.zero, Vector2.zero));
            signText.text = winners.Count > 0 ? "SAFE IN THE BUNKER" : "NOBODY MADE IT";
            signText.color = Ink;
            var signSub = NewText("Sub", sign, 18, FontStyles.Normal, TextAlignmentOptions.Center, new Vector2(0f, 0.12f), new Vector2(1f, 0.35f), Vector2.zero, Vector2.zero);
            signSub.text = $"DAY {view.SundownDay} · SUNDOWN · {view.BunkerCapacity} SEATS{(winners.Count >= view.BunkerCapacity ? (view.BunkerCapacity == 2 ? ", BOTH TAKEN" : ", ALL TAKEN") : "")}";
            signSub.characterSpacing = 4f;
            signSub.color = new Color32(0x5A, 0x4A, 0x3A, 255);
            parts.pops.Add((sign, 0f, new Vector2(0f, 60f)));

            // The winners, under the lamp, each on a plaque with why
            float spacing = winners.Count >= 3 ? 380f : 470f; // three fit between the list on the left and the cans card
            float first = 960f - spacing * (winners.Count - 1) / 2f;
            for (int i = 0; i < winners.Count; i++)
            {
                PlayerData w = winners[i];
                int seat = players.IndexOf(w) + 1;
                float x = first + i * spacing;
                float tall = winners.Count >= 3 ? 450f : 520f; // three stand a little smaller so their frames still show
                RectTransform wallFrame = HangFrame(layer, w, x, winners.Count >= 3 ? 470f : 540f, tall); // their frame, behind them on the wall
                parts.pops.Add((wallFrame, 0.1f + i * 0.3f, new Vector2(0f, 40f)));
                Puppet puppet = Puppet.Create(layer, new Vector2(x / 1920f, 262f / 1080f), seat, tall, seat % 2 == 0, false,
                    PlayerLook.For(w.playerName), PlayerLook.WearFor(w.playerName));
                parts.pops.Add(((RectTransform)puppet.transform, 0.2f + i * 0.3f, new Vector2(0f, -60f)));
                RectTransform plaque = Plaque(layer, x, w.playerName.ToUpperInvariant() + (w == me ? " · YOU" : ""),
                    w.HoldsKey ? "Held the Bunker Key" : $"{w.SupplyKinds} kinds of Supply");
                parts.pops.Add((plaque, 0.6f + i * 0.2f, new Vector2(0f, -30f)));
            }
            if (winners.Count > 0)
            {
                RectTransform ribbon = Px(layer, "Ribbon", 960 - 160, 270, 320, 70);
                ribbon.localEulerAngles = new Vector3(0f, 0f, -4f);
                Image ribbonImage = ribbon.gameObject.AddComponent<Image>();
                ribbonImage.color = new Color32(0xB8, 0x32, 0x2A, 255);
                var edge = ribbon.gameObject.AddComponent<Outline>();
                edge.effectColor = Ink;
                edge.effectDistance = new Vector2(3f, -3f);
                var ribbonText = SundownFonts.UseTitle(NewText("Text", ribbon, 36, FontStyles.Normal, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, 4f)));
                ribbonText.text = winners.Count == 1 ? "LONE SURVIVOR" : "SURVIVORS";
                ribbonText.characterSpacing = 4f;
                ribbonText.color = Yellow;
                if (winners.Count == 1) ribbon.anchoredPosition = new Vector2(300f, 0f);
                parts.pops.Add((ribbon, 1.0f, new Vector2(0f, 30f)));
            }

            // Who didn't make it, and why
            if (losers.Count > 0)
            {
                float rowH = 86f;
                RectTransform list = Px(layer, "DidntMakeIt", 56, 220, 360, 64 + rowH * losers.Count);
                Rounded(list.gameObject.AddComponent<Image>(), new Color(0.08f, 0.05f, 0.04f, 0.88f), 12).raycastTarget = false;
                var listEdge = list.gameObject.AddComponent<Outline>();
                listEdge.effectColor = new Color32(0x6A, 0x4A, 0x3A, 255);
                listEdge.effectDistance = new Vector2(2f, -2f);
                var head = SundownFonts.UseTitle(NewText("Title", list, 28, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -54f), new Vector2(-16f, -12f)));
                head.text = "DIDN'T MAKE IT";
                head.color = new Color32(0xE0, 0x7A, 0x5F, 255);
                for (int i = 0; i < losers.Count; i++)
                {
                    PlayerData l = losers[i];
                    var row = NewRect(l.playerName, list, new Vector2(0f, 1f), Vector2.one, new Vector2(16f, -60f - rowH * (i + 1)), new Vector2(-12f, -60f - rowH * i));
                    var line = NewRect("Line", row, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -1f), Vector2.zero);
                    line.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);
                    var photo = NewRect("Photo", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -32f), new Vector2(64f, 32f));
                    Image disc = photo.gameObject.AddComponent<Image>();
                    disc.sprite = CircleSprite();
                    disc.color = new Color32(0x3A, 0x2A, 0x22, 255);
                    photo.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                    int seat = players.IndexOf(l) + 1;
                    Puppet bust = Puppet.Create(photo, new Vector2(0.5f, 0f), seat, 140f, seat % 2 == 0, false, PlayerLook.For(l.playerName), PlayerLook.WearFor(l.playerName));
                    ((RectTransform)bust.transform).anchoredPosition = new Vector2(0f, -54f);
                    bust.enabled = false;
                    foreach (Graphic g in bust.GetComponentsInChildren<Graphic>()) g.color = Color.Lerp(g.color, new Color(0.35f, 0.33f, 0.32f, g.color.a), 0.55f);
                    var text = NewText("Text", row, 15, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, Vector2.zero, Vector2.one, new Vector2(78f, 0f), Vector2.zero);
                    (string word, string why, _) = Verdict(l, 0);
                    text.text = $"<b><size=130%>{l.playerName.ToUpperInvariant()}{(l == me ? "  · YOU" : "")}</size></b>\n{Title(word)}  <color=#B8A890>{why}</color>";
                    text.color = new Color32(0xE8, 0xDC, 0xC6, 255);
                    parts.pops.Add((row, 1.4f + 0.3f * i, new Vector2(-40f, 0f)));
                }
                parts.pops.Add((list, 1.2f, new Vector2(-60f, 0f)));
            }

            // Your cans
            parts.cansTotal = cansSupply + cansSeat;
            RectTransform card = Px(layer, "Cans", 1530, 220, 330, 230);
            card.localEulerAngles = new Vector3(0f, 0f, 1.5f);
            Rounded(card.gameObject.AddComponent<Image>(), Paper, 10).raycastTarget = false;
            var cardEdge = card.gameObject.AddComponent<Outline>();
            cardEdge.effectColor = Ink;
            cardEdge.effectDistance = new Vector2(2.5f, -2.5f);
            var cardTitle = SundownFonts.UseTitle(NewText("Title", card, 28, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), Vector2.one, new Vector2(22f, -54f), new Vector2(-16f, -14f)));
            cardTitle.text = "CANS BROUGHT HOME";
            cardTitle.color = Ink;
            parts.cans = SundownFonts.UseTitle(NewText("Count", card, 60, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), Vector2.one, new Vector2(22f, -128f), new Vector2(-16f, -56f)));
            parts.cans.text = "+0";
            parts.cans.color = new Color32(0x3E, 0x7A, 0x34, 255);
            var canIcon = NewRect("Can", card, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-96f, -126f), new Vector2(-30f, -60f));
            Image canImage = canIcon.gameObject.AddComponent<Image>();
            canImage.sprite = Wardrobe.CanIcon;
            canImage.preserveAspect = true;
            canImage.raycastTarget = false;
            if (canImage.sprite == null) canImage.color = Color.clear;
            var breakdown = NewText("Why", card, 17, FontStyles.Normal, TextAlignmentOptions.TopLeft, Vector2.zero, Vector2.one, new Vector2(22f, 12f), new Vector2(-16f, -132f));
            string streak = StreakLine();
            breakdown.text = $"1 per Supply card kept · {cansSupply}\nReached the bunker · {cansSeat}" +
                             $"\n<color=#5A4A3A>You have {Wardrobe.Cans} cans{(streak.Length > 0 ? " · " + streak : "")}</color>";
            breakdown.color = Ink;
            parts.pops.Add((card, 1.8f, new Vector2(60f, 0f)));

            // Buttons
            var buttons = new GameObject("Buttons", typeof(RectTransform)).GetComponent<RectTransform>();
            buttons.SetParent(layer, false);
            buttons.anchorMin = Vector2.zero;
            buttons.anchorMax = Vector2.one;
            buttons.offsetMin = buttons.offsetMax = Vector2.zero;
            bool online = NetworkGameBridge.IsOnline;
            PaperButton(buttons, "UI3/btn_small", online ? "LEAVE TABLE" : "MAIN MENU", 30, online ? 730 : 560, 960, online ? 460 : 300, 92, OnBackToMenuPressed);
            if (!online) PaperButton(buttons, "UI3/btn_play", "PLAY AGAIN", 42, 900, 944, 460, 112, OnPlayAgainPressed);
            parts.pops.Add((buttons, 2.4f, new Vector2(0f, -30f)));

            ArtKit.Full(layer, "ScreenFrame", ArtKit.Get("UI3/screen_frame"));
            foreach ((RectTransform rect, _, _) in parts.pops)
            {
                Group(rect.gameObject).alpha = 0f;
            }
            return layer;
        }

        private static string Title(string word) => $"<b>{word}</b>";

        /// <summary>
        /// A player's character in their mirror frame (Wardrobe.Look.frame; the vanity mirror if they have none), the way
        /// the main menu's mirror shows yours: glass, head and shoulders, then the frame on top. The top edge sits at
        /// `top` px from the parent's top.
        /// </summary>
        private static RectTransform FramedPortrait(RectTransform parent, PlayerData player, int seat, float height, float top)
        {
            float width = height * 520f / 720f; // the frames' art size
            var frame = NewRect("Frame", parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-width / 2f, top - height), new Vector2(width / 2f, top));
            Wardrobe.Look wear = PlayerLook.WearFor(player.playerName);
            Sprite glassArt = ArtKit.Get("UI3/mirror_back");
            Image glass = ArtKit.Full(frame, "Glass", glassArt);
            if (glassArt == null) { glass.sprite = CircleSprite(); glass.color = new Color32(0x2A, 0x33, 0x38, 255); }
            glass.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            Puppet bust = Puppet.Create(glass.transform, new Vector2(0.5f, (720f - 665f) / 720f), seat, height * 470f / 720f, seat % 2 == 0, false,
                PlayerLook.For(player.playerName), wear);
            if (bust != null) bust.enabled = false; // a still portrait
            Image art = ArtKit.Full(frame, "FrameArt", Wardrobe.FrameSprite(wear != null ? wear.frame : Wardrobe.DefaultFrame));
            art.raycastTarget = false;
            return frame;
        }

        /// <summary>The winner's mirror frame hung on the bunker wall behind them, so it rings their head and shoulders.</summary>
        private static RectTransform HangFrame(RectTransform layer, PlayerData player, float x, float h, float puppetHeight)
        {
            Wardrobe.Look wear = PlayerLook.WearFor(player.playerName);
            float w = h * 520f / 720f;
            float bottom = 262f + puppetHeight * 0.66f - h / 2f; // centred on the standing puppet's chest and head
            var frame = NewRect("WallFrame", layer, new Vector2(x / 1920f, 0f), new Vector2(x / 1920f, 0f), new Vector2(-w / 2f, bottom), new Vector2(w / 2f, bottom + h));
            Image glass = ArtKit.Full(frame, "Glass", ArtKit.Get("UI3/mirror_back"));
            if (glass.sprite == null) glass.color = new Color(0f, 0f, 0f, 0f);
            else glass.color = new Color(0.75f, 0.78f, 0.8f, 1f); // the glass in the lamp's shade
            Image art = ArtKit.Full(frame, "FrameArt", Wardrobe.FrameSprite(wear != null ? wear.frame : Wardrobe.DefaultFrame));
            art.raycastTarget = false;
            var shadow = art.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            shadow.effectDistance = new Vector2(8f, -10f);
            return frame;
        }

        private static RectTransform Plaque(RectTransform layer, float x, string name, string why)
        {
            var plaque = NewRect("Plaque", layer, new Vector2(x / 1920f, 0f), new Vector2(x / 1920f, 0f), new Vector2(-180f, 150f), new Vector2(180f, 268f));
            Image plate = plaque.gameObject.AddComponent<Image>();
            plate.sprite = ArtKit.Get("UI3/plaque");
            if (plate.sprite == null) Rounded(plate, Paper, 10);
            plate.raycastTarget = false;
            var title = SundownFonts.UseTitle(NewText("Name", plaque, 34, FontStyles.Normal, TextAlignmentOptions.Center, new Vector2(0f, 0.45f), new Vector2(1f, 0.86f), new Vector2(30f, 0f), new Vector2(-30f, 0f)));
            title.text = name;
            title.color = Ink;
            title.enableAutoSizing = true;
            title.fontSizeMin = 16f;
            title.fontSizeMax = 34f;
            var small = NewText("Why", plaque, 15, FontStyles.Bold, TextAlignmentOptions.Center, new Vector2(0f, 0.2f), new Vector2(1f, 0.45f), Vector2.zero, Vector2.zero);
            small.text = why;
            small.color = new Color32(0x2A, 0x1C, 0x14, 255);
            return plaque;
        }

        private IEnumerator Reveal(RectTransform bunker)
        {
            float start = Time.unscaledTime;
            foreach ((RectTransform rect, float delay, Vector2 from) in parts.pops)
                StartCoroutine(PopIn(rect, delay, from));
            yield return new WaitForSecondsRealtime(2.3f);
            // Count the cans up
            for (int i = 1; i <= parts.cansTotal; i++)
            {
                parts.cans.text = $"+{i}";
                parts.cans.rectTransform.localScale = Vector3.one * 1.25f;
                Sfx.Play("can_tick", 0.6f);
                StartCoroutine(Over(0.12f, k => parts.cans.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, k), false));
                yield return new WaitForSecondsRealtime(Mathf.Clamp(1.4f / parts.cansTotal, 0.06f, 0.15f));
            }
        }

        private IEnumerator PopIn(RectTransform rect, float delay, Vector2 from)
        {
            if (rect == null) yield break;
            CanvasGroup g = rect.GetComponent<CanvasGroup>();
            Vector2 home = rect.anchoredPosition;
            rect.anchoredPosition = home + from;
            yield return new WaitForSecondsRealtime(delay);
            yield return Over(0.45f, k =>
            {
                if (rect == null) return;
                g.alpha = Mathf.Clamp01(k * 2f);
                rect.anchoredPosition = Vector2.LerpUnclamped(home + from, home, Back(k));
            }, false);
        }

        // ---------- Small builders ----------

        /// <summary>Darkens the edges (strength 0..1); returns the vignette so callers can fade it.</summary>
        private static RawImage Vignette(RectTransform parent, float strength)
        {
            var rect = NewRect("Vignette", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = VignetteTexture();
            image.color = new Color(1f, 1f, 1f, strength);
            image.raycastTarget = false;
            return image;
        }

        private static CanvasGroup Group(GameObject target)
        {
            CanvasGroup group = target.GetComponent<CanvasGroup>();
            return group != null ? group : target.AddComponent<CanvasGroup>();
        }

        private static RectTransform Px(Transform parent, string name, float x, float y, float w, float h)
            => NewRect(name, parent, new Vector2(x / 1920f, 1f - (y + h) / 1080f), new Vector2((x + w) / 1920f, 1f - y / 1080f), Vector2.zero, Vector2.zero);

        private static TextMeshProUGUI Label(Transform parent, string name, float size, bool title, TextAlignmentOptions align,
            float x, float y, float w, float h, Color color)
        {
            RectTransform box = Px(parent, name, x, y, w, h);
            var text = NewText("Text", box, size, FontStyles.Normal, align, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (title) SundownFonts.UseTitle(text);
            text.color = color;
            return text;
        }

        private static Button PaperButton(Transform parent, string sprite, string text, float size, float x, float y, float w, float h, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rect = Px(parent, text, x, y, w, h);
            Image image = rect.gameObject.AddComponent<Image>();
            Sprite art = ArtKit.Get(sprite);
            if (art != null) ArtKit.Skin(image, art);
            else Rounded(image, UITheme.Brick, 14);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = Tints(Color.white);
            button.onClick.AddListener(onClick);
            rect.gameObject.AddComponent<MenuButtonFx>();
            var label = SundownFonts.UseTitle(NewText("Label", rect, size, FontStyles.Normal, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(12f, 8f), new Vector2(-12f, 0f)));
            label.text = text;
            label.color = new Color32(0xF4, 0xEC, 0xD2, 255);
            return button;
        }
    }
}
