using System;
using System.Collections.Generic;

namespace Gonggam.Rhythm
{
    // Prepare the playable chart before creating either visuals or the scoring session.
    public static class SpecialPatternExclusivity
    {
        public const string ScoreKeySuffix = ".centre-active-v2";

        private sealed class Span
        {
            public double Start, End;
            public bool Special;
        }

        public static List<ChartNote> Prepare(IReadOnlyList<ChartNote> source)
        {
            if (source == null) throw new ArgumentException("A chart must not be null.");
            var result = new List<ChartNote>(source.Count);
            if (source.Count == 0) return result;
            // Validate before filtering so a malformed chain cannot be silently discarded.
            var original = new RhythmSession(source);
            var chains = new Dictionary<int, Span>();
            var specials = new List<Span>();
            for (int i = 0; i < original.TotalNotes; i++)
            {
                ChartNote note = original.GetNote(i);
                if (note.chainId == 0) continue;
                if (!chains.TryGetValue(note.chainId, out Span span))
                {
                    span = new Span { Start = note.time, End = note.time, Special = note.special };
                    chains.Add(note.chainId, span);
                    if (note.special) specials.Add(span);
                }
                span.End = note.time;
            }
            var blockedChains = new HashSet<int>();
            foreach (var chain in chains)
                if (!chain.Value.Special && OverlapsSpecial(chain.Value.Start, chain.Value.End, specials))
                    blockedChains.Add(chain.Key);

            for (int i = 0; i < original.TotalNotes; i++)
            {
                ChartNote note = original.GetNote(i);
                bool blocked = note.chainId > 0 ? blockedChains.Contains(note.chainId)
                    : OverlapsSpecial(note.time, note.time, specials);
                if (note.special || !blocked) result.Add(note);
            }
            return result;
        }

        private static bool OverlapsSpecial(double start, double end, List<Span> specials)
        {
            // Compare authored play times only: preview travel and optional timing/recovery
            // windows must not remove side notes. A hold occupies its whole head-to-tail span.
            foreach (Span special in specials)
                if (end >= special.Start && start <= special.End)
                    return true;
            return false;
        }
    }
}
