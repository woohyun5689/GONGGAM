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
                    PlayerPrefs.DeleteKey("Gonggam.Best." + song.songId);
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
            yield return null;
            Assert.That(game.SelectedSong, Is.SameAs(songs[0]));
            Assert.That(game.HasChart, Is.EqualTo(withCharts));
            var menu = root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay");
            menu.Find("Next song").GetComponent<Button>().onClick.Invoke();
            Assert.That(game.SelectedSong, Is.SameAs(songs[1]));
            menu.Find("Next song").GetComponent<Button>().onClick.Invoke();
            Assert.That(game.SelectedSong, Is.SameAs(songs[0]));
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
                menu.Find("Primary").GetComponent<Button>().onClick.Invoke();
                double deadline = Time.realtimeSinceStartupAsDouble + 20;
                while ((game.State == PlayState.Loading || game.SongTime < 0.8) && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                if (withCharts)
                {
                    Assert.That(game.Session, Is.Not.Null);
                    Assert.That(game.Session.TotalNotes, Is.EqualTo(songs[index].notes.Count));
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
                Assert.That(menu.Find("Primary").gameObject.activeSelf, Is.True);
                game.ResumeSong();
                yield return new WaitForSecondsRealtime(0.3f);
                Assert.That(video.clockTime, Is.EqualTo(source.time).Within(0.25));
                Assert.That(video.time, Is.EqualTo(source.time).Within(0.25));
                game.PauseSong();
                menu.Find("Secondary").GetComponent<Button>().onClick.Invoke();
                Assert.That(game.SongTime, Is.LessThan(0));
                Assert.That(background.texture, Is.Null);
                if (withCharts)
                {
                    Assert.That(game.Session.Score, Is.Zero);
                    Assert.That(game.Session.JudgedNotes, Is.Zero);
                }
                typeof(RhythmGameController).GetField("startDsp", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(game, AudioSettings.dspTime - songs[index].music.length - 1);
                yield return null;
                Assert.That(game.State, Is.EqualTo(PlayState.Results));
                Assert.That(menu.Find("Title").GetComponent<Text>().text,
                    Is.EqualTo(withCharts ? "TRACK COMPLETE" : "PLAYBACK COMPLETE"));
                if (withCharts) Assert.That(game.Session.Complete, Is.True);
                menu.Find("Song select").GetComponent<Button>().onClick.Invoke();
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
