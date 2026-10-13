using System;
using UnityEngine;

namespace Gonggam.Rhythm
{
    // Precompute short snare drums once; gameplay only starts overlapping one-shots.
    public sealed class HitSoundPlayer : IDisposable
    {
        private readonly AudioSource source;
        private readonly AudioClip perfect, great, good;

        public HitSoundPlayer(Transform parent)
        {
            var audioObject = new GameObject("Note hit sounds");
            audioObject.transform.SetParent(parent, false);
            source = audioObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
            source.priority = 64;
            source.ignoreListenerPause = true;
            perfect = CreateSnare("Perfect snare", 1.04, 0.85, 1);
            great = CreateSnare("Great snare", 1, 0.75, 0.9);
            good = CreateSnare("Good snare", 0.94, 0.6, 0.75);
        }

        public void Play(Judgement judgement, float volume)
        {
            if (volume <= 0 || source == null || !source.isActiveAndEnabled) return;
            AudioClip clip;
            switch (judgement)
            {
                case Judgement.Perfect: clip = perfect; break;
                case Judgement.Great: clip = great; break;
                case Judgement.Good: clip = good; break;
                default: return; // Misses and empty presses have no success sound.
            }
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        public void Stop()
        {
            if (source != null) source.Stop();
        }

        public void Dispose()
        {
            Stop();
            if (source != null) UnityEngine.Object.Destroy(source.gameObject);
            UnityEngine.Object.Destroy(perfect);
            UnityEngine.Object.Destroy(great);
            UnityEngine.Object.Destroy(good);
        }

        private static AudioClip CreateSnare(string name, double pitch, double wireLevel, double gain)
        {
            const int rate = 44100;
            const double duration = 0.15;
            var samples = new float[(int)(rate * duration)];
            var noise = new System.Random(137);
            double noiseLow = 0, noiseHigh = 0, peak = 0;
            double lowCut = 1 - Math.Exp(-2 * Math.PI * 900 / rate);
            double highCut = 1 - Math.Exp(-2 * Math.PI * 7500 / rate);
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)rate;
                double currentNoise = noise.NextDouble() * 2 - 1;
                double attack = Math.Min(t / 0.0004, 1);
                double release = Math.Min((samples.Length - 1 - i) / (rate * 0.012), 1);

                // A falling low drumhead tone and its second mode provide the drum body.
                double bodyPhase = pitch * (180 * t + 60.0 / 55 * (1 - Math.Exp(-55 * t)));
                double body = Math.Sin(2 * Math.PI * bodyPhase) * Math.Exp(-42 * t) * 0.48;
                double head = Math.Sin(2 * Math.PI * 335 * pitch * t) * Math.Exp(-48 * t) * 0.2;

                // Band-limited noise gives the snare wires a short, papery rattle.
                noiseLow += lowCut * (currentNoise - noiseLow);
                noiseHigh += highCut * (currentNoise - noiseHigh);
                double wires = (noiseHigh - noiseLow) * Math.Exp(-32 * t) * wireLevel;
                double strike = currentNoise * Math.Exp(-180 * t) * 0.12;
                samples[i] = (float)((body + head + wires + strike) * attack * release);
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }
            // Leave headroom for simultaneous notes while preserving judgement dynamics.
            float scale = (float)(0.8 * gain / Math.Max(peak, 0.001));
            for (int i = 0; i < samples.Length; i++) samples[i] *= scale;
            var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
