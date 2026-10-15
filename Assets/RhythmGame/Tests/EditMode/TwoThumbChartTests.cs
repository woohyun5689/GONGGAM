using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace Gonggam.Rhythm.Tests
{
    public sealed class TwoThumbChartTests
    {
        private const double HandGap = .18, LaneGap = .3, Epsilon = .0001;

        private static List<ChartNote> Chart(string folder) => folder == null ? DemoSong.CreateChart() :
            AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/" + folder + "/Song.asset").notes;

        [TestCase("MarinoImSorryMom")]
        [TestCase("TakPppp")]
        [TestCase(null)]
        public void SideActionsNeverRequireTheSameThumbTwice(string folder)
        {
            // Validate authored data too, so hidden centre-overlap notes cannot
            // reintroduce a same-hand chord if the centre arrangement changes.
            var session = new RhythmSession(Chart(folder));
            for (int i = 0; i < session.TotalNotes; i++)
            {
                var a = session.GetNote(i);
                if (a.special) continue;
                Assert.That(a.lane, Is.Not.EqualTo(2));
                for (int j = i + 1; j < session.TotalNotes; j++)
                {
                    var b = session.GetNote(j);
                    if (b.special || (a.chainId > 0 && a.chainId == b.chainId)) continue;
                    if ((a.lane < 2) != (b.lane < 2)) continue;
                    Assert.That(b.time - a.time, Is.GreaterThanOrEqualTo((a.lane == b.lane ? LaneGap : HandGap) - Epsilon),
                        $"{folder}: lanes {a.lane}/{b.lane} at {a.time}/{b.time} require one thumb twice.");
                }
                if (session.PreviousInChain(i) >= 0) continue;
                int tail = i;
                while (session.NextInChain(tail) >= 0)
                {
                    tail = session.NextInChain(tail);
                    Assert.That(session.GetNote(tail).lane < 2, Is.EqualTo(a.lane < 2));
                }
                for (int j = i + 1; j < session.TotalNotes; j++)
                {
                    var b = session.GetNote(j);
                    if (b.special || (a.chainId > 0 && a.chainId == b.chainId) || (a.lane < 2) != (b.lane < 2)) continue;
                    Assert.That(b.time - session.GetNote(tail).time, Is.GreaterThanOrEqualTo(HandGap - Epsilon),
                        $"{folder}: thumb is occupied by hold {a.chainId} until {session.GetNote(tail).time}.");
                }
            }
        }

        [TestCase("MarinoImSorryMom")]
        [TestCase("TakPppp")]
        [TestCase(null)]
        public void FullPlayableChartScoresPerfectlyUsingOnlyTwoPointers(string folder)
        {
            var session = new RhythmSession(SpecialPatternExclusivity.Prepare(Chart(folder)));
            int[] holding = { -1, -1 };
            double[] ready = { -1, -1 };
            double sampled = 0;

            void SampleUntil(double end)
            {
                while (sampled < end)
                {
                    sampled = Math.Min(end, sampled + 1.0 / 120);
                    for (int pointer = 0; pointer < 2; pointer++)
                    {
                        if (holding[pointer] < 0) continue;
                        float target = session.PointerTarget(pointer, sampled);
                        if (!float.IsNaN(target)) session.Move(pointer, target, sampled);
                        if (!session.IsChainActive(holding[pointer]))
                        {
                            session.Release(pointer, sampled);
                            holding[pointer] = -1;
                        }
                    }
                    session.Advance(sampled);
                }
            }

            for (int i = 0; i < session.TotalNotes; i++)
            {
                var note = session.GetNote(i);
                SampleUntil(note.time);
                if (session.PreviousInChain(i) >= 0) continue;
                int tail = i;
                while (session.NextInChain(tail) >= 0) tail = session.NextInChain(tail);
                int pointer = note.lane < 2 ? 0 : 1;
                if (note.special)
                {
                    pointer = -1;
                    for (int thumb = 0; thumb < 2; thumb++)
                    {
                        if (holding[thumb] >= 0 || ready[thumb] > note.time + Epsilon) continue;
                        bool canReturn = true;
                        for (int j = tail + 1; j < session.TotalNotes &&
                             session.GetNote(j).time < session.GetNote(tail).time + HandGap - Epsilon; j++)
                        {
                            var next = session.GetNote(j);
                            if (!next.special && (next.lane < 2 ? 0 : 1) == thumb) canReturn = false;
                        }
                        if (canReturn) { pointer = thumb; break; }
                    }
                    Assert.That(pointer, Is.GreaterThanOrEqualTo(0), $"No thumb can enter and leave the centre at {note.time}.");
                }
                Assert.That(holding[pointer], Is.EqualTo(-1), $"A third finger is needed at {note.time}.");
                Assert.That(ready[pointer], Is.LessThanOrEqualTo(note.time + Epsilon),
                    $"A thumb has insufficient recovery time at {note.time}.");
                if (note.IsFlick)
                {
                    session.Press(pointer, note.lane, note.time - .06);
                    session.Move(pointer, note.lane + (note.gesture == NoteGesture.FlickLeft ? -.22f : .22f), note.time);
                }
                else session.Press(pointer, note.Position, note.time);
                ready[pointer] = session.GetNote(tail).time + HandGap;
                if (tail != i) holding[pointer] = i;
                else session.Release(pointer, note.time);
            }
            SampleUntil(session.LastNoteTime + .2);
            Assert.That(session.Complete, Is.True);
            Assert.That(session.Score, Is.EqualTo(1000000));
            Assert.That(session.Count(Judgement.Miss), Is.Zero);
        }
    }
}
