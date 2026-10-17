using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Persistent song sleeves: only the UI moves over the selected song's video.</summary>
    public sealed class SongSelectionFanView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private sealed class Sleeve
        {
            public int Index, Offset;
            public RectTransform Root;
            public Button Button;
            public CanvasGroup Group;
            public MenuSurfaceGraphic Edge;
            public Pose From, Current, To;
            public float Elapsed, Duration;
            public bool Retiring;
        }

        private struct Pose
        {
            public Vector2 Position;
            public float Scale, Angle, Alpha;
        }

        private readonly List<Sleeve> sleeves = new List<Sleeve>();
        private readonly Dictionary<int, int> visible = new Dictionary<int, int>();
        private RhythmGameController game;
        private RectTransform page;
        private Canvas canvas;
        private Font font;
        private Text title, artist, position, best, brand;
        private Button menu, previous, next, play;
        private MenuSurfaceGraphic footer;
        private Vector2 layoutSize, fanCenter;
        private float layoutScale, density, sleeveWidth, spacing, suppressedClickUntil, visualScale = 1;
        private int selected = -1, pendingDirection, tickFrame = -1;
        private int heldDirection, heldPointer = int.MinValue, keyboardDirection, dragPointer = int.MinValue;
        private float holdAt, keyboardAt;
        private bool repeated, compact, dragging;
        private Vector2 dragStart;
        public MenuCharacterView Characters { get; private set; }
        private bool CanInteract => game != null && game.State == PlayState.Ready && !game.IsTransitioning;

        public void Initialize(RhythmGameController controller, Font menuFont, Texture2D characters)
        {
            game = controller;
            font = menuFont;
            page = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            var swipeSurface = gameObject.AddComponent<Image>();
            swipeSurface.color = Color.clear;
            swipeSurface.raycastTarget = true;
            footer = Surface("Mobile controls panel", page, new Color(.08f, .065f, .06f, .92f), 26);
            menu = Action("Menu", "", game.ShowMenu, PauseActionIconGraphic.Symbol.Menu);
            menu.GetComponentInChildren<PauseActionIconGraphic>().color = new Color(.94f, .42f, .33f);
            brand = Label("Brand", "GONGGAM", 36, true);
            title = Label("Title", "", 54, true);
            artist = Label("Subtitle", "", 28);
            artist.color = new Color(.91f, .85f, .76f);
            position = Label("Selection index", "", 28);
            best = Label("Best", "", 24);
            best.color = new Color(.91f, .85f, .76f);
            previous = Action("Previous song", "", () => NavigateClick(-1), PauseActionIconGraphic.Symbol.Previous);
            next = Action("Next song", "", () => NavigateClick(1), PauseActionIconGraphic.Symbol.Next);
            play = Action("Primary", "플레이", game.StartSong, PauseActionIconGraphic.Symbol.Play, true);
            BindHold(previous, -1);
            BindHold(next, 1);
            if (characters != null)
                Characters = new MenuCharacterView(page, characters, new Rect(0, 0, 420, 140), MenuCharacterMood.Selection);
            RefreshLayout(true);
            RefreshSong(false);
        }

        public void SetDirection(int direction) => pendingDirection = direction < 0 ? -1 : 1;

        public void RefreshSong(bool animate)
        {
            int count = game.SongCount;
            int index = Mathf.Max(0, game.SelectedSongIndex);
            int direction = pendingDirection;
            pendingDirection = 0;
            if (direction == 0 && selected >= 0)
            {
                int difference = index - selected;
                if (count > 2 && Mathf.Abs(difference) > count / 2f) difference -= (difference > 0 ? count : -count);
                direction = difference < 0 ? -1 : 1;
            }
            selected = index;
            visible.Clear();
            int total = Mathf.Max(1, count);
            int shown = Mathf.Min(total, 5);
            int first = -(shown - 1) / 2;
            for (int offset = first; offset < first + shown; offset++)
                visible[(index + offset + total) % total] = offset;

            foreach (var item in visible)
            {
                Sleeve sleeve = sleeves.Find(candidate => candidate.Index == item.Key);
                if (sleeve == null)
                {
                    sleeve = CreateSleeve(item.Key, count > 0 ? game.SongAt(item.Key) : game.SelectedSong);
                    sleeve.Current = AtSlot(animate ? item.Value + direction : item.Value);
                    if (animate) sleeve.Current.Alpha = 0;
                    sleeves.Add(sleeve);
                }
                sleeve.Retiring = false;
                sleeve.Offset = item.Value;
                sleeve.Button.interactable = count > 1;
                sleeve.Group.blocksRaycasts = true;
                sleeve.Edge.color = item.Key == index ? new Color(1f, .60f, .46f) : new Color(1f, .91f, .76f, .48f);
                sleeve.Edge.BorderWidth = item.Key == index ? 4 : 2;
                sleeve.Edge.SetVerticesDirty();
                Animate(sleeve, AtSlot(item.Value), animate);
            }
            foreach (Sleeve sleeve in sleeves)
            {
                if (visible.ContainsKey(sleeve.Index) || sleeve.Retiring) continue;
                sleeve.Retiring = true;
                sleeve.Group.blocksRaycasts = false;
                sleeve.Button.interactable = false;
                Pose target = AtSlot(sleeve.Offset - direction);
                target.Alpha = 0;
                Animate(sleeve, target, animate);
            }
            // Draw the closest sleeve last, without covering the controls or the spectators.
            sleeves.Sort((a, b) => Mathf.Abs(b.Offset).CompareTo(Mathf.Abs(a.Offset)));
            for (int i = 0; i < sleeves.Count; i++) sleeves[i].Root.SetSiblingIndex(i);
            SongChart song = game.SelectedSong;
            title.text = song != null ? song.title : "NEON STEPS";
            artist.text = song != null ? song.artist : "Original synth demo";
            position.text = count > 0 ? (index + 1) + " / " + count : song != null ? "1 / 1" : "DEMO";
            best.text = "BEST  " + game.SelectedBestScore.ToString("N0");
            previous.interactable = next.interactable = count > 1;
            play.interactable = game.CanPlaySelectedSong;
        }

        private Pose AtSlot(int offset)
        {
            int distance = Mathf.Abs(offset);
            return new Pose
            {
                Position = fanCenter + new Vector2(offset * spacing, distance * sleeveWidth * .10f),
                Scale = distance == 0 ? 1 : distance == 1 ? .76f : .56f,
                Angle = offset == 0 ? -7 : -offset * 10,
                Alpha = distance > 2 ? 0 : distance == 0 ? 1 : distance == 1 ? .85f : .62f
            };
        }

        private void Animate(Sleeve sleeve, Pose target, bool animate)
        {
            sleeve.From = sleeve.Current;
            sleeve.To = target;
            sleeve.Elapsed = 0;
            sleeve.Duration = animate ? (heldDirection != 0 || keyboardDirection != 0 ? .18f : .44f) : 0;
            if (!animate) sleeve.Current = target;
            Apply(sleeve);
        }

        public void Tick()
        {
            if (tickFrame == Time.frameCount) return;
            tickFrame = Time.frameCount;
            float delta = Mathf.Min(Time.unscaledDeltaTime, .05f);
            for (int i = sleeves.Count - 1; i >= 0; i--)
            {
                Sleeve sleeve = sleeves[i];
                sleeve.Elapsed += delta;
                float t = sleeve.Duration > 0 ? Mathf.Clamp01(sleeve.Elapsed / sleeve.Duration) : 1;
                float eased = 1 - Mathf.Pow(1 - t, 3);
                sleeve.Current = new Pose
                {
                    Position = Vector2.Lerp(sleeve.From.Position, sleeve.To.Position, eased),
                    Scale = Mathf.Lerp(sleeve.From.Scale, sleeve.To.Scale, eased),
                    Angle = Mathf.LerpAngle(sleeve.From.Angle, sleeve.To.Angle, eased),
                    Alpha = Mathf.Lerp(sleeve.From.Alpha, sleeve.To.Alpha, eased)
                };
                Apply(sleeve);
                if (sleeve.Retiring && t >= 1)
                {
                    sleeve.Root.gameObject.SetActive(false);
                    Destroy(sleeve.Root.gameObject);
                    sleeves.RemoveAt(i);
                }
            }
            if (!CanInteract) { CancelInput(); return; }
            if (heldDirection != 0 && Time.unscaledTime >= holdAt)
            {
                repeated = true;
                holdAt = Time.unscaledTime + .14f;
                game.ChangeSong(heldDirection);
            }
            Keyboard keyboard = Keyboard.current;
            int direction = keyboard == null ? 0 : (keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0);
            if (direction != keyboardDirection)
            {
                keyboardDirection = direction;
                keyboardAt = Time.unscaledTime + .4f;
            }
            // The controller handles the first key press; this view handles only held repeats.
            else if (direction != 0 && Time.unscaledTime >= keyboardAt)
            {
                keyboardAt = Time.unscaledTime + .14f;
                game.ChangeSong(direction);
            }
        }

        private void Apply(Sleeve sleeve)
        {
            sleeve.Root.anchorMin = sleeve.Root.anchorMax = ResponsiveUi.BottomLeft;
            sleeve.Root.pivot = ResponsiveUi.Center;
            sleeve.Root.anchoredPosition = sleeve.Current.Position;
            sleeve.Root.sizeDelta = new Vector2(sleeveWidth, sleeveWidth * 1.25f);
            sleeve.Root.localScale = Vector3.one * sleeve.Current.Scale;
            sleeve.Root.localRotation = Quaternion.Euler(0, 0, sleeve.Current.Angle);
            sleeve.Group.alpha = sleeve.Current.Alpha;
        }

        public void RefreshLayout(bool force = false)
        {
            if (page == null) return;
            page.ForceUpdateRectTransforms();
            Vector2 size = page.rect.size;
            float scale = Mathf.Max(.01f, canvas.scaleFactor);
            float nextDensity = ResponsiveUi.PixelDensity;
            if (!force && size == layoutSize && Mathf.Approximately(layoutScale, scale) && Mathf.Approximately(density, nextDensity)) return;
            if (size.x <= 0 || size.y <= 0) return;
            layoutSize = size; layoutScale = scale; density = nextDensity;
            float w = size.x, h = size.y;
            visualScale = Mathf.Sqrt(w / 1672f * h / 941f);
            float margin = Mathf.Max(32, 16 * density / scale);
            float smallButton = Mathf.Max(88 * visualScale, 48 * density / scale);
            float buttonHeight = Mathf.Max(104 * visualScale, 56 * density / scale);
            float gap = Mathf.Max(18 * visualScale, 8 * density / scale);
            // Choose the stacked fallback only when the actual controls cannot fit.
            // A Fold's aspect ratio or reported DPI alone must not change the design.
            compact = w < h || w < margin * 2 + buttonHeight * 5 + gap * 4;
            Place(menu, w - margin - smallButton, margin, smallButton, smallButton);
            Place(brand.rectTransform, margin, margin, w * .25f, smallButton);
            float titleHeight = FontSize(50, 20) * 2.4f;
            float line = FontSize(28, 15) * 1.4f;
            float characterWidth;
            Vector2 characterCenter;
            footer.gameObject.SetActive(compact);
            if (compact)
            {
                float panelHeight = titleHeight + line + buttonHeight + gap * 3;
                float panelTop = h - margin - panelHeight;
                Place(footer.rectTransform, margin, panelTop, w - margin * 2, panelHeight);
                Place(title.rectTransform, margin + gap, panelTop + gap, w - margin * 2 - gap * 2, titleHeight);
                Place(artist.rectTransform, margin + gap, panelTop + gap + titleHeight, w * .48f, line);
                Place(position.rectTransform, w * .58f, panelTop + gap + titleHeight, w * .17f, line);
                Place(best.rectTransform, w * .76f, panelTop + gap + titleHeight, w - margin - gap - w * .76f, line);
                float y = h - margin - gap - buttonHeight;
                float side = Mathf.Max(buttonHeight, (w - margin * 2 - gap * 4) * .22f);
                Place(previous, margin + gap, y, side, buttonHeight);
                Place(next, w - margin - gap - side, y, side, buttonHeight);
                Place(play, margin + gap * 2 + side, y, w - margin * 2 - gap * 4 - side * 2, buttonHeight);
                float available = Mathf.Max(180, panelTop - margin - smallButton - gap * 2);
                sleeveWidth = Mathf.Min(w * .23f, available * .50f);
                spacing = sleeveWidth * .68f;
                fanCenter = new Vector2(w * .5f, h - panelTop + gap + sleeveWidth * .68f);
                characterWidth = Mathf.Min(420, sleeveWidth * 1.35f);
                characterCenter = fanCenter + new Vector2(-sleeveWidth * 1.15f, sleeveWidth * .94f);
            }
            else
            {
                sleeveWidth = Mathf.Min(250 * visualScale, w * .17f);
                spacing = sleeveWidth * .65f;
                fanCenter = new Vector2(w * .29f, margin + buttonHeight + sleeveWidth * .65f);
                float rightX = w * .60f, rightWidth = w - rightX - margin;
                float bottomLineY = h - margin - line;
                float playY = bottomLineY - gap - buttonHeight;
                float artistY = playY - gap - line;
                Place(title.rectTransform, rightX, artistY - gap - titleHeight, rightWidth, titleHeight);
                Place(artist.rectTransform, rightX, artistY, rightWidth, line);
                float playWidth = Mathf.Min(rightWidth, Mathf.Max(300 * visualScale, buttonHeight * 2.6f));
                Place(play, w - margin - playWidth, playY, playWidth, buttonHeight);
                Place(previous, margin, h - margin - buttonHeight, buttonHeight, buttonHeight);
                Place(next, rightX - gap - buttonHeight, h - margin - buttonHeight, buttonHeight, buttonHeight);
                Place(position.rectTransform, rightX, h - margin - line, rightWidth * .35f, line);
                Place(best.rectTransform, rightX + rightWidth * .4f, h - margin - line, rightWidth * .6f, line);
                characterWidth = Mathf.Min(360 * visualScale, w * .25f);
                characterCenter = fanCenter + new Vector2(-sleeveWidth * .8f, sleeveWidth * .96f);
            }
            title.alignment = compact ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            artist.alignment = compact ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            position.alignment = compact ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            best.alignment = TextAnchor.MiddleRight;
            SetFont(title, 50, 20); SetFont(artist, 28, 15); SetFont(position, 28, 15); SetFont(best, 24, 12); SetFont(brand, 36, 18);
            foreach (Button button in new[] { menu, previous, next, play }) ResizeButton(button);
            if (Characters != null)
            {
                // The character pieces were authored at 420 x 140; scale their parent uniformly.
                Place(Characters.Root, characterCenter.x - 210, h - characterCenter.y - 70, 420, 140);
                Characters.Root.localScale = Vector3.one * (characterWidth / 420);
            }
            foreach (Sleeve sleeve in sleeves)
            {
                Pose pose = AtSlot(sleeve.Offset);
                if (sleeve.Retiring) pose.Alpha = 0;
                Animate(sleeve, pose, false);
            }
        }

        private Sleeve CreateSleeve(int index, SongChart song)
        {
            RectTransform rect = Child("Song " + index, page);
            rect.sizeDelta = new Vector2(sleeveWidth, sleeveWidth * 1.25f);
            var button = MenuButtonStyle.Create(rect, "", font, () =>
            {
                if (CanInteract && !dragging && Time.unscaledTime >= suppressedClickUntil) game.SelectSong(index);
            }, card: true);
            button.colors = new ColorBlock { normalColor = Color.white, highlightedColor = Color.white,
                selectedColor = Color.white, pressedColor = new Color(.8f, .8f, .8f), disabledColor = Color.white,
                colorMultiplier = 1, fadeDuration = .1f };
            button.targetGraphic.CrossFadeColor(Color.white, 0, true, true);
            var mask = Child("Cover mask", rect);
            mask.offsetMin = Vector2.one * 5;
            mask.offsetMax = -Vector2.one * 5;
            var surface = mask.gameObject.AddComponent<MenuSurfaceGraphic>();
            surface.color = new Color(.20f, .18f, .20f);
            surface.Radius = 10;
            surface.raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (song != null && song.menuThumbnail != null)
            {
                var image = Child("Cover", mask).gameObject.AddComponent<RawImage>();
                image.texture = song.menuThumbnail;
                image.raycastTarget = false;
                float aspect = (float)song.menuThumbnail.width / song.menuThumbnail.height;
                if (aspect > .8f) { float crop = .8f / aspect; image.uvRect = new Rect((1 - crop) * .5f, 0, crop, 1); }
                else { float crop = aspect / .8f; image.uvRect = new Rect(0, (1 - crop) * .5f, 1, crop); }
            }
            else
            {
                Text fallback = TextAt("Cover title", mask, song != null ? song.title : "NEON STEPS", 32, true);
                fallback.rectTransform.offsetMin = new Vector2(18, 18);
                fallback.rectTransform.offsetMax = new Vector2(-18, -18);
            }
            var edge = Surface("Selection frame", rect, Color.white, 12);
            edge.BorderWidth = 3;
            return new Sleeve { Index = index, Root = rect, Button = button, Edge = edge, Group = rect.gameObject.AddComponent<CanvasGroup>() };
        }

        private void BindHold(Button button, int direction)
        {
            var trigger = button.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trigger, EventTriggerType.PointerDown, data =>
            {
                var pointer = (PointerEventData)data;
                if (!CanInteract || dragging || !button.interactable || pointer.button != PointerEventData.InputButton.Left || heldDirection != 0) return;
                heldPointer = pointer.pointerId; heldDirection = direction; repeated = false; holdAt = Time.unscaledTime + .4f;
            });
            AddTrigger(trigger, EventTriggerType.PointerUp, data =>
            {
                if (((PointerEventData)data).pointerId == heldPointer) { heldDirection = 0; heldPointer = int.MinValue; }
            });
            AddTrigger(trigger, EventTriggerType.PointerExit, data =>
            {
                if (((PointerEventData)data).pointerId == heldPointer) { heldDirection = 0; heldPointer = int.MinValue; }
            });
        }

        private static void AddTrigger(EventTrigger trigger, EventTriggerType type, UnityAction<BaseEventData> action)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(action);
            trigger.triggers.Add(entry);
        }

        private void NavigateClick(int direction)
        {
            if (repeated) { repeated = false; return; }
            if (CanInteract) game.ChangeSong(direction);
        }

        public void CancelInput()
        {
            heldDirection = keyboardDirection = 0; heldPointer = dragPointer = int.MinValue; repeated = false; dragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!CanInteract || dragging || heldDirection != 0 || eventData.button != PointerEventData.InputButton.Left) return;
            dragging = true; dragPointer = eventData.pointerId; dragStart = eventData.pressPosition;
            eventData.eligibleForClick = false;
        }
        public void OnDrag(PointerEventData eventData) { }
        public void OnEndDrag(PointerEventData eventData)
        {
            if (!dragging || eventData.pointerId != dragPointer) return;
            dragging = false; dragPointer = int.MinValue;
            suppressedClickUntil = Time.unscaledTime + .2f;
            Vector2 delta = eventData.position - dragStart;
            if (CanInteract && Mathf.Abs(delta.x) > 36 * density && Mathf.Abs(delta.x) > Mathf.Abs(delta.y) * 1.2f)
                game.ChangeSong(delta.x < 0 ? 1 : -1);
        }
        private void OnDisable() => CancelInput();
        private void OnApplicationFocus(bool focus) { if (!focus) CancelInput(); }
        private void OnApplicationPause(bool paused) { if (paused) CancelInput(); }

        private Button Action(string name, string caption, UnityAction callback, PauseActionIconGraphic.Symbol? symbol = null, bool primary = false)
        {
            var rect = Child(name, page);
            rect.sizeDelta = new Vector2(160, 104);
            var button = MenuButtonStyle.Create(rect, caption, font, () =>
            {
                if (CanInteract && !dragging && Time.unscaledTime >= suppressedClickUntil) callback();
            }, symbol, primary);
            var colors = button.colors;
            colors.normalColor = primary ? new Color(.94f, .42f, .33f) : new Color(.08f, .065f, .06f, .95f);
            colors.highlightedColor = primary ? new Color(1f, .57f, .44f) : new Color(.27f, .21f, .17f);
            colors.selectedColor = colors.normalColor;
            colors.pressedColor = primary ? new Color(.72f, .29f, .24f) : new Color(.14f, .10f, .08f);
            button.colors = colors;
            button.targetGraphic.CrossFadeColor(colors.normalColor, 0, true, true);
            return button;
        }

        private void ResizeButton(Button button)
        {
            if (button == menu)
            {
                Rect bounds = ((RectTransform)button.transform).rect;
                foreach (var surface in button.GetComponentsInChildren<MenuSurfaceGraphic>())
                {
                    surface.Radius = Mathf.Min(bounds.width, bounds.height) * .5f;
                    surface.SetVerticesDirty();
                }
            }
            Text caption = button.GetComponentInChildren<Text>();
            var icon = button.GetComponentInChildren<PauseActionIconGraphic>();
            if (caption != null)
            {
                SetFont(caption, 32, 16);
                float inset = icon != null ? Mathf.Max(72, 36 * density / layoutScale) : 16;
                caption.rectTransform.offsetMin = new Vector2(inset, 8);
            }
            if (icon != null)
            {
                float size = Mathf.Max(42, 24 * density / layoutScale);
                icon.rectTransform.sizeDelta = Vector2.one * size;
                if (caption != null) icon.rectTransform.anchoredPosition = new Vector2(size * .8f, 0);
            }
        }
        private int FontSize(int authored, int dp) => Mathf.RoundToInt(Mathf.Max(authored * visualScale, dp * density / Mathf.Max(.01f, layoutScale)));
        private void SetFont(Text text, int authored, int dp)
        {
            int size = FontSize(authored, dp);
            text.fontSize = text.resizeTextMaxSize = size;
            text.resizeTextMinSize = Mathf.Max(18, Mathf.RoundToInt(size * .85f));
        }
        private Text Label(string name, string text, int size, bool bold = false) => TextAt(name, page, text, size, bold);
        private Text TextAt(string name, Transform parent, string text, int size, bool bold)
        {
            var label = Child(name, parent).gameObject.AddComponent<Text>();
            label.font = font; label.text = text; label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = new Color(1, .94f, .85f); label.raycastTarget = false;
            label.alignment = TextAnchor.MiddleLeft; label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 20; label.resizeTextMaxSize = size;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }
        private static MenuSurfaceGraphic Surface(string name, Transform parent, Color color, float radius)
        {
            var surface = Child(name, parent).gameObject.AddComponent<MenuSurfaceGraphic>();
            surface.color = color; surface.Radius = radius; surface.raycastTarget = false; return surface;
        }
        private static RectTransform Child(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); ResponsiveUi.Fill(rect); return rect;
        }
        private static void Place(Button button, float x, float y, float width, float height) => Place((RectTransform)button.transform, x, y, width, height);
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = ResponsiveUi.TopLeft; rect.pivot = ResponsiveUi.Center;
            rect.anchoredPosition = new Vector2(x + width * .5f, -y - height * .5f);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
