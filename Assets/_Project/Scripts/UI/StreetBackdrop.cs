using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TDTS.Audio;
using TDTS.Managers;
using static TDTS.UI.SundownArt;

namespace TDTS.UI
{
    /// <summary>
    /// The v3 main-menu backdrop: the Filipino street at sundown (M-A) as painted layers, alive (Andre, Nov 30):
    ///   the jeepney loops: drives in from the right, brakes, idles with exhaust puffs, honks, drives off left;
    ///   the rooster pecks and now and then crows; the cat on the water tank swishes its tail, blinks, sometimes meows;
    ///   the BUKAS sign blinks; the hatch lamp flickers and buzzes; litter blows across the road;
    ///   clouds drift, crows cross the sky, laundry swings; a dog and a tricycle are heard far off.
    /// Every mover has its own sound. A dark wash on each side keeps the buttons and the mirror readable.
    /// Sprites: Resources/StreetV3 (street_base_live + movers from src/street_live.py; old street_base as a fallback).
    /// Reduce motion: everything holds still (the jeepney stays parked), only the sounds of the street remain.
    /// </summary>
    public class StreetBackdrop : MonoBehaviour
    {
        // Boxes in the 1920 x 1080 frame (x, y from the top, w, h), from src/street_live.py
        private static readonly int[] JeepneyBox = { 633, 585, 790, 254 };
        private static readonly int[] WheelBox = { 905, 485, 118, 119 };
        private static readonly Vector2 WheelCentre = new Vector2(960f, 540f);          // where the wheel sprite was drawn
        private static readonly Vector2[] WheelsAt = { new Vector2(749.6f, 808.4f), new Vector2(1251f, 808.4f) };
        private static readonly Vector2 Tailpipe = new Vector2(1420f, 812f);
        // On the open road in front of the jeepney, clear of the menu buttons on the left
        private static readonly int[] RoosterBox = { 922, 872, 153, 140 };
        private static readonly Vector2 RoosterFeet = new Vector2(980f, 993f);
        private static readonly int[] CatBox = { 1598, 266, 48, 48 };
        private static readonly int[] CatEyesBox = { 1611, 283, 20, 6 };
        private static readonly int[] CatTailBox = { 1638, 276, 40, 30 };
        private static readonly Vector2 CatTailRoot = new Vector2(1640f, 304f);
        private static readonly int[] LedBox = { 379, 478, 99, 34 };
        private static readonly Vector2 HatchLamp = new Vector2(1520f, 774f);
        private const float WheelRadius = 39f; // 34 px drawn, scale 1.15

        private RectTransform root, clouds, crows, laundry;
        private RectTransform jeep, rooster, catTail, catEyes, movers;
        private readonly RectTransform[] wheels = new RectTransform[2];
        private Image led;
        private RawImage lampGlow;
        private float lastCrowPhase, nextJeepney, nextDog, nextTricycle;
        private int laundrySide;
        private bool live;

        public static bool Available => ArtKit.Has("StreetV3/street_base");

        public static StreetBackdrop Create(Transform canvas)
        {
            var root = NewRect("StreetBackdrop", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            root.SetAsFirstSibling();
            var backdrop = root.gameObject.AddComponent<StreetBackdrop>();
            backdrop.Build(root);
            Sfx.Ambience(Sfx.Bed.Street); // wind and far-off traffic
            return backdrop;
        }

        private void Build(RectTransform rootRect)
        {
            root = rootRect;
            live = ArtKit.Has("StreetV3/street_base_live") && ArtKit.Has("StreetV3/street_jeepney");
            ArtKit.Full(root, "Street", ArtKit.Get(live ? "StreetV3/street_base_live" : "StreetV3/street_base"));
            clouds = ArtKit.Box(root, "Clouds", ArtKit.Get("StreetV3/street_clouds"), RoomArtLayout.StreetClouds).rectTransform;
            crows = ArtKit.Box(root, "Crows", ArtKit.Get("StreetV3/street_crows"), RoomArtLayout.StreetCrows).rectTransform;
            int[] l = RoomArtLayout.StreetLaundry;
            laundry = ArtKit.Box(root, "Laundry", ArtKit.Get("StreetV3/street_laundry"), l, new Vector2(l[0] + l[2] / 2f, l[1])).rectTransform;

            if (live) BuildMovers();

            // Dark washes behind the buttons (left) and the mirror (right)
            Wash(root, "WashLeft", new Vector2(0f, 0f), new Vector2(0.55f, 1f), 0.78f, true);
            Wash(root, "WashRight", new Vector2(0.6f, 0f), new Vector2(1f, 1f), 0.55f, false);
            ScreenOverlays.Create(root, false); // OV10 warm + OV7 paper

            if (live)
            {
                StartCoroutine(JeepneyLoop());
                StartCoroutine(RoosterLoop());
                StartCoroutine(CatLoop());
                StartCoroutine(LampLoop());
                StartCoroutine(LitterLoop());
            }
            float t = Time.unscaledTime;
            nextDog = t + Random.Range(15f, 30f);
            nextTricycle = t + Random.Range(25f, 50f);
            nextJeepney = live ? float.MaxValue : 0f; // the old far-off jeepney sound only without the live jeepney
        }

        private void BuildMovers()
        {
            movers = NewRect("Movers", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            ArtKit.Box(movers, "Cat", ArtKit.Get("StreetV3/street_cat"), CatBox);
            catTail = ArtKit.Box(movers, "CatTail", ArtKit.Get("StreetV3/street_cat_tail"), CatTailBox, CatTailRoot).rectTransform;
            catEyes = ArtKit.Box(movers, "CatEyes", ArtKit.Get("StreetV3/street_cat_eyes"), CatEyesBox).rectTransform;
            led = ArtKit.Box(movers, "Bukas", ArtKit.Get("StreetV3/street_led"), LedBox);

            lampGlow = Glow(movers, HatchLamp, 260f, new Color(1f, 0.82f, 0.45f, 0.35f));
            rooster = ArtKit.Box(movers, "Rooster", ArtKit.Get("StreetV3/street_rooster"), RoosterBox, RoosterFeet).rectTransform;

            // The jeepney: body with its two wheels as children, so they all move together
            jeep = ArtKit.Box(movers, "Jeepney", ArtKit.Get("StreetV3/street_jeepney"), JeepneyBox).rectTransform;
            Sprite wheel = ArtKit.Get("StreetV3/street_wheel");
            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = WheelsAt[i] - WheelCentre;
                int[] box = { (int)(WheelBox[0] + offset.x), (int)(WheelBox[1] + offset.y), WheelBox[2], WheelBox[3] };
                wheels[i] = ArtKit.Box(movers, $"Wheel{i}", wheel, box, WheelsAt[i]).rectTransform;
                wheels[i].SetParent(jeep, true);
            }
        }

        private static RawImage Glow(Transform parent, Vector2 at, float size, Color color)
        {
            var rect = NewRect("LampGlow", parent, new Vector2(at.x / 1920f, 1f - at.y / 1080f), new Vector2(at.x / 1920f, 1f - at.y / 1080f), Vector2.zero, Vector2.zero);
            rect.sizeDelta = new Vector2(size, size);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = PoolTexture();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static bool Still => GameSettings.ReduceMotion;

        // ---------- The jeepney ----------

        private IEnumerator JeepneyLoop()
        {
            // It starts parked where the painting has it, so the menu opens on the familiar street
            bool first = true;
            while (true)
            {
                if (Still) { SetJeep(0f); yield return new WaitForSecondsRealtime(1f); continue; }

                if (!first)
                {
                    // In from the right, slowing to a stop with a squeal of brakes
                    Sfx.Play("jeep_arrive", 0.6f, 0.02f);
                    yield return Drive(1500f, 0f, 3.8f, k => 1f - (1f - k) * (1f - k));
                }
                first = false;

                // Idles: shakes, puffs, then honks
                float idle = Random.Range(4f, 7f);
                Sfx.Play("jeep_idle", 0.45f, 0.02f);
                for (float t = 0f; t < idle; t += Time.unscaledDeltaTime)
                {
                    jeep.anchoredPosition = new Vector2(0f, Mathf.Sin(Time.unscaledTime * 95f) * 1.2f);
                    if (Random.value < Time.unscaledDeltaTime * 2.2f) StartCoroutine(Puff(false));
                    if (idle - t < 1.1f && idle - t + Time.unscaledDeltaTime >= 1.1f) Sfx.Play("jeep_horn", 0.55f, 0.02f);
                    yield return null;
                }

                // Off to the left, picking up speed, a puff as it pulls away
                Sfx.Play("jeep_leave", 0.6f, 0.02f);
                StartCoroutine(Puff(true));
                StartCoroutine(Puff(true));
                yield return Drive(0f, -1700f, 4.2f, k => k * k);
                yield return new WaitForSecondsRealtime(Random.Range(8f, 16f));
            }
        }

        private float jeepX;

        private void SetJeep(float x)
        {
            float moved = jeepX - x; // leftward is positive: the wheels turn anticlockwise
            jeepX = x;
            jeep.anchoredPosition = new Vector2(x, 0f);
            foreach (RectTransform w in wheels)
                if (w != null) w.localEulerAngles += new Vector3(0f, 0f, moved / WheelRadius * Mathf.Rad2Deg);
        }

        private IEnumerator Drive(float from, float to, float seconds, System.Func<float, float> ease)
        {
            jeepX = from;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                if (Still) break;
                SetJeep(Mathf.Lerp(from, to, ease(t)));
                jeep.anchoredPosition += new Vector2(0f, Mathf.Abs(Mathf.Sin(Time.unscaledTime * 22f)) * 2f); // bumps in the road
                yield return null;
            }
            SetJeep(to);
        }

        /// <summary>A grey puff from the tailpipe that grows, drifts up and back, and fades.</summary>
        private IEnumerator Puff(bool big)
        {
            Vector2 start = Tailpipe + new Vector2(jeepX, 0f);
            var puff = NewRect("Puff", movers, new Vector2(start.x / 1920f, 1f - start.y / 1080f), new Vector2(start.x / 1920f, 1f - start.y / 1080f), Vector2.zero, Vector2.zero);
            puff.SetSiblingIndex(jeep.GetSiblingIndex());
            var image = puff.gameObject.AddComponent<RawImage>();
            image.texture = PoolTexture();
            image.raycastTarget = false;
            float size = big ? 90f : 50f, life = big ? 1.6f : 1.1f;
            Vector2 drift = new Vector2(Random.Range(40f, 90f), Random.Range(30f, 60f));
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / life)
            {
                puff.sizeDelta = Vector2.one * Mathf.Lerp(size * 0.3f, size, Mathf.Sqrt(t));
                puff.anchoredPosition = drift * t;
                image.color = new Color(0.35f, 0.33f, 0.32f, 0.55f * (1f - t));
                yield return null;
            }
            Destroy(puff.gameObject);
        }

        // ---------- The rooster ----------

        private IEnumerator RoosterLoop()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(Random.Range(3f, 7f));
                if (Still) continue;
                if (Random.value < 0.3f)
                {
                    // Crows: stretches up and back, holds, settles
                    Sfx.Play("rooster_crow", 0.55f, 0.03f);
                    yield return Tilt(rooster, 0f, 12f, 0.25f);
                    yield return new WaitForSecondsRealtime(1.3f);
                    yield return Tilt(rooster, 12f, 0f, 0.3f);
                }
                else
                {
                    // Pecks at the ground two or three times
                    int pecks = Random.Range(2, 4);
                    for (int i = 0; i < pecks; i++)
                    {
                        yield return Tilt(rooster, 0f, -22f, 0.09f);
                        yield return Tilt(rooster, -22f, 0f, 0.12f);
                    }
                }
            }
        }

        private static IEnumerator Tilt(RectTransform part, float from, float to, float seconds)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                part.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)));
                yield return null;
            }
            part.localEulerAngles = new Vector3(0f, 0f, to);
        }

        // ---------- The cat, the sign, the lamp, the litter ----------

        private IEnumerator CatLoop()
        {
            float nextBlink = Time.unscaledTime + 2f, nextMeow = Time.unscaledTime + Random.Range(18f, 35f);
            while (true)
            {
                float t = Time.unscaledTime;
                if (!Still) catTail.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 1.3f) * 14f + Mathf.Sin(t * 3.1f) * 4f);
                if (t >= nextBlink)
                {
                    catEyes.localScale = new Vector3(1f, 0.1f, 1f);
                    yield return new WaitForSecondsRealtime(0.14f);
                    catEyes.localScale = Vector3.one;
                    nextBlink = Time.unscaledTime + Random.Range(2.5f, 6f);
                }
                if (t >= nextMeow)
                {
                    Sfx.Play("cat_meow", 0.45f, 0.06f);
                    nextMeow = t + Random.Range(25f, 50f);
                }
                yield return null;
            }
        }

        private IEnumerator LampLoop()
        {
            while (true)
            {
                float t = Time.unscaledTime;
                // The BUKAS (open) sign: on most of the time, a short blink off, sometimes a stutter
                bool off = Mathf.Repeat(t, 2.2f) > 1.95f || (Mathf.Repeat(t * 0.37f, 1f) > 0.97f && Mathf.Repeat(t * 9f, 1f) > 0.5f);
                led.color = off ? new Color(1f, 1f, 1f, 0.15f) : Color.white;
                // The hatch lamp: a steady glow that sometimes flickers, with a buzz
                if (!Still && Random.value < Time.unscaledDeltaTime * 0.08f)
                {
                    Sfx.Play("lamp_buzz", 0.4f, 0.05f);
                    for (int i = 0; i < 6; i++)
                    {
                        lampGlow.color = new Color(1f, 0.82f, 0.45f, Random.Range(0.05f, 0.4f));
                        yield return new WaitForSecondsRealtime(Random.Range(0.04f, 0.1f));
                    }
                }
                lampGlow.color = new Color(1f, 0.82f, 0.45f, 0.32f + Mathf.Sin(t * 5f) * 0.03f);
                yield return null;
            }
        }

        private IEnumerator LitterLoop()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(Random.Range(18f, 35f));
                if (Still) continue;
                Sfx.Play("paper_rustle", 0.5f, 0.1f);
                float y = Random.Range(900f, 1010f);
                var scrap = NewRect("Litter", movers, new Vector2(0f, 1f - y / 1080f), new Vector2(0f, 1f - y / 1080f), Vector2.zero, Vector2.zero);
                scrap.sizeDelta = new Vector2(38f, 26f);
                Rounded(scrap.gameObject.AddComponent<Image>(), new Color32(0xBF, 0xAE, 0x86, 255), 4).raycastTarget = false;
                var edge = scrap.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color32(0x1E, 0x14, 0x11, 255);
                edge.effectDistance = new Vector2(1.5f, -1.5f);
                float seconds = Random.Range(5f, 8f);
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
                {
                    float x = Mathf.Lerp(-60f, 1980f, t) + Mathf.Sin(t * 20f) * 12f;
                    scrap.anchoredPosition = new Vector2(x, Mathf.Abs(Mathf.Sin(t * 14f)) * 26f);
                    scrap.localEulerAngles = new Vector3(0f, 0f, t * 900f);
                    scrap.localScale = new Vector3(1f, Mathf.Lerp(0.4f, 1f, Mathf.Abs(Mathf.Cos(t * 18f))), 1f);
                    yield return null;
                }
                Destroy(scrap.gameObject);
            }
        }

        // ---------- Sounds that follow the old movers, and the far-off street ----------

        private void StreetSounds(float t)
        {
            float crowPhase = Mathf.Repeat(t * 22f, 360f);
            if (crowPhase < lastCrowPhase) Sfx.PlayAny(0.5f, "crow_caw_1", "crow_caw_2");
            lastCrowPhase = crowPhase;

            float swing = Mathf.Sin(t * 1.7f);
            int side = swing > 0.97f ? 1 : swing < -0.97f ? -1 : 0;
            if (side != 0 && side != laundrySide && Random.value < 0.35f) Sfx.Play("laundry_flap", 0.5f, 0.15f);
            if (side != 0) laundrySide = side;

            if (t >= nextJeepney)
            {
                if (nextJeepney > 0f) Sfx.Play("jeepney_far", 0.6f, 0.03f);
                nextJeepney = t + Random.Range(35f, 70f);
            }
            if (t >= nextDog) { Sfx.Play("dog_far", 0.5f, 0.08f); nextDog = t + Random.Range(30f, 60f); }
            if (t >= nextTricycle) { Sfx.Play("tricycle_far", 0.5f, 0.05f); nextTricycle = t + Random.Range(40f, 80f); }
        }

        private static void Wash(Transform parent, string name, Vector2 min, Vector2 max, float strength, bool darkOnLeft)
        {
            var rect = NewRect(name, parent, min, max, Vector2.zero, Vector2.zero);
            var image = rect.gameObject.AddComponent<RawImage>();
            var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 64; x++)
            {
                float t = x / 63f;
                float a = darkOnLeft ? Mathf.Lerp(strength, 0f, Mathf.SmoothStep(0.55f, 1f, t)) : Mathf.Lerp(0f, strength, Mathf.SmoothStep(0f, 0.6f, t));
                tex.SetPixel(x, 0, new Color(0.055f, 0.03f, 0.024f, a));
            }
            tex.Apply();
            image.texture = tex;
            image.raycastTarget = false;
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            StreetSounds(t);
            if (Still) return;
            clouds.anchoredPosition = new Vector2(Mathf.Sin(t * 0.05f) * 45f, 0f);
            crows.anchoredPosition = new Vector2(-Mathf.Repeat(t * 22f, 360f), -Mathf.Repeat(t * 22f, 360f) * 0.12f);
            laundry.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 1.7f) * 1.4f);
        }
    }
}
