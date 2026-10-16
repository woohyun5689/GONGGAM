using System;
using UnityEngine;

namespace Gonggam.Rhythm
{
    // One-shots mark the path's milestones; a quiet loop follows active tracking.
    public sealed class SpecialPatternSoundPlayer : IDisposable
    {
        private const float StartGain = 0.45f;
        private const float ProgressGain = 0.045f;
        private const float StepGain = 0.65f;
        private const float CompleteGain = 0.80f;
        private readonly AudioSource accents, progress;
        private readonly NoteSoundPalette sounds;
        private readonly AudioClip loop;
        private RhythmSession session;
        private int head = -1;

        public SpecialPatternSoundPlayer(Transform parent) : this(parent, new NoteSoundPalette()) { }

        internal SpecialPatternSoundPlayer(Transform parent, NoteSoundPalette sounds)
        {
            this.sounds = sounds;
            accents = CreateSource(parent, "Special pattern accents");
            progress = CreateSource(parent, "Special pattern shaker");
            loop = Resources.Load<AudioClip>("Rhythm/Minimal/streaming");
            progress.clip = loop;
            progress.loop = true;
            progress.volume = 0;
            if (loop == null) Debug.LogWarning("Minimal centre support loop is missing.");
        }

        private static AudioSource CreateSource(Transform parent, string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
            source.pitch = 1;
            source.priority = 64;
            source.ignoreListenerPause = true;
            return source;
        }

        private void UseSession(RhythmSession value)
        {
            if (session == value) return;
            Stop();
            session = value;
            head = -1;
        }

        public void Judge(RhythmSession value, HitResult result, float bpm, float volume)
        {
            UseSession(value);
            if (value == null || result.NoteIndex < 0 || result.NoteIndex >= value.TotalNotes ||
                result.Judgement == Judgement.None) return;
            ChartNote note = value.GetNote(result.NoteIndex);
            if (!note.special) return;
            bool success = result.Judgement == Judgement.Perfect || result.Judgement == Judgement.Great ||
                result.Judgement == Judgement.Good;
            if (value.PreviousInChain(result.NoteIndex) < 0)
            {
                if (!success) return;
                Stop();
                // Keep the accepted head even while muted. The session registers its
                // active hold after emitting this judgement, so Tick checks tracking.
                bool hasPath = value.NextInChain(result.NoteIndex) >= 0;
                head = hasPath ? result.NoteIndex : -1;
                PlayAccent(hasPath ? sounds.Original : sounds.Step(value, result.NoteIndex), result.Judgement, volume,
                    hasPath ? StartGain : CompleteGain);
            }
            else if (head >= 0 && value.GetNote(head).chainId == note.chainId)
            {
                // A missed middle checkpoint can recover; silence it without losing
                // the head or replaying the start cue when tracking resumes.
                if (!success) Stop();
                if (value.NextInChain(result.NoteIndex) < 0)
                {
                    StopProgress();
                    head = -1;
                    if (success) PlayAccent(sounds.Step(value, result.NoteIndex), result.Judgement, volume, CompleteGain);
                }
                else if (success) PlayAccent(sounds.Step(value, result.NoteIndex), result.Judgement, volume, StepGain);
            }
        }

        private void PlayAccent(AudioClip clip, Judgement judgement, float volume, float gain)
        {
            if (clip == null || volume <= 0 || accents == null || !accents.isActiveAndEnabled) return;
            float strength = judgement == Judgement.Perfect ? 1 : judgement == Judgement.Great ? 0.95f : 0.88f;
            accents.PlayOneShot(clip, Mathf.Clamp01(volume) * strength * gain);
        }

        public void Tick(RhythmSession value, double songTime, float volume, float deltaTime)
        {
            UseSession(value);
            if (volume <= 0)
            {
                Stop();
                return;
            }
            if (session == null || head < 0 || progress == null || !progress.isActiveAndEnabled) return;
            if (!session.IsChainActive(head))
            {
                StopProgress();
                head = -1;
                return;
            }
            float target = session.IsChainTracking(head) ? Mathf.Clamp01(volume) * ProgressGain : 0;
            if (target > 0 && !progress.isPlaying && loop != null && loop.samples > 0)
            {
                // BPM does not change a cue's pitch or duration. Seeking from song
                // time preserves the loop's phase after drift, mute or pause.
                double elapsed = Math.Max(0, songTime - session.GetNote(head).time);
                progress.timeSamples = (int)(elapsed * loop.frequency % loop.samples);
                progress.Play();
            }
            progress.volume = Mathf.MoveTowards(progress.volume, target, ProgressGain * Math.Max(0, deltaTime) / 0.04f);
            if (target == 0 && progress.volume == 0) StopProgress();
        }

        private void StopProgress()
        {
            if (progress == null) return;
            progress.Stop();
            progress.volume = 0;
        }

        // Retain the chain so a fresh grab after pause can resume without a second start accent.
        public void Stop()
        {
            if (accents != null) accents.Stop();
            StopProgress();
        }

        public void Dispose()
        {
            Stop();
            if (accents != null) UnityEngine.Object.Destroy(accents.gameObject);
            if (progress != null) UnityEngine.Object.Destroy(progress.gameObject);
            // Imported Resources clips are shared and are not owned by this player.
        }
    }
}
