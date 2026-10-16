using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace Gonggam.Rhythm.Tests
{
    public sealed class RegisteredChartTests
    {
        [TestCase("MarinoImSorryMom", "normal-v14-special-phrases")]
        [TestCase("TakPppp", "normal-v15-special-phrases")]
        public void ScoreAuthoredChartIsPlayableAndCanBePerfectlyCompleted(string folder, string revision)
        {
            var chart = AssetDatabase.LoadAssetAtPath<SongChart>(
                "Assets/RhythmGame/Songs/" + folder + "/Song.asset");
            Assert.That(chart, Is.Not.Null);
            Assert.That(chart.music, Is.Not.Null);
            Assert.That(chart.backgroundVideo, Is.Not.Null);
            Assert.That(chart.notes.Count, Is.GreaterThan(100));
            Assert.That(chart.songId, Does.Contain(revision));
            var session = new RhythmSession(chart.notes);
            var lanes = new HashSet<int>();
            var chainIds = new HashSet<int>();
            int specials = 0;
            var lastInLane = new double[] { -10, -10, -10, -10, -10 };
            float previousTime = -1;
            int simultaneous = 0;
            for (int i = 0; i < session.TotalNotes; i++)
            {
                ChartNote note = session.GetNote(i);
                // Check serialization order too: the asset is readable without runtime sorting.
                Assert.That(note.time, Is.EqualTo(chart.notes[i].time));
                Assert.That(note.lane, Is.EqualTo(chart.notes[i].lane));
                Assert.That(note.time, Is.InRange(1.5f, chart.music.length - 0.5f));
                Assert.That(note.time - lastInLane[note.lane], Is.GreaterThanOrEqualTo(note.special ? 0.18 : 0.299));
                simultaneous = note.time == previousTime ? simultaneous + 1 : 1;
                Assert.That(simultaneous, Is.LessThanOrEqualTo(2));
                lastInLane[note.lane] = previousTime = note.time;
                lanes.Add(note.lane);
                if (note.chainId > 0) chainIds.Add(note.chainId);
                if (note.special && session.PreviousInChain(i) < 0) specials++;
                Assert.That(note.lane != 2 || note.special, Is.True, "Centre contains only special patterns.");
                int next = session.NextInChain(i);
                if (next >= 0)
                {
                    ChartNote end = session.GetNote(next);
                    Assert.That(end.time - note.time, Is.InRange(note.special ? 0.18f : System.Math.Max(0.35f, 0.9f * 60 / chart.bpm) - 0.0001f, 3.2f));
                    Assert.That(System.Math.Abs(end.lane - note.lane), Is.LessThanOrEqualTo(1), "No rapid lane zigzags.");
                    for (int other = i + 1; other < session.TotalNotes && session.GetNote(other).time <= end.time; other++)
                    {
                        ChartNote tap = session.GetNote(other);
                        if (tap.chainId == note.chainId) continue;
                        float target = note.Position + (end.Position - note.Position) * (tap.time - note.time) / (end.time - note.time);
                        if (note.special)
                        {
                            Assert.That(tap.lane, Is.Not.EqualTo(2));
                            continue;
                        }
                        Assert.That(System.Math.Abs(tap.lane - target), Is.GreaterThanOrEqualTo(1.649), "Other-hand accents must stay away from the hold.");
                    }
                }
            }
            // Drive the whole chart through actual hold sampling, including all turns.
            int cursor = 0, paths = 0;
            for (double time = 0; time <= session.LastNoteTime + 0.02; time += 1.0 / 120)
            {
                while (cursor < session.TotalNotes && session.GetNote(cursor).time <= time)
                {
                    ChartNote note = session.GetNote(cursor);
                    if (session.PreviousInChain(cursor) < 0)
                    {
                        GestureNoteTests.PlayHead(session, cursor);
                        if (note.chainId > 0) paths++;
                    }
                    cursor++;
                }
                foreach (int id in chainIds)
                {
                    float target = session.PointerTarget(id, time);
                    if (!float.IsNaN(target)) GestureNoteTests.MoveHeld(session, id, time);
                }
                session.Advance(time);
            }
            // Path density follows the source phrases; do not require invented holds.
            Assert.That(paths, Is.GreaterThan(0));
            Assert.That(specials, Is.GreaterThan(0));
            Assert.That(lanes.Count, Is.EqualTo(5));
            Assert.That(session.LastNoteTime, Is.GreaterThan(chart.music.length * 0.9));
            Assert.That(session.Complete, Is.True);
            Assert.That(session.Score, Is.EqualTo(1000000));
            Assert.That(session.MaxCombo, Is.EqualTo(chart.notes.Count));
            var unattended = new RhythmSession(chart.notes);
            unattended.Advance(chart.music.length + 1);
            Assert.That(unattended.Complete, Is.True);
            Assert.That(unattended.Count(Judgement.Miss), Is.EqualTo(chart.notes.Count));
        }
    }
}
