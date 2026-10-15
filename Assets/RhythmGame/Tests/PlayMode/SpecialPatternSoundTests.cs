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

        [Test]
        public void PercussionResourcesAreLoadedAndLoopBoundaryIsSilent()
        {
            foreach (string name in new[] { "SpecialStart", "SpecialShakerLoop", "SpecialComplete" })
            {
                var clip = Resources.Load<AudioClip>("Rhythm/" + name);
                Assert.That(clip, Is.Not.Null, name);
                Assert.That(clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded), name);
                Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad), name);
                var samples = new float[clip.samples * clip.channels];
                Assert.That(clip.GetData(samples, 0), Is.True);
                Assert.That(samples[0], Is.EqualTo(0).Within(0.001f), name);
                Assert.That(samples[samples.Length - 1], Is.EqualTo(0).Within(0.001f), name);
            }
            Assert.That(shaker.clip.length, Is.EqualTo(4).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator SuccessfulPatternHasDistinctStartProgressAndCompletion()
        {
            session.Press(7, 2, 1);
            Assert.That(accents.isPlaying, Is.True);
            Assert.That(normal.isPlaying, Is.False, "Special heads must not also play the old centre hi-hat.");
            Tick(1);
            Assert.That(shaker.isPlaying, Is.True);
            Assert.That(shaker.volume, Is.InRange(0.01f, 0.2f), "Progress stays quieter than the accents.");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(accents.isPlaying, Is.False);
            session.Move(7, 2, 2);
            Tick(2);
            Assert.That(accents.isPlaying, Is.False, "Intermediate checkpoints have no extra attacks.");
            session.Move(7, 2, 3);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.True, "A successful final node plays the completion crash.");
            Tick(3);
            Assert.That(shaker.isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator MissedTurnSilencesProgressAndRecoveryDoesNotReplayStart()
        {
            session.Press(7, 2, 1);
            Tick(1);
            yield return new WaitForSecondsRealtime(0.5f);
            session.Move(7, 2.49f, 1.5);
            Tick(1.5);
            Assert.That(shaker.isPlaying, Is.False, "Leaving the path fades the shaker out.");
            session.Move(7, 2.49f, 2.3);
            Tick(2.3);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
            Assert.That(accents.isPlaying, Is.False);
            session.Move(7, 2, 2.4);
            Tick(2.4);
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
            yield return new WaitForSecondsRealtime(0.5f);
            session.Release(7, 1.5);
            Tick(1.5);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.False);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(2));

            UseChart(120, new ChartNote(2, 1, 2, true), new ChartNote(2, 2, 2, true));
            session.Press(8, 2, 1);
            Tick(1);
            yield return new WaitForSecondsRealtime(0.5f);
            session.Move(8, 2.49f, 2.4);
            Tick(2.4);
            Assert.That(shaker.isPlaying, Is.False);
            Assert.That(accents.isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator PauseRequiresRegrabAndMuteResumesAtSongPhase()
        {
            UseChart(152, new ChartNote(2, 1, 1, true), new ChartNote(2, 5, 1, true));
            session.Press(7, 2, 1);
            Tick(1.2);
            Assert.That(shaker.pitch, Is.EqualTo(152f / 120).Within(0.001f));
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
            Assert.That(shaker.timeSamples, Is.EqualTo(0.8 * 152 / 120 * shaker.clip.frequency).Within(4096));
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
            Assert.That(Resources.Load<AudioClip>("Rhythm/SpecialShakerLoop"), Is.SameAs(clip));
        }
    }
}
