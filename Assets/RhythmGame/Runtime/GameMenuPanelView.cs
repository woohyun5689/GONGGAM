using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Bottom rhythm-pad launcher and independent, task-specific setting controls.</summary>
    public sealed class GameMenuPanelView : IDisposable
    {
        private enum Category { Play, Display, Audio }
        private static readonly Color Ivory = MenuButtonStyle.SettingsInk;
        private static readonly Color Muted = new Color(.73f, .65f, .56f);
        private static readonly Color Coral = MenuButtonStyle.SettingsAccent;
        private static readonly Color Line = new Color(.31f, .25f, .21f);
        private static readonly Color Card = new Color(.13f, .105f, .09f);
        private static readonly Color DarkInk = MenuButtonStyle.SettingsDarkInk;
        private readonly RhythmGameController game;
        private readonly Font font;
        private readonly RectTransform root;
        private readonly CanvasGroup visibility;
        private readonly Image shade;
        private RectTransform frame, body;
        private RectTransform viewport;
        private ScrollRect scroll;
        private Vector2 layoutSize;
        private Category category;
        private bool settingsOpen, returnToMenu;
        private float reveal;
        public bool IsVisible => root.gameObject.activeSelf;

        public GameMenuPanelView(RhythmGameController controller, Transform parent, Font menuFont)
        {
            game = controller;
            font = menuFont;
            root = Child("Menu overlay", parent);
            ResponsiveUi.Fill(root);
            visibility = root.gameObject.AddComponent<CanvasGroup>();
            shade = root.gameObject.AddComponent<Image>();
            var dismiss = root.gameObject.AddComponent<Button>();
            dismiss.targetGraphic = shade;
            dismiss.transition = Selectable.Transition.None;
            dismiss.navigation = new Navigation { mode = Navigation.Mode.None };
            dismiss.onClick.AddListener(game.CloseSettings);
            root.gameObject.SetActive(false);
        }

        public void ShowMenu()
        {
            settingsOpen = false;
            returnToMenu = true;
            BuildFrame("Rhythm pad menu", new Vector2(1536, 580));
            Label(frame, "Title", "메뉴", new Rect(36, 18, 640, 74), 54, Ivory, true);
            Label(frame, "Hint", "나의 리듬에 맞춰 골라보세요", new Rect(38, 94, 900, 38), 24, Muted);
            Action(frame, "Close menu", "", new Rect(1404, 24, 96, 96), game.CloseSettings,
                PauseActionIconGraphic.Symbol.Close, round: true);
            MenuPad("Play settings", "01", "플레이", "노트 속도\n타격 효과", new Rect(36, 190, 256, 326),
                PauseActionIconGraphic.Symbol.Notes, () => ShowCategory(Category.Play));
            MenuPad("Display settings", "02", "화면", "배경 영상 · 밝기\n레인 불투명도", new Rect(312, 170, 256, 346),
                PauseActionIconGraphic.Symbol.Display, () => ShowCategory(Category.Display));
            MenuPad("Audio settings", "03", "음량", "음악\n타격음", new Rect(588, 150, 256, 366),
                PauseActionIconGraphic.Symbol.Audio, () => ShowCategory(Category.Audio));
            MenuPad("Timing calibration", "04", "판정 보정", "판정 타이밍\n오디오 싱크", new Rect(864, 170, 256, 346),
                PauseActionIconGraphic.Symbol.Timing, () =>
                {
                    category = Category.Audio;
                    settingsOpen = true;
                    game.ShowTimingCalibration();
                });
            Button practice = MenuPad("Practice", "PRACTICE", "노트 조작 연습", "탭 · 홀드 · 플릭\n중앙 드래그", new Rect(1140, 130, 360, 386),
                PauseActionIconGraphic.Symbol.Practice, game.ReplayTutorial, true);
            practice.interactable = game.HasChart;
            Label(frame, "Availability", game.HasChart ? "GONGGAM  /  " + Application.version : "플레이 가능한 곡을 선택하면 노트 조작을 연습할 수 있어요.",
                new Rect(38, 539, 1400, 30), 20, Muted);
            CreateScrollBody();
            foreach (string name in new[] { "Play settings", "Display settings", "Audio settings", "Timing calibration", "Practice" })
                frame.Find(name).SetParent(body, false);
            RefreshLayout();
        }

        private Button MenuPad(string name, string index, string caption, string description, Rect bounds,
            PauseActionIconGraphic.Symbol symbol, UnityAction callback, bool primary = false)
        {
            Button button = Action(frame, name, "", bounds, callback, primary: primary);
            var parent = (RectTransform)button.transform;
            Color ink = primary ? DarkInk : Ivory;
            Label(parent, "Index", index, new Rect(24, 22, bounds.width - 48, 30), 19, primary ? DarkInk : Coral, true);
            Icon(parent, "Icon", new Rect(24, 81, 72, 72), symbol, ink);
            Label(parent, "Caption", caption, new Rect(24, bounds.height - 146, bounds.width - 48, 50), 30, ink, true);
            Label(parent, "Description", description, new Rect(24, bounds.height - 88, bounds.width - 48, 62), 22,
                primary ? DarkInk : Muted);
            Surface("Foot", parent, new Rect(24, bounds.height - 8, bounds.width - 48, 3), primary ? DarkInk : Coral, 1);
            return button;
        }

        public void ShowSettings(bool restoreNavigation = false)
        {
            if (!restoreNavigation) returnToMenu = false;
            ShowCategory(category);
        }

        public bool BackToMenu()
        {
            if (!IsVisible || !settingsOpen || !returnToMenu) return false;
            PlayerPrefs.Save();
            ShowMenu();
            return true;
        }

        private void ShowCategory(Category next)
        {
            PlayerPrefs.Save();
            category = next;
            settingsOpen = true;
            BuildFrame("Settings workbench", new Vector2(1536, 840));
            Action(frame, "Back", "", new Rect(36, 24, 96, 96), game.CloseSettings,
                PauseActionIconGraphic.Symbol.Back, round: true);
            string title = category == Category.Play ? "플레이" : category == Category.Display ? "화면" : "음량 · 싱크";
            string subtitle = category == Category.Play ? "속도와 효과를 손끝에 맞춰보세요" : category == Category.Display ? "노트가 잘 보이는 화면을 만들어보세요" : "음악과 타격음의 균형을 맞춰보세요";
            Label(frame, "Section title", title, new Rect(144, 25, 1050, 72), 50, Ivory, true);
            Label(frame, "Section description", subtitle, new Rect(146, 104, 1300, 38), 23, Muted);
            Label(frame, "Brand", "GONGGAM", new Rect(1236, 43, 264, 40), 24, Coral, true).alignment = TextAnchor.MiddleRight;
            CreateScrollBody();
            if (category == Category.Play) PlaySettings();
            else if (category == Category.Display) DisplaySettings();
            else AudioSettings();
            CategoryButton("플레이", Category.Play, 36, PauseActionIconGraphic.Symbol.Notes);
            CategoryButton("화면", Category.Display, 290, PauseActionIconGraphic.Symbol.Display);
            CategoryButton("음량 · 싱크", Category.Audio, 544, PauseActionIconGraphic.Symbol.Audio);
            Label(frame, "Save hint", "닫을 때 자동 저장", new Rect(826, 749, 352, 44), 23, Muted);
            Action(frame, "Done", returnToMenu ? "메뉴로" : "완료", new Rect(1220, 736, 280, 96), game.CloseSettings,
                PauseActionIconGraphic.Symbol.Check, true, true);
            RefreshLayout();
        }

        private void CategoryButton(string caption, Category value, float x, PauseActionIconGraphic.Symbol symbol)
        {
            bool selected = category == value;
            Button button = Action(frame, "Category " + value, caption, new Rect(x, 736, 238, 96),
                () => ShowCategory(value), symbol, selected, true);
            if (!selected) return;
            var colors = button.colors;
            colors.disabledColor = Coral;
            button.colors = colors;
            button.interactable = false;
        }

        private void PlaySettings()
        {
            RectTransform speed = Module("Speed module", new Rect(0, 0, 620, 518));
            Label(speed, "Title", "노트 속도", new Rect(28, 24, 550, 50), 30, Ivory, true);
            Ring(speed, "Speed ring", new Rect(196, 96, 228, 228), Line, 3);
            Ring(speed, "Inner ring", new Rect(210, 110, 200, 200), Coral, 1);
            Text value = Label(speed, "노트 속도 value", "", new Rect(134, 151, 352, 110), 76, Ivory, true);
            value.alignment = TextAnchor.MiddleCenter;
            Text speedHint = Label(speed, "Speed unit", "노트 이동 배율", new Rect(198, 266, 224, 36), 20, Muted);
            speedHint.alignment = TextAnchor.MiddleCenter;
            Slider slider = ControlSlider(speed, "노트 속도", new Rect(136, 340, 348, 96), false, game.NoteSpeed,
                RhythmGameController.MinNoteSpeed, RhythmGameController.MaxNoteSpeed, .1f, current =>
                {
                    game.SetNoteSpeed(current);
                    value.text = current.ToString("F1") + "×";
                });
            value.text = game.NoteSpeed.ToString("F1") + "×";
            StepButtons(speed, "노트 속도", slider, .1f, new Rect(28, 340, 96, 96), new Rect(496, 340, 96, 96));
            Label(speed, "Speed help", "조작 연습에서는 기본 속도를 사용합니다.", new Rect(28, 455, 564, 38), 22, Muted)
                .alignment = TextAnchor.MiddleCenter;

            RectTransform effects = Module("Effects module", new Rect(648, 0, 816, 518));
            Label(effects, "Title", "타격 효과", new Rect(28, 24, 740, 50), 30, Ivory, true);
            Label(effects, "Hint", "노트를 맞혔을 때의 표현을 선택하세요", new Rect(28, 80, 740, 38), 23, Muted);
            Button standard = null, simple = null;
            void Refresh(bool full)
            {
                EffectSelection(standard, full);
                EffectSelection(simple, !full);
            }
            void Select(bool full)
            {
                game.SetSimpleHitEffects(!full);
                Refresh(full);
            }
            standard = EffectCard(effects, "Standard effects", "표준", new Rect(28, 140, 366, 284), false, () => Select(true));
            simple = EffectCard(effects, "Simple effects", "간소화", new Rect(422, 140, 366, 284), true, () => Select(false));
            Refresh(!game.SimpleHitEffects);
            Label(effects, "Effects help", "타격음과 판정은 동일하게 유지됩니다.", new Rect(28, 455, 760, 38), 22, Muted);
        }

        private Button EffectCard(Transform parent, string name, string caption, Rect bounds, bool simple, UnityAction callback)
        {
            Button button = Action(parent, name, "", bounds, callback);
            var card = (RectTransform)button.transform;
            float center = bounds.width / 2;
            Ring(card, "Hit ring", new Rect(center - 53, 45, 106, 106), Coral, simple ? 3 : 6);
            Surface("Note", card, new Rect(center - 24, 74, 48, 48), Ivory, 24);
            if (!simple)
            {
                Ring(card, "Outer burst", new Rect(center - 74, 24, 148, 148), Muted, 2);
                for (int i = 0; i < 6; i++)
                {
                    float angle = i * Mathf.PI / 3;
                    Surface("Spark " + i, card, new Rect(center + Mathf.Cos(angle) * 91 - 4, 98 + Mathf.Sin(angle) * 91 - 4, 8, 8), Coral, 4);
                }
            }
            Label(card, "Caption", caption, new Rect(24, 207, bounds.width - 48, 48), 29, Ivory, true).alignment = TextAnchor.MiddleCenter;
            Icon(card, "Selected", new Rect(bounds.width - 52, 20, 28, 28), PauseActionIconGraphic.Symbol.Check, Coral);
            return button;
        }

        private static void EffectSelection(Button button, bool selected)
        {
            var colors = button.colors;
            colors.disabledColor = new Color(.27f, .15f, .105f);
            button.colors = colors;
            button.interactable = !selected;
            button.transform.Find("Selected").gameObject.SetActive(selected);
        }

        private void DisplaySettings()
        {
            RectTransform preview = Module("Display preview", new Rect(0, 0, 640, 518));
            Label(preview, "Title", "배경 · 레인 미리보기", new Rect(28, 24, 584, 50), 30, Ivory, true);
            RectTransform screen = Box("Preview screen", preview, new Rect(28, 96, 584, 246));
            var fallback = Surface("Backdrop", screen, new Rect(0, 0, 584, 246), Card, 0);
            var artwork = Box("Background image", screen, new Rect(0, 0, 584, 246)).gameObject.AddComponent<RawImage>();
            artwork.texture = game.SelectedSong != null ? game.SelectedSong.menuThumbnail : null;
            artwork.raycastTarget = false;
            if (artwork.texture != null)
            {
                float aspect = (float)artwork.texture.width / artwork.texture.height;
                float target = 584f / 246;
                if (aspect < target) artwork.uvRect = new Rect(0, (1 - aspect / target) / 2, 1, aspect / target);
                else artwork.uvRect = new Rect((1 - target / aspect) / 2, 0, target / aspect, 1);
            }
            var lanes = new MenuSurfaceGraphic[5];
            for (int i = 0; i < lanes.Length; i++)
            {
                float x = 74 + i * 88;
                lanes[i] = Surface("Lane " + i, screen, new Rect(x, 0, 80, 246), Color.black, 0);
                Surface("Note " + i, screen, new Rect(x + 28, 38 + (i % 3) * 42, 24, 24), i == 2 ? Coral : Ivory, 12);
                Surface("Pad " + i, screen, new Rect(x + 10, 206, 60, 8), Coral, 4);
            }
            void RefreshPreview()
            {
                float brightness = game.BackgroundBrightness;
                bool enabled = game.BackgroundVideoEnabled;
                artwork.enabled = enabled && artwork.texture != null;
                artwork.color = new Color(brightness, brightness, brightness);
                fallback.color = enabled ? new Color(.40f * brightness, .27f * brightness, .20f * brightness) : Color.black;
                foreach (var lane in lanes) lane.color = new Color(.025f, .020f, .018f, game.LaneOpacity);
            }
            Label(preview, "Video title", "배경 영상", new Rect(28, 365, 228, 44), 26, Ivory, true);
            ChoicePills(preview, "배경 영상", new Rect(290, 350, 322, 96), "켜기", "끄기", game.BackgroundVideoEnabled,
                enabled => { game.SetBackgroundVideoEnabled(enabled); RefreshPreview(); });
            Label(preview, "Video help", "영상을 꺼도 음악은 계속 재생됩니다.", new Rect(28, 458, 584, 36), 22, Muted);
            Fader("배경 밝기", "배경 영상의 밝기", new Rect(668, 0, 384, 518), game.BackgroundBrightness,
                current => { game.SetBackgroundBrightness(current); RefreshPreview(); }, PauseActionIconGraphic.Symbol.Display);
            Fader("레인 불투명도", "높일수록 레인이 선명해져요", new Rect(1080, 0, 384, 518), game.LaneOpacity,
                current => { game.SetLaneOpacity(current); RefreshPreview(); }, PauseActionIconGraphic.Symbol.Notes);
            RefreshPreview();
        }

        private void AudioSettings()
        {
            Fader("음악", "곡 · 메뉴 미리듣기", new Rect(0, 0, 360, 518), game.MusicVolume,
                game.SetMusicVolume, PauseActionIconGraphic.Symbol.Audio);
            Fader("타격음", "노트 조작 효과음", new Rect(388, 0, 360, 518), game.HitSoundVolume,
                game.SetHitSoundVolume, PauseActionIconGraphic.Symbol.Notes);
            RectTransform timing = Module("Timing module", new Rect(776, 0, 688, 518));
            Icon(timing, "Timing icon", new Rect(30, 30, 64, 64), PauseActionIconGraphic.Symbol.Timing, Coral);
            Label(timing, "Title", "판정 보정", new Rect(118, 32, 528, 54), 34, Ivory, true);
            Label(timing, "Help", "메트로놈과 내려오는 노트에 맞춰\n판정과 장치의 오디오 지연을 조절합니다.",
                new Rect(30, 116, 628, 80), 24, Muted);
            Label(timing, "Input caption", "판정", new Rect(30, 240, 284, 38), 23, Muted);
            Label(timing, "Input value", game.InputOffsetMs.ToString("+0;-0;0") + " ms", new Rect(30, 282, 284, 74), 44, Ivory, true);
            Surface("Value divider", timing, new Rect(342, 240, 1, 116), Line, 0);
            Label(timing, "Audio caption", "오디오", new Rect(374, 240, 284, 38), 23, Muted);
            Label(timing, "Audio value", game.AudioOffsetMs.ToString("+0;-0;0") + " ms", new Rect(374, 282, 284, 74), 44, Ivory, true);
            Action(timing, "Timing calibration", "보정 시작", new Rect(30, 398, 628, 96), game.ShowTimingCalibration,
                PauseActionIconGraphic.Symbol.Timing, true);
        }

        private void Fader(string caption, string help, Rect bounds, float value, UnityAction<float> onChange, PauseActionIconGraphic.Symbol symbol)
        {
            RectTransform panel = Module(caption + " fader module", bounds);
            Label(panel, "Title", caption, new Rect(24, 22, bounds.width - 48, 46), 28, Ivory, true);
            Label(panel, "Help", help, new Rect(24, 73, bounds.width - 48, 34), 20, Muted);
            Text reading = Label(panel, caption + " value", Percent(value), new Rect(24, 116, bounds.width - 48, 74), 54, Ivory, true);
            reading.alignment = TextAnchor.MiddleCenter;
            float center = bounds.width / 2;
            Icon(panel, "Fader icon", new Rect(28, 229, 34, 34), symbol, Muted);
            for (int i = 0; i <= 10; i++)
                Surface("Scale " + i, panel, new Rect(center + 38, 210 + i * 18, i % 5 == 0 ? 26 : 14, 2), Line, 0);
            Slider slider = ControlSlider(panel, caption, new Rect(center - 48, 196, 96, 200), true, value, 0, 1, .01f, current =>
            {
                onChange(current);
                reading.text = Percent(current);
            });
            StepButtons(panel, caption, slider, .01f, new Rect(center - 108, 406, 96, 96), new Rect(center + 12, 406, 96, 96));
        }

        private Slider ControlSlider(Transform parent, string name, Rect bounds, bool vertical, float value,
            float min, float max, float step, UnityAction<float> onChange)
        {
            RectTransform rect = Box("Slider " + name, parent, bounds);
            rect.gameObject.AddComponent<Image>().color = Color.clear;
            Rect track = vertical ? new Rect(bounds.width / 2 - 4, 16, 8, bounds.height - 32)
                : new Rect(16, bounds.height / 2 - 4, bounds.width - 32, 8);
            Surface("Track", rect, track, Line, 4);
            RectTransform fillArea = Box("Fill area", rect, track);
            var fill = Child("Fill", fillArea).gameObject.AddComponent<MenuSurfaceGraphic>();
            ResponsiveUi.Fill(fill.rectTransform);
            fill.color = Coral;
            fill.Radius = 4;
            fill.raycastTarget = false;
            Rect handleBounds = vertical ? new Rect(bounds.width / 2, 16, 0, bounds.height - 32)
                : new Rect(16, bounds.height / 2, bounds.width - 32, 0);
            RectTransform handleArea = Box("Handle area", rect, handleBounds);
            var handle = Child("Handle", handleArea).gameObject.AddComponent<MenuSurfaceGraphic>();
            handle.color = Ivory;
            handle.Radius = 6;
            handle.rectTransform.sizeDelta = vertical ? new Vector2(80, 36) : new Vector2(36, 80);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.targetGraphic = handle;
            slider.direction = vertical ? Slider.Direction.BottomToTop : Slider.Direction.LeftToRight;
            slider.handleRect = handle.rectTransform;
            slider.fillRect = fill.rectTransform;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(current =>
            {
                float rounded = Mathf.Clamp(Mathf.Round(current / step) * step, min, max);
                slider.SetValueWithoutNotify(rounded);
                onChange(rounded);
            });
            return slider;
        }

        private void StepButtons(Transform parent, string name, Slider slider, float step, Rect minusBounds, Rect plusBounds)
        {
            Button minus = Action(parent, name + " minus", "−", minusBounds, () => slider.value -= step, round: true);
            Button plus = Action(parent, name + " plus", "+", plusBounds, () => slider.value += step, round: true);
            void Refresh(float ignored)
            {
                minus.interactable = slider.value > slider.minValue + step * .1f;
                plus.interactable = slider.value < slider.maxValue - step * .1f;
            }
            slider.onValueChanged.AddListener(Refresh);
            Refresh(slider.value);
        }

        private void ChoicePills(Transform parent, string name, Rect bounds, string first, string second, bool value, UnityAction<bool> onChange)
        {
            Button left = null, right = null;
            void Refresh(bool selected)
            {
                ChoiceStyle(left, first, selected);
                ChoiceStyle(right, second, !selected);
            }
            void Select(bool selected) { onChange(selected); Refresh(selected); }
            float width = (bounds.width - 12) / 2;
            left = Action(parent, name + " first", first, new Rect(bounds.x, bounds.y, width, bounds.height), () => Select(true), round: true);
            right = Action(parent, name + " second", second, new Rect(bounds.x + width + 12, bounds.y, width, bounds.height), () => Select(false), round: true);
            Refresh(value);
        }

        private static void ChoiceStyle(Button button, string caption, bool selected)
        {
            var colors = button.colors;
            colors.disabledColor = Coral;
            button.colors = colors;
            button.interactable = !selected;
            Text label = button.GetComponentInChildren<Text>();
            label.text = caption + (selected ? " ✓" : "");
            label.color = selected ? DarkInk : Ivory;
        }

        private RectTransform Module(string name, Rect bounds)
        {
            RectTransform rect = Box(name, body, bounds);
            var plate = rect.gameObject.AddComponent<MenuSurfaceGraphic>();
            plate.color = Card;
            plate.CornerCut = 32;
            plate.raycastTarget = false;
            return rect;
        }

        private void BuildFrame(string name, Vector2 size)
        {
            if (frame != null)
            {
                frame.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(frame.gameObject);
            }
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            SetPageVisible(true);
            shade.color = new Color(.025f, .018f, .015f, settingsOpen ? .92f : .78f);
            frame = Child(name, root);
            frame.sizeDelta = size;
            layoutSize = Vector2.zero;
            body = viewport = null;
            scroll = null;
            // An invisible hit surface keeps gaps within the workbench from dismissing it.
            var hit = frame.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var blocker = frame.gameObject.AddComponent<Button>();
            blocker.targetGraphic = hit;
            blocker.transition = Selectable.Transition.None;
            blocker.navigation = new Navigation { mode = Navigation.Mode.None };
            reveal = 0;
        }

        private void CreateScrollBody()
        {
            viewport = Box("Settings viewport", frame, new Rect(36, 168, 1464, 518));
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            body = Box("Setting modules", viewport, new Rect(0, 0, 1464, 518));
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = body;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 48;
        }

        public void Tick(float delta)
        {
            if (!IsVisible) return;
            reveal = Mathf.Min(1, reveal + Mathf.Max(0, delta) / .24f);
            RefreshLayout();
        }

        public void RefreshLayout()
        {
            if (!IsVisible || frame == null) return;
            root.ForceUpdateRectTransforms();
            float scale = ResponsiveUi.PanelScale(root.GetComponentInParent<Canvas>());
            Vector2 available = root.rect.size / scale - new Vector2(48, 48);
            if (available.x <= 0 || available.y <= 0) return;
            Vector2 size = new Vector2(Mathf.Min(1536, available.x), available.y);
            frame.localScale = Vector3.one * scale;
            frame.anchorMin = frame.anchorMax = frame.pivot = ResponsiveUi.Center;
            frame.sizeDelta = size;
            frame.anchoredPosition = new Vector2(0, -Mathf.Pow(1 - reveal, 3) * 20 * scale);
            if (size == layoutSize || body == null) return;
            layoutSize = size;
            float width = size.x - 72;
            float footer = settingsOpen ? 144 : 68;
            ResponsiveUi.SetBounds(viewport, new Rect(36, 168, width, Mathf.Max(96, size.y - 168 - footer)));
            // Wrap whole modules instead of shrinking the controls inside them.
            float x = 0, y = 0, rowHeight = 0, contentWidth = width;
            float moduleGap = settingsOpen ? 24 : 20;
            foreach (RectTransform child in body)
            {
                Vector2 module = child.sizeDelta;
                if (x > 0 && x + module.x > width) { x = 0; y += rowHeight + moduleGap; rowHeight = 0; }
                ResponsiveUi.SetBounds(child, new Rect(x, y, module.x, module.y));
                contentWidth = Mathf.Max(contentWidth, x + module.x);
                x += module.x + moduleGap;
                rowHeight = Mathf.Max(rowHeight, module.y);
            }
            ResponsiveUi.SetBounds(body, new Rect(0, 0, contentWidth, y + rowHeight + 16));
            scroll.StopMovement();
            scroll.horizontal = contentWidth > width;
            scroll.verticalNormalizedPosition = 1;
            if (settingsOpen)
            {
                SetFrameBounds("Section title", new Rect(152, 20, width - 116, 72));
                SetFrameBounds("Section description", new Rect(36, 112, width, 44));
                frame.Find("Brand").gameObject.SetActive(false);
                frame.Find("Save hint").gameObject.SetActive(false);
                float gap = 16, buttonWidth = (width - gap * 3) / 4;
                int i = 0;
                foreach (string name in new[] { "Category Play", "Category Display", "Category Audio", "Done" })
                    SetFrameBounds(name, new Rect(36 + i++ * (buttonWidth + gap), size.y - 120, buttonWidth, 96));
            }
            else
            {
                SetFrameBounds("Title", new Rect(36, 18, width - 112, 74));
                SetFrameBounds("Hint", new Rect(36, 104, width - 112, 44));
                SetFrameBounds("Close menu", new Rect(size.x - 132, 24, 96, 96));
                SetFrameBounds("Availability", new Rect(36, size.y - 56, width, 44));
            }
        }

        private void SetFrameBounds(string name, Rect bounds) =>
            ResponsiveUi.SetBounds((RectTransform)frame.Find(name), bounds);

        public void Hide() => root.gameObject.SetActive(false);
        public void SetPageVisible(bool visible)
        {
            visibility.alpha = visible ? 1 : 0;
            visibility.interactable = visible;
            visibility.blocksRaycasts = visible;
        }
        public void Close() { Hide(); returnToMenu = false; }
        public void Dispose() => UnityEngine.Object.Destroy(root.gameObject);
        private static string Percent(float value) => Mathf.RoundToInt(value * 100) + "%";

        private Button Action(Transform parent, string name, string caption, Rect bounds, UnityAction callback,
            PauseActionIconGraphic.Symbol? symbol = null, bool primary = false, bool round = false) =>
            MenuButtonStyle.CreateSettings(Box(name, parent, bounds), caption, font,
                () => { if (!game.IsTransitioning) callback(); }, symbol, primary, round);

        private Text Label(Transform parent, string name, string text, Rect bounds, int size, Color color, bool bold = false)
        {
            size = Mathf.Max(28, size);
            bounds.height = Mathf.Max(bounds.height, size * (text.Contains("\n") ? 2.6f : 1.35f));
            var label = Box(name, parent, bounds).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 28;
            label.resizeTextMaxSize = size;
            return label;
        }

        private static void Icon(Transform parent, string name, Rect bounds, PauseActionIconGraphic.Symbol symbol, Color color)
        {
            var icon = Box(name, parent, bounds).gameObject.AddComponent<PauseActionIconGraphic>();
            icon.Shape = symbol;
            icon.color = color;
            icon.raycastTarget = false;
        }

        private static MenuSurfaceGraphic Surface(string name, Transform parent, Rect bounds, Color color, float radius)
        {
            var surface = Box(name, parent, bounds).gameObject.AddComponent<MenuSurfaceGraphic>();
            surface.color = color;
            surface.Radius = radius;
            surface.raycastTarget = false;
            return surface;
        }

        private static void Ring(Transform parent, string name, Rect bounds, Color color, float thickness)
        {
            var ring = Surface(name, parent, bounds, color, bounds.width / 2);
            ring.BorderWidth = thickness;
        }

        private static RectTransform Box(string name, Transform parent, Rect bounds)
        {
            RectTransform rect = Child(name, parent);
            rect.anchorMin = rect.anchorMax = ResponsiveUi.TopLeft;
            rect.pivot = ResponsiveUi.Center;
            rect.anchoredPosition = new Vector2(bounds.center.x, -bounds.center.y);
            rect.sizeDelta = bounds.size;
            return rect;
        }

        private static RectTransform Child(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
