using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gonggam.Rhythm.Tests
{
    // Existing gameplay fixtures exercise returning-player flows. Preserve the user's
    // preference while keeping their entry point independent of first-run onboarding.
    [SetUpFixture]
    public sealed class ReturningPlayerTestPreferences
    {
        internal const string Seen = "Gonggam.Onboarding.Pads.v1.Seen";
        private bool hadSeen;
        private int seen;
        [OneTimeSetUp]
        public void Save()
        {
            hadSeen = PlayerPrefs.HasKey(Seen);
            seen = PlayerPrefs.GetInt(Seen);
            PlayerPrefs.SetInt(Seen, 1);
        }
        [OneTimeTearDown]
        public void Restore()
        {
            if (hadSeen) PlayerPrefs.SetInt(Seen, seen);
            else PlayerPrefs.DeleteKey(Seen);
            PlayerPrefs.Save();
        }
    }

    public sealed class OnboardingPlayTests
    {
        private const string Completed = "Gonggam.Onboarding.Pads.v1.Completed";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private RhythmGameController game;
        private bool hadSeen, hadCompleted;
        private int seen, completed;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            hadSeen = PlayerPrefs.HasKey(ReturningPlayerTestPreferences.Seen);
            seen = PlayerPrefs.GetInt(ReturningPlayerTestPreferences.Seen);
            hadCompleted = PlayerPrefs.HasKey(Completed);
            completed = PlayerPrefs.GetInt(Completed);
            PlayerPrefs.DeleteKey(ReturningPlayerTestPreferences.Seen);
            PlayerPrefs.DeleteKey(Completed);
            root = new GameObject("First play onboarding");
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, 0f);
            game.ReturnToSelection();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            if (hadSeen) PlayerPrefs.SetInt(ReturningPlayerTestPreferences.Seen, seen);
            else PlayerPrefs.DeleteKey(ReturningPlayerTestPreferences.Seen);
            if (hadCompleted) PlayerPrefs.SetInt(Completed, completed);
            else PlayerPrefs.DeleteKey(Completed);
            PlayerPrefs.Save();
            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstPlayUsesSilentPracticeAndSkipRestoresSelectedChart()
        {
            game.StartSong();
            Assert.That(game.IsTutorial, Is.True);
            Assert.That(game.Session.TotalNotes, Is.EqualTo(1));
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            Assert.That(PlayerPrefs.GetInt(Completed), Is.Zero);
            game.SkipTutorial();
            yield return null;
            Assert.That(game.IsTutorial, Is.False);
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.Session.TotalNotes, Is.GreaterThan(1));
            Assert.That(PlayerPrefs.GetInt(ReturningPlayerTestPreferences.Seen), Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetInt(Completed), Is.Zero, "Skipping must not claim all lessons were passed.");
        }

        [UnityTest]
        public IEnumerator ReplayPauseRestartsCurrentStepAndExitDoesNotSaveAScore()
        {
            string bestKey = (string)typeof(RhythmGameController).GetField("bestKey", Private).GetValue(game);
            bool hadBest = PlayerPrefs.HasKey(bestKey);
            int best = PlayerPrefs.GetInt(bestKey);
            game.ReplayTutorial();
            var first = game.Session;
            game.PauseSong();
            game.ResumeSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Paused));
            Assert.That(game.Session, Is.SameAs(first), "Practice remains frozen during the resume countdown.");
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (game.State == PlayState.Paused && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.IsTutorial, Is.True);
            Assert.That(game.Session, Is.Not.SameAs(first));
            Assert.That(game.Session.TotalNotes, Is.EqualTo(1));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
            game.SkipTutorial();
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(game.IsTutorial, Is.False);
            Assert.That(PlayerPrefs.HasKey(bestKey), Is.EqualTo(hadBest));
            Assert.That(PlayerPrefs.GetInt(bestKey), Is.EqualTo(best));
        }
    }
}
