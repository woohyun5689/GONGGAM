using System;
using System.Collections.Generic;

namespace Gonggam.Rhythm
{
    [Serializable]
    public struct ChartNote
    {
        public int lane;
        public float time;
        // 0 is a tap. Notes sharing a positive ID form one continuous hold path.
        public int chainId;

        public ChartNote(int lane, float time, int chainId = 0)
        {
            this.lane = lane;
            this.time = time;
            this.chainId = chainId;
        }
    }

    public enum Judgement { None, Perfect, Great, Good, Miss }

    public readonly struct HitResult
    {
        public readonly int NoteIndex;
        public readonly Judgement Judgement;
        public readonly double Error;

        public HitResult(int noteIndex, Judgement judgement, double error)
        {
            NoteIndex = noteIndex;
            Judgement = judgement;
            Error = error;
        }
    }

    // Pure timing/scoring logic: independent of frame rate, rendering and input devices.
    public sealed class RhythmSession
    {
        public const int LaneCount = 5;
        public const double PerfectWindow = 0.045;
        public const double GreatWindow = 0.090;
        public const double GoodWindow = 0.150;
        public const float HoldLaneTolerance = 0.65f;
        public const double HoldDriftGrace = 0.120;
        public const double ResumeGrabWindow = 0.350;
        private const double Epsilon = 0.000001;
        private readonly ChartNote[] notes;
        private readonly bool[] resolved;
        private readonly int[] next, previous;
        private readonly Dictionary<int, Hold> holds = new Dictionary<int, Hold>();
        private bool suspended;
        private sealed class Hold
        {
            public int Node, Pointer;
            public float Position;
            public double SampleTime, OutsideSince = double.NaN, GrabUntil;
            public bool Active = true, NeedsGrab;
        }
        private readonly int[] counts = new int[5];
        private long weight;
        private int expiryCursor;

        public int TotalNotes => notes.Length;
        public int JudgedNotes { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int Score => (int)Math.Round(weight * 1000000.0 / (TotalNotes * 1000.0));
        public double Accuracy => JudgedNotes == 0 ? 100 : weight * 100.0 / (JudgedNotes * 1000.0);
        public bool Complete => JudgedNotes == TotalNotes;
        public float LastNoteTime => notes[notes.Length - 1].time;
        public event Action<HitResult> Judged;

        public RhythmSession(IReadOnlyList<ChartNote> chart)
        {
            if (chart == null || chart.Count == 0)
                throw new ArgumentException("A chart must contain at least one note.");
            notes = new ChartNote[chart.Count];
            for (int i = 0; i < chart.Count; i++)
            {
                ChartNote note = chart[i];
                if (note.lane < 0 || note.lane >= LaneCount || float.IsNaN(note.time) ||
                    float.IsInfinity(note.time) || note.time < 0 || note.chainId < 0)
                    throw new ArgumentException("Notes need lane 0–4 and a finite, non-negative time.");
                notes[i] = note;
            }
            Array.Sort(notes, (a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.lane.CompareTo(b.lane));
            for (int i = 1; i < notes.Length; i++)
                if (notes[i].lane == notes[i - 1].lane && notes[i].time == notes[i - 1].time)
                    throw new ArgumentException("Two notes cannot occupy the same lane at the same time.");
            resolved = new bool[notes.Length];
            next = new int[notes.Length];
            previous = new int[notes.Length];
            var last = new Dictionary<int, int>();
            for (int i = 0; i < notes.Length; i++)
            {
                next[i] = previous[i] = -1;
                int id = notes[i].chainId;
                if (id == 0) continue;
                if (last.TryGetValue(id, out int prior))
                {
                    if (notes[i].time <= notes[prior].time)
                        throw new ArgumentException("Connected notes must have increasing times.");
                    next[prior] = i;
                    previous[i] = prior;
                }
                last[id] = i;
            }
            foreach (int end in last.Values)
                if (previous[end] < 0) throw new ArgumentException("A hold path needs at least two notes with the same Chain Id.");
        }

        public ChartNote GetNote(int index) => notes[index];
        public bool IsResolved(int index) => resolved[index];
        public int Count(Judgement judgement) => counts[(int)judgement];
        public int NextInChain(int index) => next[index];
        public int PreviousInChain(int index) => previous[index];
        public bool IsChainActive(int index) => holds.TryGetValue(notes[index].chainId, out Hold hold) && hold.Active;
        public bool IsChainTracking(int index) => holds.TryGetValue(notes[index].chainId, out Hold hold) &&
            hold.Active && !hold.NeedsGrab && double.IsNaN(hold.OutsideSince);

        public float PointerTarget(int pointer, double songTime)
        {
            foreach (Hold hold in holds.Values)
                if (hold.Active && !hold.NeedsGrab && hold.Pointer == pointer) return Target(hold.Node, songTime);
            return float.NaN;
        }

        private float Target(int node, double time)
        {
            while (next[node] >= 0 && time > notes[next[node]].time) node = next[node];
            int end = next[node];
            if (end < 0) return notes[node].lane;
            double fraction = Math.Max(0, Math.Min(1, (time - notes[node].time) / (notes[end].time - notes[node].time)));
            return (float)(notes[node].lane + (notes[end].lane - notes[node].lane) * fraction);
        }

        public void Advance(double songTime)
        {
            if (suspended) return;
            foreach (Hold hold in holds.Values) Track(hold, hold.Position, songTime);
            while (expiryCursor < notes.Length && songTime - notes[expiryCursor].time > GoodWindow + Epsilon)
            {
                if (!resolved[expiryCursor])
                {
                    if (holds.TryGetValue(notes[expiryCursor].chainId, out Hold hold) && hold.Active) Break(hold, songTime);
                    else
                    {
                        Resolve(expiryCursor, Judgement.Miss, songTime - notes[expiryCursor].time);
                        for (int node = next[expiryCursor]; node >= 0; node = next[node])
                            if (!resolved[node]) Resolve(node, Judgement.Miss, songTime - notes[node].time);
                    }
                }
                expiryCursor++;
            }
        }

        public HitResult TryHit(int lane, double songTime) => Press(-100 - lane, lane, songTime);

        public HitResult Press(int pointer, float lanePosition, double songTime)
        {
            var none = new HitResult(-1, Judgement.None, 0);
            if (suspended || float.IsNaN(lanePosition) || lanePosition < -0.5f || lanePosition > 4.5f) return none;
            // A resume requires a fresh grab; paused or stale contacts cannot finish a hold.
            foreach (Hold hold in holds.Values)
            {
                if (!hold.Active) continue;
                if (!hold.NeedsGrab && hold.Pointer == pointer) return none;
                if (hold.NeedsGrab && songTime <= hold.GrabUntil && Math.Abs(lanePosition - Target(hold.Node, songTime)) <= HoldLaneTolerance)
                {
                    hold.NeedsGrab = false;
                    hold.Pointer = pointer;
                    hold.Position = lanePosition;
                    hold.SampleTime = songTime;
                    Track(hold, lanePosition, songTime);
                    return none;
                }
            }
            Advance(songTime);
            int lane = Math.Min(4, Math.Max(0, (int)Math.Floor(lanePosition + 0.5f)));
            // Always consume the earliest hittable note in this lane; a press resolves one note only.
            for (int i = expiryCursor; i < notes.Length; i++)
            {
                double error = songTime - notes[i].time;
                if (error < -GoodWindow - Epsilon) break;
                if (resolved[i] || notes[i].lane != lane || previous[i] >= 0) continue;
                double distance = Math.Abs(error);
                Judgement judgement = distance <= PerfectWindow + Epsilon ? Judgement.Perfect :
                    distance <= GreatWindow + Epsilon ? Judgement.Great : Judgement.Good;
                HitResult result = Resolve(i, judgement, error);
                if (next[i] >= 0)
                    holds[notes[i].chainId] = new Hold { Node = i, Pointer = pointer, Position = lanePosition, SampleTime = songTime };
                return result;
            }
            return new HitResult(-1, Judgement.None, 0);
        }

        public void Move(int pointer, float lanePosition, double songTime)
        {
            if (suspended) return;
            foreach (Hold hold in holds.Values)
                if (hold.Active && !hold.NeedsGrab && hold.Pointer == pointer) Track(hold, lanePosition, songTime);
        }

        public void Release(int pointer, double songTime)
        {
            if (suspended) return;
            foreach (Hold hold in holds.Values)
            {
                if (!hold.Active || hold.NeedsGrab || hold.Pointer != pointer) continue;
                Track(hold, hold.Position, songTime);
                if (hold.Active) Break(hold, songTime);
            }
        }

        public void SuspendHolds()
        {
            suspended = true;
            foreach (Hold hold in holds.Values)
                if (hold.Active) hold.NeedsGrab = true;
        }

        public void ResumeHolds(double songTime)
        {
            suspended = false;
            foreach (Hold hold in holds.Values)
            {
                hold.SampleTime = songTime;
                hold.GrabUntil = songTime + ResumeGrabWindow;
                hold.OutsideSince = double.NaN;
            }
        }

        private void Track(Hold hold, float position, double time)
        {
            if (!hold.Active || time < hold.SampleTime) return;
            if (hold.NeedsGrab)
            {
                if (time > hold.GrabUntil) Break(hold, time);
                return;
            }
            double start = hold.SampleTime;
            float from = hold.Position;
            // Interpolate between input samples, including every checkpoint, so a low frame
            // rate neither skips a turn nor awards an entire path from its final position.
            int steps = Math.Max(1, (int)Math.Ceiling((time - start) * 120));
            for (int step = 1; step <= steps && hold.Active; step++)
            {
                double sample = start + (time - start) * step / steps;
                if (next[hold.Node] >= 0 && notes[next[hold.Node]].time > hold.SampleTime && notes[next[hold.Node]].time < sample)
                    Sample(hold, Interpolate(from, position, (notes[next[hold.Node]].time - start) / Math.Max(Epsilon, time - start)), notes[next[hold.Node]].time);
                if (hold.Active) Sample(hold, Interpolate(from, position, (double)step / steps), sample);
            }
            hold.SampleTime = time;
            hold.Position = position;
        }

        private static float Interpolate(float from, float to, double fraction) =>
            float.IsNaN(to) || (float.IsNaN(from) && fraction < 1) ? float.NaN :
                float.IsNaN(from) ? to : (float)(from + (to - from) * fraction);

        private void Sample(Hold hold, float position, double time)
        {
            bool onPath = !float.IsNaN(position) && !float.IsInfinity(position) && Math.Abs(position - Target(hold.Node, time)) <= HoldLaneTolerance;
            if (!onPath)
            {
                if (double.IsNaN(hold.OutsideSince)) hold.OutsideSince = time;
                if (time - hold.OutsideSince > HoldDriftGrace + Epsilon) Break(hold, time);
                return;
            }
            hold.OutsideSince = double.NaN;
            int end = next[hold.Node];
            if (end >= 0 && time + Epsilon >= notes[end].time)
            {
                if (time - notes[end].time > GoodWindow + Epsilon) { Break(hold, time); return; }
                Resolve(end, Judgement.Perfect, 0);
                hold.Node = end;
                if (next[end] < 0) hold.Active = false;
            }
        }

        private void Break(Hold hold, double time)
        {
            hold.Active = false;
            for (int node = next[hold.Node]; node >= 0; node = next[node])
                if (!resolved[node]) Resolve(node, Judgement.Miss, time - notes[node].time);
        }

        private HitResult Resolve(int index, Judgement judgement, double error)
        {
            resolved[index] = true;
            JudgedNotes++;
            counts[(int)judgement]++;
            if (judgement == Judgement.Miss) Combo = 0;
            else
            {
                Combo++;
                MaxCombo = Math.Max(MaxCombo, Combo);
                weight += judgement == Judgement.Perfect ? 1000 : judgement == Judgement.Great ? 700 : 400;
            }
            var result = new HitResult(index, judgement, error);
            Judged?.Invoke(result);
            return result;
        }
    }
}
