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
        [Tooltip("Menu highlight start in seconds, shared by the music and background video.")]
        [Min(0)] public float previewStartSeconds = 30f;
        [Tooltip("Duration in seconds of the repeating menu highlight excerpt.")]
        [Min(1)] public float previewDurationSeconds = 30f;
        [Tooltip("Optional still from the video, used only on the song selection card.")]
        public Texture2D menuThumbnail;
        [Min(1)] public float bpm = 120;
        [Min(0.5f)] public float approachSeconds = 1.8f;
        [Tooltip("Sides 0/1/3/4: taps, holds (chainId>0), FlickLeft/Right (chainId=0). Side notes use special=false. Centre lane 2 keeps special=true trace chains. Time is seconds from audio start.")]
        public List<ChartNote> notes = new List<ChartNote>();
    }
}
