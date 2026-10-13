using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace Gonggam.Rhythm.Tests
{
    public sealed class RegisteredChartTests
    {
        [TestCase("MarinoImSorryMom")]
        [TestCase("TakPppp")]
        public void FullSongDraftIsPlayableAndCanBePerfectlyCompleted(string folder)
        {
            var chart = AssetDatabase.LoadAssetAtPath<SongChart>(
                "Assets/RhythmGame/Songs/" + folder + "/Song.asset");
            Assert.That(chart, Is.Not.Null);
            Assert.That(chart.music, Is.Not.Null);
            Assert.That(chart.backgroundVideo, Is.Not.Null);
            Assert.That(chart.notes.Count, Is.GreaterThan(100));
            Assert.That(chart.songId, Does.Contain("normal-v3"));
            var session = new RhythmSession(chart.notes);
            var lanes = new HashSet<int>();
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
                Assert.That(note.time - lastInLane[note.lane], Is.GreaterThanOrEqualTo(0.299));
                simultaneous = note.time == previousTime ? simultaneous + 1 : 1;
                Assert.That(simultaneous, Is.LessThanOrEqualTo(2));
                lastInLane[note.lane] = previousTime = note.time;
                lanes.Add(note.lane);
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
                        session.Press(note.chainId > 0 ? note.chainId : -1, note.lane, note.time);
                        if (note.chainId > 0) paths++;
                    }
                    cursor++;
                }
                for (int id = 1; id <= paths; id++)
                {
                    float target = session.PointerTarget(id, time);
                    if (!float.IsNaN(target)) session.Move(id, target, time);
                }
                session.Advance(time);
            }
            Assert.That(paths, Is.GreaterThan(0));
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
