using System;
using System.Collections.Generic;

namespace Gonggam.Rhythm
{
    // Keep serialized flick values stable; value 1 is retired.
    public enum NoteGesture { Trace = 0, FlickLeft = 2, FlickRight = 3 }

    [Serializable]
    public struct ChartNote
    {
        public int lane;
        public float time;
        // 0 is a single tap/flick. Notes sharing a positive ID form one continuous hold path.
        public int chainId;
        // Special paths move continuously within the wide centre lane, never into the tap lanes.
        public bool special;
        public float offset;
        public NoteGesture gesture;
        public bool IsFlick => gesture == NoteGesture.FlickLeft || gesture == NoteGesture.FlickRight;
        public float Position => lane + (special ? offset : 0);

        public ChartNote(int lane, float time, int chainId = 0, bool special = false, float offset = 0, NoteGesture gesture = NoteGesture.Trace)
        {
            this.lane = lane;
            this.time = time;
            this.chainId = chainId;
            this.special = special;
            this.offset = offset;
            this.gesture = gesture;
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
        // Inclusive early/late windows shared by taps and flick completion.
        public const double PerfectWindow = 0.070;
        public const double GreatWindow = 0.130;
        public const double GoodWindow = 0.220;
        public const float HoldLaneTolerance = 0.80f;
        public const float SpecialTolerance = 0.28f;
        public const double SpecialRecoveryWindow = 0.360;
        public const string SpecialScoreKeySuffix = ".centre-easy-v1";
        public const double HoldDriftGrace = 0.180;
        public const double ResumeGrabWindow = 0.350;
        public const float FlickTravel = 0.18f;
        public const double FlickWindow = 0.16;
        private const double Epsilon = 0.000001;
        private readonly ChartNote[] notes;
        private readonly bool[] resolved;
        private readonly int[] next, previous;
        private readonly Dictionary<int, Hold> holds = new Dictionary<int, Hold>();
        private readonly Dictionary<int, Contact> contacts = new Dictionary<int, Contact>();
        private readonly struct FlickSample
        {
            public readonly float Position;
            public readonly double Time;
            public FlickSample(float position, double time) { Position = position; Time = time; }
        }
        private sealed class Contact
        {
            public float Position, Anchor;
            public double Time, AnchorTime;
            public int Direction;
            public int Lane;
            public readonly Queue<FlickSample> Samples = new Queue<FlickSample>();
        }
        private bool suspended;
        private sealed class Hold
        {
            public int Node, Pointer;
            public float Position;
            public double SampleTime, OutsideSince = double.NaN, GrabUntil;
            public bool Active = true, NeedsGrab;
        }
        private readonly int[] counts = new int[5];
        private struct ComboEvent
        {
            public int NoteIndex, Combo, MaxCombo;
            public double Time;
            public bool Miss;
        }
        private readonly List<ComboEvent> comboEvents = new List<ComboEvent>();
        private long weight;
        private int expiryCursor;

        public int TotalNotes => notes.Length;
        public bool HasSpecialNotes { get; private set; }
        public bool HasGestureNotes { get; private set; }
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
                HasSpecialNotes |= note.special;
                HasGestureNotes |= note.gesture != NoteGesture.Trace;
                if (!Enum.IsDefined(typeof(NoteGesture), note.gesture) ||
                    (note.gesture != NoteGesture.Trace && (note.special || note.lane == 2)) ||
                    (note.IsFlick && note.chainId != 0))
                    throw new ArgumentException("Use a supported note gesture. Flicks must be single notes in the four side lanes.");
                if (note.special && (note.lane != 2 || note.chainId <= 0 ||
                    float.IsNaN(note.offset) || float.IsInfinity(note.offset) || Math.Abs(note.offset) > 0.34f))
                    throw new ArgumentException("Special nodes need lane 2, a chain and an offset within -0.34 to 0.34.");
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
                    if (notes[i].special != notes[prior].special || notes[i].gesture != notes[prior].gesture)
                        throw new ArgumentException("A chain cannot mix special and ordinary nodes.");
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

        public bool PointerIsSpecial(int pointer)
        {
            foreach (Hold hold in holds.Values)
                if (hold.Active && hold.Pointer == pointer) return notes[hold.Node].special;
            return false;
        }

        public bool PointerNeedsGrab(int pointer)
        {
            foreach (Hold hold in holds.Values)
                if (hold.Active && hold.Pointer == pointer && hold.NeedsGrab) return true;
            return false;
        }

        public bool CanBeginSideGesture(int lane, double songTime)
        {
            if (suspended || lane == 2 || lane < 0 || lane >= LaneCount) return false;
            for (int i = expiryCursor; i < notes.Length && notes[i].time <= songTime + GoodWindow + Epsilon; i++)
                if (!resolved[i] && previous[i] < 0 && notes[i].lane == lane &&
                    notes[i].gesture != NoteGesture.Trace && songTime - notes[i].time <= GoodWindow + Epsilon) return true;
            return false;
        }

        // The guide uses the very same interpolation and tolerance as hold judgement.
        public bool TryGetSpecialTarget(double songTime, double previewWindow, out float position, out bool active)
        {
            foreach (Hold hold in holds.Values)
                if (hold.Active && notes[hold.Node].special)
                {
                    position = Target(hold.Node, songTime);
                    active = !hold.NeedsGrab;
                    return true;
                }
            active = false;
            for (int i = expiryCursor; i < notes.Length; i++)
            {
                if (notes[i].time > songTime + previewWindow) break;
                if (!resolved[i] && notes[i].special && previous[i] < 0 && songTime - notes[i].time <= GoodWindow + Epsilon)
                {
                    position = notes[i].Position;
                    return true;
                }
            }
            position = 2;
            return false;
        }

        private float Tolerance(int node) => notes[node].special ? SpecialTolerance : HoldLaneTolerance;

        private float Target(int node, double time)
        {
            // Keep an overdue special checkpoint visible until caught or missed.
            // Following the next segment must not award a skipped turn automatically.
            if (notes[node].special && next[node] >= 0 && time >= notes[next[node]].time)
                return notes[next[node]].Position;
            while (next[node] >= 0 && time > notes[next[node]].time) node = next[node];
            int end = next[node];
            if (end < 0) return notes[node].Position;
            double fraction = Math.Max(0, Math.Min(1, (time - notes[node].time) / (notes[end].time - notes[node].time)));
            return (float)(notes[node].Position + (notes[end].Position - notes[node].Position) * fraction);
        }

        public void Advance(double songTime)
        {
            if (suspended) return;
            foreach (Hold hold in holds.Values) Track(hold, hold.Position, songTime);
            ExpireUnstartedNotes(songTime);
        }

        private void ExpireUnstartedNotes(double songTime)
        {
            while (expiryCursor < notes.Length && songTime - notes[expiryCursor].time > GoodWindow + Epsilon)
            {
                // Active paths belong to their pointer samples and the end-of-frame Advance.
                // A second finger's press must never evaluate a path using stale input.
                if (!resolved[expiryCursor] &&
                    !(holds.TryGetValue(notes[expiryCursor].chainId, out Hold hold) && hold.Active))
                {
                    double expiredAt = notes[expiryCursor].time + GoodWindow + Epsilon;
                    Resolve(expiryCursor, Judgement.Miss, songTime - notes[expiryCursor].time, expiredAt);
                    for (int node = next[expiryCursor]; node >= 0; node = next[node])
                        if (!resolved[node]) Resolve(node, Judgement.Miss, songTime - notes[node].time, expiredAt);
                }
                expiryCursor++;
            }
        }

        public HitResult TryHit(int lane, double songTime) => Press(-100 - lane, lane, songTime);

        public HitResult Press(int pointer, float lanePosition, double songTime)
        {
            var none = new HitResult(-1, Judgement.None, 0);
            if (suspended || float.IsNaN(lanePosition) || lanePosition < -0.5f || lanePosition > 4.5f) return none;
            contacts[pointer] = new Contact { Position = lanePosition, Anchor = lanePosition, Time = songTime,
                AnchorTime = songTime, Lane = Math.Min(4, Math.Max(0, (int)Math.Floor(lanePosition + .5f))) };
            // A resume requires a fresh grab; paused or stale contacts cannot finish a hold.
            foreach (Hold hold in holds.Values)
            {
                if (!hold.Active) continue;
                if (!hold.NeedsGrab && hold.Pointer == pointer) return none;
            }
            if (TryResumeHold(pointer, lanePosition, songTime, false)) return none;
            ExpireUnstartedNotes(songTime);
            int lane = Math.Min(4, Math.Max(0, (int)Math.Floor(lanePosition + 0.5f)));
            // Always consume the earliest hittable note in this lane; a press resolves one note only.
            for (int i = expiryCursor; i < notes.Length; i++)
            {
                double error = songTime - notes[i].time;
                if (error < -GoodWindow - Epsilon) break;
                if (resolved[i] || notes[i].lane != lane || previous[i] >= 0 || notes[i].IsFlick) continue;
                // The character can arm a special anywhere in the centre; wait for arrival.
                if (notes[i].special && error < -Epsilon) continue;
                double distance = Math.Abs(error);
                Judgement judgement = distance <= PerfectWindow + Epsilon ? Judgement.Perfect :
                    distance <= GreatWindow + Epsilon ? Judgement.Great : Judgement.Good;
                HitResult result = Resolve(i, judgement, error, songTime);
                if (next[i] >= 0)
                    holds[notes[i].chainId] = new Hold { Node = i, Pointer = pointer, Position = lanePosition, SampleTime = songTime };
                return result;
            }
            return new HitResult(-1, Judgement.None, 0);
        }

        public void Move(int pointer, float lanePosition, double songTime, float? gesturePosition = null)
        {
            if (suspended) return;
            float gestureSample = gesturePosition ?? lanePosition;
            SampleFlick(pointer, gestureSample, songTime);
            foreach (Hold hold in holds.Values)
                if (hold.Active && !hold.NeedsGrab && hold.Pointer == pointer)
                    Track(hold, lanePosition, songTime);
        }

        // A captured character can be held before the next special head arrives.
        // Ordinary taps still require a fresh press.
        public void SustainSpecial(int pointer, float position, double songTime)
        {
            if (suspended || float.IsNaN(position) || float.IsInfinity(position) || position < 1.5f || position >= 2.5f) return;
            // A fresh grab can start outside the moving target. Let that same contact
            // reconnect after dragging into range, without accepting pre-pause contacts.
            if (TryResumeHold(pointer, position, songTime, true)) return;
            Move(pointer, position, songTime);
            foreach (Hold hold in holds.Values)
                if (hold.Active && hold.Pointer == pointer) return;
            for (int i = expiryCursor; i < notes.Length && notes[i].time <= songTime; i++)
            {
                if (resolved[i] || !notes[i].special || notes[i].IsFlick || previous[i] >= 0 ||
                    songTime - notes[i].time > GoodWindow) continue;
                Press(pointer, position, songTime);
                return;
            }
        }

        private bool TryResumeHold(int pointer, float position, double time, bool specialOnly)
        {
            if (!contacts.TryGetValue(pointer, out Contact contact) || time < contact.Time ||
                (specialOnly && contact.Lane != 2)) return false;
            foreach (Hold hold in holds.Values)
                if (hold.Active && !hold.NeedsGrab && hold.Pointer == pointer) return false;
            foreach (Hold hold in holds.Values)
            {
                if (!hold.Active || !hold.NeedsGrab || time > hold.GrabUntil ||
                    (specialOnly && !notes[hold.Node].special) ||
                    Math.Abs(position - Target(hold.Node, time)) > Tolerance(hold.Node)) continue;
                hold.NeedsGrab = false;
                hold.Pointer = pointer;
                hold.Position = position;
                hold.SampleTime = time;
                Track(hold, position, time);
                return true;
            }
            return false;
        }

        public void Release(int pointer, double songTime)
        {
            contacts.Remove(pointer);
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
            contacts.Clear();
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
                if (time > hold.GrabUntil) Break(hold, hold.GrabUntil);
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
            if (notes[hold.Node].special)
            {
                SampleSpecial(hold, position, time);
                return;
            }
            bool onPath = !float.IsNaN(position) && !float.IsInfinity(position) &&
                Math.Abs(position - Target(hold.Node, time)) <= Tolerance(hold.Node);
            if (!onPath)
            {
                if (double.IsNaN(hold.OutsideSince)) hold.OutsideSince = time;
                if (time - hold.OutsideSince > HoldDriftGrace + Epsilon)
                    Break(hold, hold.OutsideSince + HoldDriftGrace + Epsilon);
                return;
            }
            hold.OutsideSince = double.NaN;
            int end = next[hold.Node];
            if (end >= 0 && time + Epsilon >= notes[end].time)
            {
                if (time - notes[end].time > GoodWindow + Epsilon) { Break(hold, time); return; }
                Resolve(end, Judgement.Perfect, 0, Math.Max(time, notes[end].time));
                hold.Node = end;
                if (next[end] < 0) hold.Active = false;
            }
        }

        private void Break(Hold hold, double time)
        {
            hold.Active = false;
            for (int node = next[hold.Node]; node >= 0; node = next[node])
                if (!resolved[node]) Resolve(node, Judgement.Miss, time - notes[node].time, time);
        }

        private void SampleSpecial(Hold hold, float position, double time)
        {
            bool inside = !float.IsNaN(position) && !float.IsInfinity(position) &&
                position >= 1.5f && position < 2.5f && Math.Abs(position - Target(hold.Node, time)) <= SpecialTolerance;
            if (inside) hold.OutsideSince = double.NaN;
            else if (double.IsNaN(hold.OutsideSince)) hold.OutsideSince = time;
            int end = next[hold.Node];
            if (end < 0 || time + Epsilon < notes[end].time) return;
            double late = Math.Max(0, time - notes[end].time);
            if (!inside && late <= SpecialRecoveryWindow + Epsilon) return;
            // A missed turn no longer destroys the rest of the held pattern.
            Judgement result = late > SpecialRecoveryWindow + Epsilon ? Judgement.Miss :
                late <= PerfectWindow + Epsilon ? Judgement.Perfect :
                late <= GreatWindow + Epsilon ? Judgement.Great : Judgement.Good;
            Resolve(end, result, late, result == Judgement.Miss
                ? notes[end].time + SpecialRecoveryWindow + Epsilon : Math.Max(time, notes[end].time));
            hold.Node = end;
            if (next[end] < 0) hold.Active = false;
        }

        // A flick consumes a short directional stroke, never the press that begins it.
        private void SampleFlick(int pointer, float position, double time)
        {
            if (!contacts.TryGetValue(pointer, out Contact contact) || time < contact.Time) return;
            if (float.IsNaN(position) || float.IsInfinity(position)) { contacts.Remove(pointer); return; }
            float delta = position - contact.Position;
            int direction = Math.Sign(delta);
            if (direction != 0 && contact.Direction != 0 && direction != contact.Direction)
            {
                contact.Anchor = contact.Position;
                contact.AnchorTime = contact.Time;
                contact.Samples.Clear();
            }
            if (direction != 0) contact.Direction = direction;
            contact.Position = position;
            contact.Time = time;
            contact.Samples.Enqueue(new FlickSample(position, time));
            // Measure the most recent 160ms continuously. Resetting to the previous
            // frame when an anchor expires discards valid movement across that boundary.
            double cutoff = time - FlickWindow;
            while (contact.Samples.Count > 0 && contact.Samples.Peek().Time <= cutoff)
            {
                FlickSample expired = contact.Samples.Dequeue();
                contact.Anchor = expired.Position;
                contact.AnchorTime = expired.Time;
            }
            if (contact.AnchorTime < cutoff && contact.Samples.Count > 0)
            {
                FlickSample first = contact.Samples.Peek();
                contact.Anchor = Interpolate(contact.Anchor, first.Position,
                    (cutoff - contact.AnchorTime) / (first.Time - contact.AnchorTime));
                contact.AnchorTime = cutoff;
            }
            float distance = position - contact.Anchor;
            // Lane-relative float subtraction must not reject the inclusive 18% boundary.
            if (Math.Abs(distance) < FlickTravel - Epsilon) return;
            Flick(pointer, Math.Sign(distance), time);
            // Every stroke is consumed even when too early or in the wrong direction.
            contact.Anchor = position;
            contact.AnchorTime = time;
            contact.Samples.Clear();
        }

        // Keyboard accessibility: a held lane key + a fresh Left/Right key press is one stroke.
        public HitResult Flick(int pointer, int direction, double songTime)
        {
            var none = new HitResult(-1, Judgement.None, 0);
            if (suspended || (direction != -1 && direction != 1) ||
                !contacts.TryGetValue(pointer, out Contact contact) || contact.Lane == 2) return none;
            foreach (Hold hold in holds.Values)
                if (hold.Active && hold.Pointer == pointer) return none;
            ExpireUnstartedNotes(songTime);
            for (int i = expiryCursor; i < notes.Length; i++)
            {
                double error = songTime - notes[i].time;
                if (error < -GoodWindow - Epsilon) break;
                if (resolved[i] || !notes[i].IsFlick || notes[i].lane != contact.Lane) continue;
                if (direction != (notes[i].gesture == NoteGesture.FlickLeft ? -1 : 1)) return none;
                double distance = Math.Abs(error);
                return Resolve(i, distance <= PerfectWindow + Epsilon ? Judgement.Perfect :
                    distance <= GreatWindow + Epsilon ? Judgement.Great : Judgement.Good, error, songTime);
            }
            return none;
        }

        private void RecordCombo(int index, bool miss, double time)
        {
            // Independent pointers may report a held checkpoint before an older miss
            // is discovered. Replay only the affected suffix in judgement-time order.
            int first = 0, last = comboEvents.Count;
            while (first < last)
            {
                int middle = first + (last - first) / 2;
                ComboEvent item = comboEvents[middle];
                if (item.Time < time || (item.Time == time && item.NoteIndex < index)) first = middle + 1;
                else last = middle;
            }
            comboEvents.Insert(first, new ComboEvent { NoteIndex = index, Time = time, Miss = miss });
            int combo = first == 0 ? 0 : comboEvents[first - 1].Combo;
            int maximum = first == 0 ? 0 : comboEvents[first - 1].MaxCombo;
            for (int i = first; i < comboEvents.Count; i++)
            {
                ComboEvent item = comboEvents[i];
                combo = item.Miss ? 0 : combo + 1;
                maximum = Math.Max(maximum, combo);
                item.Combo = combo;
                item.MaxCombo = maximum;
                comboEvents[i] = item;
            }
            Combo = combo;
            MaxCombo = maximum;
        }

        private HitResult Resolve(int index, Judgement judgement, double error, double judgedAt)
        {
            resolved[index] = true;
            JudgedNotes++;
            counts[(int)judgement]++;
            RecordCombo(index, judgement == Judgement.Miss, judgedAt);
            if (judgement != Judgement.Miss)
                weight += judgement == Judgement.Perfect ? 1000 : judgement == Judgement.Great ? 700 : 400;
            var result = new HitResult(index, judgement, error);
            Judged?.Invoke(result);
            return result;
        }
    }
}
