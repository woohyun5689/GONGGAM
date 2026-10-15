using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Gonggam.Rhythm
{
    /// <summary>Local menu videos and their matching songs, independent of gameplay selection.</summary>
    public sealed class MenuVideoPlaylist
    {
        private readonly List<VideoClip> clips = new List<VideoClip>();
        private readonly Dictionary<VideoClip, SongChart> songsByClip = new Dictionary<VideoClip, SongChart>();
        public int Count => clips.Count;

        public MenuVideoPlaylist(IEnumerable<SongChart> songs, VideoClip fallback, SongChart fallbackSong = null)
        {
            if (songs != null)
                foreach (var song in songs)
                    if (song != null) Add(song.backgroundVideo, song);
            if (clips.Count == 0)
                Add(fallback, fallbackSong != null && fallbackSong.backgroundVideo == fallback ? fallbackSong : null);
        }

        private void Add(VideoClip clip, SongChart song)
        {
            if (clip == null || clips.Contains(clip)) return;
            clips.Add(clip);
            if (song != null) songsByClip.Add(clip, song);
        }

        public SongChart SongFor(VideoClip clip) =>
            clip != null && songsByClip.TryGetValue(clip, out var song) ? song : null;

        public VideoClip Next(VideoClip previous)
        {
            if (clips.Count == 0) return null;
            if (clips.Count == 1) return clips[0];
            int oldIndex = clips.IndexOf(previous);
            int index = Random.Range(0, clips.Count - (oldIndex >= 0 ? 1 : 0));
            if (oldIndex >= 0 && index >= oldIndex) index++;
            return clips[index];
        }
    }
}
