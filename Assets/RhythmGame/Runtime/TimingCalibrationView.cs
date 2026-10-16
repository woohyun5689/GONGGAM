using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    public sealed class TimingCalibrationView : MonoBehaviour
    {
        private RhythmGameController game;
        private Font font;
        private Action<bool> mutePreview;
        private AudioSource audioSource;
        private AudioClip clicks;
        private TimingCalibration measurement;
        private Text valueLabel, status;
        private Slider slider;
        private Button start, apply;
        private float recommendation;
        public bool Running { get; private set; }
        public int SampleCount => measurement?.SampleCount ?? 0;

        public void Initialize(RhythmGameController controller, Font labelFont, Action<bool> setPreviewMuted)
        {
            game = controller; font = labelFont; mutePreview = setPreviewMuted;
            var panel = gameObject.AddComponent<MenuSurfaceGraphic>();
            panel.color = new Color(.035f, .04f, .05f, .92f); panel.Radius = 24; panel.raycastTarget = false;
            Label("Timing title", "판정 싱크", new Rect(30, 22, 620, 52), 32);
            valueLabel = Label("Offset value", "", new Rect(30, 80, 620, 58), 38);
            Label("Offset help", "늦게 인식되면 + / 빠르게 인식되면 −\n노트 표시와 판정 시간을 함께 조절합니다.", new Rect(30, 148, 620, 76), 21);
            var track = Rect("Offset slider", new Rect(36, 242, 604, 64));
            var hit = track.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            Rect("Track", new Rect(0, 29, 604, 6), track).gameObject.AddComponent<Image>().color = new Color(1, 1, 1, .3f);
            var handleArea = Rect("Handle area", new Rect(24, 32, 556, 0), track);
            var handle = Rect("Handle", new Rect(0, 0, 48, 48), handleArea).gameObject.AddComponent<MenuSurfaceGraphic>();
            handle.color = Color.white; handle.Radius = 18;
            handle.rectTransform.pivot = new Vector2(.5f, .5f);
            handle.rectTransform.anchoredPosition = Vector2.zero;
            slider = track.gameObject.AddComponent<Slider>();
            slider.handleRect = handle.rectTransform; slider.targetGraphic = handle;
            slider.minValue = -TimingCalibration.MaxOffsetMs; slider.maxValue = TimingCalibration.MaxOffsetMs;
            slider.wholeNumbers = true; slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.onValueChanged.AddListener(SetOffset);
            Button("Offset minus", "−10 ms", new Rect(30, 322, 194, 78), () => SetOffset(game.InputOffsetMs - 10));
            Button("Offset reset", "초기화", new Rect(241, 322, 194, 78), () => SetOffset(0));
            Button("Offset plus", "+10 ms", new Rect(452, 322, 194, 78), () => SetOffset(game.InputOffsetMs + 10));
            status = Label("Calibration status", "느린 클릭 4박 준비 후, 8박 동안 아래를 누르세요.\n약 15초 · 사용할 스피커·이어폰으로 측정하세요.", new Rect(30, 422, 620, 84), 21);
            start = Button("Calibration start", "소리로 자동 측정", new Rect(30, 526, 300, 90), StartCalibration);
            apply = Button("Calibration apply", "측정값 적용", new Rect(346, 526, 300, 90), ApplyRecommendation);
            apply.interactable = false;
            var tap = Button("Calibration tap", "박자에 맞춰 누르기 / Space", new Rect(30, 638, 616, 90), () => { });
            var trigger = tap.gameObject.AddComponent<EventTrigger>();
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener(data => { if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left) RegisterTap(); });
            trigger.triggers.Add(down);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.spatialBlend = 0; audioSource.ignoreListenerPause = true;
            audioSource.volume = .55f;
            RefreshOffset();
        }

        private void SetOffset(float value)
        {
            CancelMeasurement();
            game.SetInputOffsetMs(value);
            RefreshOffset();
            status.text = "저장했습니다. 곡을 플레이하며 싱크를 확인하세요.";
        }

        private void RefreshOffset()
        {
            slider.SetValueWithoutNotify(game.InputOffsetMs);
            valueLabel.text = game.InputOffsetMs.ToString("+0;-0;0") + " ms";
        }

        public void StartCalibration()
        {
            if (!isActiveAndEnabled || game.State != PlayState.Settings) return;
            CancelMeasurement();
            if (clicks == null) clicks = CreateClickTrack();
            measurement = new TimingCalibration(AudioSettings.dspTime + .75);
            audioSource.clip = clicks;
            mutePreview?.Invoke(true);
            audioSource.PlayScheduled(measurement.StartDsp);
            Running = true; start.interactable = false; apply.interactable = false;
            status.text = "느린 클릭 4박을 듣고 준비한 뒤,\n소리에 맞춰 8번 누르세요. (약 15초)";
        }

        public void RegisterTap()
        {
            if (Running && measurement.Tap(AudioSettings.dspTime))
                status.text = "측정 중  " + measurement.SampleCount + " / 8\n화면보다 들리는 소리에 맞춰 누르세요.";
        }

        private void Update()
        {
            if (!Running) return;
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) RegisterTap();
            if (AudioSettings.dspTime <= measurement.EndDsp) return;
            Running = false; audioSource.Stop(); mutePreview?.Invoke(false); start.interactable = true;
            bool valid = measurement.TryEstimate(out recommendation);
            apply.interactable = valid;
            status.text = valid ? "추천 보정  " + recommendation.ToString("+0;-0;0") + " ms\n‘측정값 적용’을 누르면 저장됩니다." :
                "박자가 일정하지 않거나 측정 범위를 벗어났습니다.\n다시 측정하거나 위에서 직접 조절하세요.";
        }

        private void ApplyRecommendation()
        {
            if (apply.interactable) SetOffset(recommendation);
        }

        public void CancelMeasurement()
        {
            bool interrupted = Running;
            bool discardedRecommendation = apply != null && apply.interactable;
            Running = false; measurement = null;
            if (audioSource != null) audioSource.Stop();
            mutePreview?.Invoke(false);
            if (start != null) start.interactable = true;
            if (apply != null) apply.interactable = false;
            if (interrupted && status != null) status.text = "측정을 중단했습니다. 다시 시작해 주세요.";
            else if (discardedRecommendation && status != null)
                status.text = "측정값을 적용하지 않고 초기화했습니다.\n다시 측정하거나 위에서 직접 조절하세요.";
        }

        private void OnDisable() => CancelMeasurement();
        private void OnApplicationFocus(bool focused) { if (!focused) CancelMeasurement(); }
        private void OnApplicationPause(bool paused) { if (paused) CancelMeasurement(); }
        private void OnDestroy() { if (clicks != null) Destroy(clicks); }

        private static AudioClip CreateClickTrack()
        {
            const int rate = 44100;
            int count = TimingCalibration.WarmupBeats + TimingCalibration.MeasuredBeats;
            var samples = new float[(int)(count * TimingCalibration.BeatSeconds * rate)];
            for (int beat = 0; beat < count; beat++)
                for (int i = 0; i < rate * .045; i++)
                {
                    double t = (double)i / rate;
                    samples[(int)Math.Round(beat * TimingCalibration.BeatSeconds * rate) + i] =
                        (float)(Math.Sin(t * 2 * Math.PI * 1100) * Math.Exp(-t * 95) * Math.Min(1, t * 1500) * .65);
                }
            var clip = AudioClip.Create("Timing calibration clicks", samples.Length, 1, rate, false);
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
            label.font = font; label.fontSize = ResponsiveUi.ReadableFontSize(size); label.color = Color.white; label.text = value;
            label.alignment = TextAnchor.MiddleLeft; label.raycastTarget = false;
            return label;
        }

        private Button Button(string name, string caption, Rect bounds, UnityEngine.Events.UnityAction action) =>
            MenuButtonStyle.Create(Rect(name, bounds), caption, font, action);
    }
}
