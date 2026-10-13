using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Gonggam.Rhythm
{
    [CreateAssetMenu(menuName = "Gonggam/Song Chart", fileName = "NewSongChart")]
    public sealed class SongChart : ScriptableObject
    {
        [Tooltip("Unique key for the locally saved best score. Change when replacing the chart.")]
        public string songId = "my-song-v1";
        public string title = "My Song";
        public string artist = "Local track";
        public AudioClip music;
        public VideoClip backgroundVideo;
        [Min(1)] public float bpm = 120;
        [Min(0.5f)] public float approachSeconds = 1.8f;
        [Tooltip("Seconds from the beginning of the audio clip; lane indices are 0–4.")]
        public List<ChartNote> notes = new List<ChartNote>();
    }
}
