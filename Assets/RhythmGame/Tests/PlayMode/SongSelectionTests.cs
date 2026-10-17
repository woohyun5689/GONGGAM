#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Gonggam.Rhythm.Tests
{
    public sealed class SongSelectionTests
    {
        private GameObject root;
        private RhythmGameController game;
        private SongChart[] testSongs;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            if (testSongs != null)
                foreach (var song in testSongs)
                {
                    if (song == null) continue;
                    PlayerPrefs.DeleteKey("Gonggam.Best." + song.songId);
                    PlayerPrefs.DeleteKey("Gonggam.Best." + song.songId + SpecialPatternExclusivity.ScoreKeySuffix);
                    PlayerPrefs.DeleteKey("Gonggam.Best." + song.songId + SpecialPatternExclusivity.ScoreKeySuffix + RhythmSession.SpecialScoreKeySuffix);
                    Object.Destroy(song);
                }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RegisteredSongsSelectPlayVideoPauseRestartAndFinishWithoutCharts()
        {
            return ExerciseRegisteredSongs(false);
        }

        [UnityTest]
        public IEnumerator RegisteredChartsRenderJudgePauseRestartAndFinishWithVideo()
        {
            return ExerciseRegisteredSongs(true);
        }

        private IEnumerator ExerciseRegisteredSongs(bool withCharts)
        {
            var songs = new[] {
                AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset"),
                AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/TakPppp/Song.asset")
            };
            // Preserve real assets and real user best scores, including preview coverage.
            for (int i = 0; i < songs.Length; i++)
            {
                Assert.That(songs[i], Is.Not.Null);
                songs[i] = Object.Instantiate(songs[i]);
                songs[i].songId = "test-chart-" + System.Guid.NewGuid().ToString("N");
                if (!withCharts) songs[i].notes.Clear();
            }
            testSongs = songs;
            root = new GameObject("Song selection test");
            root.AddComponent<AudioListener>();
            root.AddComponent<Camera>();
            root.SetActive(false);
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("songLibrary", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(game, songs);
            root.SetActive(true);
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, 0f);
            yield return null;
            Assert.That(game.SelectedSong, Is.SameAs(songs[0]));
            Assert.That(game.HasChart, Is.EqualTo(withCharts));
            Assert.That(game.State, Is.EqualTo(PlayState.Title));
            var menuRoot = root.transform.Find("Rhythm Canvas/Video-first menu");
            var ambient = menuRoot.GetComponent<VideoBackdrop>();
            Assert.That(menuRoot.GetComponentInChildren<TitleStageView>(), Is.Not.Null);
            Assert.That(menuRoot.GetComponent<AudioSource>().isPlaying, Is.False);
            Capture("stage-title.png");
            game.ReturnToSelection();
            Assert.That(ambient.Clip, Is.SameAs(songs[0].backgroundVideo));
            yield return WaitForMenuVideo(ambient, ambient.Clip);
            var ambientPlayer = menuRoot.GetComponentInChildren<VideoPlayer>();
            var ambientAudio = menuRoot.GetComponent<AudioSource>();
            Assert.That(ambientPlayer, Is.Not.Null);
            Assert.That(ambientPlayer.isPlaying, Is.True);
            Assert.That(ambientPlayer.frame, Is.GreaterThan(0));
            Assert.That(ambientPlayer.audioOutputMode, Is.EqualTo(VideoAudioOutputMode.None));
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            Canvas.ForceUpdateCanvases();
            foreach (var surface in menuRoot.GetComponentsInChildren<MenuSurfaceGraphic>())
            {
                Assert.That(surface.canvasRenderer, Is.Not.Null, surface.name + " must have a renderer.");
                Assert.That(surface.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0), surface.name + " must render over bright video.");
            }
            var firstMusic = ambientAudio.clip;
            float beforeSettings = ambientAudio.time;
            double settingsOpened = AudioSettings.dspTime;
            MenuButton("Settings").onClick.Invoke();
            Assert.That(game.State, Is.EqualTo(PlayState.Settings));
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(menuRoot.GetComponent<AudioSource>(), Is.SameAs(ambientAudio));
            Assert.That(ambientAudio.clip, Is.SameAs(firstMusic));
            Assert.That(ambientAudio.isPlaying, Is.True);
            Assert.That(ambientAudio.time, Is.EqualTo(beforeSettings + AudioSettings.dspTime - settingsOpened).Within(0.2),
                "Opening settings must continue the current highlight without restarting it.");
            Capture("video-first-settings.png");
            MenuButton("Back").onClick.Invoke();
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            var menu = root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay");
            yield return WaitForMenuVideo(ambient, songs[0].backgroundVideo);
            MenuButton("Next song").onClick.Invoke();
            Assert.That(game.SelectedSong, Is.SameAs(songs[1]));
            Assert.That(game.MenuBackgroundClip, Is.SameAs(songs[1].backgroundVideo));
            yield return WaitForMenuVideo(ambient, songs[1].backgroundVideo);
            Capture("selected-video-pppp.png");
            MenuButton("Song 0").onClick.Invoke();
            Assert.That(game.SelectedSong, Is.SameAs(songs[0]));
            yield return WaitForMenuVideo(ambient, songs[0].backgroundVideo);
            // A song without video must not retain the previously selected song's footage.
            var secondVideo = songs[1].backgroundVideo;
            songs[1].backgroundVideo = null;
            MenuButton("Previous song").onClick.Invoke();
            Assert.That(game.SelectedSong, Is.SameAs(songs[1]));
            Assert.That(game.MenuBackgroundClip, Is.Null);
            Assert.That(menuRoot.GetComponentInChildren<RawImage>().texture, Is.Null);
            Assert.That(ambientPlayer.isPlaying, Is.False);
            yield return WaitForMenuAudio(songs[1], songs[1].previewStartSeconds);
            songs[1].backgroundVideo = secondVideo;
            // Rapid navigation should settle on the final selected video, not a stale preparation callback.
            MenuButton("Next song").onClick.Invoke();
            MenuButton("Next song").onClick.Invoke();
            MenuButton("Next song").onClick.Invoke();
            yield return WaitForMenuVideo(ambient, songs[0].backgroundVideo);
            Capture(withCharts ? "charted-song-selection.png" : "song-selection.png");
            game.StartSong();
            game.ReturnToSelection();
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(game.State, Is.EqualTo(PlayState.Ready), "Cancelling video loading must not start playback later.");
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);

            for (int index = 0; index < 2; index++)
            {
                Assert.That(game.SelectedSong, Is.SameAs(songs[index]));
                Assert.That(songs[index].notes.Count > 0, Is.EqualTo(withCharts));
                var source = root.GetComponent<AudioSource>();
                Assert.That(source.clip, Is.SameAs(songs[index].music));
                Assert.That(root.GetComponent<VideoBackdrop>().Clip, Is.SameAs(songs[index].backgroundVideo));
                MenuButton("Primary").onClick.Invoke();
                double deadline = Time.realtimeSinceStartupAsDouble + 20;
                while ((game.State == PlayState.Loading || game.SongTime < 0.8) && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                Assert.That(root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.activeSelf, Is.False,
                    "Menu video and graphics must be disabled during the unchanged playfield.");
                Assert.That(ambientPlayer.isPlaying, Is.False);
                Assert.That(ambientAudio.isPlaying, Is.False, "Menu music must stop before gameplay audio starts.");
                if (withCharts)
                {
                    Assert.That(game.Session, Is.Not.Null);
                    var playable = SpecialPatternExclusivity.Prepare(songs[index].notes);
                    Assert.That(game.Session.TotalNotes, Is.EqualTo(playable.Count));
                    for (int noteIndex = 0; noteIndex < playable.Count; noteIndex++)
                        Assert.That(game.Session.GetNote(noteIndex), Is.EqualTo(playable[noteIndex]));
                    int visible = 0;
                    foreach (Transform note in root.transform.Find("Rhythm Canvas/Safe Area/Content/Notes"))
                        if (note.gameObject.activeSelf) visible++;
                    Assert.That(visible, Is.GreaterThan(0), "Upcoming chart notes must render over the video.");
                }
                else Assert.That(game.Session, Is.Null);
                var video = root.GetComponentInChildren<VideoPlayer>();
                Assert.That(source.isPlaying, Is.True);
                Assert.That(video.isPlaying, Is.True);
                Assert.That(video.audioOutputMode, Is.EqualTo(VideoAudioOutputMode.None));
                Assert.That(video.clockTime, Is.EqualTo(source.time).Within(0.25));
                Assert.That(video.externalReferenceTime, Is.EqualTo(game.SongTime).Within(0.05));
                Assert.That(video.time, Is.EqualTo(source.time).Within(0.25));
                Assert.That(video.frame, Is.GreaterThan(0));
                var background = root.GetComponentInChildren<RawImage>();
                Assert.That(background.texture, Is.Not.Null);
                if (withCharts)
                {
                    Capture("charted-song-" + index + ".png");
                    // Use the running audio clock so the following A/V checks remain valid.
                    int upcoming = 0;
                    while (game.Session.GetNote(upcoming).time < game.SongTime + 0.15) upcoming++;
                    ChartNote target = game.Session.GetNote(upcoming);
                    while (game.SongTime < target.time) yield return null;
                    game.PressLane(target.lane);
                    Assert.That(game.Session.Score, Is.GreaterThan(0));
                }
                else game.PressLane(0);
                game.ChangeSong(1);
                Assert.That(game.SelectedSong, Is.SameAs(songs[index]), "Selection must not change during playback.");
                game.PauseSong();
                double paused = game.SongTime;
                yield return new WaitForSecondsRealtime(0.2f);
                Assert.That(game.SongTime, Is.EqualTo(paused));
                Assert.That(source.isPlaying, Is.False);
                Assert.That(video.isPlaying, Is.False);
                Assert.That(menuRoot.gameObject.activeSelf, Is.True);
                Assert.That(menuRoot.GetComponentInChildren<RawImage>(true).gameObject.activeInHierarchy, Is.False);
                Assert.That(ambientPlayer.isPlaying, Is.False, "A pause must retain the gameplay video, not start a random clip.");
                Assert.That(ambientAudio.isPlaying, Is.False, "The pause overlay must not play a menu highlight.");
                Assert.That(MenuButton("Primary").gameObject.activeInHierarchy, Is.True);
                if (withCharts) Capture("video-first-pause-" + index + ".png");
                MenuButton("Primary").onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.3f);
                Assert.That(video.clockTime, Is.EqualTo(source.time).Within(0.25));
                Assert.That(video.time, Is.EqualTo(source.time).Within(0.25));
                game.PauseSong();
                MenuButton("Restart").onClick.Invoke();
                Assert.That(game.SongTime, Is.LessThan(0));
                Assert.That(background.texture, Is.Null);
                if (withCharts)
                {
                    Assert.That(game.Session.Score, Is.Zero);
                    Assert.That(game.Session.JudgedNotes, Is.Zero);
                }
                typeof(RhythmGameController).GetField("startDsp", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(game, AudioSettings.dspTime - songs[index].music.length - 1 - game.AudioOffsetMs / 1000.0);
                yield return null;
                Assert.That(game.State, Is.EqualTo(PlayState.Results));
                Assert.That(root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.activeSelf, Is.True);
                Assert.That(game.SelectedSong, Is.SameAs(songs[index]));
                yield return WaitForMenuVideo(ambient, songs[index].backgroundVideo);
                Assert.That(ambientAudio.clip, Is.SameAs(songs[index].music),
                    "Results must replay the finished song, not another menu track.");
                var resultsPage = menuRoot.Find("Safe Area/Content/Page");
                Assert.That(resultsPage.Find("Title").GetComponent<Text>().text, Is.EqualTo(songs[index].title));
                Assert.That(resultsPage.Find("Background credit").GetComponent<Text>().text,
                    Is.EqualTo("지금 재생 중  ·  " + songs[index].artist + " — " + songs[index].title));
                Assert.That(ambientPlayer.isPlaying, Is.True);
                Capture("video-first-results-" + index + ".png");
                Assert.That(menu.Find("Title").GetComponent<Text>().text,
                    Is.EqualTo(withCharts ? "TRACK COMPLETE" : "PLAYBACK COMPLETE"));
                if (withCharts) Assert.That(game.Session.Complete, Is.True);
                MenuButton("Song select").onClick.Invoke();
                Assert.That(game.State, Is.EqualTo(PlayState.Ready));
                Assert.That(source.isPlaying, Is.False);
                yield return null;
                int noteLayers = 0;
                foreach (Transform child in root.transform.Find("Rhythm Canvas/Safe Area/Content"))
                    if (child.name == "Notes") noteLayers++;
                Assert.That(noteLayers, Is.EqualTo(1));
                game.ChangeSong(1);
            }
        }

        [UnityTest]
        public IEnumerator MenuMusicVolumeAndFocusPausePreserveTheHighlight()
        {
            const string volumeKey = "Gonggam.MusicVolume";
            bool hadVolume = PlayerPrefs.HasKey(volumeKey);
            float savedVolume = PlayerPrefs.GetFloat(volumeKey);
            try
            {
                var song = CloneMenuSong();
                CreateMenuGame(song);
                var backdrop = root.transform.Find("Rhythm Canvas/Video-first menu").GetComponent<VideoBackdrop>();
                yield return WaitForMenuVideo(backdrop, song.backgroundVideo);
                var audio = MenuAudio;
                var video = backdrop.GetComponentInChildren<VideoPlayer>();
                game.ShowSettings();
                var slider = root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page/Slider 음악").GetComponent<Slider>();
                slider.value = 0.23f;
                Assert.That(audio.volume, Is.EqualTo(0.23f).Within(0.001f));
                Assert.That(root.GetComponent<AudioSource>().volume, Is.EqualTo(audio.volume));
                Assert.That(game.MusicVolume, Is.EqualTo(audio.volume));

                game.SendMessage("OnApplicationFocus", false);
                float pausedAudio = audio.time;
                double pausedVideo = video.time;
                yield return new WaitForSecondsRealtime(0.25f);
                Assert.That(audio.isPlaying, Is.False);
                Assert.That(video.isPlaying, Is.False);
                Assert.That(audio.time, Is.EqualTo(pausedAudio).Within(0.05));
                Assert.That(video.time, Is.EqualTo(pausedVideo).Within(0.05));
                game.SendMessage("OnApplicationFocus", true);
                yield return new WaitForSecondsRealtime(0.25f);
                Assert.That(audio.isPlaying, Is.True);
                Assert.That(video.isPlaying, Is.True);
                Assert.That(audio.time, Is.InRange(pausedAudio + 0.1f, pausedAudio + 0.65f));
                Assert.That(video.time, Is.EqualTo(audio.time).Within(0.3));
                Assert.That(audio.clip, Is.SameAs(song.music));
            }
            finally
            {
                if (hadVolume) PlayerPrefs.SetFloat(volumeKey, savedVolume);
                else PlayerPrefs.DeleteKey(volumeKey);
            }
        }

        [UnityTest]
        public IEnumerator PreviewWaitsForBothPauseAndFocusToClear()
        {
            var song = CloneMenuSong();
            song.backgroundVideo = null;
            CreateMenuGame(song);
            yield return WaitForMenuAudio(song, song.previewStartSeconds);
            var audio = MenuAudio;
            game.SendMessage("OnApplicationPause", true);
            game.SendMessage("OnApplicationFocus", false);
            float pausedAt = audio.time;
            game.SendMessage("OnApplicationPause", false);
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(audio.isPlaying, Is.False, "An application resume must not unpause a preview while focus is still lost.");
            Assert.That(audio.time, Is.EqualTo(pausedAt).Within(.05));
            game.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(audio.isPlaying, Is.True);
            Assert.That(audio.time, Is.InRange(pausedAt + .1f, pausedAt + .65f));
            Assert.That(audio.clip, Is.SameAs(song.music));
        }

        [UnityTest]
        public IEnumerator InvalidSongCanReturnToSelectionAndChooseAPlayableSong()
        {
            var valid = CloneMenuSong();
            valid.backgroundVideo = null;
            var invalid = Object.Instantiate(valid);
            invalid.songId = "test-invalid-song-" + System.Guid.NewGuid().ToString("N");
            invalid.music = null;
            testSongs = new[] { valid, invalid };
            CreateMenuGame(valid, testSongs);
            Assert.That(game.CanPlaySelectedSong, Is.True);
            Assert.That(root.GetComponent<AudioSource>().clip, Is.SameAs(valid.music));

            LogAssert.Expect(LogType.Error, "Assign an AudioClip to the Song Chart.");
            MenuButton("Song 1").onClick.Invoke();
            Assert.That(game.CanPlaySelectedSong, Is.False);
            Assert.That(game.HasChart, Is.False, "An invalid selection must not retain the previous song's chart.");
            Assert.That(root.GetComponent<AudioSource>().clip, Is.Null);
            MenuButton("Song select").onClick.Invoke();
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(game.IsTransitioning, Is.False);
            Assert.That(MenuButton("Primary").interactable, Is.False);
            game.StartSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));

            MenuButton("Song 0").onClick.Invoke();
            Assert.That(game.SelectedSong, Is.SameAs(valid));
            Assert.That(game.CanPlaySelectedSong, Is.True);
            Assert.That(MenuButton("Primary").interactable, Is.True);
            Assert.That(root.GetComponent<AudioSource>().clip, Is.SameAs(valid.music));
            yield return null;
        }

        [UnityTest]
        public IEnumerator VideoTimeoutReturnsToSelectionWithoutWaitingForTheSameVideoAgain()
        {
            var song = CloneMenuSong();
            song.notes.Clear(); // Loading coverage must not enter the first-play lesson.
            Assert.That(song.backgroundVideo, Is.Not.Null);
            CreateMenuGame(song);
            var gameplayVideo = root.GetComponent<VideoBackdrop>();
            var menuVideo = root.transform.Find("Rhythm Canvas/Video-first menu").GetComponent<VideoBackdrop>();
            // Keep readiness false without depending on a decoder failure or a slow machine.
            gameplayVideo.enabled = menuVideo.enabled = false;
            gameplayVideo.StopAndClear();
            menuVideo.StopAndClear();
            Assert.That(gameplayVideo.ReadyToStart, Is.False);
            Assert.That(menuVideo.ReadyToStart, Is.False);
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, .1f);
            game.StartSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Loading));
            Assert.That(game.IsTransitioning, Is.True);
            // Advance the foreground deadline directly; the test need not spend 15 seconds waiting.
            var suspendedDuration = typeof(RhythmGameController).GetField("suspendedDuration", BindingFlags.Instance | BindingFlags.NonPublic);
            suspendedDuration.SetValue(game, (double)suspendedDuration.GetValue(game) - 16);
            double deadline = Time.realtimeSinceStartupAsDouble + 2;
            while (game.IsTransitioning && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.IsTransitioning, Is.False);
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(menuVideo.ReadyToStart, Is.False);
            var preparing = typeof(VideoBackdrop).GetField("preparing", BindingFlags.Instance | BindingFlags.NonPublic);
            var seeking = typeof(VideoBackdrop).GetField("seeking", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (VideoBackdrop video in new[] { gameplayVideo, menuVideo })
            {
                preparing.SetValue(video, true);
                seeking.SetValue(video, true);
            }
            MenuButton("Song select").onClick.Invoke();
            Assert.That(game.IsTransitioning, Is.False, "Error recovery must show navigation even while the failed video is still unprepared.");
            Assert.That(MenuButton("Primary").gameObject.activeInHierarchy, Is.True);
            Assert.That(game.CanPlaySelectedSong, Is.True, "A video timeout must not discard the song's valid audio/chart configuration.");
            foreach (VideoBackdrop video in new[] { gameplayVideo, menuVideo })
            {
                // Both backdrops remain disabled in this fixture, so no new prepare
                // can replace the stale work that recovery is required to clear.
                Assert.That((bool)preparing.GetValue(video), Is.False);
                Assert.That((bool)seeking.GetValue(video), Is.False);
            }
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(game.IsTransitioning, Is.False);
        }

        [UnityTest]
        public IEnumerator ShortMenuHighlightRepeatsMusicAndVideoAtTheHighlight()
        {
            var song = CloneMenuSong();
            song.previewDurationSeconds = 1;
            CreateMenuGame(song);
            var backdrop = root.transform.Find("Rhythm Canvas/Video-first menu").GetComponent<VideoBackdrop>();
            yield return WaitForMenuVideo(backdrop, song.backgroundVideo);
            var audio = MenuAudio;
            float previous = audio.time;
            bool restarted = false;
            double deadline = Time.realtimeSinceStartupAsDouble + 8;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
                if (!audio.isPlaying) continue; // A decoder may take a moment to seek between excerpts.
                float current = audio.time;
                if (current < previous - 0.4f) { restarted = true; break; }
                previous = current;
            }
            Assert.That(restarted, Is.True, "The preview must repeat its configured excerpt instead of continuing to the song end.");
            Assert.That(audio.time, Is.InRange(song.previewStartSeconds - 0.1f, song.previewStartSeconds + 0.6f));
            yield return new WaitForSecondsRealtime(0.2f);
            var video = backdrop.GetComponentInChildren<VideoPlayer>();
            Assert.That(video.isPlaying, Is.True);
            Assert.That(video.time, Is.EqualTo(audio.time).Within(0.3));
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator AudioOnlyPreviewsClampInvalidHighlightStarts()
        {
            var song = CloneMenuSong();
            song.backgroundVideo = null;
            song.previewDurationSeconds = 1;
            CreateMenuGame(song);
            float[] invalidStarts = { float.NaN, float.PositiveInfinity, -10, float.MaxValue };
            foreach (float start in invalidStarts)
            {
                song.previewStartSeconds = start;
                game.ReturnToTitle();
                game.ReturnToSelection();
                double expected = start == float.MaxValue ? song.music.length - song.previewDurationSeconds : 0;
                yield return WaitForMenuAudio(song, expected, 0.5);
                Assert.That(game.MenuBackgroundClip, Is.Null);
                Assert.That(root.transform.Find("Rhythm Canvas/Video-first menu").GetComponentInChildren<RawImage>().texture, Is.Null);
                Assert.That(MenuAudio.time, Is.GreaterThanOrEqualTo(0).And.LessThan(song.music.length));
                Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            }
        }

        [UnityTest]
        public IEnumerator RegisteredPhrasingPathsRenderAndRemainHeldUntilTheAudioRelease()
        {
            testSongs = new SongChart[2];
            int songIndex = 0;
            foreach (string folder in new[] { "MarinoImSorryMom", "TakPppp" })
            {
                var original = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/" + folder + "/Song.asset");
                var preview = Object.Instantiate(original);
                preview.songId = "test-phrasing-" + System.Guid.NewGuid().ToString("N");
                preview.backgroundVideo = null; // Freeze gameplay without waiting for a media decoder.
                // Isolate authored side phrasing here; special preview exclusion has
                // separate integration coverage and can remove these entire holds.
                preview.notes.RemoveAll(note => note.special);
                testSongs[songIndex++] = preview;
                root = new GameObject("Phrasing preview");
                root.SetActive(false);
                game = root.AddComponent<RhythmGameController>();
                typeof(RhythmGameController).GetField("song", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, preview);
                root.SetActive(true);
                typeof(RhythmGameController).GetField("sceneTransitionSeconds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, 0f);
                game.StartSong();
                yield return null;
                int head = -1;
                for (int i = 0; i < game.Session.TotalNotes; i++)
                {
                    int next = game.Session.NextInChain(i);
                    ChartNote note = game.Session.GetNote(i);
                    if (next >= 0 && !note.special && note.gesture == NoteGesture.Trace) { head = i; break; }
                }
                Assert.That(head, Is.GreaterThanOrEqualTo(0), "The chart should contain audio-bounded holds.");
                ChartNote start = game.Session.GetNote(head), end = game.Session.GetNote(game.Session.NextInChain(head));
                game.Session.Advance(start.time - 0.16);
                game.Session.Press(7, start.lane, start.time);
                double time = start.time + (end.time - start.time) * 0.35;
                float lane = Mathf.Lerp(start.lane, end.lane, 0.35f);
                game.Session.Move(7, lane, time);
                typeof(RhythmGameController).GetField("startDsp", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(game, AudioSettings.dspTime - time - game.AudioOffsetMs / 1000.0);
                game.PauseSong();
                game.Session.ResumeHolds(time);
                game.Session.Press(8, lane, time);
                root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay").gameObject.SetActive(false);
                root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(game.Session.IsChainTracking(head), Is.True);
                var ribbon = root.GetComponentInChildren<LongNoteRibbonGraphic>();
                Assert.That(ribbon.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(100));
                Capture("phrasing-" + folder + ".png");
                game.Session.Move(8, end.lane, end.time);
                Assert.That(game.Session.IsResolved(game.Session.NextInChain(head)), Is.True);
                Object.Destroy(root);
                yield return null;
            }
        }

        private Button MenuButton(string name) => root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page/" + name).GetComponent<Button>();

        private AudioSource MenuAudio => root.transform.Find("Rhythm Canvas/Video-first menu").GetComponent<AudioSource>();

        private SongChart CloneMenuSong()
        {
            var original = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset");
            var song = Object.Instantiate(original);
            song.songId = "test-menu-highlight-" + System.Guid.NewGuid().ToString("N");
            testSongs = new[] { song };
            return song;
        }

        private void CreateMenuGame(SongChart song, SongChart[] library = null)
        {
            root = new GameObject("Menu highlight test");
            root.AddComponent<AudioListener>();
            root.SetActive(false);
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("songLibrary", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(game, library ?? new[] { song });
            root.SetActive(true);
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, 0f);
            game.ReturnToSelection();
        }

        private IEnumerator WaitForMenuAudio(SongChart expected, double expectedStart, double startTolerance = 2)
        {
            var audio = MenuAudio;
            Assert.That(audio, Is.Not.Null);
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while ((!audio.isPlaying || audio.clip != expected.music) && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(audio.isPlaying, Is.True);
            Assert.That(audio.clip, Is.SameAs(expected.music));
            Assert.That(audio.time, Is.InRange(expectedStart - 0.1, expectedStart + startTolerance),
                "Menu music must begin at the matching song's highlight.");
        }

        private IEnumerator WaitForMenuVideo(VideoBackdrop backdrop, VideoClip expected)
        {
            Assert.That(game.MenuBackgroundClip, Is.SameAs(expected));
            SongChart expectedSong = System.Array.Find(testSongs, song => song.backgroundVideo == expected);
            Assert.That(expectedSong, Is.Not.Null, "The displayed video must resolve to a song in this test library.");
            yield return WaitForMenuAudio(expectedSong, expectedSong.previewStartSeconds);
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            var player = backdrop.GetComponentInChildren<VideoPlayer>();
            while ((!player.isPlaying || player.clip != expected || player.frame < 1) && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(player.clip, Is.SameAs(expected));
            Assert.That(player.isPlaying, Is.True);
            Assert.That(player.frame, Is.GreaterThan(0));
            Assert.That(backdrop.GetComponentInChildren<RawImage>().texture, Is.Not.Null);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(MenuAudio.isPlaying, Is.True);
            Assert.That(player.time, Is.EqualTo(MenuAudio.time).Within(0.3), "The highlight audio and visible video must stay synchronized.");
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False, "Selecting a preview must not start gameplay audio.");
        }

        private void Capture(string file)
        {
            string directory = System.Environment.GetEnvironmentVariable("GONGGAM_MEDIA_SCREENSHOTS");
            if (string.IsNullOrEmpty(directory)) return;
            var canvas = root.GetComponentInChildren<Canvas>();
            var cameraObject = new GameObject("Capture camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var target = new RenderTexture(1672, 941, 24);
            target.Create();
            camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            game.SendMessage("RefreshLayout");
            foreach (var text in canvas.GetComponentsInChildren<Text>()) text.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(1672, 941, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1672, 941), 0, 0);
            image.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, file), image.EncodeToPNG());
            RenderTexture.active = previous;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = null;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(image);
            Object.Destroy(cameraObject);
        }
    }
}
#endif
