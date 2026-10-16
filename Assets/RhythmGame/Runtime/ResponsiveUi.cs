using UnityEngine;

namespace Gonggam.Rhythm
{
    /// <summary>Reference positions span the safe viewport; typography retains a uniform scale.</summary>
    public static class ResponsiveUi
    {
        public static readonly Vector2 TopLeft = new Vector2(0, 1);
        public static readonly Vector2 TopRight = Vector2.one;
        public static readonly Vector2 Center = new Vector2(.5f, .5f);
        public static readonly Vector2 CenterLeft = new Vector2(0, .5f);
        public static readonly Vector2 CenterRight = new Vector2(1, .5f);
        public static readonly Vector2 BottomLeft = Vector2.zero;
        public static readonly Vector2 BottomRight = new Vector2(1, 0);
        public static readonly Vector2 BottomCenter = new Vector2(.5f, 0);
        private static readonly Vector2 ReferenceSize = new Vector2(1672, 941);

        // Use physical touch sizes on devices, and a phone-sized viewport in the editor.
        // Some Android displays report no DPI; use the short edge as a fallback.
        public static float PixelDensity => Application.isMobilePlatform && Screen.dpi >= 120 && Screen.dpi <= 800
            ? Screen.dpi / 160f : Mathf.Max(1, Mathf.Min(Screen.width, Screen.height) / 420f);

        public static float TouchUnits(Canvas canvas, float dp = 48) =>
            dp * PixelDensity / Mathf.Max(.01f, canvas.scaleFactor);

        // Settings artwork uses two local units per density-independent pixel.
        public static float PanelScale(Canvas canvas) => TouchUnits(canvas, 1) / 2;

        public static void SetBounds(RectTransform rect, Rect bounds)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = TopLeft;
            rect.anchoredPosition = new Vector2(bounds.x, -bounds.y);
            rect.sizeDelta = bounds.size;
        }

        // Increase readable UI independently of the lane/input coordinate system.
        public static int ReadableFontSize(int authored) => authored >= 90 ? authored :
            Mathf.RoundToInt(authored * (authored <= 32 ? 1.2f : 1.1f));

        // Keep reference-sized controls at a semantic anchor, with a stable inset from that anchor.
        public static void Pin(RectTransform rect, Rect bounds, Vector2 anchor)
        {
            Span(rect, bounds, anchor, anchor);
        }

        // Only axes whose anchors differ stretch. Offsets preserve the authored margins and padding.
        public static void Span(RectTransform rect, Rect bounds, Vector2 min, Vector2 max)
        {
            rect.pivot = Center;
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = new Vector2(bounds.xMin, ReferenceSize.y - bounds.yMax) - Vector2.Scale(min, ReferenceSize);
            rect.offsetMax = new Vector2(bounds.xMax, ReferenceSize.y - bounds.yMin) - Vector2.Scale(max, ReferenceSize);
        }

        public static Rect SafeRect(Rect viewport, Rect safe)
        {
            Rect clipped = Rect.MinMaxRect(Mathf.Max(viewport.xMin, safe.xMin), Mathf.Max(viewport.yMin, safe.yMin),
                Mathf.Min(viewport.xMax, safe.xMax), Mathf.Min(viewport.yMax, safe.yMax));
            return clipped.width > 0 && clipped.height > 0 ? clipped : viewport;
        }

        public static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // Unfolded landscape displays gain height, not a different composition.
        // Keep the authored stage centred without scaling text or touch targets down.
        // Portrait fallback and wider phones retain their existing responsive layout.
        public static void FitLandscapeComposition(RectTransform rect)
        {
            var parent = rect.parent as RectTransform;
            if (parent == null) return;
            parent.ForceUpdateRectTransforms();
            Vector2 size = parent.rect.size;
            float inset = 0;
            if (size.x >= size.y && size.y > 0)
                inset = Mathf.Max(0, (1 - size.x / size.y * ReferenceSize.y / ReferenceSize.x) * .5f);
            rect.anchorMin = new Vector2(0, inset);
            rect.anchorMax = new Vector2(1, 1 - inset);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.ForceUpdateRectTransforms();
        }

        public static void Place(RectTransform rect, Rect bounds)
        {
            rect.anchorMin = new Vector2(bounds.xMin / 1672, 1 - bounds.yMax / 941);
            rect.anchorMax = new Vector2(bounds.xMax / 1672, 1 - bounds.yMin / 941);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // Illustrations and self-contained panels move with the layout without stretching their contents.
        public static void PlaceFixed(RectTransform rect, Rect bounds)
        {
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchorMin = rect.anchorMax = new Vector2(bounds.center.x / 1672, 1 - bounds.center.y / 941);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = bounds.size;
        }

        public static void MirrorSafeArea(RectTransform target, RectTransform source)
        {
            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.offsetMin = target.offsetMax = Vector2.zero;
            target.ForceUpdateRectTransforms();
        }

        public static void PinTop(RectTransform rect, Rect bounds, bool right)
        {
            Pin(rect, bounds, right ? TopRight : TopLeft);
        }
    }
}
