using System;
using NUnit.Framework;

namespace Gonggam.Rhythm.Tests
{
    public sealed class RhythmSessionTests
    {
        [TestCase(-0.220, Judgement.Good)]
        [TestCase(-0.131, Judgement.Good)]
        [TestCase(-0.130, Judgement.Great)]
        [TestCase(-0.071, Judgement.Great)]
        [TestCase(-0.070, Judgement.Perfect)]
        [TestCase(0, Judgement.Perfect)]
        [TestCase(0.070, Judgement.Perfect)]
        [TestCase(0.071, Judgement.Great)]
        [TestCase(0.130, Judgement.Great)]
        [TestCase(0.131, Judgement.Good)]
        [TestCase(0.220, Judgement.Good)]
        public void TimingWindowsAreSymmetricAndInclusive(double offset, Judgement expected)
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1) });
            Assert.That(game.TryHit(0, 1 + offset).Judgement, Is.EqualTo(expected));
        }

        [Test]
        public void EarlyAndWrongLanePressesDoNotConsumeNotes()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1) });
            Assert.That(game.TryHit(0, 0.779).Judgement, Is.EqualTo(Judgement.None));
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
            game.Advance(2.221);
            Assert.That(game.Count(Judgement.Miss), Is.EqualTo(1));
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

        [TestCase(false, false)] [TestCase(false, true)]
        [TestCase(true, false)] [TestCase(true, true)]
        public void MissAndHoldCompletionKeepTheSameComboAcrossFrameBatches(bool splitFrame, bool moveFirst)
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1, 1),
                new ChartNote(4, 1.5f), new ChartNote(0, 2, 1) });
            int notifications = 0, displayedCombo = -1, displayedMaximum = -1;
            game.Judged += result => {
                notifications++;
                displayedCombo = game.Combo;
                displayedMaximum = game.MaxCombo;
            };
            game.Press(7, 0, 1);
            if (splitFrame) game.Advance(1.5 + RhythmSession.GoodWindow + .01);
            if (moveFirst) game.Move(7, 0, 2);
            game.Advance(2);
            Assert.That(game.Combo, Is.EqualTo(1));
            Assert.That(game.MaxCombo, Is.EqualTo(1));
            Assert.That(displayedCombo, Is.EqualTo(game.Combo));
            Assert.That(displayedMaximum, Is.EqualTo(game.MaxCombo));
            Assert.That(game.Score, Is.EqualTo(666667));
            Assert.That(notifications, Is.EqualTo(3), "Reordering combo history must not replay hit sounds or feedback.");
        }

        [TestCase(false)] [TestCase(true)]
        public void IndependentHoldSamplesUseTheirEventTimesForCombo(bool laterCheckpointFirst)
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(0, 3, 1),
                new ChartNote(4, 1, 2), new ChartNote(4, 4, 2) });
            game.Press(7, 0, 1);
            game.Press(8, 4, 1);
            if (laterCheckpointFirst) game.Move(7, 0, 3);
            game.Release(8, 2);
            if (!laterCheckpointFirst) game.Move(7, 0, 3);
            Assert.That(game.Combo, Is.EqualTo(1));
            Assert.That(game.MaxCombo, Is.EqualTo(2));
            Assert.That(game.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void UnstartedChainMissesUseTheHeadDeadlineForCombo()
        {
            var game = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(0, 2, 1),
                new ChartNote(4, 1.5f, 2), new ChartNote(4, 4, 2) });
            game.Press(7, 0, 1);
            game.Advance(2);
            Assert.That(game.Combo, Is.EqualTo(1));
            Assert.That(game.MaxCombo, Is.EqualTo(1));
            Assert.That(game.Count(Judgement.Miss), Is.EqualTo(2));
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
            game.TryHit(1, 2.10);
            game.TryHit(2, 3.18);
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
            var ids = new System.Collections.Generic.HashSet<int>();
            foreach (ChartNote note in DemoSong.CreateChart()) if (note.chainId > 0) ids.Add(note.chainId);
            int cursor = 0;
            for (double time = 0; time < DemoSong.Duration; time += 1.0 / 120)
            {
                while (cursor < game.TotalNotes && game.GetNote(cursor).time <= time)
                {
                    ChartNote note = game.GetNote(cursor);
                    if (game.PreviousInChain(cursor) < 0)
                        GestureNoteTests.PlayHead(game, cursor);
                    cursor++;
                }
                foreach (int id in ids) GestureNoteTests.MoveHeld(game, id, time);
                game.Advance(time);
            }
            Assert.That(game.TotalNotes, Is.EqualTo(DemoSong.CreateChart().Count));
            Assert.That(game.Score, Is.EqualTo(1000000));
            Assert.That(game.Accuracy, Is.EqualTo(100));
            Assert.That(game.MaxCombo, Is.EqualTo(game.TotalNotes));
        }
    }
}
