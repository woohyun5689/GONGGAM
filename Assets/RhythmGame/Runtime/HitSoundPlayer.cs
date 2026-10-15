using System;
using UnityEngine;

namespace Gonggam.Rhythm
{
    // Side lanes use sampled kick/snare/hi-hat/clap; special chains keep their own lifecycle.
    public sealed class HitSoundPlayer : IDisposable
    {
        private readonly AudioSource source;
        private readonly AudioClip[] drums;
        private readonly AudioClip[] laneHits;
        // Samples peak near -0.3 dBFS. Keep bright hats/claps quieter and leave mixing headroom.
        private static readonly float[] SampleGains = { 0.83f, 0.83f, 1f, 0.57f, 0.75f };
        private readonly SpecialPatternSoundPlayer specialSounds;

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
            specialSounds = new SpecialPatternSoundPlayer(parent);
            laneHits = new[] {
                Resources.Load<AudioClip>("Rhythm/Lane1Kick"),
                Resources.Load<AudioClip>("Rhythm/Lane2Snare"),
                null, // The centre is reserved for special-pattern audio.
                Resources.Load<AudioClip>("Rhythm/Lane4HiHat"),
                Resources.Load<AudioClip>("Rhythm/NormalHitClap")
            };
            for (int lane = 0; lane < laneHits.Length; lane++)
                if (lane != 2 && laneHits[lane] == null)
                    Debug.LogWarning("Hit sample is missing for lane " + (lane + 1) + "; using its generated drum.");
            drums = new[] {
                CreateDrum("Lane 1 - Kick", 0),
                CreateDrum("Lane 2 - Snare", 1),
                CreateDrum("Lane 3 - Closed hi-hat", 2),
                CreateDrum("Lane 4 - Tom", 3),
                CreateDrum("Lane 5 - Clap", 4)
            };
        }

        public void Play(int lane, Judgement judgement, float volume)
        {
            if (lane < 0 || lane >= drums.Length || volume <= 0 || source == null || !source.isActiveAndEnabled) return;
            float strength;
            switch (judgement)
            {
                case Judgement.Perfect: strength = 1; break;
                case Judgement.Great: strength = 0.95f; break;
                case Judgement.Good: strength = 0.88f; break;
                default: return; // Misses and empty presses have no success sound.
            }
            // Per-voice gain preserves other lanes and earlier hits during chords/rolls.
            AudioClip clip = laneHits[lane] != null ? laneHits[lane] : drums[lane];
            float gain = laneHits[lane] != null ? SampleGains[lane] : 1f;
            source.PlayOneShot(clip, Mathf.Clamp01(volume) * strength * gain);
        }

        public void Stop()
        {
            if (source != null) source.Stop();
            specialSounds.Stop();
        }

        public void PlayJudgement(RhythmSession session, HitResult result, float bpm, float volume)
        {
            ChartNote note = session.GetNote(result.NoteIndex);
            if (note.special) specialSounds.Judge(session, result, bpm, volume);
            // Ordinary hold checkpoints/releases remain silent.
            else if (session.PreviousInChain(result.NoteIndex) < 0) Play(note.lane, result.Judgement, volume);
        }

        public void UpdateSpecial(RhythmSession session, double songTime, float volume, float deltaTime) =>
            specialSounds.Tick(session, songTime, volume, deltaTime);

        public void Dispose()
        {
            Stop();
            specialSounds.Dispose();
            if (source != null) UnityEngine.Object.Destroy(source.gameObject);
            foreach (AudioClip drum in drums) UnityEngine.Object.Destroy(drum);
            // laneHits are shared imported resources, not runtime-owned clips.
        }

        private static AudioClip CreateDrum(string name, int lane)
        {
            const int rate = 44100;
            double duration = 0.12, lowHz = 1200, highHz = 8500, level = 0.8;
            switch (lane)
            {
                case 0: duration = 0.14; break;
                case 1: duration = 0.11; break;
                case 2: duration = 0.065; lowHz = 5500; highHz = 14000; level = 0.55; break;
                case 3: duration = 0.16; break;
                case 4: lowHz = 900; highHz = 7000; level = 0.72; break;
                default: throw new ArgumentOutOfRangeException(nameof(lane));
            }
            var samples = new float[(int)(rate * duration)];
            var noise = new System.Random(137 + lane * 31);
            double noiseLow = 0, noiseHigh = 0, peak = 0;
            double lowCut = 1 - Math.Exp(-2 * Math.PI * lowHz / rate);
            double highCut = 1 - Math.Exp(-2 * Math.PI * highHz / rate);
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)rate;
                double currentNoise = noise.NextDouble() * 2 - 1;
                double attack = Math.Min(t / 0.00015, 1);
                double release = Math.Min((samples.Length - 1 - i) / (rate * 0.01), 1);

                noiseLow += lowCut * (currentNoise - noiseLow);
                noiseHigh += highCut * (currentNoise - noiseHigh);
                double filteredNoise = noiseHigh - noiseLow;
                double impact;
                switch (lane)
                {
                    case 0:
                        // Deep kick with harmonics that remain audible on smaller speakers.
                        double kickPhase = 2 * Math.PI * (65 * t + 125.0 / 75 * (1 - Math.Exp(-75 * t)));
                        impact = (Math.Sin(kickPhase) + 0.3 * Math.Sin(2 * kickPhase) + 0.1 * Math.Sin(3 * kickPhase)) * Math.Exp(-38 * t);
                        impact += currentNoise * Math.Exp(-260 * t) * 0.16;
                        break;
                    case 1:
                        // Tight drumhead body under a strong snare-wire crack.
                        double snarePhase = 2 * Math.PI * (185 * t + 55.0 / 80 * (1 - Math.Exp(-80 * t)));
                        impact = Math.Sin(snarePhase) * Math.Exp(-52 * t) * 0.5;
                        impact += Math.Sin(2 * Math.PI * 335 * t) * Math.Exp(-65 * t) * 0.18;
                        impact += filteredNoise * Math.Exp(-52 * t) * 1.25 + currentNoise * Math.Exp(-220 * t) * 0.2;
                        break;
                    case 2:
                        // Bright, closed hat: high noise and inharmonic metal partials, no bass.
                        double metal = Math.Sin(2 * Math.PI * 6400 * t) + 0.6 * Math.Sin(2 * Math.PI * 8730 * t);
                        impact = (filteredNoise * 1.6 + metal * 0.12) * Math.Exp(-95 * t);
                        break;
                    case 3:
                        // A mid tom rings longer and higher than the kick, without snare wires.
                        double tomPhase = 2 * Math.PI * (145 * t + 65.0 / 45 * (1 - Math.Exp(-45 * t)));
                        impact = (Math.Sin(tomPhase) + 0.26 * Math.Sin(tomPhase * 1.58)) * Math.Exp(-31 * t) * 0.85;
                        impact += currentNoise * Math.Exp(-240 * t) * 0.08;
                        break;
                    default:
                        // Three close hand transients distinguish the clap from the snare.
                        double clapEnvelope = Math.Exp(-350 * t);
                        if (t >= 0.008) clapEnvelope += 0.8 * Math.Exp(-350 * (t - 0.008));
                        if (t >= 0.016) clapEnvelope += 0.65 * Math.Exp(-300 * (t - 0.016));
                        impact = filteredNoise * (clapEnvelope * 1.5 + Math.Exp(-52 * t) * 0.4);
                        break;
                }
                samples[i] = (float)(Math.Tanh(impact * attack * 1.8) * release);
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }
            // Balance sharp high-frequency instruments against the kick/snare/tom.
            float scale = (float)(level / Math.Max(peak, 0.001));
            for (int i = 0; i < samples.Length; i++) samples[i] *= scale;
            var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
