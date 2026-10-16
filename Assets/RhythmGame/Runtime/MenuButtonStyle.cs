using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>One button system for menus, transitions and the gameplay HUD.</summary>
    public static class MenuButtonStyle
    {
        public const float Radius = 16;
        public const float Height = 90;
        public static readonly Color Ink = new Color(.97f, .96f, .94f);
        public static readonly Color SettingsInk = new Color(1f, .94f, .85f);
        public static readonly Color SettingsAccent = new Color(.94f, .42f, .33f);
        public static readonly Color SettingsDarkInk = new Color(.16f, .08f, .055f);

        // Both the settings workbench and calibration use these shapes, icons and states.
        public static Button CreateSettings(RectTransform rect, string caption, Font font, UnityAction action,
            PauseActionIconGraphic.Symbol? symbol = null, bool primary = false, bool round = false)
        {
            var surface = rect.gameObject.AddComponent<MenuSurfaceGraphic>();
            if (round) surface.Radius = Mathf.Min(rect.rect.width, rect.rect.height) / 2;
            else surface.CornerCut = Mathf.Min(32, rect.rect.height * .24f);
            surface.color = Color.white;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(action);
            var colors = button.colors;
            colors.normalColor = primary ? SettingsAccent : new Color(.20f, .16f, .135f);
            colors.highlightedColor = primary ? new Color(1f, .57f, .44f) : new Color(.29f, .225f, .185f);
            colors.selectedColor = colors.normalColor;
            colors.pressedColor = primary ? new Color(.78f, .34f, .25f) : new Color(.14f, .10f, .08f);
            colors.disabledColor = primary ? new Color(.56f, .49f, .42f) : new Color(.25f, .22f, .195f);
            colors.fadeDuration = .1f;
            button.colors = colors;
            surface.CrossFadeColor(colors.normalColor, 0, true, true);
            bool hasCaption = !string.IsNullOrEmpty(caption);
            Color ink = primary ? SettingsDarkInk : SettingsInk;
            if (symbol.HasValue)
            {
                var icon = Child("Icon", rect).gameObject.AddComponent<PauseActionIconGraphic>();
                icon.Shape = symbol.Value;
                icon.color = ink;
                icon.raycastTarget = false;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(hasCaption ? 0 : .5f, .5f);
                icon.rectTransform.sizeDelta = Vector2.one * 36;
                icon.rectTransform.anchoredPosition = new Vector2(hasCaption ? 38 : 0, 0);
            }
            if (hasCaption)
            {
                var label = Child("Caption", rect).gameObject.AddComponent<Text>();
                label.font = font;
                label.text = caption;
                label.fontSize = 32;
                label.fontStyle = FontStyle.Bold;
                label.color = ink;
                label.alignment = TextAnchor.MiddleCenter;
                label.raycastTarget = false;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 28;
                label.resizeTextMaxSize = 32;
                label.rectTransform.offsetMin = new Vector2(symbol.HasValue ? 68 : 12, 4);
                label.rectTransform.offsetMax = new Vector2(-12, -4);
            }
            return button;
        }

        public static Button Create(RectTransform rect, string caption, Font font, UnityAction action,
            PauseActionIconGraphic.Symbol? symbol = null, bool primary = false, bool card = false)
        {
            var surface = rect.gameObject.AddComponent<MenuSurfaceGraphic>();
            surface.Radius = Radius;
            surface.color = Color.white;
            surface.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(action);
            var colors = button.colors;
            colors.normalColor = primary ? new Color(.16f, .17f, .18f, .97f) : new Color(.045f, .05f, .055f, .92f);
            colors.highlightedColor = new Color(.25f, .26f, .27f, .98f);
            colors.pressedColor = new Color(.09f, .10f, .11f, 1);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(.055f, .06f, .065f, .55f);
            colors.fadeDuration = .12f;
            button.colors = colors;
            // New screens must start in their final normal color, without a white first-frame flash.
            surface.CrossFadeColor(colors.normalColor, 0, true, true);
            if (!card)
            {
                var frame = Child("Frame", rect).gameObject.AddComponent<MenuSurfaceGraphic>();
                frame.Radius = Radius;
                frame.BorderWidth = primary ? 2 : 1.5f;
                frame.color = new Color(Ink.r, Ink.g, Ink.b, primary ? .85f : .35f);
                frame.raycastTarget = false;
            }
            bool hasCaption = !string.IsNullOrEmpty(caption);
            if (symbol.HasValue)
            {
                var icon = Child("Icon", rect).gameObject.AddComponent<PauseActionIconGraphic>();
                icon.Shape = symbol.Value;
                icon.color = Ink;
                icon.raycastTarget = false;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(hasCaption ? 0 : .5f, .5f);
                float size = hasCaption ? 42 : Mathf.Min(rect.rect.width, rect.rect.height) * .68f;
                icon.rectTransform.sizeDelta = new Vector2(size, size);
                icon.rectTransform.anchoredPosition = new Vector2(hasCaption ? 39 : 0, 0);
            }
            if (hasCaption)
            {
                var label = Child("Caption", rect).gameObject.AddComponent<Text>();
                label.font = font;
                label.text = caption;
                label.fontSize = 32;
                label.color = Ink;
                label.alignment = symbol.HasValue ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                label.raycastTarget = false;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 26;
                label.resizeTextMaxSize = 32;
                label.rectTransform.offsetMin = new Vector2(symbol.HasValue ? 72 : 20, 8);
                label.rectTransform.offsetMax = new Vector2(-20, -8);
            }
            return button;
        }

        private static RectTransform Child(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
    }
}
