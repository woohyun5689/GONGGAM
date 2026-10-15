using System;
using System.Collections.Generic;

namespace Gonggam.Rhythm
{
    // Raw DSP tap error: positive means the player hears/responds after the scheduled beat.
    // Never subtract the previously saved offset while measuring a new one.
    public sealed class TimingCalibration
    {
        public const int WarmupBeats = 4, MeasuredBeats = 8, MinimumSamples = 6;
        // Keep the accepted delay well below half a beat. A short .6 s pulse
        // mistakes a +420 ms response for -180 ms on the following beat.
        public const double BeatSeconds = 1.2, TapWindow = .55;
        public const float MaxOffsetMs = 500;
        public readonly double StartDsp;
        private readonly Dictionary<int, double> samples = new Dictionary<int, double>();
        public int SampleCount => samples.Count;
        public double EndDsp => StartDsp + (WarmupBeats + MeasuredBeats - 1) * BeatSeconds + TapWindow;

        public TimingCalibration(double startDsp) { StartDsp = startDsp; }
        public static float ClampOffset(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0 :
            (float)Math.Round(Math.Max(-MaxOffsetMs, Math.Min(MaxOffsetMs, value)));

        public bool Tap(double dspTime)
        {
            double beat = (dspTime - StartDsp) / BeatSeconds;
            if (double.IsNaN(beat) || double.IsInfinity(beat) || beat < WarmupBeats - .5 || beat > WarmupBeats + MeasuredBeats - .5)
                return false;
            int index = (int)Math.Round(beat);
            if (index < WarmupBeats || index >= WarmupBeats + MeasuredBeats || samples.ContainsKey(index)) return false;
            double error = dspTime - (StartDsp + index * BeatSeconds);
            if (Math.Abs(error) > TapWindow) return false;
            samples.Add(index, error * 1000);
            return true;
        }

        public bool TryEstimate(out float offsetMs)
        {
            offsetMs = 0;
            if (samples.Count < MinimumSamples) return false;
            var values = new List<double>(samples.Values);
            values.Sort();
            double middle = Median(values);
            // Ignore up to two accidental taps, but do not save an inconsistent rhythm.
            values.RemoveAll(value => Math.Abs(value - middle) > 35);
            if (values.Count < MinimumSamples || Math.Abs(Median(values)) > MaxOffsetMs + .000001) return false;
            offsetMs = ClampOffset((float)Median(values));
            return true;
        }

        private static double Median(List<double> values) =>
            (values[(values.Count - 1) / 2] + values[values.Count / 2]) * .5;
    }
}
