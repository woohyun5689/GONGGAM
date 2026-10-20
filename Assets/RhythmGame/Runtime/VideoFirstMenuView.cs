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
        private readonly RectTransform root, safeArea, content, referenceSafeArea, playfieldContent;
        private readonly Font font;
        private readonly VideoBackdrop background;
        private readonly AudioSource previewAudio;
        private readonly GameObject videoSurface;
        private readonly MenuSurfaceGraphic scrim;
        private readonly MenuVideoPlaylist playlist;
        private readonly Texture2D characters;
        private readonly TitleStageView titleStage;
        private readonly System.Collections.Generic.List<RawImage> thumbnails = new System.Collections.Generic.List<RawImage>();
        private readonly System.Collections.Generic.List<(RectTransform rect, Rect bounds, Vector2 anchor)> touchButtons =
            new System.Collections.Generic.List<(RectTransform, Rect, Vector2)>();
        private bool isTitle;
        private bool isCalibration;
        private readonly GameMenuPanelView menuPanel;
        private MenuCharacterView characterView;
        private SongSelectionFanView selectionView;
        private float characterTime;
        private int characterFrame = -1;
        private bool skipCharacterDelta;
        private SongChart lastSelection;
        private bool hasSelection;
        private RectTransform page, loadingIndicator;
        private Vector2 pageAnchor = ResponsiveUi.TopLeft;
        private Text backgroundCaption, resumeCountdown;
        private double videoStart;
        private SongChart previewSong;
        private double previewStart, previewEnd;
        private bool clockStarted;
        private double previewWaitStarted = -1;
        private bool suspended;
        private bool isPauseOverlay;
        private double suspendedAt;
        private readonly Color paper = new Color(0.97f, 0.96f, 0.94f);
        private readonly Color charcoal = new Color(0.09f, 0.09f, 0.10f, 0.76f);
        public VideoClip BackgroundClip => background.Clip;
        public bool IsVisible => root.gameObject.activeSelf;
        public bool BackgroundReady => isTitle || background.ReadyToStart;
        public bool TitleExitComplete => titleStage.ExitComplete;
        public bool TitleEntranceComplete => isTitle && titleStage.EntranceComplete;
        public MenuCharacterView CharactersView => characterView;

        public VideoFirstMenuView(RhythmGameController controller, Canvas canvas, RectTransform playContent,
            MenuVideoPlaylist videos)
        {
            game = controller;
            playlist = videos;
            font = Resources.Load<Font>("Rhythm/Fonts/NanumGothic-Regular") ??
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            characters = Resources.Load<Texture2D>("Rhythm/Menu/Characters");
            playfieldContent = playContent;
            referenceSafeArea = (RectTransform)playContent.parent;
            root = Stretch("Video-first menu", canvas.transform);
            background = root.gameObject.AddComponent<VideoBackdrop>();
            ApplyBackgroundSettings();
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
            ResponsiveUi.Fill(content);
            titleStage = Stretch("Stage title", root).gameObject.AddComponent<TitleStageView>();
            titleStage.Initialize(referenceSafeArea, font);
            titleStage.gameObject.SetActive(false);
            menuPanel = new GameMenuPanelView(game, content, font);
            Canvas.preWillRenderCanvases += RefreshLayout;
            root.gameObject.SetActive(false);
        }

        private void Open(bool newVideo, bool pauseOverlay = false, bool useSelectedVideo = false, bool titleScreen = false,
            bool resultScreen = false, bool selectionScreen = false, bool calibrationScreen = false)
        {
            bool wasVisible = IsVisible;
            bool wasPaused = isPauseOverlay;
            bool wasTitle = isTitle;
            bool wasCalibration = isCalibration;
            isTitle = titleScreen;
            isCalibration = calibrationScreen;
            menuPanel.Hide();
            if (!wasVisible || wasPaused) skipCharacterDelta = true;
            isPauseOverlay = pauseOverlay;
            // Only the pause menu shares its background with the playfield.
            playfieldContent.gameObject.SetActive(pauseOverlay);
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            videoSurface.SetActive(!pauseOverlay && !isTitle && !isCalibration);
            scrim.gameObject.SetActive(!isTitle);
            titleStage.gameObject.SetActive(isTitle);
            if (pauseOverlay || isTitle || isCalibration) StopPreview();
            // Pausing shows the frozen gameplay underneath, never a random menu video.
            scrim.LeftOpacity = isCalibration ? 1 : pauseOverlay ? 0.42f : selectionScreen ? 0.20f : resultScreen ? 0.78f : 0.86f;
            scrim.RightOpacity = isCalibration ? 1 : pauseOverlay ? 0.42f : selectionScreen ? 0.26f : resultScreen ? 0.78f : 0.18f;
            scrim.SetVerticesDirty();
            if (!pauseOverlay && !isTitle && !isCalibration)
            {
                bool restart = newVideo || !wasVisible || wasPaused || wasTitle || wasCalibration;
                // Selection/loading/results use the selected track, including its missing-video fallback.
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
                    previewWaitStarted = -1;
                }
            }
            // Keep sleeve transforms and pointer capture alive while changing tracks.
            // Video preparation remains independent of the UI animation.
            if (selectionScreen && selectionView != null && page != null && wasVisible && !wasPaused && !wasTitle)
            {
                page.gameObject.SetActive(true);
                return;
            }
            selectionView = null;
            if (page != null)
            {
                page.gameObject.SetActive(false);
                page.name = "Retired page";
                UnityEngine.Object.Destroy(page.gameObject);
            }
            loadingIndicator = null;
            thumbnails.Clear();
            touchButtons.Clear();
            characterView = null;
            backgroundCaption = null;
            resumeCountdown = null;
            page = Stretch("Page", content);
            pageAnchor = ResponsiveUi.TopLeft;
            if (!pauseOverlay && !isTitle && !resultScreen && !selectionScreen && !isCalibration)
            {
                Panel("Background credit panel", new Rect(1018, 30, 592, 54), charcoal, 27, ResponsiveUi.TopRight);
                backgroundCaption = Label("Background credit", "", new Rect(1040, 42, 548, 30), 17, anchor: ResponsiveUi.TopRight);
                backgroundCaption.alignment = TextAnchor.MiddleRight;
                Label("Version", "GONGGAM  " + Application.version, new Rect(64, 887, 420, 30), 16, anchor: ResponsiveUi.BottomLeft);
                UpdateBackgroundCaption();
            }
            Tick();
        }

        public void ShowPause(string track)
        {
            Open(false, true);
            pageAnchor = ResponsiveUi.Center;
            Label("Title", "PAUSE", new Rect(496, 242, 680, 96), 76, true).alignment = TextAnchor.MiddleCenter;
            var bounds = new Rect(324, 392, 1024, 320);
            Panel("Pause panel", bounds, new Color(0.045f, 0.045f, 0.055f, 0.88f), 32);
            // Edge-to-edge gaps are 144 and 224 reference units. Keep the resume
            // action farther from the two actions that discard the current run.
            PauseAction("Song select", 388, PauseActionIconGraphic.Symbol.Back, game.ReturnToSelection);
            PauseAction("Restart", 708, PauseActionIconGraphic.Symbol.Restart, game.StartSong);
            PauseAction("Primary", 1108, PauseActionIconGraphic.Symbol.Play, game.ResumeSong);
            Label("Hint", game.IsTutorial ? "이어하면 현재 연습 단계부터 다시 시작합니다" : "이어하기 버튼을 눌러 계속 플레이하세요",
                new Rect(376, 748, 920, 48), 24).alignment = TextAnchor.MiddleCenter;
        }

        private void PauseAction(string name, float x, PauseActionIconGraphic.Symbol symbol, UnityAction action)
        {
            MenuButtonStyle.Create(Rect(name, page, new Rect(x, 424, 176, 176)), "", font, action,
                symbol, name == "Primary");
            Label(name + " label", name == "Song select" ? "곡 선택" : name == "Restart" ? "다시 시작" : "이어하기",
                new Rect(x - 40, 632, 256, 48), 28).alignment = TextAnchor.MiddleCenter;
        }

        public void ShowResumeCountdown(int seconds)
        {
            // Replace the pause buttons immediately; the full-screen scrim blocks
            // touches from reaching gameplay or the retired pause controls.
            Open(false, true);
            pageAnchor = ResponsiveUi.Center;
            Label("Title", "잠시 후 이어집니다", new Rect(476, 240, 720, 64), 36, true)
                .alignment = TextAnchor.MiddleCenter;
            resumeCountdown = Label("Resume countdown", seconds.ToString(), new Rect(676, 330, 320, 200), 156, true);
            resumeCountdown.alignment = TextAnchor.MiddleCenter;
            Label("Hint", "손가락을 플레이 위치로 옮겨주세요", new Rect(376, 568, 920, 56), 28)
                .alignment = TextAnchor.MiddleCenter;
        }

        public void SetResumeCountdown(int seconds)
        {
            if (resumeCountdown == null) return;
            string value = Mathf.Clamp(seconds, 1, 3).ToString();
            if (resumeCountdown.text != value) resumeCountdown.text = value;
        }

        public void ShowTitle()
        {
            Open(false, titleScreen: true);
            titleStage.Open();
        }

        public void PlayTitleExit(Vector2 screenPoint) => titleStage.BeginExit(screenPoint);
        public void CancelTitleExit() => titleStage.CancelExit();

        public void SetSelectionDirection(int direction) => selectionView?.SetDirection(direction);

        public void ShowSelection(bool newVideo = false)
        {
            bool changedSong = hasSelection && lastSelection != game.SelectedSong;
            hasSelection = true;
            lastSelection = game.SelectedSong;
            Open(newVideo, useSelectedVideo: true, selectionScreen: true);
            if (selectionView == null)
            {
                selectionView = page.gameObject.AddComponent<SongSelectionFanView>();
                selectionView.Initialize(game, font, characters);
                characterView = selectionView.Characters;
                characterView?.SetElapsedTime(characterTime);
            }
            else selectionView.RefreshSong(changedSong);
            if (changedSong) characterView?.ReactToSelection();
        }

        public void ShowLoading(string track)
        {
            Open(false, useSelectedVideo: true);
            pageAnchor = ResponsiveUi.CenterLeft;
            Label("Eyebrow", "다음 곡을 준비하고 있어요", new Rect(72, 300, 1050, 50), 26);
            Label("Title", track, new Rect(68, 365, 1250, 105), 70, true);
            Label("Subtitle", "영상 준비가 끝나면 카운트다운이 시작됩니다.", new Rect(72, 490, 1000, 44), 26);
            Panel("Loading track", new Rect(72, 574, 680, 8), new Color(1, 1, 1, 0.22f), 4);
            loadingIndicator = Panel("Loading indicator", new Rect(72, 574, 180, 8), paper, 4).rectTransform;
            Button("Cancel", "취소", new Rect(72, 630, 208, 72), game.ReturnToSelection, symbol: PauseActionIconGraphic.Symbol.Close);
            Characters(new Rect(816, 677, 768, 256), MenuCharacterMood.Loading, ResponsiveUi.BottomRight);
        }

        public void ShowResults(RhythmSession session, int best, bool newRecord = false)
        {
            Open(true, useSelectedVideo: true, resultScreen: true);
            SongChart song = game.SelectedSong;
            Color gold = new Color(1f, .83f, .30f);
            Color muted = new Color(.78f, .79f, .81f);
            Color glass = new Color(.055f, .045f, .045f, .96f);

            ResultBand("Results header", new Rect(0, 40, 1672, 306), new Color(.12f, .07f, .04f, .96f), false);
            ResultBand("Header rule", new Rect(0, 350, 1672, 2), new Color(1, .78f, .32f, .65f), false);
            Panel("Cover frame", new Rect(62, 80, 224, 224), new Color(1, 1, 1, .4f), 4);
            Panel("Cover fallback", new Rect(64, 82, 220, 220), new Color(.12f, .10f, .09f), 2);
            if (song != null && song.menuThumbnail != null)
            {
                var cover = Rect("Song cover", page, new Rect(64, 82, 220, 220)).gameObject.AddComponent<RawImage>();
                cover.texture = song.menuThumbnail;
                cover.raycastTarget = false;
                cover.uvRect = Crop((float)cover.texture.width / cover.texture.height, 1);
                thumbnails.Add(cover);
            }
            else ResultLabel("Cover initials", "GONGGAM", new Rect(80, 166, 188, 48), 24, gold, TextAnchor.MiddleCenter);
            ResultLabel("Eyebrow", "플레이 결과", new Rect(316, 76, 438, 36), 22, gold);
            var title = Label("Title", song != null ? song.title : "NEON STEPS", new Rect(312, 120, 448, 100), 36, true);
            title.resizeTextMinSize = 22;
            ResultLabel("Artist", song != null ? song.artist : "Original synth demo", new Rect(316, 228, 438, 34), 23, paper);
            Panel("Chart badge", new Rect(316, 278, 210, 42), new Color(.04f, .36f, .52f, .94f), 8);
            ResultLabel("Chart mode", session != null ? "5레인 터치" : "음악 감상",
                new Rect(326, 281, 190, 36), 18, paper, TextAnchor.MiddleCenter);

            Panel("Record badge", new Rect(878, 64, 434, 52),
                newRecord ? new Color(.04f, .37f, .53f, .96f) : new Color(.12f, .12f, .13f, .76f), 8, ResponsiveUi.TopRight);
            ResultLabel("Record", session == null ? "LISTENING COMPLETE" : newRecord ? "NEW RECORD!" : "TRACK COMPLETE",
                new Rect(890, 66, 410, 46), 28, paper, TextAnchor.MiddleCenter, ResponsiveUi.TopRight);
            ResultLabel("Score", session != null ? session.Score.ToString("N0") : "THANK YOU",
                new Rect(792, 128, 528, 130), session != null ? 92 : 56, paper, TextAnchor.MiddleRight, ResponsiveUi.TopRight);
            ResultLabel("Best", session != null ? "HIGH SCORE  " + best.ToString("N0") : "음악 감상 완료",
                new Rect(800, 280, 520, 40), 26, muted, TextAnchor.MiddleRight, ResponsiveUi.TopRight);

            Panel("Rank medallion", new Rect(1370, 78, 234, 234), new Color(.10f, .08f, .025f, .84f), 117, ResponsiveUi.TopRight);
            Panel("Rank outer ring", new Rect(1370, 78, 234, 234), gold, 117, ResponsiveUi.TopRight).BorderWidth = 7;
            Panel("Rank inner ring", new Rect(1382, 90, 210, 210), new Color(1, 1, .85f, .7f), 105, ResponsiveUi.TopRight).BorderWidth = 2;
            string rank = session == null ? "—" : ResultRank(session);
            var rankLabel = ResultLabel("Rank", rank, new Rect(1388, 91, 198, 180), 124, gold, TextAnchor.MiddleCenter, ResponsiveUi.TopRight);
            rankLabel.fontStyle = FontStyle.BoldAndItalic;
            ResultLabel("Rank caption", session == null ? "COMPLETE" : "RANK", new Rect(1400, 274, 174, 30), 18, gold,
                TextAnchor.MiddleCenter, ResponsiveUi.TopRight);

            pageAnchor = ResponsiveUi.BottomLeft;
            Panel("Accuracy panel", new Rect(64, 390, 286, 354), glass, 12);
            var statsBounds = new Rect(374, 390, 1234, 354);
            var statsPanel = Panel("Results panel", statsBounds, glass, 12);
            ResponsiveUi.Span(statsPanel.rectTransform, statsBounds, ResponsiveUi.BottomLeft, ResponsiveUi.BottomRight);
            ResultLabel("Accuracy caption", "정확도", new Rect(88, 418, 238, 42), 25, gold);
            ResultLabel("Accuracy", session != null ? session.Accuracy.ToString("F2") + "%" : "—",
                new Rect(84, 470, 246, 72), 48, new Color(.70f, 1, .40f));
            ResultLabel("Note count", session != null ? "판정  " + session.JudgedNotes.ToString("N0") : "감상 완료",
                new Rect(88, 556, 238, 38), 18, muted);

            if (session != null)
            {
                ResultLabel("Combo caption", "MAX COMBO", new Rect(416, 458, 366, 44), 28, muted);
                ResultLabel("Max combo", session.MaxCombo.ToString("N0"), new Rect(410, 508, 372, 94), 68, paper);
                ResultLabel("Combo total", "/ " + session.TotalNotes.ToString("N0") + " NOTES", new Rect(416, 620, 366, 36), 23, muted);
                ResultJudgement(session, Judgement.Perfect, 414, gold);
                ResultJudgement(session, Judgement.Great, 492, new Color(.56f, .88f, 1));
                ResultJudgement(session, Judgement.Good, 570, paper);
                ResultJudgement(session, Judgement.Miss, 648, new Color(1, .52f, .48f));
            }
            else
            {
                ResultLabel("Preview complete", "음악 감상이 끝났습니다.", new Rect(428, 458, 1080, 70), 42, paper);
                ResultLabel("Preview hint", "다시 감상하거나 다른 곡을 선택해 보세요.", new Rect(432, 564, 1080, 58), 28, muted);
            }
            Characters(new Rect(72, 620, 270, 90), MenuCharacterMood.Results, ResponsiveUi.BottomLeft);
            characterView?.Celebrate();
            string summary = session == null ? "MUSIC + VIDEO" : session.Complete && session.MaxCombo == session.TotalNotes
                ? "FULL COMBO!" : "플레이 완료 · 수고하셨습니다!";
            ResultLabel("Clear status", summary, new Rect(374, 752, 1234, 40), 23, gold,
                TextAnchor.MiddleCenter, ResponsiveUi.BottomRight);
            ResultBand("Navigation shade", new Rect(0, 804, 1672, 137), new Color(.035f, .025f, .025f, .76f), true);
            ResultBand("Navigation rule", new Rect(0, 804, 1672, 2), new Color(1, .78f, .32f, .4f), true);
            ResultButton("Primary", session != null ? "다시 플레이" : "다시 감상", new Rect(438, 830, 360, 90),
                game.StartSong, PauseActionIconGraphic.Symbol.Restart);
            ResultButton("Song select", "곡 선택", new Rect(874, 830, 360, 90), game.ReturnToSelection, PauseActionIconGraphic.Symbol.Next);
        }

        private static string ResultRank(RhythmSession session)
        {
            // Grades use weighted accuracy; an unplayed session must not show its default 100% as S.
            double accuracy = session.JudgedNotes > 0 ? session.Accuracy : 0;
            return accuracy >= 95 ? "S" : accuracy >= 90 ? "A" : accuracy >= 80 ? "B" : accuracy >= 70 ? "C" : "D";
        }

        private Text ResultLabel(string name, string text, Rect bounds, int size, Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft, Vector2? anchor = null)
        {
            var label = Label(name, text, bounds, size, true, anchor);
            label.color = color;
            label.alignment = alignment;
            return label;
        }

        private void ResultBand(string name, Rect bounds, Color color, bool bottom)
        {
            var band = Panel(name, bounds, color, 0);
            ResponsiveUi.Span(band.rectTransform, bounds, bottom ? ResponsiveUi.BottomLeft : ResponsiveUi.TopLeft,
                bottom ? ResponsiveUi.BottomRight : ResponsiveUi.TopRight);
        }

        private void ResultJudgement(RhythmSession session, Judgement judgement, float y, Color color)
        {
            int count = session.Count(judgement);
            double percent = session.JudgedNotes > 0 ? count * 100.0 / session.JudgedNotes : 0;
            ResultLabel(judgement + " label", judgement.ToString().ToUpperInvariant(), new Rect(910, y, 238, 52), 27,
                color, anchor: ResponsiveUi.BottomRight);
            ResultLabel(judgement + " count", count.ToString("N0"), new Rect(1158, y - 4, 216, 60), 39,
                paper, TextAnchor.MiddleRight, ResponsiveUi.BottomRight);
            ResultLabel(judgement + " percent", "(" + percent.ToString("F2") + "%)", new Rect(1388, y + 6, 178, 40), 22,
                new Color(.78f, .79f, .81f), TextAnchor.MiddleRight, ResponsiveUi.BottomRight);
        }

        private void ResultButton(string name, string caption, Rect bounds, UnityAction action, PauseActionIconGraphic.Symbol symbol)
        {
            var button = Button(name, caption, bounds, action, true, symbol, ResponsiveUi.BottomCenter);
            var colors = button.colors;
            colors.normalColor = new Color(.48f, .065f, .035f, .96f);
            colors.highlightedColor = new Color(.68f, .15f, .075f, 1);
            colors.pressedColor = new Color(.28f, .035f, .02f, 1);
            colors.selectedColor = colors.highlightedColor;
            button.colors = colors;
            button.targetGraphic.CrossFadeColor(colors.normalColor, 0, true, true);
            var frame = button.transform.Find("Frame").GetComponent<MenuSurfaceGraphic>();
            frame.color = new Color(1, .78f, .44f, .8f);
        }

        public void ShowError(string message)
        {
            Open(false);
            pageAnchor = ResponsiveUi.CenterLeft;
            Label("Title", "곡을 준비하지 못했어요", new Rect(72, 264, 1150, 95), 58, true);
            Label("Error", message, new Rect(76, 385, 1130, 140), 26);
            Button("Song select", "노래 선택으로", new Rect(72, 585, 340, 72), game.ReturnToSelection, true, PauseActionIconGraphic.Symbol.Back);
        }

        public void ShowMenu()
        {
            selectionView?.CancelInput();
            menuPanel.ShowMenu();
            if (page != null) page.gameObject.SetActive(false);
        }

        public void ShowSettings(bool restoreNavigation = false)
        {
            // Full-page screens need a selection backdrop before opening the dialog.
            if (isTitle || isCalibration || !IsVisible || selectionView == null) ShowSelection();
            selectionView?.CancelInput();
            menuPanel.ShowSettings(restoreNavigation);
            if (page != null) page.gameObject.SetActive(false);
        }

        public bool BackToMenu() => menuPanel.BackToMenu();
        public void CloseMenu()
        {
            menuPanel.Close();
            if (page != null) page.gameObject.SetActive(true);
            skipCharacterDelta = true;
        }

        public void ShowTimingCalibration()
        {
            Open(false, calibrationScreen: true);
            var timingRect = Rect("Timing calibration screen", page, new Rect(68, 70, 1536, 800), ResponsiveUi.Center);
            var timing = timingRect.gameObject.AddComponent<TimingCalibrationView>();
            timing.Initialize(game, font, muted => { if (previewAudio != null) previewAudio.mute = muted; });
        }

        public void Hide()
        {
            menuPanel.Hide();
            selectionView?.CancelInput();
            StopPreview();
            root.gameObject.SetActive(false);
            playfieldContent.gameObject.SetActive(true);
            skipCharacterDelta = true;
        }

        public void SetMusicVolume(float volume) => previewAudio.volume = Mathf.Clamp01(volume);

        public void ApplyBackgroundSettings() => background.SetPresentation(game.BackgroundVideoEnabled, game.BackgroundBrightness);

        private void StopPreview()
        {
            previewAudio.Stop();
            background.StopAndClear();
            clockStarted = false;
            previewWaitStarted = -1;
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
                previewWaitStarted = -1;
            }
            if (!clockStarted)
            {
                // Seek while silent so decoder startup does not play the intro or offset the music.
                if (previewWaitStarted < 0) previewWaitStarted = game.ForegroundTime;
                if (!background.PrepareAt(previewStart))
                {
                    // isPrepared alone does not cover a seek whose completion callback
                    // never arrives. Keep the menu usable and let its audio start without
                    // video after a bounded foreground wait, including on the result page.
                    if (game.ForegroundTime - previewWaitStarted < 15) return;
                    background.UseBlackFallback("Menu preview preparation or seeking timed out.");
                }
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
            menuPanel.SetPageVisible(visible);
            if (page == null) return;
            if (!visible) selectionView?.CancelInput();
            bool showPage = visible && !menuPanel.IsVisible;
            if (page.gameObject.activeSelf != showPage) skipCharacterDelta = true;
            page.gameObject.SetActive(showPage);
            // The title is also the full-screen background. Keep it behind transitions,
            // and hide only its start prompt with the other page controls.
            if (isTitle) titleStage.StartPrompt.gameObject.SetActive(visible);
        }

        public void Suspend(bool pause)
        {
            if (suspended == pause) return;
            suspended = pause;
            skipCharacterDelta = true;
            titleStage.SkipNextDelta();
            if (pause)
            {
                selectionView?.CancelInput();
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
            RefreshLayout();
            menuPanel.Tick(suspended ? 0 : Time.unscaledDeltaTime);
            if (isTitle)
            {
                // A return transition covers the title; its entrance starts once it is visible.
                titleStage.Tick(!suspended && (!game.IsTransitioning || titleStage.IsExiting));
                return;
            }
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
                    selectionView?.Tick();
                }
                if (!isCalibration) TickPreview();
            }
            if (loadingIndicator != null)
                ResponsiveUi.Pin(loadingIndicator, new Rect(72 + Mathf.PingPong(Time.unscaledTime * 280, 500), 574, 180, 8), ResponsiveUi.CenterLeft);
        }

        public void RefreshLayout()
        {
            if (root == null) return;
            ResponsiveUi.MirrorSafeArea(safeArea, referenceSafeArea);
            ResponsiveUi.Fill(content);
            menuPanel.RefreshLayout();
            selectionView?.RefreshLayout();
            foreach (RawImage art in thumbnails)
            {
                if (art == null || art.texture == null) continue;
                Vector2 size = art.rectTransform.rect.size;
                if (size.x > 0 && size.y > 0)
                    art.uvRect = Crop((float)art.texture.width / art.texture.height, size.x / size.y);
            }
            titleStage.RefreshLayout();
            foreach (var target in touchButtons)
            {
                Rect bounds = target.bounds;
                float unit = ResponsiveUi.TouchUnits(root.GetComponentInParent<Canvas>(), 1);
                bounds.width = Mathf.Max(bounds.width, 96 * unit);
                bounds.height = Mathf.Max(bounds.height, 48 * unit);
                // Keep footer actions inside the safe bottom edge as their hit area grows.
                if (target.anchor.y == 0) bounds.y = Mathf.Min(bounds.y, 941 - 16 - bounds.height);
                ResponsiveUi.Pin(target.rect, bounds, target.anchor);
                Text caption = target.rect.GetComponentInChildren<Text>();
                if (caption != null)
                {
                    caption.fontSize = caption.resizeTextMaxSize = Mathf.RoundToInt(Mathf.Max(32, 16 * unit));
                    caption.resizeTextMinSize = Mathf.RoundToInt(14 * unit);
                    bool icon = target.rect.GetComponentInChildren<PauseActionIconGraphic>() != null;
                    caption.rectTransform.offsetMin = new Vector2((icon ? 40 : 8) * unit, 4 * unit);
                    caption.rectTransform.offsetMax = new Vector2(-8 * unit, -4 * unit);
                }
                var symbol = target.rect.GetComponentInChildren<PauseActionIconGraphic>();
                if (symbol != null)
                {
                    symbol.rectTransform.sizeDelta = Vector2.one * (24 * unit);
                    symbol.rectTransform.anchoredPosition = new Vector2(20 * unit, 0);
                }
            }
        }

        private void UpdateBackgroundCaption()
        {
            backgroundCaption.text = previewSong != null
                ? "지금 재생 중  ·  " + previewSong.artist + " — " + previewSong.title : "";
        }

        private void Characters(Rect bounds, MenuCharacterMood mood = MenuCharacterMood.Listening, Vector2? anchor = null)
        {
            if (characters == null) return;
            characterView = new MenuCharacterView(page, characters, bounds, mood);
            ResponsiveUi.Pin(characterView.Root, bounds, anchor ?? ResponsiveUi.BottomCenter);
            characterView.SetElapsedTime(characterTime);
        }

        private Text Label(string name, string text, Rect bounds, int size, bool bold = false, Vector2? anchor = null)
        {
            int readableMinimum = Mathf.CeilToInt(ResponsiveUi.TouchUnits(root.GetComponentInParent<Canvas>(), 12));
            size = Mathf.Max(ResponsiveUi.ReadableFontSize(size), readableMinimum);
            bounds.height = Mathf.Max(bounds.height, size * (text.Contains("\n") ? 2.6f : 1.3f));
            var label = Rect(name, page, bounds, anchor).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = paper;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Math.Min(size, Math.Max(readableMinimum, Mathf.RoundToInt(size * .8f)));
            label.resizeTextMaxSize = size;
            return label;
        }

        private MenuSurfaceGraphic Panel(string name, Rect bounds, Color color, float radius, Vector2? anchor = null)
        {
            var graphic = Rect(name, page, bounds, anchor).gameObject.AddComponent<MenuSurfaceGraphic>();
            graphic.color = color;
            graphic.Radius = radius;
            graphic.raycastTarget = false;
            return graphic;
        }

        private Button Button(string name, string caption, Rect bounds, UnityAction action, bool primary = false,
            PauseActionIconGraphic.Symbol? symbol = null, Vector2? anchor = null)
        {
            bounds.height = MenuButtonStyle.Height;
            var rect = Rect(name, page, bounds, anchor);
            touchButtons.Add((rect, bounds, anchor ?? pageAnchor));
            return MenuButtonStyle.Create(rect, caption, font, action, symbol, primary);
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

        private RectTransform Rect(string name, Transform parent, Rect bounds, Vector2? anchor = null)
        {
            var rect = Stretch(name, parent);
            ResponsiveUi.Pin(rect, bounds, anchor ?? pageAnchor);
            return rect;
        }

        public void Dispose()
        {
            Canvas.preWillRenderCanvases -= RefreshLayout;
            menuPanel.Dispose();
            StopPreview();
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
