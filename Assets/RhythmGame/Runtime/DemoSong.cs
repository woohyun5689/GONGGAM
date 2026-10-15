using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gonggam.Rhythm
{
    public static class DemoSong
    {
        public const float Bpm = 120;
        public const float Duration = 35;

        public static List<ChartNote> CreateChart()
        {
            var notes = new List<ChartNote>();
            int[] pattern = { 0, 2, 1, 3, 2, 4, 3, 1, 0, 1, 2, 4, 3, 2, 1, 4 };
            for (int beat = 0; beat < 64; beat++)
            {
                float time = 2 + beat * 0.5f;
                int lane = pattern[beat % pattern.Length];
                notes.Add(new ChartNote(lane, time));
                if (beat >= 16 && beat % 8 == 7) notes.Add(new ChartNote((lane + 2) % 5, time));
                if (beat >= 32 && beat % 4 == 2) notes.Add(new ChartNote((lane + 1) % 5, time + 0.25f));
            }
            notes.RemoveAll(note => note.lane == 2);
            for (int path = 0; path < 8; path++)
            {
                float start = 2.5f + path * 4;
                // Reserve one hand for tracing; keep the first side accent of a chord.
                var occupied = new HashSet<float>();
                notes.RemoveAll(note => note.time >= start && note.time <= start + 1.5f && !occupied.Add(note.time));
                float direction = path % 2 == 0 ? 1 : -1;
                notes.Add(new ChartNote(2, start, path + 1, true));
                notes.Add(new ChartNote(2, start + .5f, path + 1, true, .3f * direction));
                notes.Add(new ChartNote(2, start + 1, path + 1, true, -.3f * direction));
                notes.Add(new ChartNote(2, start + 1.5f, path + 1, true));
            }
            // Short side holds and flicks in the gaps between centre traces.
            foreach (float start in new[] { 4.75f, 12.75f, 20.75f, 28.75f })
            {
                int lane = start < 16 ? 0 : 4;
                // The holding thumb needs time to enter and leave either lane on its half.
                notes.RemoveAll(note => !note.special && (note.lane < 2) == (lane < 2) &&
                    note.time >= start - (note.lane == lane ? .3f : .18f) &&
                    note.time < start + .6f + (note.lane == lane ? .3f : .18f));
                int chain = 100 + (int)start;
                notes.Add(new ChartNote(lane, start, chain));
                notes.Add(new ChartNote(lane, start + .6f, chain));
            }
            foreach (float time in new[] { 8.75f, 16.75f, 24.75f, 32.75f })
            {
                notes.RemoveAll(note => note.time >= time - .3f && note.time <= time + .3f);
                int lane = time < 20 ? 1 : 3;
                notes.Add(new ChartNote(lane, time, 0, false, 0, lane == 1 ? NoteGesture.FlickLeft : NoteGesture.FlickRight));
            }
            notes.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.lane.CompareTo(b.lane));
            return notes;
        }

        // Original synthesized demo, generated locally. No downloads or audio assets required.
        public static AudioClip CreateAudio()
        {
            const int rate = 44100;
            var samples = new float[(int)(Duration * rate)];
            double[] melody = { 261.63, 329.63, 293.66, 392.0, 329.63, 440.0, 392.0, 293.66 };
            var noise = new System.Random(71);
            for (int beat = 0; beat < 68; beat++)
            {
                double start = beat * 0.5;
                AddTone(samples, rate, start, 0.20, beat % 4 < 2 ? 130.81 : 110, 0.12);
                AddTone(samples, rate, start, 0.24, melody[beat % melody.Length], 0.13);
                if (beat >= 36 && beat % 4 == 2)
                    AddTone(samples, rate, start + 0.25, 0.17, melody[(beat + 1) % melody.Length], 0.10);
                for (int j = 0; j < rate * 0.20; j++)
                {
                    int index = (int)(start * rate) + j;
                    double t = j / (double)rate;
                    samples[index] += (float)(Math.Sin(2 * Math.PI * (48 * t + 7 * (1 - Math.Exp(-t * 35)))) * Math.Exp(-t * 23) * 0.28);
                    if (beat % 2 == 1) samples[index] += (float)((noise.NextDouble() * 2 - 1) * Math.Exp(-t * 40) * 0.14);
                }
                for (int half = 0; half < 2; half++)
                    for (int j = 0; j < rate * 0.035; j++)
                        samples[(int)((start + half * 0.25) * rate) + j] +=
                            (float)((noise.NextDouble() * 2 - 1) * Math.Exp(-j / (rate * 0.008)) * 0.055);
            }
            var clip = AudioClip.Create("Neon Steps - Offline Demo", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void AddTone(float[] buffer, int rate, double start, double duration, double hz, double volume)
        {
            for (int j = 0; j < duration * rate; j++)
            {
                double t = j / (double)rate;
                double envelope = Math.Min(t * 150, 1) * Math.Exp(-t * 12);
                buffer[(int)(start * rate) + j] += (float)(Math.Sin(t * hz * 2 * Math.PI) * envelope * volume);
            }
        }
    }
}
