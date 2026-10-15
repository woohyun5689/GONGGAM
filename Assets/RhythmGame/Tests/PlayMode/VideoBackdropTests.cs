using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Gonggam.Rhythm.Tests
{
    public sealed class VideoBackdropTests
    {
        [UnityTest]
        public IEnumerator NoVideoStaysBlackThroughCountdownPlaybackPauseAndRestart()
        {
            var root = new GameObject("Backdrop test", typeof(RectTransform));
            try
            {
                new GameObject("Foreground", typeof(RectTransform)).transform.SetParent(root.transform, false);
                var backdrop = root.AddComponent<VideoBackdrop>();
                backdrop.Initialize(root.transform);

                var surface = root.transform.GetChild(0).GetComponent<Image>();
                Assert.That(surface, Is.Not.Null);
                Assert.That(surface.color, Is.EqualTo(Color.black));
                Assert.That(surface.raycastTarget, Is.False);
                var background = surface.GetComponentInChildren<RawImage>();
                Assert.That(background, Is.Not.Null, "The black background must remain behind the gameplay.");
                Assert.That(background.raycastTarget, Is.False, "Background must not intercept lane taps.");
                Assert.That(background.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(background.rectTransform.anchorMax, Is.EqualTo(Vector2.one));

                backdrop.Restart();
                backdrop.Synchronize(-3, true);
                backdrop.Synchronize(2, true);
                backdrop.Pause();
                backdrop.Resume(2);
                backdrop.StopAndClear();
                backdrop.SetClip(null);
                backdrop.Initialize(root.transform);
                yield return null;

                Assert.That(background.color, Is.EqualTo(Color.black));
                Assert.That(background.texture, Is.Null);
                Assert.That(backdrop.Clip, Is.Null);
                Assert.That(backdrop.IsPrepared, Is.False);
                Assert.That(root.GetComponentsInChildren<RawImage>().Length, Is.EqualTo(1));
                Assert.That(root.GetComponentsInChildren<VideoPlayer>().Length, Is.Zero,
                    "An empty offline background must not create a player or attempt to decode video.");
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }
    }
}
