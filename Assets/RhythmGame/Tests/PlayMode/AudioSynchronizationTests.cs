using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Gonggam.Rhythm.Tests
{
    public sealed class AudioSynchronizationTests
    {
        [UnityTest]
        public IEnumerator ScheduledSongClockTracksActualAudioSamplesAcrossPause()
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = new GameObject("Actual audio clock test");
            AudioClip clip = null;
            try
            {
                if (Object.FindFirstObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
                var game = root.AddComponent<RhythmGameController>();
                typeof(RhythmGameController).GetField("sceneTransitionSeconds", fields).SetValue(game, 0f);
                clip = AudioClip.Create("Known audio timeline", 44100 * 8, 1, 44100, false);
                var samples = new float[clip.samples];
                for (int beat = 1; beat < 8; beat++)
                    for (int i = 0; i < 441; i++) samples[beat * 44100 + i] = (float)Math.Sin(i * .3) * .02f;
                clip.SetData(samples, 0);
                var source = root.GetComponent<AudioSource>();
                source.clip = clip;
                game.StartSong();
                double deadline = Time.realtimeSinceStartupAsDouble + 12;
                while ((game.State != PlayState.Playing || game.SongTime < .2) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(source.timeSamples, Is.GreaterThan(0), "The test must observe actual audio playback.");
                var log = new List<string> { "phase,song_seconds,audio_seconds,error_ms" };
                double maxError = 0;
                for (int phase = 0; phase < 2; phase++)
                {
                    double end = AudioSettings.dspTime + .65;
                    while (AudioSettings.dspTime < end && Time.realtimeSinceStartupAsDouble < deadline)
                    {
                        double time = game.SongTime;
                        double audio = (double)source.timeSamples / clip.frequency;
                        double error = time + game.AudioOffsetMs / 1000.0 - audio;
                        maxError = Math.Max(maxError, Math.Abs(error));
                        log.Add(FormattableString.Invariant($"{phase},{time:F6},{audio:F6},{error * 1000:F3}"));
                        yield return null;
                    }
                    if (phase == 0)
                    {
                        game.PauseSong();
                        double paused = game.SongTime;
                        yield return new WaitForSecondsRealtime(.15f);
                        Assert.That(game.SongTime, Is.EqualTo(paused));
                        game.ResumeSong();
                        while (game.State == PlayState.Paused && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                        Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                    }
                }
                string directory = Environment.GetEnvironmentVariable("GONGGAM_AUDIO_SYNC_REPORT");
                AudioSettings.GetDSPBufferSize(out int length, out int count);
                log.Insert(0, $"# buffer_samples={length},buffers={count},sample_rate={AudioSettings.outputSampleRate},max_error_ms={maxError * 1000:F3}");
                if (!string.IsNullOrEmpty(directory))
                {
                    System.IO.Directory.CreateDirectory(directory);
                    System.IO.File.WriteAllLines(System.IO.Path.Combine(directory, "audio-clock.csv"), log);
                }
                Assert.That(maxError, Is.LessThan(.05), "The music transport and note clock must remain within 50 ms.");
            }
            finally
            {
                Object.Destroy(root);
                if (clip != null) Object.Destroy(clip);
            }
            yield return null;
        }
    }
}
