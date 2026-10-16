using UnityEngine;

namespace Gonggam.Rhythm
{
    // Pre-rendered variants already contain their pitch and ascending step gains.
    internal sealed class NoteSoundPalette
    {
        internal readonly AudioClip Original, Blue, Red, Scratch;
        private readonly AudioClip[] blueSteps = new AudioClip[4];
        private readonly AudioClip[] redSteps = new AudioClip[4];

        internal NoteSoundPalette()
        {
            Original = Load("note-hit-original");
            Blue = Load("note-hit-blue");
            Red = Load("note-hit-red");
            Scratch = Load("long-note-original");
            for (int i = 0; i < 4; i++)
            {
                blueSteps[i] = Load("long-note-blue-step-" + (i + 1));
                redSteps[i] = Load("long-note-red-step-" + (i + 1));
            }
        }

        private static AudioClip Load(string name)
        {
            var clip = Resources.Load<AudioClip>("Rhythm/PromptBeat/" + name);
            if (clip == null) Debug.LogWarning("Note sound is missing: " + name);
            return clip;
        }

        // The left green/blue lanes use the brighter blue variant; the right
        // pink/orange lanes use the lower red variant. The centre stays neutral.
        internal AudioClip Tap(int lane) => lane < 2 ? Blue : lane > 2 ? Red : Original;

        internal AudioClip Step(RhythmSession session, int index)
        {
            ChartNote note = session.GetNote(index);
            int previous = session.PreviousInChain(index);
            float side = note.special ? note.offset : note.lane - 2;
            // A path returning to the centre keeps the timbre of the side it left.
            if (note.special && Mathf.Abs(side) < 0.001f && previous >= 0)
                side = session.GetNote(previous).offset;
            AudioClip[] steps = side > 0 ? redSteps : blueSteps;
            if (session.NextInChain(index) < 0) return steps[3];

            int ordinal = 0, total = 1;
            for (int node = previous; node >= 0; node = session.PreviousInChain(node)) ordinal++;
            total += ordinal;
            for (int node = session.NextInChain(index); node >= 0; node = session.NextInChain(node)) total++;
            // Spread intermediate checkpoints over steps 1–3, reserving step 4
            // for a successful tail. Misses cannot advance audio independently.
            int stage = Mathf.Clamp((ordinal - 1) * 3 / Mathf.Max(1, total - 2), 0, 2);
            return steps[stage];
        }
    }
}
