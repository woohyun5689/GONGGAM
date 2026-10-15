using NUnit.Framework;

namespace Gonggam.Rhythm.Tests
{
    public sealed class TimingCalibrationTests
    {
        [Test]
        public void LongAudioDelayMustNotBecomeAnEarlyRecommendationForTheFollowingBeat()
        {
            var model = new TimingCalibration(10);
            for (int i = 0; i < TimingCalibration.MeasuredBeats; i++)
                model.Tap(10 + (i + TimingCalibration.WarmupBeats) * TimingCalibration.BeatSeconds + .42);
            Assert.That(model.TryEstimate(out float measured), Is.True);
            Assert.That(measured, Is.EqualTo(420), "A late response must not be aliased onto the next beat as an early one.");
        }

        [TestCase(-500)] [TestCase(-120)] [TestCase(0)] [TestCase(80)] [TestCase(200)] [TestCase(420)] [TestCase(500)]
        public void MeasuresAbsoluteEarlyAndLateOffsetsWithSmallTapJitter(int offset)
        {
            var model = new TimingCalibration(10);
            double[] jitter = { -4, 2, 3, -1, 1, -3, 4, -2 };
            for (int i = 0; i < jitter.Length; i++)
                Assert.That(model.Tap(10 + (i + TimingCalibration.WarmupBeats) * TimingCalibration.BeatSeconds + (offset + jitter[i]) / 1000.0), Is.True);
            Assert.That(model.TryEstimate(out float measured), Is.True);
            Assert.That(measured, Is.EqualTo(offset));
        }

        [Test]
        public void WarmupDuplicateAndOutOfSequenceTapsCannotFillTheMeasurement()
        {
            var model = new TimingCalibration(10);
            Assert.That(model.Tap(10), Is.False);
            double firstBeat = 10 + TimingCalibration.WarmupBeats * TimingCalibration.BeatSeconds;
            Assert.That(model.Tap(firstBeat + .08), Is.True);
            Assert.That(model.Tap(firstBeat + .09), Is.False);
            Assert.That(model.Tap(double.NaN), Is.False);
            Assert.That(model.Tap(40), Is.False);
            Assert.That(model.SampleCount, Is.EqualTo(1));
            Assert.That(model.TryEstimate(out _), Is.False);
        }

        [Test]
        public void TwoBadTapsDoNotDistortOtherwiseConsistentTiming()
        {
            var model = new TimingCalibration(10);
            for (int i = 0; i < 8; i++) model.Tap(10 + (i + 4) * TimingCalibration.BeatSeconds + (i == 0 ? -.2 : i == 7 ? .24 : .08));
            Assert.That(model.TryEstimate(out float measured), Is.True);
            Assert.That(measured, Is.EqualTo(80));
        }

        [Test]
        public void UnstableOrOutOfRangeTimingDoesNotProduceARecommendation()
        {
            foreach (bool outside in new[] { false, true })
            {
                var model = new TimingCalibration(10);
                for (int i = 0; i < 8; i++) model.Tap(10 + (i + 4) * TimingCalibration.BeatSeconds + (outside ? .53 : i % 2 == 0 ? -.12 : .12));
                Assert.That(model.TryEstimate(out _), Is.False);
            }
        }

        [TestCase(float.NaN, 0)] [TestCase(float.PositiveInfinity, 0)]
        [TestCase(1000, 500)] [TestCase(-1000, -500)] [TestCase(81.3f, 81)]
        public void SavedOffsetIsFiniteRoundedAndBounded(float value, float expected) =>
            Assert.That(TimingCalibration.ClampOffset(value), Is.EqualTo(expected));
    }
}
