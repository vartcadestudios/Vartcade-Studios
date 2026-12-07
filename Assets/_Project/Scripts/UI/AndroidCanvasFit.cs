using UnityEngine;
using UnityEngine.UI;

namespace TDTS.UI
{
    /// <summary>Fits the centred 1920 x 1080 layout inside the Android display's safe area.</summary>
    internal sealed class AndroidCanvasFit : MonoBehaviour
    {
        private CanvasScaler scaler;
        private Vector2 referenceResolution;

        internal static bool Apply(CanvasScaler scaler)
        {
            if (Application.platform != RuntimePlatform.Android || scaler == null) return false;

            var fit = scaler.gameObject.AddComponent<AndroidCanvasFit>();
            fit.scaler = scaler;
            fit.referenceResolution = scaler.referenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            fit.Update();
            return true;
        }

        private void Update()
        {
            Vector2 screen = new Vector2(Screen.width, Screen.height);
            Vector2 centre = screen * 0.5f;
            Rect safe = Screen.safeArea;

            // Keep the board centred so scene controls positioned relative to the canvas still line up.
            float width = 2f * Mathf.Min(centre.x - safe.xMin, safe.xMax - centre.x);
            float height = 2f * Mathf.Min(centre.y - safe.yMin, safe.yMax - centre.y);
            if (width <= 0f || height <= 0f) return;

            scaler.referenceResolution = new Vector2(
                referenceResolution.x * screen.x / Mathf.Min(width, screen.x),
                referenceResolution.y * screen.y / Mathf.Min(height, screen.y));
        }
    }
}
