using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Gonggam.Rhythm.Tests
{
    public sealed class MenuVideoPlaylistTests
    {
        [Test]
        public void EmptyLibraryKeepsTheOfflineFallback()
        {
            Assert.That(new MenuVideoPlaylist(null, null).Next(null), Is.Null);
            var song = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset");
            var playlist = new MenuVideoPlaylist(new SongChart[] { null }, song.backgroundVideo);
            Assert.That(playlist.Count, Is.EqualTo(1));
            Assert.That(playlist.Next(song.backgroundVideo), Is.SameAs(song.backgroundVideo));
        }

        [Test]
        public void RegisteredVideosAreDeduplicatedAndNeverImmediatelyRepeat()
        {
            var first = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset");
            var second = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/TakPppp/Song.asset");
            var empty = ScriptableObject.CreateInstance<SongChart>();
            var previousRandom = Random.state;
            try
            {
                var playlist = new MenuVideoPlaylist(new[] { null, first, first, empty, second }, null);
                Assert.That(playlist.Count, Is.EqualTo(2));
                var previous = playlist.Next(null);
                Assert.That(previous, Is.EqualTo(first.backgroundVideo).Or.EqualTo(second.backgroundVideo));
                for (int i = 0; i < 30; i++)
                {
                    var next = playlist.Next(previous);
                    Assert.That(next, Is.Not.SameAs(previous));
                    Assert.That(next, Is.EqualTo(first.backgroundVideo).Or.EqualTo(second.backgroundVideo));
                    previous = next;
                }
                Assert.That(new MenuVideoPlaylist(new[] { empty }, null).Next(null), Is.Null);
            }
            finally
            {
                Random.state = previousRandom;
                Object.DestroyImmediate(empty);
            }
        }

        [Test]
        public void VideoLookupRetainsTheFirstActualSongForEachClip()
        {
            var first = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset");
            var second = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/TakPppp/Song.asset");
            var duplicate = Object.Instantiate(first);
            var empty = ScriptableObject.CreateInstance<SongChart>();
            try
            {
                var playlist = new MenuVideoPlaylist(new[] { null, first, duplicate, empty, second }, null);
                Assert.That(playlist.Count, Is.EqualTo(2));
                Assert.That(playlist.SongFor(first.backgroundVideo), Is.SameAs(first));
                Assert.That(playlist.SongFor(second.backgroundVideo), Is.SameAs(second));
                Assert.That(playlist.SongFor(null), Is.Null);
                Assert.That(new MenuVideoPlaylist(new[] { first }, null).SongFor(second.backgroundVideo), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(duplicate);
                Object.DestroyImmediate(empty);
            }
        }

        [Test]
        public void FallbackMapsOnlyItsMatchingSongAndDoesNotExpandTheLibrary()
        {
            var first = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/MarinoImSorryMom/Song.asset");
            var second = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/TakPppp/Song.asset");
            var standalone = Object.Instantiate(first);
            try
            {
                var playlist = new MenuVideoPlaylist(null, standalone.backgroundVideo, standalone);
                Assert.That(playlist.Count, Is.EqualTo(1));
                Assert.That(playlist.Next(null), Is.SameAs(standalone.backgroundVideo));
                Assert.That(playlist.SongFor(standalone.backgroundVideo), Is.SameAs(standalone));
                Assert.That(new MenuVideoPlaylist(null, first.backgroundVideo).SongFor(first.backgroundVideo), Is.Null);
                Assert.That(new MenuVideoPlaylist(null, first.backgroundVideo, second).SongFor(first.backgroundVideo), Is.Null);

                var populated = new MenuVideoPlaylist(new[] { second }, standalone.backgroundVideo, standalone);
                Assert.That(populated.Count, Is.EqualTo(1));
                Assert.That(populated.Next(null), Is.SameAs(second.backgroundVideo));
                Assert.That(populated.SongFor(standalone.backgroundVideo), Is.Null);
                Assert.That(populated.SongFor(second.backgroundVideo), Is.SameAs(second));
            }
            finally
            {
                Object.DestroyImmediate(standalone);
            }
        }

        [TestCase("MarinoImSorryMom")]
        [TestCase("TakPppp")]
        public void RegisteredHighlightsFitInsideBothMusicAndVideo(string folder)
        {
            var song = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/" + folder + "/Song.asset");
            Assert.That(song, Is.Not.Null);
            Assert.That(song.music, Is.Not.Null);
            Assert.That(song.backgroundVideo, Is.Not.Null);
            Assert.That(float.IsNaN(song.previewStartSeconds) || float.IsInfinity(song.previewStartSeconds), Is.False);
            Assert.That(float.IsNaN(song.previewDurationSeconds) || float.IsInfinity(song.previewDurationSeconds), Is.False);
            Assert.That(song.previewStartSeconds, Is.GreaterThan(0));
            Assert.That(song.previewDurationSeconds, Is.GreaterThanOrEqualTo(1));
            double end = (double)song.previewStartSeconds + song.previewDurationSeconds;
            Assert.That(end, Is.LessThanOrEqualTo(song.music.length));
            Assert.That(end, Is.LessThanOrEqualTo(song.backgroundVideo.length));
        }
    }
}
