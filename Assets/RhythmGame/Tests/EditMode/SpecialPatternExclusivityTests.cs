using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace Gonggam.Rhythm.Tests
{
    public sealed class SpecialPatternExclusivityTests
    {
        [Test]
        public void OnlyActualPlayTimesAreExcludedIncludingExactStartAndEnd()
        {
            var source = new List<ChartNote> {
                new ChartNote(0, 8.5f), new ChartNote(1, 9.999f), new ChartNote(3, 10),
                new ChartNote(2, 10, 1, true), new ChartNote(0, 11),
                new ChartNote(2, 12, 1, true), new ChartNote(3, 12, gesture: NoteGesture.FlickLeft),
                new ChartNote(4, 12.001f, gesture: NoteGesture.FlickRight), new ChartNote(0, 13.5f)
            };
            var prepared = SpecialPatternExclusivity.Prepare(source);
            Assert.That(source.Count, Is.EqualTo(9), "Do not modify the authored asset.");
            Assert.That(prepared, Is.EqualTo(new[] { source[0], source[1], source[3], source[5], source[7], source[8] }));
            Assert.That(SpecialPatternExclusivity.Prepare(prepared), Is.EqualTo(prepared));
        }

        [Test]
        public void RestoresCompleteHoldsWhoseActualPlayTimesAreOutsideTheSpecial()
        {
            var source = new[] {
                new ChartNote(0, 8, 2), new ChartNote(0, 9.999f, 2),
                new ChartNote(2, 10, 1, true), new ChartNote(2, 12, 1, true),
                new ChartNote(4, 12.001f, 3), new ChartNote(4, 14, 3)
            };
            Assert.That(SpecialPatternExclusivity.Prepare(source), Is.EqualTo(source),
                "Visual approach and judgement grace overlap must not remove a playable hold.");
        }

        [Test]
        public void RemovesEntireCrossingHoldEvenWhenBothEndpointsAreOutside()
        {
            var source = new[] {
                new ChartNote(0, 1, 2),
                new ChartNote(2, 10, 1, true), new ChartNote(2, 12, 1, true),
                new ChartNote(0, 20, 2),
                new ChartNote(4, 25, 3), new ChartNote(4, 26, 3)
            };
            var prepared = SpecialPatternExclusivity.Prepare(source);
            Assert.That(prepared.Count, Is.EqualTo(4));
            Assert.That(prepared.Exists(note => note.chainId == 2), Is.False);
            Assert.That(prepared.FindAll(note => note.chainId == 3).Count, Is.EqualTo(2));
        }

        [Test]
        public void EmptyAndOrdinaryChartsRemainPlayable()
        {
            Assert.That(SpecialPatternExclusivity.Prepare(new ChartNote[0]), Is.Empty);
            var source = new[] { new ChartNote(0, 2), new ChartNote(4, 4) };
            Assert.That(SpecialPatternExclusivity.Prepare(source), Is.EqualTo(source));
        }

        [TestCase("MarinoImSorryMom")]
        [TestCase("TakPppp")]
        [TestCase(null)]
        public void ActualPlayableChartsAreExclusiveAndCanReceiveFullScore(string folder)
        {
            var asset = folder == null ? null : AssetDatabase.LoadAssetAtPath<SongChart>(
                "Assets/RhythmGame/Songs/" + folder + "/Song.asset");
            var authored = asset == null ? DemoSong.CreateChart() : asset.notes;
            var prepared = SpecialPatternExclusivity.Prepare(authored);
            var session = new RhythmSession(prepared);
            var chains = new HashSet<int>();
            int specialCount = 0, ordinaryCount = 0;
            for (int i = 0; i < session.TotalNotes; i++)
            {
                var note = session.GetNote(i);
                if (!note.special) ordinaryCount++;
                if (note.chainId > 0) chains.Add(note.chainId);
                if (!note.special || session.PreviousInChain(i) >= 0) continue;
                specialCount++;
                int tail = i;
                while (session.NextInChain(tail) >= 0) tail = session.NextInChain(tail);
                double start = note.time;
                double end = session.GetNote(tail).time;
                for (int j = 0; j < session.TotalNotes; j++)
                {
                    var side = session.GetNote(j);
                    if (side.special) continue;
                    int sideTail = j;
                    while (session.NextInChain(sideTail) >= 0) sideTail = session.NextInChain(sideTail);
                    Assert.That(session.GetNote(sideTail).time < start ||
                        side.time > end, Is.True, "Side note/hold overlaps actual central play time.");
                }
            }
            Assert.That(specialCount, Is.GreaterThan(0));
            if (asset != null) Assert.That(ordinaryCount, Is.GreaterThan(0));
            int cursor = 0;
            for (double time = 0; time <= session.LastNoteTime + .02; time += 1.0 / 120)
            {
                while (cursor < session.TotalNotes && session.GetNote(cursor).time <= time)
                {
                    if (session.PreviousInChain(cursor) < 0) GestureNoteTests.PlayHead(session, cursor);
                    cursor++;
                }
                foreach (int id in chains)
                    if (!float.IsNaN(session.PointerTarget(id, time))) GestureNoteTests.MoveHeld(session, id, time);
                session.Advance(time);
            }
            Assert.That(session.Complete, Is.True);
            Assert.That(session.Score, Is.EqualTo(1000000));
            Assert.That(session.MaxCombo, Is.EqualTo(prepared.Count));
            Assert.That(session.Count(Judgement.Miss), Is.Zero);
        }

        [TestCase("MarinoImSorryMom", 422, 348, 91, 21)]
        [TestCase("TakPppp", 756, 611, 160, 38)]
        public void RegisteredSongsRestoreSideNotesWithoutChangingTheirAuthoredData(string folder,
            int authoredCount, int playableCount, int specialNodes, int flicks)
        {
            var song = AssetDatabase.LoadAssetAtPath<SongChart>("Assets/RhythmGame/Songs/" + folder + "/Song.asset");
            var snapshot = song.notes.ToArray();
            var prepared = SpecialPatternExclusivity.Prepare(song.notes);
            Assert.That(song.notes.Count, Is.EqualTo(authoredCount));
            Assert.That(song.notes, Is.EqualTo(snapshot));
            Assert.That(prepared.Count, Is.EqualTo(playableCount));
            Assert.That(prepared.FindAll(n => n.special).Count, Is.EqualTo(specialNodes));
            Assert.That(prepared.FindAll(n => n.IsFlick).Count, Is.EqualTo(flicks));
            Assert.That(prepared.FindAll(n => !n.special && n.chainId > 0),
                Is.EquivalentTo(song.notes.FindAll(n => !n.special && n.chainId > 0)),
                "Both registered songs must recover their full side holds.");
            foreach (var note in prepared) Assert.That(snapshot, Does.Contain(note));
        }
    }
}
