using System;
using UnityEngine;

namespace Gonggam.Rhythm
{
    // Accents are one-shots; the quiet shaker follows the held path and song clock.
    public sealed class SpecialPatternSoundPlayer : IDisposable
    {
        private const float ProgressGain = 0.22f;
        private readonly AudioSource accents, progress;
        private readonly AudioClip start, loop, complete;
        private RhythmSession session;
        private int head = -1;

        public SpecialPatternSoundPlayer(Transform parent)
        {
            accents = CreateSource(parent, "Special pattern accents");
            progress = CreateSource(parent, "Special pattern shaker");
            start = Resources.Load<AudioClip>("Rhythm/SpecialStart");
            loop = Resources.Load<AudioClip>("Rhythm/SpecialShakerLoop");
            complete = Resources.Load<AudioClip>("Rhythm/SpecialComplete");
            progress.clip = loop;
            progress.loop = true;
            progress.volume = 0;
            if (start == null || loop == null || complete == null)
                Debug.LogWarning("Special pattern audio resources are missing.");
        }

        private static AudioSource CreateSource(Transform parent, string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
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
            ChartNote note = value.GetNote(result.NoteIndex);
            if (!note.special) return;
            bool success = result.Judgement == Judgement.Perfect || result.Judgement == Judgement.Great ||
                result.Judgement == Judgement.Good;
            if (value.PreviousInChain(result.NoteIndex) < 0)
            {
                if (!success) return;
                Stop();
                head = result.NoteIndex;
                progress.pitch = Mathf.Clamp(bpm / 120f, 0.25f, 3f);
                PlayAccent(start, result.Judgement, volume);
            }
            else if (head >= 0 && value.GetNote(head).chainId == note.chainId)
            {
                if (!success) StopProgress();
                if (value.NextInChain(result.NoteIndex) < 0)
                {
                    StopProgress();
                    head = -1;
                    if (success) PlayAccent(complete, result.Judgement, volume * 0.78f);
                }
            }
        }

        private void PlayAccent(AudioClip clip, Judgement judgement, float volume)
        {
            if (clip == null || volume <= 0 || accents == null || !accents.isActiveAndEnabled) return;
            float strength = judgement == Judgement.Perfect ? 1 : judgement == Judgement.Great ? 0.95f : 0.88f;
            accents.PlayOneShot(clip, Mathf.Clamp01(volume) * strength);
        }

        public void Tick(RhythmSession value, double songTime, float volume, float deltaTime)
        {
            UseSession(value);
            if (session == null || head < 0 || progress == null || !progress.isActiveAndEnabled) return;
            if (!session.IsChainActive(head))
            {
                StopProgress();
                head = -1;
                return;
            }
            if (volume <= 0)
            {
                Stop();
                return;
            }
            float target = session.IsChainTracking(head) ? Mathf.Clamp01(volume) * ProgressGain : 0;
            if (target > 0 && !progress.isPlaying && loop != null)
            {
                // Seeking from song time keeps the shaker in phase after drift, mute or pause.
                double elapsed = Math.Max(0, songTime - session.GetNote(head).time);
                progress.timeSamples = (int)(elapsed * progress.pitch * loop.frequency % loop.samples);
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
