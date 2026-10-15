using NUnit.Framework;
using UnityEngine;

namespace Gonggam.Rhythm.Tests
{
    public sealed class MenuCharacterAnimationTests
    {
        private GameObject root;
        private Texture2D texture;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Menu animation test", typeof(RectTransform));
            texture = new Texture2D(2172, 724);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(texture);
        }

        private MenuCharacterView Create(MenuCharacterMood mood) =>
            new MenuCharacterView(root.transform, texture, new Rect(100, 200, 1086, 362), mood);

        [Test]
        public void SelectionWaitsForAnActualReactionAndReturnsToIdle()
        {
            var view = Create(MenuCharacterMood.Selection);
            view.SetElapsedTime(3.2f);
            Assert.That(view.CharacterAt(0).Pose.Lift, Is.Zero);
            view.ReactToSelection();
            view.Tick(0.2f);
            Assert.That(view.CharacterAt(0).Pose.Lift, Is.GreaterThan(0));
            view.Tick(0.6f);
            for (int i = 0; i < view.CharacterCount; i++)
                Assert.That(view.CharacterAt(i).Pose.Equals(
                    MenuCharacterView.EvaluatePose(i, MenuCharacterMood.Listening, view.Elapsed)), Is.True);
        }

        [Test]
        public void ResultCelebrationFinishesOnceAndDoesNotRestartAfterAnIdleCycle()
        {
            var view = Create(MenuCharacterMood.Results);
            view.SetElapsedTime(5);
            view.Celebrate();
            view.Tick(0.28f);
            Assert.That(view.CharacterAt(0).Pose.Lift, Is.GreaterThan(5));
            Assert.That(view.CharacterAt(4).Pose.Lift, Is.EqualTo(0).Within(0.0001f),
                "The final character should still be preparing while the first one is in the air.");
            foreach (float time in new[] { 6f, 9f, 25.28f })
            {
                view.SetElapsedTime(time);
                for (int i = 0; i < view.CharacterCount; i++)
                {
                    Assert.That(view.CharacterAt(i).Pose.Lift, Is.Zero);
                    Assert.That(view.CharacterAt(i).Pose.Arms, Is.Zero);
                }
            }
        }

        [Test]
        public void SliderEventsDoNotRestartANodEveryFrame()
        {
            var view = Create(MenuCharacterMood.Settings);
            view.SetListeningVolume(0.5f, true);
            view.Tick(0.15f);
            view.SetListeningVolume(0.5f, true);
            view.Tick(0.15f);
            CharacterPose expected = MenuCharacterView.EvaluatePose(0, MenuCharacterMood.Settings,
                0.3f, 0.3f, 0.5f);
            Assert.That(view.CharacterAt(0).Pose, Is.EqualTo(expected));
            view.Tick(0.3f);
            view.SetListeningVolume(0.5f, true);
            view.Tick(0.17f);
            Assert.That(view.CharacterAt(0).Pose.ScaleY, Is.LessThan(0.99f),
                "A later volume adjustment should still trigger a fresh nod.");
        }

        [Test]
        public void DownsizedAtlasRetainsCompositionAndCommonGroundWithoutInputTargets()
        {
            Object.DestroyImmediate(texture);
            texture = new Texture2D(1086, 362);
            var view = Create(MenuCharacterMood.Listening);
            Assert.That(view.CharacterCount, Is.EqualTo(5));
            Assert.That(view.Root.anchoredPosition, Is.EqualTo(new Vector2(100, -200)));
            float previousRight = 0;
            for (int i = 0; i < view.CharacterCount; i++)
            {
                CharacterArtworkGraphic graphic = view.CharacterAt(i);
                RectTransform rect = graphic.rectTransform;
                Assert.That(graphic.raycastTarget, Is.False);
                Assert.That(rect.anchoredPosition.y - rect.sizeDelta.y, Is.EqualTo(-342).Within(0.001f),
                    "Every character keeps the source ground line at y=684 of the native 724-pixel atlas.");
                Assert.That(graphic.SourceRect.xMin, Is.EqualTo(previousRight).Within(0.001f));
                Assert.That(graphic.SourceRect.x, Is.EqualTo(rect.anchoredPosition.x).Within(0.001f));
                Assert.That(graphic.SourceRect.width, Is.EqualTo(rect.sizeDelta.x).Within(0.001f));
                previousRight = graphic.SourceRect.xMax;
            }
            Assert.That(previousRight, Is.EqualTo(texture.width).Within(0.001f));
        }
    }
}
