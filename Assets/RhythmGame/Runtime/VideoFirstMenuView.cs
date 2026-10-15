using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Gonggam.Rhythm
{
    /// <summary>Video-first menus on their own layer. The reference playfield remains untouched.</summary>
    public sealed class VideoFirstMenuView : IDisposable
    {
        private readonly RhythmGameController game;
        private readonly RectTransform root, safeArea, content, referenceSafeArea;
        private readonly Font font;
        private readonly VideoBackdrop background;
        private readonly AudioSource previewAudio;
        private readonly GameObject videoSurface;
        private readonly MenuSurfaceGraphic scrim;
        private readonly MenuVideoPlaylist playlist;
        private readonly Texture2D characters;
        private MenuCharacterView characterView;
        private float characterTime;
        private int characterFrame = -1;
        private bool skipCharacterDelta;
        private SongChart lastSelection;
        private bool hasSelection;
        private RectTransform page, loadingIndicator;
        private Text backgroundCaption;
        private double videoStart;
        private SongChart previewSong;
        private double previewStart, previewEnd;
        private bool clockStarted;
        private bool suspended;
        private bool isPauseOverlay;
        private double suspendedAt;
        private readonly Color paper = new Color(0.97f, 0.96f, 0.94f);
        private readonly Color charcoal = new Color(0.09f, 0.09f, 0.10f, 0.76f);
        public VideoClip BackgroundClip => background.Clip;
        public bool IsVisible => root.gameObject.activeSelf;
        public bool BackgroundReady => background.ReadyToStart;
        public MenuCharacterView CharactersView => characterView;

        public VideoFirstMenuView(RhythmGameController controller, Canvas canvas, RectTransform playContent,
            MenuVideoPlaylist videos)
        {
            game = controller;
            playlist = videos;
            font = Resources.Load<Font>("Rhythm/Fonts/NanumGothic-Regular") ??
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            characters = Resources.Load<Texture2D>("Rhythm/Menu/Characters");
            referenceSafeArea = (RectTransform)playContent.parent;
            root = Stretch("Video-first menu", canvas.transform);
            background = root.gameObject.AddComponent<VideoBackdrop>();
            background.Initialize(root);
            previewAudio = root.gameObject.AddComponent<AudioSource>();
            previewAudio.playOnAwake = false;
            previewAudio.loop = false;
            previewAudio.spatialBlend = 0;
            previewAudio.ignoreListenerPause = true;
            previewAudio.volume = game.MusicVolume;
            videoSurface = root.GetChild(0).gameObject;
            scrim = Stretch("Video scrim", root).gameObject.AddComponent<MenuSurfaceGraphic>();
            scrim.color = Color.black;
            scrim.Radius = 0;
            scrim.LeftOpacity = 0.86f;
            scrim.RightOpacity = 0.18f;
            scrim.GradientStart = 0.35f;
            scrim.raycastTarget = true;
            safeArea = Stretch("Safe Area", root);
            content = Stretch("Content", safeArea);
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(1672, 941);
            root.gameObject.SetActive(false);
        }

        private void Open(bool newVideo, bool pauseOverlay = false, bool useSelectedVideo = false)
        {
            bool wasVisible = IsVisible;
            bool wasPaused = isPauseOverlay;
            if (!wasVisible || wasPaused) skipCharacterDelta = true;
            isPauseOverlay = pauseOverlay;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            videoSurface.SetActive(!pauseOverlay);
            if (pauseOverlay) StopPreview();
            // Pausing shows the frozen gameplay underneath, never a random menu video.
            scrim.LeftOpacity = pauseOverlay ? 0.42f : 0.86f;
            scrim.RightOpacity = pauseOverlay ? 0.42f : 0.18f;
            scrim.SetVerticesDirty();
            if (!pauseOverlay)
            {
                bool restart = newVideo || !wasVisible || wasPaused;
                // Selection/loading preview the highlighted track, including its missing-video fallback.
                VideoClip next = useSelectedVideo ? game.SelectedSong?.backgroundVideo
                    : restart ? playlist.Next(background.Clip) : background.Clip;
                SongChart nextSong = useSelectedVideo ? game.SelectedSong : playlist.SongFor(next);
                if (restart || next != background.Clip || nextSong != previewSong)
                {
                    previewAudio.Stop();
                    previewSong = nextSong;
                    previewAudio.clip = nextSong != null ? nextSong.music : null;
                    if (previewAudio.clip != null && previewAudio.clip.loadState == AudioDataLoadState.Unloaded)
                        previewAudio.clip.LoadAudioData();
                    background.SetClip(next);
                    background.Restart();
                    SetPreviewRange();
                    clockStarted = false;
                }
            }
            if (page != null)
            {
                page.gameObject.SetActive(false);
                page.name = "Retired page";
                UnityEngine.Object.Destroy(page.gameObject);
            }
            loadingIndicator = null;
            characterView = null;
            page = Stretch("Page", content);
            if (!pauseOverlay)
            {
                Panel("Background credit panel", new Rect(1018, 30, 592, 54), charcoal, 27);
                backgroundCaption = Label("Background credit", "", new Rect(1040, 42, 548, 30), 17);
                backgroundCaption.alignment = TextAnchor.MiddleRight;
                Label("Version", "GONGGAM  " + Application.version, new Rect(64, 893, 420, 24), 16);
                UpdateBackgroundCaption();
            }
            Tick();
        }

        public void ShowPause(string track)
        {
            Open(false, true);
            Label("Title", "PAUSE", new Rect(496, 280, 680, 96), 76, true).alignment = TextAnchor.MiddleCenter;
            var bounds = new Rect(516, 417, 640, 178);
            Panel("Pause panel", bounds, new Color(0.045f, 0.045f, 0.055f, 0.88f), 32);
            PauseAction("Song select", 548, PauseActionIconGraphic.Symbol.Back, game.ReturnToSelection);
            PauseAction("Restart", 748, PauseActionIconGraphic.Symbol.Restart, game.StartSong);
            PauseAction("Primary", 948, PauseActionIconGraphic.Symbol.Play, game.ResumeSong);
            Label("Hint", "Esc / Enter 키로 이어하기", new Rect(496, 610, 680, 32), 20).alignment = TextAnchor.MiddleCenter;
        }

        private void PauseAction(string name, float x, PauseActionIconGraphic.Symbol symbol, UnityAction action)
        {
            MenuButtonStyle.Create(Rect(name, page, new Rect(x + 24, 442, 128, 128)), "", font, action,
                symbol, name == "Primary");
        }

        public void ShowTitle()
        {
            Open(true);
            Label("Eyebrow", "영상과 함께하는 리듬 게임", new Rect(72, 187, 620, 44), 25);
            Label("Title", "GONGGAM", new Rect(64, 246, 950, 123), 106, true);
            Label("Subtitle", "좋아하는 순간을, 리듬으로.", new Rect(72, 375, 680, 50), 30);
            Button("Primary", "게임 시작", new Rect(72, 479, 416, 72), game.ReturnToSelection, true, PauseActionIconGraphic.Symbol.Play);
            Button("Settings", "음량 설정", new Rect(72, 571, 416, 72), game.ShowSettings, symbol: PauseActionIconGraphic.Symbol.Settings);
            Characters(new Rect(610, 599, 970, 323));
        }

        public void ShowSelection(bool newVideo = false)
        {
            bool changedSong = hasSelection && lastSelection != game.SelectedSong;
            hasSelection = true;
            lastSelection = game.SelectedSong;
            Open(newVideo, useSelectedVideo: true);
            SongChart song = game.SelectedSong;
            Button("Back", "타이틀", new Rect(64, 30, 208, 72), game.ReturnToTitle, symbol: PauseActionIconGraphic.Symbol.Back);
            Label("Eyebrow", "노래 선택", new Rect(68, 137, 720, 42), 26);
            Label("Title", song != null ? song.title : "NEON STEPS", new Rect(64, 185, 1150, 102), 76, true);
            float seconds = song != null && song.music != null ? song.music.length : 0;
            string length = TimeSpan.FromSeconds(seconds).ToString(@"m\:ss");
            string details = song != null ? song.artist + "   /   " + song.bpm.ToString("0") + " BPM   /   " + length : "Original synth demo / 120 BPM";
            Label("Subtitle", details, new Rect(70, 300, 1000, 48), 29);
            Label("Chart", game.HasChart ? "TAP / HOLD / FLICK + CENTER TRACE   ·   NORMAL" : "MUSIC + VIDEO", new Rect(70, 386, 1100, 35), 23);
            Label("Best", "BEST  " + game.SelectedBestScore.ToString("N0"), new Rect(70, 433, 550, 30), 22);
            if (game.HasChart)
                Label("Controls", "좌우 레인: 탭 · 홀드 · 파랑 화살표 튕기기 / 중앙: 금색 따라가기\nPC: D / F / J / K 유지 + ← →로 플릭 · 중앙은 Space + ← →", new Rect(70, 475, 1150, 65), 19);
            Button("Primary", "플레이", new Rect(1182, 407, 420, 72), game.StartSong, true, PauseActionIconGraphic.Symbol.Play);

            Panel("Filmstrip", new Rect(58, 516, 1556, 217), new Color(0.08f, 0.08f, 0.09f, 0.66f), 28);
            int count = game.SongCount;
            int slots = Mathf.Min(count, 4);
            float cardWidth = slots > 0 ? Mathf.Min(350, 1228f / slots - 16) : 350;
            int first = Mathf.Clamp(game.SelectedSongIndex - 1, 0, Mathf.Max(0, count - slots));
            for (int slot = 0; slot < slots; slot++)
            {
                int index = first + slot;
                SongChart item = game.SongAt(index);
                float x = 222 + slot * (cardWidth + 16);
                bool selected = item == song;
                var card = MenuButtonStyle.Create(Rect("Song " + index, page, new Rect(x, 540, cardWidth, 165)),
                    "", font, () => game.SelectSong(index), card: true);
                card.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                Texture2D thumbnail = item != null ? item.menuThumbnail : null;
                if (thumbnail != null)
                {
                    var art = Stretch("Video still", card.transform).gameObject.AddComponent<RawImage>();
                    art.texture = thumbnail;
                    art.raycastTarget = false;
                    // The still is confined to the card; fill its width without distorting it.
                    art.uvRect = Crop((float)thumbnail.width / thumbnail.height, cardWidth / 165);
                    var shade = Stretch("Caption shade", card.transform).gameObject.AddComponent<Image>();
                    shade.color = new Color(0, 0, 0, 0.74f);
                    shade.raycastTarget = false;
                    shade.rectTransform.anchorMax = new Vector2(1, 0.3f);
                }
                var caption = Label("Song caption " + index, item != null ? item.title : "Unavailable",
                    new Rect(x + 14, 661, cardWidth - 28, 36), 22, selected);
                caption.alignment = TextAnchor.MiddleCenter;
                Panel("Song border " + index, new Rect(x, 540, cardWidth, 165),
                    selected ? paper : new Color(1, 1, 1, .3f), MenuButtonStyle.Radius).BorderWidth = selected ? 3 : 1.5f;
            }
            Button("Previous song", "", new Rect(89, 583, 72, 72), () => game.ChangeSong(-1), symbol: PauseActionIconGraphic.Symbol.Previous).interactable = count > 1;
            Button("Next song", "", new Rect(1511, 583, 72, 72), () => game.ChangeSong(1), symbol: PauseActionIconGraphic.Symbol.Next).interactable = count > 1;
            Label("Selection index", count > 0 ? (game.SelectedSongIndex + 1) + " / " + count : "DEMO",
                new Rect(1497, 686, 94, 30), 18).alignment = TextAnchor.MiddleCenter;
            Characters(new Rect(491, 694, 690, 230), MenuCharacterMood.Selection);
            if (changedSong) characterView?.ReactToSelection();
        }

        public void ShowLoading(string track)
        {
            Open(false, useSelectedVideo: true);
            Label("Eyebrow", "다음 곡을 준비하고 있어요", new Rect(72, 300, 1050, 50), 26);
            Label("Title", track, new Rect(68, 365, 1250, 105), 70, true);
            Label("Subtitle", "영상 준비가 끝나면 카운트다운이 시작됩니다.", new Rect(72, 490, 1000, 44), 26);
            Panel("Loading track", new Rect(72, 574, 680, 8), new Color(1, 1, 1, 0.22f), 4);
            loadingIndicator = Panel("Loading indicator", new Rect(72, 574, 180, 8), paper, 4).rectTransform;
            Button("Cancel", "취소", new Rect(72, 630, 208, 72), game.ReturnToSelection, symbol: PauseActionIconGraphic.Symbol.Close);
            Characters(new Rect(816, 694, 768, 256), MenuCharacterMood.Loading);
        }

        public void ShowResults(RhythmSession session, int best)
        {
            Open(true);
            Button("Back", "노래 선택", new Rect(64, 30, 240, 72), game.ReturnToSelection, symbol: PauseActionIconGraphic.Symbol.Back);
            Panel("Results panel", new Rect(914, 119, 694, 735), charcoal, 32);
            Label("Eyebrow", "플레이 결과", new Rect(964, 163, 570, 38), 25);
            Label("Title", game.SelectedSong != null ? game.SelectedSong.title : "NEON STEPS", new Rect(964, 215, 590, 68), 42, true);
            if (session != null)
            {
                Label("Score", session.Score.ToString("N0"), new Rect(964, 305, 590, 95), 78, true);
                Label("Accuracy", "정확도  " + session.Accuracy.ToString("F2") + "%", new Rect(968, 410, 540, 40), 26);
                Label("Max combo", "최대 콤보  " + session.MaxCombo + " / " + session.TotalNotes, new Rect(968, 461, 540, 37), 24);
                Label("Judgements", "PERFECT   " + session.Count(Judgement.Perfect) + "     GREAT   " + session.Count(Judgement.Great) +
                    "\nGOOD         " + session.Count(Judgement.Good) + "     MISS       " + session.Count(Judgement.Miss),
                    new Rect(968, 522, 572, 90), 23);
                Label("Best", "BEST  " + best.ToString("N0"), new Rect(968, 635, 540, 34), 24);
            }
            else Label("Preview complete", "음악 감상이 끝났습니다.\n다른 곡도 감상해 보세요.", new Rect(968, 354, 540, 160), 28);
            Button("Primary", "다시 플레이", new Rect(964, 722, 283, 72), game.StartSong, true, PauseActionIconGraphic.Symbol.Restart);
            Button("Song select", "노래 선택", new Rect(1268, 722, 282, 72), game.ReturnToSelection, symbol: PauseActionIconGraphic.Symbol.Back);
            Characters(new Rect(50, 605, 820, 273), MenuCharacterMood.Results);
            characterView?.Celebrate();
        }

        public void ShowError(string message)
        {
            Open(false);
            Label("Title", "곡을 준비하지 못했어요", new Rect(72, 264, 1150, 95), 58, true);
            Label("Error", message, new Rect(76, 385, 1130, 140), 26);
            Button("Song select", "노래 선택으로", new Rect(72, 585, 340, 72), game.ReturnToSelection, true, PauseActionIconGraphic.Symbol.Back);
        }

        public void ShowSettings()
        {
            Open(false);
            Label("Title", "음량 설정", new Rect(72, 187, 750, 92), 64, true);
            VolumeSlider("음악", 343, game.MusicVolume, game.SetMusicVolume);
            VolumeSlider("타격음", 493, game.HitSoundVolume, game.SetHitSoundVolume);
            Button("Back", "완료", new Rect(72, 674, 320, 72), game.ReturnToTitle, true, PauseActionIconGraphic.Symbol.Check);
            Characters(new Rect(865, 650, 740, 247), MenuCharacterMood.Settings);
            characterView?.SetListeningVolume(game.MusicVolume);
        }

        private void VolumeSlider(string caption, float y, float value, UnityAction<float> onChange)
        {
            Label(caption, caption, new Rect(72, y, 250, 40), 28);
            Text reading = Label(caption + " value", Mathf.RoundToInt(value * 100) + "%", new Rect(687, y, 120, 40), 26);
            var rect = Rect("Slider " + caption, page, new Rect(72, y + 54, 700, 54));
            var hit = rect.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var track = Stretch("Track", rect).gameObject.AddComponent<Image>();
            track.color = new Color(1, 1, 1, 0.24f);
            track.rectTransform.anchorMin = new Vector2(0, 0.43f);
            track.rectTransform.anchorMax = new Vector2(1, 0.57f);
            var handleArea = Stretch("Handle area", rect);
            handleArea.anchorMin = new Vector2(0, .5f);
            handleArea.anchorMax = new Vector2(1, .5f);
            handleArea.offsetMin = new Vector2(18, 0);
            handleArea.offsetMax = new Vector2(-18, 0);
            var handle = Stretch("Handle", handleArea).gameObject.AddComponent<MenuSurfaceGraphic>();
            handle.color = paper;
            handle.Radius = MenuButtonStyle.Radius;
            handle.rectTransform.anchorMin = handle.rectTransform.anchorMax = new Vector2(0, 0.5f);
            handle.rectTransform.sizeDelta = new Vector2(36, 36);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(v =>
            {
                onChange(v);
                reading.text = Mathf.RoundToInt(v * 100) + "%";
                characterView?.SetListeningVolume(game.MusicVolume, true);
            });
        }

        public void Hide()
        {
            StopPreview();
            root.gameObject.SetActive(false);
            skipCharacterDelta = true;
        }

        public void SetMusicVolume(float volume) => previewAudio.volume = Mathf.Clamp01(volume);

        private void StopPreview()
        {
            previewAudio.Stop();
            background.StopAndClear();
            clockStarted = false;
        }

        private void SetPreviewRange()
        {
            double length = previewAudio.clip != null ? previewAudio.clip.length : double.PositiveInfinity;
            if (background.Clip != null && background.Clip.length > 0)
                length = Math.Min(length, background.Clip.length);
            double duration = previewSong != null ? previewSong.previewDurationSeconds : length;
            if (double.IsNaN(duration) || duration <= 0 || (previewSong != null && double.IsInfinity(duration))) duration = 30;
            duration = Math.Min(duration, length);
            previewStart = previewSong != null ? previewSong.previewStartSeconds : 0;
            if (double.IsNaN(previewStart) || double.IsInfinity(previewStart)) previewStart = 0;
            // Invalid metadata on short clips still yields a useful excerpt, never an end-of-file seek.
            previewStart = Math.Max(0, previewStart);
            if (previewStart >= length) previewStart = Math.Max(0, length - duration);
            previewEnd = Math.Min(length, previewStart + duration);
        }

        private void TickPreview()
        {
            if (clockStarted && AudioSettings.dspTime - videoStart >= previewEnd)
            {
                previewAudio.Stop();
                background.Restart();
                clockStarted = false;
            }
            if (!clockStarted)
            {
                // Seek while silent so decoder startup does not play the intro or offset the music.
                if (!background.PrepareAt(previewStart)) return;
                if (previewAudio.clip != null && previewAudio.clip.loadState == AudioDataLoadState.Loading) return;
                videoStart = AudioSettings.dspTime - previewStart;
                clockStarted = true;
                if (previewAudio.clip != null && previewAudio.clip.loadState == AudioDataLoadState.Loaded)
                {
                    previewAudio.timeSamples = Math.Min(previewAudio.clip.samples - 1,
                        (int)(previewStart * previewAudio.clip.frequency));
                    previewAudio.Play();
                }
            }
            background.Synchronize(AudioSettings.dspTime - videoStart, true);
        }

        public void SetPageVisible(bool visible)
        {
            if (page == null) return;
            if (page.gameObject.activeSelf != visible) skipCharacterDelta = true;
            page.gameObject.SetActive(visible);
        }

        public void Suspend(bool pause)
        {
            if (suspended == pause) return;
            suspended = pause;
            skipCharacterDelta = true;
            if (pause)
            {
                suspendedAt = AudioSettings.dspTime;
                background.Pause();
                previewAudio.Pause();
            }
            else if (clockStarted)
            {
                videoStart += AudioSettings.dspTime - suspendedAt;
                previewAudio.UnPause();
            }
        }

        public void Tick()
        {
            if (!IsVisible) return;
            safeArea.anchorMin = referenceSafeArea.anchorMin;
            safeArea.anchorMax = referenceSafeArea.anchorMax;
            if (!suspended && !isPauseOverlay)
            {
                if (page != null && page.gameObject.activeInHierarchy)
                {
                    // Open() and Update() may both tick one frame. Hidden time and the first
                    // delta after focus/visibility resumes must not consume a queued reaction.
                    if (characterFrame != Time.frameCount)
                    {
                        characterFrame = Time.frameCount;
                        if (skipCharacterDelta) skipCharacterDelta = false;
                        else characterTime += Time.unscaledDeltaTime;
                    }
                    characterView?.SetElapsedTime(characterTime);
                }
                TickPreview();
            }
            if (loadingIndicator != null)
                loadingIndicator.anchoredPosition = new Vector2(72 + Mathf.PingPong(Time.unscaledTime * 280, 500), -574);
        }

        private void UpdateBackgroundCaption()
        {
            backgroundCaption.text = previewSong != null
                ? "지금 재생 중  ·  " + previewSong.artist + " — " + previewSong.title : "";
        }

        private void Characters(Rect bounds, MenuCharacterMood mood = MenuCharacterMood.Listening)
        {
            if (characters == null) return;
            characterView = new MenuCharacterView(page, characters, bounds, mood);
            characterView.SetElapsedTime(characterTime);
        }

        private Text Label(string name, string text, Rect bounds, int size, bool bold = false)
        {
            var label = Rect(name, page, bounds).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = paper;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Math.Max(16, size / 2);
            label.resizeTextMaxSize = size;
            return label;
        }

        private MenuSurfaceGraphic Panel(string name, Rect bounds, Color color, float radius)
        {
            var graphic = Rect(name, page, bounds).gameObject.AddComponent<MenuSurfaceGraphic>();
            graphic.color = color;
            graphic.Radius = radius;
            graphic.raycastTarget = false;
            return graphic;
        }

        private Button Button(string name, string caption, Rect bounds, UnityAction action, bool primary = false,
            PauseActionIconGraphic.Symbol? symbol = null)
        {
            bounds.height = MenuButtonStyle.Height;
            return MenuButtonStyle.Create(Rect(name, page, bounds), caption, font, action, symbol, primary);
        }

        private static Rect Crop(float sourceAspect, float targetAspect)
        {
            if (sourceAspect > targetAspect)
            {
                float width = targetAspect / sourceAspect;
                return new Rect((1 - width) / 2, 0, width, 1);
            }
            float height = sourceAspect / targetAspect;
            return new Rect(0, (1 - height) / 2, 1, height);
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static RectTransform Rect(string name, Transform parent, Rect bounds)
        {
            var rect = Stretch(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(bounds.x, -bounds.y);
            rect.sizeDelta = bounds.size;
            return rect;
        }

        public void Dispose()
        {
            StopPreview();
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
