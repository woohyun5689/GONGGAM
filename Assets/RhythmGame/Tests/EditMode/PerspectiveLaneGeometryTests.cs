using System;
using NUnit.Framework;
using UnityEngine;

namespace Gonggam.Rhythm.Tests
{
    public sealed class PerspectiveLaneGeometryTests
    {
        // Samples follow the reference image's trapezoids, including below the judgement line.
        [TestCase(703, 200, 0)]
        [TestCase(769, 200, 1)]
        [TestCase(835, 200, 2)]
        [TestCase(901, 200, 3)]
        [TestCase(967, 200, 4)]
        [TestCase(408, 654, 0)]
        [TestCase(625, 654, 1)]
        [TestCase(834, 654, 2)]
        [TestCase(1042, 654, 3)]
        [TestCase(1259, 654, 4)]
        [TestCase(233, 900, 0)]
        [TestCase(551, 900, 1)]
        [TestCase(835, 900, 2)]
        [TestCase(1119, 900, 3)]
        [TestCase(1437, 900, 4)]
        public void ReferenceLaneSamplesWorkAtEveryHeight(float x, float y, int lane)
        {
            Assert.That(PerspectiveLaneGeometry.LaneAt(new Vector2(x, y)), Is.EqualTo(lane));
        }

        [TestCase(100, 200)]
        [TestCase(1500, 200)]
        [TestCase(-1, 654)]
        [TestCase(1673, 654)]
        [TestCase(835, -1)]
        [TestCase(835, 942)]
        public void EmptyBackdropAndOutsideImageDoNotTriggerLanes(float x, float y)
        {
            Assert.That(PerspectiveLaneGeometry.LaneAt(new Vector2(x, y)), Is.EqualTo(-1));
        }

        [Test]
        public void DividersBelongToOneLaneAndBothOuterEdgesAreUsable()
        {
            const float y = 654;
            for (int edge = 0; edge <= 5; edge++)
            {
                float x = PerspectiveLaneGeometry.BoundaryX(edge, y);
                int expected = Math.Min(edge, 4);
                Assert.That(PerspectiveLaneGeometry.LaneAt(new Vector2(x, y)), Is.EqualTo(expected));
                if (edge > 0 && edge < 5)
                    Assert.That(PerspectiveLaneGeometry.LaneAt(new Vector2(x - 0.01f, y)), Is.EqualTo(edge - 1));
            }
        }

        [Test]
        public void NonFinitePointerCoordinatesDoNotTriggerLanes()
        {
            foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Assert.That(PerspectiveLaneGeometry.LaneAt(new Vector2(value, 654)), Is.EqualTo(-1));
                Assert.That(PerspectiveLaneGeometry.LaneAt(new Vector2(835, value)), Is.EqualTo(-1));
            }
        }

        [Test]
        public void ReceiverBandAndLowerPadsAcceptTouchWhileUpperRoadRemainsNonInteractive()
        {
            for (int lane = 0; lane < 5; lane++)
            {
                foreach (float y in new[] { 0f, 400f, 617.99f, 618f, 654f, 739.99f, 740f, 850f, 941f })
                {
                    var point = new Vector2(PerspectiveLaneGeometry.CenterX(lane, y), y);
                    Assert.That(PerspectiveLaneGeometry.LaneAt(point), Is.EqualTo(lane), "Rendering geometry must not change.");
                    Assert.That(PerspectiveLaneGeometry.TouchLaneAt(point), Is.EqualTo(y >= 618 ? lane : -1));
                    float position = PerspectiveLaneGeometry.TouchLanePositionAt(point);
                    if (y < 618) Assert.That(float.IsNaN(position), Is.True);
                    else Assert.That(position, Is.EqualTo(lane).Within(0.0001f));
                }
            }
            foreach (var point in new[] { new Vector2(0, 850), new Vector2(1672, 850),
                new Vector2(834, 942), new Vector2(float.NaN, 850), new Vector2(834, float.NaN),
                new Vector2(834, float.PositiveInfinity), new Vector2(float.NegativeInfinity, 850) })
            {
                Assert.That(PerspectiveLaneGeometry.TouchLaneAt(point), Is.EqualTo(-1));
                Assert.That(float.IsNaN(PerspectiveLaneGeometry.TouchLanePositionAt(point)), Is.True);
            }
        }

        [Test]
        public void ReferenceCoordinatesInvertVerticalAxisForUnityUi()
        {
            Assert.That(PerspectiveLaneGeometry.ReferenceToNormalized(Vector2.zero), Is.EqualTo(new Vector2(0, 1)));
            var bottomRight = new Vector2(1672, 941);
            Assert.That(PerspectiveLaneGeometry.ReferenceToNormalized(bottomRight), Is.EqualTo(new Vector2(1, 0)));
            var judgement = new Vector2(834, 654);
            var restored = PerspectiveLaneGeometry.NormalizedToReference(PerspectiveLaneGeometry.ReferenceToNormalized(judgement));
            Assert.That(restored.x, Is.EqualTo(judgement.x).Within(0.001f));
            Assert.That(restored.y, Is.EqualTo(judgement.y).Within(0.001f));
        }
    }
}
