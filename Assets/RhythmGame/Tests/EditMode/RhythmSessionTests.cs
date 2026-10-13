using System;
using NUnit.Framework;

namespace Gonggam.Rhythm.Tests
{
    public sealed class RhythmSessionTests
    {
        [TestCase(-0.150, Judgement.Good)]
        [TestCase(-0.090, Judgement.Great)]
        [TestCase(-0.045, Judgement.Perfect)]
        [TestCase(0, Judgement.Perfect)]
        [TestCase(0.045, Judgement.Perfect)]
        [TestCase(0.046, Judgement.Great)]
        [TestCase(0.090, Judgement.Great)]
        [TestCase(0.091, Judgement.Good)]
        [TestCase(0.150, Judgement.Good)]
        public void TimingWindowsAreSymmetricAndInclusive(double offset, Judgement expected)
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1) });
            Assert.That(game.TryHit(0, 1 + offset).Judgement, Is.EqualTo(expected));
        }

        [Test]
        public void EarlyAndWrongLanePressesDoNotConsumeNotes()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1) });
            Assert.That(game.TryHit(0, 0.849).Judgement, Is.EqualTo(Judgement.None));
            Assert.That(game.TryHit(1, 1).Judgement, Is.EqualTo(Judgement.None));
            Assert.That(game.JudgedNotes, Is.Zero);
            Assert.That(game.TryHit(0, 1).Judgement, Is.EqualTo(Judgement.Perfect));
        }

        [Test]
        public void ChordsAndRepeatedPressesResolveEachNoteOnlyOnce()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(4, 1) });
            game.TryHit(0, 1);
            game.TryHit(0, 1);
            Assert.That(game.JudgedNotes, Is.EqualTo(1));
            game.TryHit(4, 1);
            Assert.That(game.Score, Is.EqualTo(1000000));
            Assert.That(game.Combo, Is.EqualTo(2));
            Assert.That(game.Complete, Is.True);
        }

        [Test]
        public void MissBreaksComboAndCannotBeScoredAgain()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(0, 2), new ChartNote(0, 3) });
            game.TryHit(0, 1);
            game.Advance(2.151);
            game.Advance(2.5);
            Assert.That(game.Combo, Is.Zero);
            Assert.That(game.Count(Judgement.Miss), Is.EqualTo(1));
            game.TryHit(0, 3);
            Assert.That(game.MaxCombo, Is.EqualTo(1));
            Assert.That(game.Score, Is.EqualTo(666667));
            Assert.That(game.Accuracy, Is.EqualTo(200.0 / 3).Within(0.0001));
        }

        [Test]
        public void FrameStallExpiresEveryOverdueNote()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 3), new ChartNote(2, 1), new ChartNote(1, 2) });
            game.Advance(10);
            Assert.That(game.Count(Judgement.Miss), Is.EqualTo(3));
            Assert.That(game.Accuracy, Is.Zero);
            Assert.That(game.Complete, Is.True);
        }

        [Test]
        public void OnePressHitsOnlyEarliestNoteWithinWindow()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(0, 1.1f) });
            Assert.That(game.TryHit(0, 1.09).NoteIndex, Is.Zero);
            Assert.That(game.JudgedNotes, Is.EqualTo(1));
        }

        [Test]
        public void WeightedAccuracyAndScoreIncludeMisses()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(1, 2), new ChartNote(2, 3), new ChartNote(3, 4) });
            game.TryHit(0, 1);
            game.TryHit(1, 2.06);
            game.TryHit(2, 3.12);
            game.Advance(5);
            Assert.That(game.Score, Is.EqualTo(525000));
            Assert.That(game.Accuracy, Is.EqualTo(52.5));
            Assert.That(game.MaxCombo, Is.EqualTo(3));
        }

        [Test]
        public void InvalidChartsFailWithUsefulError()
        {
            Assert.Throws<ArgumentException>(() => new RhythmSession(Array.Empty<ChartNote>()));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(5, 1) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(0, -1) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(0, float.NaN) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(0, 1) }));
        }

        [Test]
        public void DemoChartCanBePerfectlyCompleted()
        {
            var game = new RhythmSession(DemoSong.CreateChart());
            for (int i = 0; i < game.TotalNotes; i++)
            {
                ChartNote note = game.GetNote(i);
                game.TryHit(note.lane, note.time);
            }
            Assert.That(game.TotalNotes, Is.EqualTo(78));
            Assert.That(game.Score, Is.EqualTo(1000000));
            Assert.That(game.Accuracy, Is.EqualTo(100));
            Assert.That(game.MaxCombo, Is.EqualTo(game.TotalNotes));
        }
    }
}
