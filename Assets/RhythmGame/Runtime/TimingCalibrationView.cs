using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Audio advances by the device offset; only preview applies the saved input offset to notes.
    public sealed class TimingCalibrationView : MonoBehaviour
    {
        private const double ApproachSeconds = 2.4;
        private const int BeatCount = TimingCalibration.WarmupBeats + TimingCalibration.MeasuredBeats;
        private static readonly Color Ink = MenuButtonStyle.SettingsInk;
        private static readonly Color Accent = MenuButtonStyle.SettingsAccent;
        private RhythmGameController game;
        private Font font;
        private Action<bool> mutePreview;
        private AudioSource audioSource;
        private AudioClip clicks, previewClicks;
        private TimingCalibration measurement;
        private Text valueLabel, offsetHelp, status, beatLabel, feedback;
        private Slider slider;
        private Button start, apply, preview, stop, inputTab, audioTab;
        private RectTransform metronome, controlsViewport, controlsContent;
        private ScrollRect controlsScroll;
        private Vector2 layoutSize;
        private Image judgementLine;
        private readonly Graphic[] beatLights = new Graphic[4];
        private readonly RectTransform[] notes = new RectTransform[BeatCount];
        private readonly bool[] tapped = new bool[BeatCount];
        private float recommendation;
        private double previewStart, flashUntil;
        private int lastPreviewTap = -1;
        private bool pendingPreview;
        private bool audioMode;
        private float SelectedOffset => audioMode ? game.AudioOffsetMs : game.InputOffsetMs;
        public bool Running { get; private set; }
        public bool Previewing { get; private set; }
        public int SampleCount => measurement?.SampleCount ?? 0;

        public void Initialize(RhythmGameController controller, Font labelFont, Action<bool> setPreviewMuted)
        {
            game = controller; font = labelFont; mutePreview = setPreviewMuted;
            var surface = Rect("Calibration background", new Rect(0, 0, 610, 800)).gameObject.AddComponent<MenuSurfaceGraphic>();
            surface.color = new Color(.13f, .105f, .09f); surface.CornerCut = 32; surface.raycastTarget = false;
            var controls = Rect("Calibration controls", new Rect(626, 0, 910, 800)).gameObject.AddComponent<MenuSurfaceGraphic>();
            controls.color = surface.color; controls.CornerCut = 32; controls.raycastTarget = false;
            Button("Back", "설정으로", new Rect(32, 24, 208, 72), game.CloseTimingCalibration,
                PauseActionIconGraphic.Symbol.Back, round: true);
            Label("Lane title", "METRONOME", new Rect(274, 26, 330, 50), 27);
            beatLabel = Label("Beat count", "50 BPM · 보정값 확인", new Rect(44, 98, 390, 42), 23);
            for (int i = 0; i < beatLights.Length; i++)
            {
                var light = Rect("Beat light " + i, new Rect(444 + i * 30, 110, 18, 18)).gameObject.AddComponent<MenuSurfaceGraphic>();
                light.Radius = 9; light.raycastTarget = false;
                beatLights[i] = light;
            }
            var lane = Rect("Falling note lane", new Rect(140, 156, 320, 484));
            lane.gameObject.AddComponent<Image>().color = new Color(.055f, .044f, .038f);
            lane.gameObject.AddComponent<RectMask2D>();
            var center = Rect("Lane center", new Rect(159, 0, 2, 484), lane).gameObject.AddComponent<Image>();
            center.color = new Color(1, 1, 1, .12f); center.raycastTarget = false;
            for (int i = 0; i < notes.Length; i++)
            {
                notes[i] = Rect("Beat note " + i, new Rect(124, 0, 72, 72), lane);
                var note = notes[i].gameObject.AddComponent<RhythmNoteGraphic>();
                note.Lane = 2; note.raycastTarget = false;
                notes[i].gameObject.SetActive(false);
            }
            judgementLine = Rect("Judgement line", new Rect(100, 598, 400, 4)).gameObject.AddComponent<Image>();
            judgementLine.raycastTarget = false;
            Label("Judgement label", "판정선", new Rect(36, 574, 96, 42), 18);
            feedback = Label("Tap feedback", "노트가 판정선에 닿을 때 누르세요", new Rect(44, 648, 530, 44), 22);
            var tap = Button("Calibration tap", "박자에 맞춰 터치", new Rect(44, 706, 530, 70), () => { },
                PauseActionIconGraphic.Symbol.Tap, true);
            AddTapTarget(tap.gameObject);
            AddTapTarget(lane.gameObject);

            Label("Timing title", "판정 · 오디오 보정", new Rect(650, 24, 820, 60), 38);
            inputTab = Button("Input offset tab", "판정 보정", new Rect(650, 98, 398, 60), () => SelectMode(false),
                PauseActionIconGraphic.Symbol.Timing, round: true);
            audioTab = Button("Audio offset tab", "오디오 오프셋", new Rect(1072, 98, 398, 60), () => SelectMode(true),
                PauseActionIconGraphic.Symbol.Audio, round: true);
            valueLabel = Label("Offset value", "", new Rect(650, 174, 820, 60), 36);
            offsetHelp = Label("Offset help", "", new Rect(650, 246, 820, 96), 21);
            var track = Rect("Offset slider", new Rect(650, 352, 820, 54));
            track.gameObject.AddComponent<Image>().color = Color.clear;
            Rect("Track", new Rect(24, 24, 772, 6), track).gameObject.AddComponent<Image>().color = new Color(.31f, .25f, .21f);
            var zero = Rect("Zero mark", new Rect(408, 16, 4, 22), track).gameObject.AddComponent<Image>();
            zero.color = Accent; zero.raycastTarget = false;
            var handleArea = Rect("Handle area", new Rect(24, 27, 772, 0), track);
            var handle = Rect("Handle", new Rect(0, 0, 24, 52), handleArea).gameObject.AddComponent<MenuSurfaceGraphic>();
            handle.color = Ink; handle.Radius = 6;
            handle.rectTransform.pivot = new Vector2(.5f, .5f);
            handle.rectTransform.anchoredPosition = Vector2.zero;
            slider = track.gameObject.AddComponent<Slider>();
            slider.handleRect = handle.rectTransform; slider.targetGraphic = handle;
            slider.minValue = -TimingCalibration.MaxOffsetMs; slider.maxValue = TimingCalibration.MaxOffsetMs;
            slider.wholeNumbers = true; slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.onValueChanged.AddListener(SetOffset);
            Button("Offset minus", "10 ms", new Rect(650, 418, 256, 64), () => SetOffset(SelectedOffset - 10),
                PauseActionIconGraphic.Symbol.Minus, round: true);
            Button("Offset reset", "초기화", new Rect(932, 418, 256, 64), () => SetOffset(0),
                PauseActionIconGraphic.Symbol.Restart, round: true);
            Button("Offset plus", "10 ms", new Rect(1214, 418, 256, 64), () => SetOffset(SelectedOffset + 10),
                PauseActionIconGraphic.Symbol.Plus, round: true);
            start = Button("Calibration start", "판정 자동 측정", new Rect(650, 512, 398, 64), StartCalibration,
                PauseActionIconGraphic.Symbol.Timing);
            preview = Button("Calibration preview", "보정값 확인", new Rect(1072, 512, 398, 64), StartPreview,
                PauseActionIconGraphic.Symbol.Play);
            stop = Button("Calibration stop", "정지", new Rect(650, 600, 200, 64), CancelMeasurement,
                PauseActionIconGraphic.Symbol.Stop);
            apply = Button("Calibration apply", "측정값 적용 후 확인", new Rect(874, 600, 596, 64), ApplyRecommendation,
                PauseActionIconGraphic.Symbol.Check, true);
            apply.interactable = false;
            status = Label("Calibration status", "", new Rect(650, 684, 820, 96), 21);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.spatialBlend = 0; audioSource.ignoreListenerPause = true;
            audioSource.volume = .55f;
            RefreshOffset();
            ResetVisuals();
            pendingPreview = true;
            CreateTouchLayout();
            RefreshLayout();
        }

        private void CreateTouchLayout()
        {
            metronome = Rect("Metronome artwork", new Rect(0, 0, 610, 600));
            controlsViewport = Rect("Controls viewport", new Rect(0, 0, 820, 800));
            controlsViewport.gameObject.AddComponent<Image>().color = Color.clear;
            controlsViewport.gameObject.AddComponent<RectMask2D>();
            controlsContent = Rect("Controls content", new Rect(0, 0, 820, 1036), controlsViewport);
            controlsScroll = controlsViewport.gameObject.AddComponent<ScrollRect>();
            controlsScroll.viewport = controlsViewport;
            controlsScroll.content = controlsContent;
            controlsScroll.horizontal = false;
            controlsScroll.movementType = ScrollRect.MovementType.Clamped;
            controlsScroll.scrollSensitivity = 48;
            foreach (string name in new[] { "Beat light 0", "Beat light 1", "Beat light 2", "Beat light 3",
                "Falling note lane", "Judgement line", "Judgement label" })
            {
                var child = (RectTransform)transform.Find(name);
                child.SetParent(metronome, false);
                child.anchoredPosition += new Vector2(0, 98);
            }
            foreach (string name in new[] { "Timing title", "Input offset tab", "Audio offset tab", "Offset value", "Offset help",
                "Offset slider", "Offset minus", "Offset reset", "Offset plus", "Calibration start", "Calibration preview",
                "Calibration stop", "Calibration apply", "Calibration status" })
                transform.Find(name).SetParent(controlsContent, false);
            foreach (Text label in controlsContent.GetComponentsInChildren<Text>())
            {
                label.fontSize = Mathf.Max(28, label.fontSize);
                label.resizeTextMinSize = 28;
                label.resizeTextMaxSize = Mathf.Max(28, label.resizeTextMaxSize);
            }
            beatLabel.fontSize = feedback.fontSize = 28;
        }

        private void AddTapTarget(GameObject target)
        {
            var trigger = target.AddComponent<EventTrigger>();
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener(data =>
            {
                if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left) RegisterTap();
            });
            trigger.triggers.Add(down);
        }

        private void SetOffset(float value)
        {
            // Reschedule audio changes from a new count-in; input-only changes keep playing.
            bool resumePreview = Running || Previewing;
            if (Running || audioMode) CancelMeasurement();
            apply.interactable = false;
            if (audioMode) game.SetAudioOffsetMs(value);
            else game.SetInputOffsetMs(value);
            RefreshOffset();
            if (resumePreview && !Previewing) StartPreview();
            status.text = audioMode ? "오디오 오프셋을 저장했습니다.\n소리를 맞춘 뒤 ‘판정 보정’에서 다시 측정해 주세요.\n장치를 바꾸면 이 값을 다시 확인해 주세요." :
                "판정 보정을 저장했습니다.\n노트와 소리에 맞춰 누르며 값을 조절할 수 있습니다.";
        }

        private void SelectMode(bool audio)
        {
            CancelMeasurement();
            audioMode = audio;
            RefreshOffset();
            StartPreview();
        }

        private void RefreshOffset()
        {
            slider.SetValueWithoutNotify(SelectedOffset);
            valueLabel.text = (audioMode ? "오디오  " : "판정  ") + SelectedOffset.ToString("+0;-0;0") + " ms";
            StyleMode(inputTab, !audioMode);
            StyleMode(audioTab, audioMode);
            start.interactable = !audioMode && !Running;
            offsetHelp.text = audioMode ?
                "+: 음악을 먼저 재생 / −: 음악을 늦게 재생\n소리가 늦게 들리면 +로 조절하세요. (±500 ms)\n오디오를 맞춘 뒤 판정 보정을 다시 측정하세요." :
                "늦게 인식되면 + / 빠르게 인식되면 −\n노트 표시와 판정 시간을 함께 조절합니다.\n자동 측정에는 현재 오디오 오프셋이 적용됩니다.";
        }

        private static void StyleMode(Button button, bool selected)
        {
            var colors = button.colors;
            colors.disabledColor = Accent;
            button.colors = colors;
            button.interactable = !selected;
            Color ink = selected ? MenuButtonStyle.SettingsDarkInk : Ink;
            button.GetComponentInChildren<Text>().color = ink;
            button.GetComponentInChildren<PauseActionIconGraphic>().color = ink;
        }

        private bool CanStart => isActiveAndEnabled && game != null && game.State == PlayState.Calibration && !game.IsTransitioning;

        public void StartCalibration()
        {
            if (!CanStart || audioMode) return;
            CancelMeasurement();
            if (clicks == null) clicks = CreateClickTrack(BeatCount);
            measurement = new TimingCalibration(AudioSettings.dspTime + ApproachSeconds);
            Array.Clear(tapped, 0, tapped.Length);
            audioSource.clip = clicks; audioSource.loop = false;
            mutePreview?.Invoke(true);
            audioSource.PlayScheduled(measurement.StartDsp - game.AudioOffsetMs / 1000.0);
            Running = true; start.interactable = false; stop.interactable = true;
            status.text = "4박 준비 후 메트로놈 소리에 맞춰 8번 누르세요.\n노트는 박자를 안내합니다. 소리를 기준으로 누르세요.\n측정이 끝나면 추천값을 적용할 수 있습니다.";
        }

        public void StartPreview()
        {
            if (!CanStart) return;
            CancelMeasurement();
            if (previewClicks == null) previewClicks = CreateClickTrack(4);
            previewStart = AudioSettings.dspTime + ApproachSeconds;
            lastPreviewTap = -1;
            audioSource.clip = previewClicks; audioSource.loop = true;
            mutePreview?.Invoke(true);
            audioSource.PlayScheduled(previewStart - game.AudioOffsetMs / 1000.0);
            Previewing = true; preview.interactable = false; stop.interactable = true;
            status.text = audioMode ? "현재 판정·오디오 보정값으로 반복 재생합니다.\n오디오 값을 바꾸면 처음부터 다시 재생합니다.\n장치에 맞게 조절한 뒤 판정 보정을 다시 측정하세요." :
                "현재 판정·오디오 보정값으로 반복 재생합니다.\n노트가 판정선에 닿을 때 누르세요.\n‘판정 자동 측정’으로 추천값을 구할 수 있습니다.";
        }

        public void RegisterTap()
        {
            if (!CanStart || (!Running && !Previewing)) return;
            double now = AudioSettings.dspTime;
            double origin = Running ? measurement.StartDsp : previewStart;
            double offset = Running ? 0 : game.InputOffsetMs / 1000.0;
            int beat = (int)Math.Round((now - origin - offset) / TimingCalibration.BeatSeconds);
            if (beat < 0) return;
            double error = now - origin - beat * TimingCalibration.BeatSeconds - offset;
            if (Math.Abs(error) > TimingCalibration.TapWindow) return;
            if (Running)
            {
                if (beat >= BeatCount || tapped[beat]) return;
                if (beat >= TimingCalibration.WarmupBeats && !measurement.Tap(now)) return;
                tapped[beat] = true;
                if (beat >= TimingCalibration.WarmupBeats)
                    status.text = "측정 중  " + SampleCount + " / " + TimingCalibration.MeasuredBeats +
                        "\n메트로놈 소리에 맞춰 일정하게 눌러 주세요.\n노트는 측정 박자에 맞춰 내려옵니다.";
            }
            else
            {
                if (beat <= lastPreviewTap) return;
                lastPreviewTap = beat;
            }
            flashUntil = now + .15;
            feedback.text = Running && beat < TimingCalibration.WarmupBeats ? "준비 박자 · 좋아요" :
                Math.Abs(error) <= .035 ? "정확해요!" :
                (error < 0 ? "빠름  " : "늦음  ") + Math.Abs(error * 1000).ToString("0") + " ms";
        }

        private void Update()
        {
            if (pendingPreview && CanStart) StartPreview();
            if (!Running && !Previewing) return;
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) RegisterTap();
            double now = AudioSettings.dspTime;
            RenderBeat(now);
            if (!Running || now <= measurement.EndDsp) return;
            Running = false; audioSource.Stop(); mutePreview?.Invoke(false);
            start.interactable = true; stop.interactable = false;
            bool valid = measurement.TryEstimate(out recommendation);
            apply.interactable = valid;
            ResetVisuals();
            status.text = valid ? "추천 판정 보정  " + recommendation.ToString("+0;-0;0") + " ms\n‘측정값 적용 후 확인’을 누르면 저장됩니다." :
                "박자가 일정하지 않거나 측정 횟수가 부족합니다.\n다시 측정하거나 보정값을 직접 조절해 주세요.";
        }

        private void RenderBeat(double now)
        {
            double elapsed = now - (Running ? measurement.StartDsp : previewStart);
            double audioElapsed = elapsed + game.AudioOffsetMs / 1000.0;
            int audioBeat = (int)Math.Floor(audioElapsed / TimingCalibration.BeatSeconds);
            bool audibleBeat = audioBeat >= 0 && (!Running || audioBeat < BeatCount);
            float pulse = audibleBeat ? Mathf.Clamp01(1 - (float)(audioElapsed - audioBeat * TimingCalibration.BeatSeconds) / .22f) : 0;
            for (int i = 0; i < beatLights.Length; i++)
                beatLights[i].color = AccentAlpha(i == audioBeat % 4 ? .25f + pulse * .75f : .16f);
            judgementLine.color = now < flashUntil ? Ink : AccentAlpha(.7f);
            beatLabel.text = elapsed < 0 ? "노트를 기다려 주세요" : !Running ? "50 BPM · 보정값 확인" :
                audioBeat < TimingCalibration.WarmupBeats ? "준비  " + (audioBeat + 1) + " / 4" :
                "측정  " + Math.Min(TimingCalibration.MeasuredBeats, audioBeat - TimingCalibration.WarmupBeats + 1) + " / 8";
            double displayTime = elapsed - (Running ? 0 : game.InputOffsetMs / 1000.0);
            int first = Running ? 0 : Math.Max(0, (int)Math.Floor((displayTime - TimingCalibration.TapWindow) / TimingCalibration.BeatSeconds));
            for (int i = 0; i < notes.Length; i++)
            {
                int beat = first + i;
                double untilBeat = beat * TimingCalibration.BeatSeconds - displayTime;
                bool hit = Running ? tapped[i] : beat == lastPreviewTap;
                bool visible = !hit && untilBeat <= ApproachSeconds && untilBeat >= -TimingCalibration.TapWindow;
                notes[i].gameObject.SetActive(visible);
                if (!visible) continue;
                // The note CENTER crosses the line at its DSP beat plus the saved offset.
                float centerY = 444 - (float)(untilBeat / ApproachSeconds) * 408;
                notes[i].anchoredPosition = new Vector2(124, -(centerY - 36));
            }
        }

        private void ApplyRecommendation()
        {
            if (!apply.interactable) return;
            SetOffset(recommendation);
            StartPreview();
        }

        public void CancelMeasurement()
        {
            bool interrupted = Running || Previewing;
            bool discardedRecommendation = apply != null && apply.interactable;
            pendingPreview = false; Running = false; Previewing = false; measurement = null;
            if (audioSource != null) { audioSource.Stop(); audioSource.loop = false; }
            mutePreview?.Invoke(false);
            if (start != null) start.interactable = !audioMode;
            if (preview != null) preview.interactable = true;
            if (stop != null) stop.interactable = false;
            if (apply != null) apply.interactable = false;
            ResetVisuals();
            if (interrupted && status != null) status.text = "재생을 정지했습니다.\n‘보정값 확인’으로 다시 재생할 수 있습니다.";
            else if (discardedRecommendation && status != null)
                status.text = "측정값을 적용하지 않고 초기화했습니다.\n다시 측정하거나 직접 조절하세요.";
        }

        private void ResetVisuals()
        {
            foreach (var note in notes) if (note != null) note.gameObject.SetActive(false);
            foreach (var light in beatLights) if (light != null) light.color = AccentAlpha(.16f);
            if (judgementLine != null) judgementLine.color = AccentAlpha(.7f);
            if (beatLabel != null) beatLabel.text = "50 BPM · 메트로놈";
            if (feedback != null) feedback.text = "노트가 판정선에 닿을 때 누르세요";
            flashUntil = 0;
        }

        private void LateUpdate() => RefreshLayout();
        private void RefreshLayout()
        {
            var rect = (RectTransform)transform;
            var parent = rect.parent as RectTransform;
            if (parent == null || metronome == null) return;
            parent.ForceUpdateRectTransforms();
            float scale = ResponsiveUi.PanelScale(GetComponentInParent<Canvas>());
            Vector2 size = parent.rect.size / scale - new Vector2(32, 32);
            if (size.x <= 0 || size.y <= 0) return;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * scale;
            if (size == layoutSize) return;
            layoutSize = size;
            float left = Mathf.Min(610, size.x * .40f);
            float right = size.x - left - 24;
            SetRootBounds("Calibration background", new Rect(0, 0, left, size.y));
            SetRootBounds("Calibration controls", new Rect(left + 24, 0, right, size.y));
            SetRootBounds("Back", new Rect(24, 16, Mathf.Min(260, left - 48), 96));
            // The rhythm target stays visible while the independent settings pane scrolls.
            transform.Find("Lane title").gameObject.SetActive(false);
            SetRootBounds("Beat count", new Rect(24, 120, left - 48, 44));
            SetRootBounds("Tap feedback", new Rect(24, size.y - 204, left - 48, 80));
            float artScale = Mathf.Max(.01f, Mathf.Min(left / 610, (size.y - 384) / 546));
            ResponsiveUi.SetBounds(metronome, new Rect((left - 610 * artScale) / 2, 172, 610, 546));
            metronome.localScale = Vector3.one * artScale;
            SetRootBounds("Calibration tap", new Rect(24, size.y - 116, left - 48, 96));
            ResponsiveUi.SetBounds(controlsViewport, new Rect(left + 48, 24, right - 48, size.y - 48));
            float width = right - 48, half = (width - 24) / 2, third = (width - 32) / 3;
            ResponsiveUi.SetBounds(controlsContent, new Rect(0, 0, width, 1036));
            SetControlBounds("Timing title", new Rect(0, 0, width, 60));
            SetControlBounds("Input offset tab", new Rect(0, 76, half, 96));
            SetControlBounds("Audio offset tab", new Rect(half + 24, 76, half, 96));
            SetControlBounds("Offset value", new Rect(0, 188, width, 60));
            SetControlBounds("Offset help", new Rect(0, 260, width, 128));
            SetControlBounds("Offset slider", new Rect(0, 400, width, 96));
            var track = slider.transform;
            ResponsiveUi.SetBounds((RectTransform)track.Find("Track"), new Rect(24, 45, width - 48, 6));
            ResponsiveUi.SetBounds((RectTransform)track.Find("Zero mark"), new Rect(width / 2 - 2, 32, 4, 32));
            ResponsiveUi.SetBounds((RectTransform)track.Find("Handle area"), new Rect(24, 48, width - 48, 0));
            slider.handleRect.sizeDelta = new Vector2(36, 80);
            SetControlBounds("Offset minus", new Rect(0, 512, third, 96));
            SetControlBounds("Offset reset", new Rect(third + 16, 512, third, 96));
            SetControlBounds("Offset plus", new Rect((third + 16) * 2, 512, third, 96));
            SetControlBounds("Calibration start", new Rect(0, 632, half, 96));
            SetControlBounds("Calibration preview", new Rect(half + 24, 632, half, 96));
            SetControlBounds("Calibration stop", new Rect(0, 752, third, 96));
            SetControlBounds("Calibration apply", new Rect(third + 16, 752, width - third - 16, 96));
            SetControlBounds("Calibration status", new Rect(0, 872, width, 140));
            if (width < 560)
            {
                // Narrow split-screen windows still get full-sized controls; only the
                // settings column becomes longer. The metronome and tap pad stay put.
                float y = 0;
                foreach (string name in new[] { "Timing title", "Input offset tab", "Audio offset tab", "Offset value", "Offset help",
                    "Offset slider", "Offset minus", "Offset reset", "Offset plus", "Calibration start", "Calibration preview",
                    "Calibration stop", "Calibration apply", "Calibration status" })
                {
                    float height = name == "Offset help" || name == "Calibration status"
                        ? 140 * Mathf.Ceil(820 / Mathf.Max(96, width)) : 96;
                    SetControlBounds(name, new Rect(0, y, width, height));
                    y += height + 16;
                }
                controlsContent.sizeDelta = new Vector2(width, y);
            }
            controlsScroll.StopMovement();
            controlsScroll.verticalNormalizedPosition = 1;
        }

        private void SetRootBounds(string name, Rect bounds) =>
            ResponsiveUi.SetBounds((RectTransform)transform.Find(name), bounds);
        private void SetControlBounds(string name, Rect bounds) =>
            ResponsiveUi.SetBounds((RectTransform)controlsContent.Find(name), bounds);

        private void OnEnable() { if (game != null) pendingPreview = true; }
        private void OnDisable() => CancelMeasurement();
        private void OnApplicationFocus(bool focused) { if (!focused) CancelMeasurement(); }
        private void OnApplicationPause(bool paused) { if (paused) CancelMeasurement(); }
        private void OnDestroy()
        {
            if (clicks != null) Destroy(clicks);
            if (previewClicks != null) Destroy(previewClicks);
        }

        private static AudioClip CreateClickTrack(int count)
        {
            const int rate = 44100;
            var samples = new float[(int)Math.Round(count * TimingCalibration.BeatSeconds * rate)];
            for (int beat = 0; beat < count; beat++)
                for (int i = 0; i < rate * .045; i++)
                {
                    double t = (double)i / rate;
                    double frequency = beat % 4 == 0 ? 1500 : 1100;
                    samples[(int)Math.Round(beat * TimingCalibration.BeatSeconds * rate) + i] =
                        (float)(Math.Sin(t * 2 * Math.PI * frequency) * Math.Exp(-t * 95) * Math.Min(1, t * 1500) * .65);
                }
            var clip = AudioClip.Create("Calibration metronome", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private RectTransform Rect(string name, Rect bounds, Transform parent = null)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent == null ? transform : parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(bounds.x, -bounds.y); rect.sizeDelta = bounds.size;
            return rect;
        }

        private Text Label(string name, string value, Rect bounds, int size)
        {
            var label = Rect(name, bounds).gameObject.AddComponent<Text>();
            label.font = font; label.fontSize = ResponsiveUi.ReadableFontSize(size); label.color = Ink; label.text = value;
            label.alignment = TextAnchor.MiddleLeft; label.raycastTarget = false;
            return label;
        }

        private static Color AccentAlpha(float alpha) => new Color(Accent.r, Accent.g, Accent.b, alpha);

        private Button Button(string name, string caption, Rect bounds, UnityEngine.Events.UnityAction action,
            PauseActionIconGraphic.Symbol? symbol = null, bool primary = false, bool round = false) =>
            MenuButtonStyle.CreateSettings(Rect(name, bounds), caption, font,
                () => { if (!game.IsTransitioning) action(); }, symbol, primary, round);
    }
}
