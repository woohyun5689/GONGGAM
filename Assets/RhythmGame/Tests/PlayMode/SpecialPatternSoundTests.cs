using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gonggam.Rhythm.Tests
{
    public sealed class SpecialPatternSoundTests
    {
        private GameObject root;
        private HitSoundPlayer player;
        private RhythmSession session;
        private AudioSource accents, shaker, normal;
        private const float Volume = 0.65f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            root = new GameObject("Special audio test");
            root.AddComponent<AudioListener>();
            player = new HitSoundPlayer(root.transform);
            accents = root.transform.Find("Special pattern accents").GetComponent<AudioSource>();
            shaker = root.transform.Find("Special pattern shaker").GetComponent<AudioSource>();
            normal = root.transform.Find("Note hit sounds").GetComponent<AudioSource>();
            UseChart(120, new ChartNote(2, 1, 1, true), new ChartNote(2, 2, 1, true), new ChartNote(2, 3, 1, true));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            player.Dispose();
            Object.Destroy(root);
            yield return null;
        }

        private void UseChart(float bpm, params ChartNote[] notes)
        {
            session = new RhythmSession(notes);
            session.Judged += result => player.PlayJudgement(session, result, bpm, Volume);
        }

        private void Tick(double time, float volume = Volume) => player.UpdateSpecial(session, time, volume, 0.05f);

        private static WaitForSecondsRealtime DrainCue(string name) =>
            new WaitForSecondsRealtime(Resources.Load<AudioClip>("Rhythm/PromptBeat/" + name).length + .15f);

        [Test]
        public void MinimalSupportLoopsArePreloadedAndSpecialLoopUsesStreaming()
        {
            foreach (string name in new[] { "processing", "streaming" })
            {
                var clip = Resources.Load<AudioClip>("Rhythm/Minimal/" + name);
                Assert.That(clip, Is.Not.Null, name);
                Assert.That(clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded), name);
                Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad), name);
                Assert.That(clip.samples, Is.GreaterThan(0), name);
            }
            Assert.That(shaker.clip, Is.SameAs(Resources.Load<AudioClip>("Rhythm/Minimal/streaming")));
            Assert.That(shaker.loop, Is.True);
        }

        [UnityTest]
        public IEnumerator SuccessfulPatternHasDistinctStartProgressAndCompletion()
        {
            session.Press(7, 2, 1);
            Assert.That(accents.isPlaying, Is.True);
            Assert.That(normal.isPlaying, Is.False, "Special heads must not also play the ordinary press.");
            Tick(1);
            Assert.That(shaker.isPlaying, Is.True);
            Assert.That(shaker.volume, Is.InRange(0.01f, 0.2f), "Progress stays quieter than the accents.");
            yield return DrainCue("note-hit-original");
            Assert.That(accents.isPlaying, Is.False);
            session.Move(7, 2, 2);
            Tick(2);
            Assert.That(accents.isPlaying, Is.True, "A successful intermediate checkpoint plays a scratch step.");
            yield return DrainCue("long-note-blue-step-1");
            Assert.That(accents.isPlaying, Is.False);
            session.Move(7, 2, 3);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.True, "A successful final node plays the completion cue.");
            Tick(3);
            Assert.That(shaker.isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator MissedTurnSilencesProgressAndRecoveryDoesNotReplayStart()
        {
            session.Press(7, 2, 1);
            Tick(1);
            yield return DrainCue("note-hit-original");
            session.Move(7, 2.49f, 1.5);
            Tick(1.5);
            Assert.That(shaker.isPlaying, Is.False, "Leaving the path fades the shaker out.");
            double missedTurnTime = 2 + RhythmSession.SpecialRecoveryWindow + .01;
            session.Move(7, 2.49f, missedTurnTime);
            Tick(missedTurnTime);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
            Assert.That(accents.isPlaying, Is.False);
            session.Move(7, 2, missedTurnTime + .1);
            Tick(missedTurnTime + .1);
            Assert.That(shaker.isPlaying, Is.True);
            Assert.That(accents.isPlaying, Is.False, "Recovery resumes only the shaker.");
            session.Move(7, 2, 3);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.True, "The existing recovery rules still allow a successful ending.");
        }

        [UnityTest]
        public IEnumerator ReleaseOrMissedTailNeverPlaysCompletion()
        {
            session.Press(7, 2, 1);
            Tick(1);
            yield return DrainCue("note-hit-original");
            session.Release(7, 1.5);
            Tick(1.5);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.False);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(2));

            UseChart(120, new ChartNote(2, 1, 2, true), new ChartNote(2, 2, 2, true));
            session.Press(8, 2, 1);
            Tick(1);
            yield return DrainCue("note-hit-original");
            double missedTailTime = 2 + RhythmSession.SpecialRecoveryWindow + .01;
            session.Move(8, 2.49f, missedTailTime);
            Tick(missedTailTime);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator PauseRequiresRegrabAndMuteResumesAtSongPhase()
        {
            UseChart(152, new ChartNote(2, 1, 1, true), new ChartNote(2, 5, 1, true));
            session.Press(7, 2, 1);
            Tick(1.2);
            Assert.That(shaker.pitch, Is.EqualTo(1), "Chart BPM must not change a cue's pitch.");
            session.SuspendHolds();
            player.Stop();
            Assert.That(shaker.isPlaying || accents.isPlaying, Is.False);
            session.ResumeHolds(1.2);
            Tick(1.2);
            Assert.That(shaker.isPlaying, Is.False);
            session.Press(8, 2, 1.3);
            Tick(1.3);
            Assert.That(shaker.isPlaying, Is.True);
            Assert.That(accents.isPlaying, Is.False);
            Tick(1.4, 0);
            Assert.That(shaker.isPlaying || accents.isPlaying, Is.False);
            Tick(1.8);
            Assert.That(shaker.isPlaying, Is.True);
            Assert.That(shaker.timeSamples, Is.EqualTo((int)(0.8 * shaker.clip.frequency % shaker.clip.samples)).Within(4096));
            Assert.That(accents.isPlaying, Is.False);
            // Restarting cannot carry the previous chain or loop into a new session.
            UseChart(120, new ChartNote(2, 1, 1, true), new ChartNote(2, 5, 1, true));
            Tick(0);
            Assert.That(shaker.isPlaying || accents.isPlaying, Is.False);
            session.Advance(6);
            Tick(6);
            Assert.That(shaker.isPlaying || accents.isPlaying, Is.False, "A missed head never starts special audio.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator MuteBeforeHeadAndDisposalPreserveSharedResources()
        {
            session = new RhythmSession(new[] { new ChartNote(2, 1, 1, true), new ChartNote(2, 2, 1, true) });
            session.Judged += result => player.PlayJudgement(session, result, 120, 0);
            session.Press(7, 2, 1);
            Tick(1, 0);
            session.Move(7, 2, 2);
            Assert.That(shaker.isPlaying || accents.isPlaying, Is.False);
            var clip = shaker.clip;
            var second = new HitSoundPlayer(root.transform);
            second.Dispose();
            yield return null;
            Assert.That(clip != null, Is.True);
            Assert.That(Resources.Load<AudioClip>("Rhythm/Minimal/streaming"), Is.SameAs(clip));
        }

        [UnityTest]
        public IEnumerator OrdinaryHoldsShareSustainBudgetAndFailuresStopOnlyTheirOwnLoop()
        {
            UseChart(120, new ChartNote(0, 1, 1), new ChartNote(4, 1, 2),
                new ChartNote(0, 4, 1), new ChartNote(4, 4, 2));
            session.Press(7, 0, 1);
            session.Press(8, 4, 1);
            Tick(1);
            var first = root.transform.Find("Hold sustain 1").GetComponent<AudioSource>();
            var second = root.transform.Find("Hold sustain 2").GetComponent<AudioSource>();
            Assert.That(first.isPlaying && second.isPlaying, Is.True);
            Assert.That(first.volume + second.volume, Is.EqualTo(Volume * .035f).Within(.001f));
            normal.Stop();
            session.Release(7, 1.3);
            Tick(1.3);
            Assert.That(first.isPlaying, Is.False, "Early release must stop only the released hold.");
            Assert.That(second.isPlaying, Is.True);
            Assert.That(second.volume, Is.EqualTo(Volume * .035f).Within(.001f));
            Assert.That(normal.isPlaying, Is.False, "An early release must not play the success cue.");
            session.Move(8, float.NaN, 1.4);
            session.Move(8, float.NaN, 1.4 + RhythmSession.HoldDriftGrace + .01);
            Tick(1.4 + RhythmSession.HoldDriftGrace + .01);
            Assert.That(second.isPlaying || normal.isPlaying, Is.False, "A broken hold must stop without a release cue.");
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(2));
            yield return null;
        }

        [UnityTest]
        public IEnumerator OrdinaryHoldPauseAndMuteResumePhaseWithoutReplayingTheHead()
        {
            UseChart(180, new ChartNote(0, 1, 1), new ChartNote(0, 5, 1));
            session.Press(7, 0, 1);
            Tick(1.2);
            var sustain = root.transform.Find("Hold sustain 1").GetComponent<AudioSource>();
            Assert.That(sustain.isPlaying, Is.True);
            Assert.That(sustain.pitch, Is.EqualTo(1));
            session.SuspendHolds();
            player.Stop();
            session.ResumeHolds(1.2);
            Tick(1.2);
            Assert.That(sustain.isPlaying || normal.isPlaying, Is.False);
            session.Press(8, 0, 1.3);
            Tick(1.3);
            Assert.That(sustain.isPlaying, Is.True);
            Assert.That(normal.isPlaying, Is.False, "Regrabbing must not replay press.");
            Tick(1.4, 0);
            Assert.That(sustain.isPlaying || normal.isPlaying, Is.False);
            Tick(1.8);
            Assert.That(sustain.isPlaying, Is.True);
            Assert.That(sustain.timeSamples,
                Is.EqualTo((int)(.8 * sustain.clip.frequency % sustain.clip.samples)).Within(4096));
            Assert.That(normal.isPlaying, Is.False);
            UseChart(120, new ChartNote(0, 1, 1), new ChartNote(0, 5, 1));
            Tick(0);
            Assert.That(sustain.isPlaying, Is.False, "Restart clears the old hold even when chain IDs match.");
            session.Advance(6);
            Tick(6);
            Assert.That(sustain.isPlaying || normal.isPlaying, Is.False, "A missed head never starts a sustain.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator FlickPreparationWrongDirectionAndMissAreSilentSuccessPlaysOnce()
        {
            UseChart(120, new ChartNote(0, 1, gesture: NoteGesture.FlickRight),
                new ChartNote(4, 2, gesture: NoteGesture.FlickLeft));
            session.Press(7, 0, .95);
            Assert.That(normal.isPlaying, Is.False, "A preparatory press is not a resolved flick.");
            Assert.That(session.Flick(7, -1, 1).Judgement, Is.EqualTo(Judgement.None));
            Assert.That(normal.isPlaying, Is.False);
            Assert.That(session.Flick(7, 1, 1).Judgement, Is.EqualTo(Judgement.Perfect));
            Assert.That(normal.isPlaying, Is.True);
            normal.Stop();
            Assert.That(session.Flick(7, 1, 1).Judgement, Is.EqualTo(Judgement.None));
            Assert.That(normal.isPlaying, Is.False, "The same resolved flick cannot replay its layers.");
            session.Advance(2 + RhythmSession.GoodWindow + .01);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
            Assert.That(normal.isPlaying || accents.isPlaying || shaker.isPlaying, Is.False);
            yield return null;
        }
    }
}
