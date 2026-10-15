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
        private readonly TitleStageView titleStage;
        private readonly System.Collections.Generic.List<RawImage> thumbnails = new System.Collections.Generic.List<RawImage>();
        private bool isTitle;
        private MenuCharacterView characterView;
        private float characterTime;
        private int characterFrame = -1;
        private bool skipCharacterDelta;
        private SongChart lastSelection;
        private bool hasSelection;
        private RectTransform page, loadingIndicator;
        private Vector2 pageAnchor = ResponsiveUi.TopLeft;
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
        public bool BackgroundReady => isTitle || background.ReadyToStart;
        public bool TitleExitComplete => titleStage.ExitComplete;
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
            ResponsiveUi.Fill(content);
            titleStage = Stretch("Stage title", root).gameObject.AddComponent<TitleStageView>();
            titleStage.Initialize(game, referenceSafeArea, font);
            titleStage.gameObject.SetActive(false);
            Canvas.preWillRenderCanvases += RefreshLayout;
            root.gameObject.SetActive(false);
        }

        private void Open(bool newVideo, bool pauseOverlay = false, bool useSelectedVideo = false, bool titleScreen = false,
            bool resultScreen = false)
        {
            bool wasVisible = IsVisible;
            bool wasPaused = isPauseOverlay;
            bool wasTitle = isTitle;
            isTitle = titleScreen;
            if (!wasVisible || wasPaused) skipCharacterDelta = true;
            isPauseOverlay = pauseOverlay;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            videoSurface.SetActive(!pauseOverlay && !isTitle);
            scrim.gameObject.SetActive(!isTitle);
            titleStage.gameObject.SetActive(isTitle);
            if (pauseOverlay || isTitle) StopPreview();
            // Pausing shows the frozen gameplay underneath, never a random menu video.
            scrim.LeftOpacity = pauseOverlay ? 0.42f : resultScreen ? 0.24f : 0.86f;
            scrim.RightOpacity = pauseOverlay ? 0.42f : resultScreen ? 0.24f : 0.18f;
            scrim.SetVerticesDirty();
            if (!pauseOverlay && !isTitle)
            {
                bool restart = newVideo || !wasVisible || wasPaused || wasTitle;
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
                }
            }
            if (page != null)
            {
                page.gameObject.SetActive(false);
                page.name = "Retired page";
                UnityEngine.Object.Destroy(page.gameObject);
            }
            loadingIndicator = null;
            thumbnails.Clear();
            characterView = null;
            backgroundCaption = null;
            page = Stretch("Page", content);
            pageAnchor = ResponsiveUi.TopLeft;
            if (!pauseOverlay && !isTitle && !resultScreen)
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
            Label("Title", "PAUSE", new Rect(496, 280, 680, 96), 76, true).alignment = TextAnchor.MiddleCenter;
            var bounds = new Rect(516, 417, 640, 268);
            Panel("Pause panel", bounds, new Color(0.045f, 0.045f, 0.055f, 0.88f), 32);
            PauseAction("Song select", 548, PauseActionIconGraphic.Symbol.Back, game.ReturnToSelection);
            PauseAction("Restart", 748, PauseActionIconGraphic.Symbol.Restart, game.StartSong);
            PauseAction("Primary", 948, PauseActionIconGraphic.Symbol.Play, game.ResumeSong);
            Label("Hint", game.IsTutorial ? "이어하면 현재 연습 단계부터 다시 시작합니다" : "Esc / Enter 키로 이어하기",
                new Rect(496, 710, 680, 44), 24).alignment = TextAnchor.MiddleCenter;
        }

        private void PauseAction(string name, float x, PauseActionIconGraphic.Symbol symbol, UnityAction action)
        {
            MenuButtonStyle.Create(Rect(name, page, new Rect(x + 24, 442, 148, 148)), "", font, action,
                symbol, name == "Primary");
            Label(name + " label", name == "Song select" ? "곡 선택" : name == "Restart" ? "다시 시작" : "이어하기",
                new Rect(x, 611, 196, 44), 24).alignment = TextAnchor.MiddleCenter;
        }

        public void ShowTitle()
        {
            Open(false, titleScreen: true);
            titleStage.Open();
        }

        public void PlayTitleExit(Vector2 screenPoint) => titleStage.BeginExit(screenPoint);
        public void CancelTitleExit() => titleStage.CancelExit();

        public void ShowSelection(bool newVideo = false)
        {
            bool changedSong = hasSelection && lastSelection != game.SelectedSong;
            hasSelection = true;
            lastSelection = game.SelectedSong;
            Open(newVideo, useSelectedVideo: true);
            SongChart song = game.SelectedSong;
            Button("Back", "타이틀", new Rect(64, 30, 208, 72), game.ReturnToTitle, symbol: PauseActionIconGraphic.Symbol.Back);
            Button("Settings", "설정", new Rect(292, 30, 240, 72), game.ShowSettings, symbol: PauseActionIconGraphic.Symbol.Settings);
            if (game.HasChart) Button("Practice", "조작 연습", new Rect(552, 30, 250, 90), game.ReplayTutorial);
            Label("Eyebrow", "노래 선택", new Rect(68, 137, 720, 42), 26);
            Label("Title", song != null ? song.title : "NEON STEPS", new Rect(64, 185, 1150, 102), 76, true);
            float seconds = song != null && song.music != null ? song.music.length : 0;
            string length = TimeSpan.FromSeconds(seconds).ToString(@"m\:ss");
            string details = song != null ? song.artist + "   /   " + song.bpm.ToString("0") + " BPM   /   " + length : "Original synth demo / 120 BPM";
            Label("Subtitle", details, new Rect(70, 300, 1000, 48), 29);
            Label("Chart", game.HasChart ? "탭 · 홀드 · 플릭 · 중앙 드래그" : "MUSIC + VIDEO", new Rect(70, 365, 1000, 44), 26);
            Label("Best", "BEST  " + game.SelectedBestScore.ToString("N0"), new Rect(70, 417, 550, 42), 24);
            if (game.HasChart)
                Label("Controls", "처음이라면 ‘조작 연습’에서 직접 익혀 보세요", new Rect(70, 466, 1050, 44), 26);
            Button("Primary", "플레이", new Rect(1182, 407, 420, 72), game.StartSong, true, PauseActionIconGraphic.Symbol.Play, ResponsiveUi.TopRight);

            var stripBounds = new Rect(58, 516, 1556, 217);
            var strip = Panel("Filmstrip", stripBounds, new Color(0.08f, 0.08f, 0.09f, 0.66f), 28);
            ResponsiveUi.Span(strip.rectTransform, stripBounds, ResponsiveUi.BottomLeft, ResponsiveUi.BottomRight);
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
                AnchorSongCard((RectTransform)card.transform, new Rect(x, 540, cardWidth, 165), x, cardWidth);
                card.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                Texture2D thumbnail = item != null ? item.menuThumbnail : null;
                if (thumbnail != null)
                {
                    var art = Stretch("Video still", card.transform).gameObject.AddComponent<RawImage>();
                    art.texture = thumbnail;
                    art.raycastTarget = false;
                    thumbnails.Add(art);
                    // The still is confined to the card; fill its width without distorting it.
                    art.uvRect = Crop((float)thumbnail.width / thumbnail.height, cardWidth / 165);
                    var shade = Stretch("Caption shade", card.transform).gameObject.AddComponent<Image>();
                    shade.color = new Color(0, 0, 0, 0.74f);
                    shade.raycastTarget = false;
                    shade.rectTransform.anchorMax = new Vector2(1, 0.3f);
                }
                var caption = Label("Song caption " + index, item != null ? item.title : "Unavailable",
                    new Rect(x + 14, 661, cardWidth - 28, 36), 22, selected);
                AnchorSongCard(caption.rectTransform, new Rect(x + 14, 661, cardWidth - 28, 36), x, cardWidth);
                caption.alignment = TextAnchor.MiddleCenter;
                var border = Panel("Song border " + index, new Rect(x, 540, cardWidth, 165),
                    selected ? paper : new Color(1, 1, 1, .3f), MenuButtonStyle.Radius);
                border.BorderWidth = selected ? 3 : 1.5f;
                AnchorSongCard(border.rectTransform, new Rect(x, 540, cardWidth, 165), x, cardWidth);
            }
            Button("Previous song", "", new Rect(80, 583, 90, 90), () => game.ChangeSong(-1), symbol: PauseActionIconGraphic.Symbol.Previous, anchor: ResponsiveUi.BottomLeft).interactable = count > 1;
            Button("Next song", "", new Rect(1502, 583, 90, 90), () => game.ChangeSong(1), symbol: PauseActionIconGraphic.Symbol.Next, anchor: ResponsiveUi.BottomRight).interactable = count > 1;
            Label("Selection index", count > 0 ? (game.SelectedSongIndex + 1) + " / " + count : "DEMO",
                new Rect(1497, 686, 94, 30), 18, anchor: ResponsiveUi.BottomRight).alignment = TextAnchor.MiddleCenter;
            Characters(new Rect(491, 694, 690, 230), MenuCharacterMood.Selection);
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
            Color glass = new Color(.055f, .045f, .045f, .66f);

            ResultBand("Results header", new Rect(0, 40, 1672, 306), new Color(.12f, .07f, .04f, .56f), false);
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
            ResultLabel("Chart mode", session != null ? "5 KEY / RHYTHM" : "MUSIC + VIDEO",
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
            ResultLabel("Note count", session != null ? "판정 노트  " + session.JudgedNotes.ToString("N0") : "감상해 주셔서 감사합니다",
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
            ResultButton("Back", "타이틀", new Rect(220, 830, 360, 90), game.ReturnToTitle, PauseActionIconGraphic.Symbol.Back);
            ResultButton("Primary", session != null ? "다시 플레이" : "다시 감상", new Rect(656, 830, 360, 90),
                game.StartSong, PauseActionIconGraphic.Symbol.Restart);
            ResultButton("Song select", "곡 선택", new Rect(1092, 830, 360, 90), game.ReturnToSelection, PauseActionIconGraphic.Symbol.Next);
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

        public void ShowSettings()
        {
            Open(false);
            pageAnchor = ResponsiveUi.CenterLeft;
            Label("Title", "음량 · 판정 싱크", new Rect(72, 187, 750, 92), 56, true);
            VolumeSlider("음악", 343, game.MusicVolume, game.SetMusicVolume);
            VolumeSlider("타격음", 493, game.HitSoundVolume, game.SetHitSoundVolume);
            Button("Back", "완료", new Rect(72, 674, 320, 72), game.CloseSettings, true, PauseActionIconGraphic.Symbol.Check);
            var timingRect = Rect("Timing calibration", page, new Rect(900, 140, 700, 760), ResponsiveUi.CenterRight);
            var timing = timingRect.gameObject.AddComponent<TimingCalibrationView>();
            timing.Initialize(game, font, muted => { if (previewAudio != null) previewAudio.mute = muted; });
            Characters(new Rect(414, 683, 380, 127), MenuCharacterMood.Settings, ResponsiveUi.BottomLeft);
            characterView?.SetListeningVolume(game.MusicVolume);
        }

        private void VolumeSlider(string caption, float y, float value, UnityAction<float> onChange)
        {
            Label(caption, caption, new Rect(72, y, 250, 40), 28);
            Text reading = Label(caption + " value", Mathf.RoundToInt(value * 100) + "%", new Rect(687, y, 120, 40), 26);
            var rect = Rect("Slider " + caption, page, new Rect(72, y + 54, 700, 72));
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
            handle.rectTransform.sizeDelta = new Vector2(48, 48);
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
            if (isTitle) titleStage.gameObject.SetActive(visible);
        }

        public void Suspend(bool pause)
        {
            if (suspended == pause) return;
            suspended = pause;
            skipCharacterDelta = true;
            titleStage.SkipNextDelta();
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
            RefreshLayout();
            if (isTitle)
            {
                titleStage.Tick(!suspended);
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
                }
                TickPreview();
            }
            if (loadingIndicator != null)
                ResponsiveUi.Pin(loadingIndicator, new Rect(72 + Mathf.PingPong(Time.unscaledTime * 280, 500), 574, 180, 8), ResponsiveUi.CenterLeft);
        }

        public void RefreshLayout()
        {
            if (root == null) return;
            ResponsiveUi.MirrorSafeArea(safeArea, referenceSafeArea);
            foreach (RawImage art in thumbnails)
            {
                if (art == null || art.texture == null) continue;
                Vector2 size = art.rectTransform.rect.size;
                if (size.x > 0 && size.y > 0)
                    art.uvRect = Crop((float)art.texture.width / art.texture.height, size.x / size.y);
            }
            titleStage.RefreshLayout();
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
            size = ResponsiveUi.ReadableFontSize(size);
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
            label.resizeTextMinSize = Math.Min(size, Math.Max(20, Mathf.RoundToInt(size * .8f)));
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
            return MenuButtonStyle.Create(Rect(name, page, bounds, anchor), caption, font, action, symbol, primary);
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

        private static void AnchorSongCard(RectTransform rect, Rect bounds, float x, float width)
        {
            // Expand the card row between the fixed navigation buttons, retaining vertical size and caption padding.
            ResponsiveUi.Span(rect, bounds, new Vector2((x - 222) / 1228, 0), new Vector2((x + width - 222) / 1228, 0));
        }

        public void Dispose()
        {
            Canvas.preWillRenderCanvases -= RefreshLayout;
            StopPreview();
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
