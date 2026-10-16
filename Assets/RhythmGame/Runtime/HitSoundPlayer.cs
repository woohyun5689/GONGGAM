using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gonggam.Rhythm
{
    // User-supplied percussion leads; quiet Minimal loops support held notes.
    public sealed class HitSoundPlayer : IDisposable
    {
        private const float PressGain = 0.75f;
        private const float FlickHitGain = 0.55f;
        private const float FlickScratchGain = 0.45f;
        // Scratch files already contain their ascending, attenuated step gains.
        // Lift those quiet recordings without flattening their progression.
        private const float StepGain = 1.40f;
        private const float ReleaseGain = 1.20f;
        private const float HoldGain = 0.30f;
        private readonly AudioSource source;
        private readonly NoteSoundPalette sounds;
        private readonly AudioClip processing;
        private readonly SpecialPatternSoundPlayer specialSounds;
        private readonly List<HoldVoice> holds = new List<HoldVoice>();
        private RhythmSession session;

        private sealed class HoldVoice
        {
            public AudioSource Source;
            public int Head = -1;
        }

        public HitSoundPlayer(Transform parent)
        {
            source = CreateSource(parent, "Note hit sounds");
            sounds = new NoteSoundPalette();
            specialSounds = new SpecialPatternSoundPlayer(parent, sounds);
            processing = Resources.Load<AudioClip>("Rhythm/Minimal/processing");
            if (processing == null) Debug.LogWarning("Minimal hold support loop is missing.");
        }

        private static AudioSource CreateSource(Transform parent, string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var audio = obj.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0;
            audio.dopplerLevel = 0;
            audio.pitch = 1;
            audio.priority = 64;
            audio.ignoreListenerPause = true;
            return audio;
        }

        private static float Strength(Judgement judgement)
        {
            switch (judgement)
            {
                case Judgement.Perfect: return 1;
                case Judgement.Great: return 0.95f;
                case Judgement.Good: return 0.88f;
                default: return 0; // Misses and empty presses have no success sound.
            }
        }

        private void PlayAccent(AudioClip clip, Judgement judgement, float volume, float gain)
        {
            float strength = Strength(judgement);
            if (clip == null || strength == 0 || volume <= 0 || source == null || !source.isActiveAndEnabled) return;
            // Per-voice gain preserves earlier attacks during chords and rolls.
            source.PlayOneShot(clip, Mathf.Clamp01(volume) * strength * gain);
        }

        public void Play(int lane, Judgement judgement, float volume)
        {
            if (lane < 0 || lane >= RhythmSession.LaneCount) return;
            PlayAccent(sounds.Tap(lane), judgement, volume, PressGain);
        }

        private void UseSession(RhythmSession value)
        {
            if (session == value) return;
            Stop();
            foreach (HoldVoice hold in holds) hold.Head = -1;
            session = value;
        }

        public void PlayJudgement(RhythmSession value, HitResult result, float bpm, float volume)
        {
            UseSession(value);
            if (value == null || result.NoteIndex < 0 || result.NoteIndex >= value.TotalNotes ||
                result.Judgement == Judgement.None) return;
            ChartNote note = value.GetNote(result.NoteIndex);
            if (note.special)
            {
                specialSounds.Judge(value, result, bpm, volume);
                return;
            }

            bool success = Strength(result.Judgement) > 0;
            if (note.IsFlick)
            {
                // Only the resolved flick plays; the preparatory press stays silent.
                PlayAccent(sounds.Tap(note.lane), result.Judgement, volume, FlickHitGain);
                PlayAccent(sounds.Scratch, result.Judgement, volume, FlickScratchGain);
            }
            else if (value.PreviousInChain(result.NoteIndex) < 0)
            {
                if (!success) return;
                Play(note.lane, result.Judgement, volume);
                if (value.NextInChain(result.NoteIndex) >= 0) BeginHold(result.NoteIndex);
            }
            else
            {
                bool tail = value.NextInChain(result.NoteIndex) < 0;
                if (!success || tail) EndHold(note.chainId);
                if (success) PlayAccent(sounds.Step(value, result.NoteIndex), result.Judgement, volume,
                    tail ? ReleaseGain : StepGain);
            }
        }

        private void BeginHold(int head)
        {
            HoldVoice voice = null;
            foreach (HoldVoice hold in holds)
            {
                if (hold.Head == head) return;
                if (hold.Head < 0 && hold.Source != null) voice = hold;
            }
            if (voice == null)
            {
                if (source == null) return;
                voice = new HoldVoice { Source = CreateSource(source.transform.parent, "Hold sustain " + (holds.Count + 1)) };
                voice.Source.clip = processing;
                voice.Source.loop = true;
                voice.Source.volume = 0;
                holds.Add(voice);
            }
            // Judged fires before the session registers the hold. Tick checks tracking
            // afterward, including when this head was accepted while sound was muted.
            voice.Head = head;
        }

        private void EndHold(int chainId)
        {
            foreach (HoldVoice hold in holds)
            {
                if (hold.Head < 0 || session.GetNote(hold.Head).chainId != chainId) continue;
                StopHold(hold);
                hold.Head = -1;
            }
        }

        // The existing controller update drives both ordinary holds and centre paths.
        public void UpdateSpecial(RhythmSession value, double songTime, float volume, float deltaTime)
        {
            UseSession(value);
            TickHolds(songTime, volume, deltaTime);
            specialSounds.Tick(value, songTime, volume, deltaTime);
        }

        private void TickHolds(double songTime, float volume, float deltaTime)
        {
            if (session == null) return;
            int tracking = 0;
            foreach (HoldVoice hold in holds)
            {
                if (hold.Head < 0) continue;
                if (!session.IsChainActive(hold.Head))
                {
                    StopHold(hold);
                    hold.Head = -1;
                }
                else if (session.IsChainTracking(hold.Head)) tracking++;
            }
            if (volume <= 0)
            {
                if (source != null) source.Stop();
                foreach (HoldVoice hold in holds) StopHold(hold);
                return;
            }
            // Simultaneous holds share a quiet sustain budget instead of multiplying it.
            float gain = HoldGain / Math.Max(1, tracking);
            foreach (HoldVoice hold in holds)
            {
                AudioSource audio = hold.Source;
                if (hold.Head < 0 || audio == null || !audio.isActiveAndEnabled) continue;
                float target = session.IsChainTracking(hold.Head) ? Mathf.Clamp01(volume) * gain : 0;
                if (target > 0 && !audio.isPlaying && processing != null && processing.samples > 0)
                {
                    double elapsed = Math.Max(0, songTime - session.GetNote(hold.Head).time);
                    audio.timeSamples = (int)(elapsed * processing.frequency % processing.samples);
                    audio.Play();
                }
                audio.volume = Mathf.MoveTowards(audio.volume, target, HoldGain * Math.Max(0, deltaTime) / 0.04f);
                if (target == 0 && audio.volume == 0) StopHold(hold);
            }
        }

        private static void StopHold(HoldVoice hold)
        {
            if (hold.Source == null) return;
            hold.Source.Stop();
            hold.Source.volume = 0;
        }

        // Keep hold heads across mute/pause; a new session clears them in UseSession.
        public void Stop()
        {
            if (source != null) source.Stop();
            foreach (HoldVoice hold in holds) StopHold(hold);
            specialSounds.Stop();
        }

        public void Dispose()
        {
            Stop();
            specialSounds.Dispose();
            if (source != null) UnityEngine.Object.Destroy(source.gameObject);
            foreach (HoldVoice hold in holds)
                if (hold.Source != null) UnityEngine.Object.Destroy(hold.Source.gameObject);
            holds.Clear();
            session = null;
            // Imported clips are shared resources, not runtime-owned audio.
        }
    }
}
