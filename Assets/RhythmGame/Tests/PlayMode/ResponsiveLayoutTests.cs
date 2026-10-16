using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Gonggam.Rhythm.Tests
{
    public sealed class ResponsiveLayoutTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private RhythmGameController game;
        private ReferencePlayfieldView view;
        private VideoFirstMenuView menus;
        private Camera camera;
        private RenderTexture target;
        private SongChart[] layoutSongs;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            root = new GameObject("Responsive layout integration");
            root.AddComponent<AudioListener>();
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, 0f);
            view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", Private).GetValue(game);
            view.HideMenu();
            menus = (VideoFirstMenuView)typeof(RhythmGameController).GetField("menus", Private).GetValue(game);
            camera = new GameObject("Layout capture", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.enabled = false;
            // Match the production overlay's 2D projection. Tiny perspective-space UI quads can
            // fail Unity's native RectangleContainsScreenPoint even when the local point is (0, 0).
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            view.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            view.Canvas.worldCamera = camera;
            view.Canvas.planeDistance = 1;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); }
            Object.Destroy(root);
            if (layoutSongs != null) foreach (SongChart song in layoutSongs) Object.Destroy(song);
            yield return null;
        }

        [Test]
        public void SafeAreaClipsToViewportAndHandlesOppositeNotches()
        {
            Rect viewport = new Rect(0, 0, 2400, 1080);
            Assert.That(ResponsiveUi.SafeRect(viewport, new Rect(90, 24, 2310, 1056)), Is.EqualTo(new Rect(90, 24, 2310, 1056)));
            Assert.That(ResponsiveUi.SafeRect(viewport, new Rect(0, 24, 2310, 1056)), Is.EqualTo(new Rect(0, 24, 2310, 1056)));
            Assert.That(ResponsiveUi.SafeRect(viewport, Rect.zero), Is.EqualTo(viewport));
            Assert.That(ResponsiveUi.SafeRect(new Rect(100, 50, 1800, 900), new Rect(90, 24, 2310, 1056)),
                Is.EqualTo(new Rect(100, 50, 1800, 900)));
        }

        [UnityTest]
        public IEnumerator EveryScreenUsesAvailableAreaAndKeepsControlsVisibleAfterResizing()
        {
            foreach (Vector2Int size in new[] { new Vector2Int(1280, 720), new Vector2Int(2400, 1080),
                new Vector2Int(2560, 1080), new Vector2Int(2160, 1856), new Vector2Int(1024, 768),
                new Vector2Int(960, 540), new Vector2Int(900, 1200) })
            {
                Resize(size.x, size.y);
                menus.ShowTitle();
                yield return new WaitForSecondsRealtime(.7f);
                var stage = root.GetComponentInChildren<TitleStageView>();
                Rect art = ScreenBounds(stage.ArtworkRect);
                Assert.That(art.xMin, Is.LessThanOrEqualTo(1));
                Assert.That(art.xMax, Is.GreaterThanOrEqualTo(size.x - 1));
                if (CompositionHeight(size) < size.y)
                {
                    Assert.That(art.height, Is.EqualTo(CompositionHeight(size)).Within(1));
                    Assert.That(art.center.y, Is.EqualTo(size.y * .5f).Within(1));
                    AssertInside(stage.ArtworkRect, size);
                }
                else
                {
                    Assert.That(art.yMin, Is.LessThanOrEqualTo(1));
                    Assert.That(art.yMax, Is.GreaterThanOrEqualTo(size.y - 1));
                }
                Assert.That(art.width / art.height, Is.EqualTo(1672f / 941).Within(.002));
                Save("title", size);

                menus.ShowSelection();
                ValidatePage(size, "selection");
                menus.ShowSettings();
                ValidatePage(size, "settings");
                menus.ShowLoading("NEON STEPS");
                ValidatePage(size, "loading");
                menus.ShowPause("NEON STEPS");
                ValidatePage(size, "pause");
                menus.ShowResults(new RhythmSession(new[] { new ChartNote(0, 1) }), 0);
                ValidatePage(size, "results");
                menus.ShowError("화면 크기 변경 후에도 버튼을 사용할 수 있습니다.");
                ValidatePage(size, "error");

                var transition = (SceneTransitionView)typeof(RhythmGameController).GetField("transition", Private).GetValue(game);
                transition.Show("노래 선택", () => { });
                Canvas.ForceUpdateCanvases();
                AssertInside(root.transform.Find("Rhythm Canvas/Scene transition/Safe Area/Content/Cancel") as RectTransform, size);
                Save("transition", size);
                transition.Hide();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AnchoredControlsKeepInsetsAndShapeDuringLiveResize()
        {
            layoutSongs = new SongChart[4];
            for (int i = 0; i < layoutSongs.Length; i++)
            {
                layoutSongs[i] = ScriptableObject.CreateInstance<SongChart>();
                layoutSongs[i].title = "노래 " + (i + 1);
                layoutSongs[i].songId = "layout-anchor-" + i;
            }
            typeof(RhythmGameController).GetField("songLibrary", Private).SetValue(game, layoutSongs);
            typeof(RhythmGameController).GetField("song", Private).SetValue(game, layoutSongs[0]);
            // Resize existing pages rather than rebuilding them: Unity anchors must carry the layout.
            foreach (string screen in new[] { "selection", "pause", "settings", "results", "title" })
            {
                Resize(1280, 720);
                switch (screen)
                {
                    case "selection": menus.ShowSelection(); break;
                    case "pause": menus.ShowPause("Anchor test"); break;
                    case "settings": menus.ShowSettings(); break;
                    case "results": menus.ShowResults(null, 0); break;
                    default: menus.ShowTitle(); break;
                }
                foreach (Vector2Int size in new[] { new Vector2Int(2560, 1080), new Vector2Int(2160, 1856),
                    new Vector2Int(1024, 768), new Vector2Int(2400, 1080), new Vector2Int(2160, 1856), new Vector2Int(960, 540) })
                {
                    Resize(size.x, size.y);
                    // Exercise the existing page after Unity's normal frame update.
                    yield return null;
                    var page = (RectTransform)root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page");
                    if (screen == "selection")
                    {
                        Assert.That(page.GetComponent<SongSelectionFanView>(), Is.Not.Null);
                        if (size == new Vector2Int(2160, 1856))
                        {
                            Assert.That(page.Find("Mobile controls panel").gameObject.activeSelf, Is.False,
                                "Unfolding must keep the landscape song-selection arrangement.");
                            Rect cover = ScreenBounds((RectTransform)page.Find("Song " + game.SelectedSongIndex));
                            Rect titleBounds = ScreenBounds((RectTransform)page.Find("Title"));
                            Assert.That(cover.xMax, Is.LessThan(titleBounds.xMin));
                        }
                        foreach (string name in new[] { "Menu", "Previous song", "Next song", "Primary" })
                        {
                            Rect control = ScreenBounds((RectTransform)page.Find(name));
                            float minimum = (name == "Primary" ? 56 : 48) * ResponsiveUi.PixelDensity;
                            Assert.That(control.width, Is.GreaterThanOrEqualTo(minimum - 1), name);
                            Assert.That(control.height, Is.GreaterThanOrEqualTo(minimum - 1), name);
                        }
                        // The four actual songs have unique sleeves; the selected sleeve remains foremost.
                        var selected = (RectTransform)page.Find("Song " + game.SelectedSongIndex);
                        for (int i = 0; i < game.SongCount; i++)
                        {
                            var card = page.Find("Song " + i) as RectTransform;
                            Assert.That(card, Is.Not.Null);
                            Assert.That(card.rect.width / card.rect.height, Is.EqualTo(.8f).Within(.005));
                            if (i != game.SelectedSongIndex)
                            {
                                Assert.That(selected.localScale.x, Is.GreaterThan(card.localScale.x));
                                Assert.That(selected.GetSiblingIndex(), Is.GreaterThan(card.GetSiblingIndex()));
                            }
                        }
                    }
                    else if (screen == "pause")
                    {
                        Rect panel = RelativeBounds((RectTransform)page.Find("Pause panel"), page);
                        Assert.That(panel.center.x - page.rect.center.x, Is.EqualTo(0).Within(.1));
                        Assert.That(panel.center.y - page.rect.center.y, Is.EqualTo(-80.5f).Within(.1));
                        Assert.That(Vector2.Distance(panel.size, new Vector2(640, 268)), Is.LessThan(.1));
                        foreach (string button in new[] { "Song select", "Restart", "Primary" })
                        {
                            Rect bounds = RelativeBounds((RectTransform)page.Find(button), page);
                            Assert.That(bounds.width, Is.EqualTo(148).Within(.1));
                            Assert.That(bounds.height, Is.EqualTo(148).Within(.1));
                            Assert.That(panel.Contains(bounds.min) && panel.Contains(bounds.max), Is.True);
                        }
                    }
                    else if (screen == "settings")
                    {
                        var frame = (RectTransform)root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Menu overlay/Settings workbench");
                        AssertInside(frame, size);
                        var scroll = frame.GetComponentInChildren<ScrollRect>();
                        Assert.That(scroll, Is.Not.Null);
                        AssertInside(scroll.viewport, size);
                        foreach (var control in frame.GetComponentsInChildren<Selectable>())
                        {
                            Rect bounds = ScreenBounds((RectTransform)control.transform);
                            Assert.That(Mathf.Min(bounds.width, bounds.height),
                                Is.GreaterThanOrEqualTo(48 * ResponsiveUi.PixelDensity - 1), control.name);
                        }
                    }
                    else if (screen == "results")
                    {
                        AssertInset(page, "Results panel", left: 374, right: 64, bottom: 197, height: 354);
                        AssertInset(page, "Cover frame", left: 62, top: 80, width: 224, height: 224);
                        AssertInset(page, "Rank medallion", right: 68, top: 78, width: 234, height: 234);
                        Rect replayTouch = ScreenBounds((RectTransform)page.Find("Primary"));
                        Assert.That(replayTouch.height, Is.GreaterThanOrEqualTo(48 * ResponsiveUi.PixelDensity - 1));
                        AssertInside((RectTransform)page.Find("Primary"), size);
                        Rect replay = RelativeBounds((RectTransform)page.Find("Primary"), page);
                        Assert.That(page.Find("Back"), Is.Null);
                        Rect select = RelativeBounds((RectTransform)page.Find("Song select"), page);
                        Assert.That((replay.center.x + select.center.x) * .5f, Is.EqualTo(page.rect.center.x).Within(.1));
                        Assert.That(select.xMin - replay.xMax, Is.EqualTo(76).Within(.1));
                    }
                    else
                    {
                        var stage = root.GetComponentInChildren<TitleStageView>();
                        var safe = (RectTransform)stage.StartPrompt.transform.parent;
                        AssertInset(safe, "Start prompt", bottom: 46, width: 600, height: 90);
                    }
                    if (screen != "title") ValidatePage(size, "anchored-" + screen);
                    yield return null;
                }
            }
        }

        private static Rect RelativeBounds(RectTransform rect, RectTransform parent)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = parent.InverseTransformPoint(corners[0]);
            Vector2 max = parent.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void AssertInset(RectTransform parent, string name, float? left = null, float? right = null,
            float? top = null, float? bottom = null, float? width = null, float? height = null)
        {
            Rect bounds = RelativeBounds((RectTransform)parent.Find(name), parent);
            if (left.HasValue) Assert.That(bounds.xMin - parent.rect.xMin, Is.EqualTo(left.Value).Within(.1), name + " left");
            if (right.HasValue) Assert.That(parent.rect.xMax - bounds.xMax, Is.EqualTo(right.Value).Within(.1), name + " right");
            if (top.HasValue) Assert.That(parent.rect.yMax - bounds.yMax, Is.EqualTo(top.Value).Within(.1), name + " top");
            if (bottom.HasValue) Assert.That(bounds.yMin - parent.rect.yMin, Is.EqualTo(bottom.Value).Within(.1), name + " bottom");
            if (width.HasValue) Assert.That(bounds.width, Is.EqualTo(width.Value).Within(.1), name + " width");
            if (height.HasValue) Assert.That(bounds.height, Is.EqualTo(height.Value).Within(.1), name + " height");
        }

        [UnityTest]
        public IEnumerator OppositeSafeAreaInsetsReachMenusAndTransitionInTheSameRender()
        {
            Resize(2400, 1080);
            var safe = (RectTransform)view.Content.parent;
            var transition = (SceneTransitionView)typeof(RhythmGameController).GetField("transition", Private).GetValue(game);
            // Simulate the platform changing the safe-area root during a 180-degree turn.
            foreach (Rect normalized in new[] { new Rect(.04f, .025f, .96f, .975f), new Rect(0, .025f, .96f, .975f) })
            {
                safe.anchorMin = normalized.min;
                safe.anchorMax = normalized.max;
                menus.ShowSettings();
                transition.Show("회전 확인", () => { });
                Canvas.ForceUpdateCanvases();
                Rect expected = ScreenBounds(safe);
                var page = (RectTransform)root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page");
                var frame = (RectTransform)root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Menu overlay/Settings workbench");
                Rect settings = ScreenBounds(frame);
                Assert.That(expected.Contains(settings.min) && expected.Contains(settings.max), Is.True);
                foreach (string path in new[] { "Rhythm Canvas/Video-first menu/Safe Area", "Rhythm Canvas/Scene transition/Safe Area" })
                {
                    Rect actual = ScreenBounds((RectTransform)root.transform.Find(path));
                    Assert.That(Vector2.Distance(expected.min, actual.min), Is.LessThan(1));
                    Assert.That(Vector2.Distance(expected.max, actual.max), Is.LessThan(1));
                }
                transition.Hide();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ResizedLanesNotesCharactersAndHitCoordinatesAgree()
        {
            game.ReturnToSelection();
            yield return null;
            game.StartSong();
            yield return null;
            double deadline = Time.realtimeSinceStartupAsDouble + 4;
            while (game.State != PlayState.Playing && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            foreach (Vector2Int size in new[] { new Vector2Int(2400, 1080), new Vector2Int(2160, 1856),
                new Vector2Int(1024, 768), new Vector2Int(1280, 720), new Vector2Int(2160, 1856) })
            {
                Resize(size.x, size.y);
                menus.Hide();
                view.HideMenu();
                Rect area = ScreenBounds(view.Content);
                Assert.That(area.width, Is.EqualTo(size.x).Within(1));
                Assert.That(area.height, Is.EqualTo(CompositionHeight(size)).Within(1));
                Assert.That(area.center.y, Is.EqualTo(size.y * .5f).Within(1));
                if (CompositionHeight(size) < size.y)
                    Assert.That(view.LaneAtScreenPoint(new Vector2(size.x * .5f, 1)), Is.EqualTo(-1),
                        "The margin outside the stage must not receive lane input.");
                for (int lane = 0; lane < 5; lane++)
                {
                    Vector2 point = new Vector2(PerspectiveLaneGeometry.CenterX(lane, 850), 850);
                    Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera,
                        view.Content.TransformPoint(PerspectiveLaneGeometry.ReferenceToLocal(point, view.Content.rect)));
                    Assert.That(view.LaneAtScreenPoint(screen), Is.EqualTo(lane));
                    Assert.That(view.TryReferencePoint(screen, out Vector2 roundTrip), Is.True);
                    Assert.That(Vector2.Distance(roundTrip, point), Is.LessThan(.02f));
                    var character = (RectTransform)view.Content.Find("Animated characters/Character " + (lane + 1));
                    Rect bounds = ScreenBounds(character);
                    Assert.That(bounds.width / bounds.height, Is.EqualTo(character.sizeDelta.x / character.sizeDelta.y).Within(.002));
                    AssertInside(character, size);
                }
                var center = (RectTransform)view.Content.Find("Animated characters/Character 3");
                Vector2 grab = RectTransformUtility.WorldToScreenPoint(camera, center.TransformPoint(center.rect.center));
                Assert.That(view.CanGrabCenterCharacter(grab), Is.True);
                view.RenderNotes(game.Session, 3, 2.5f);
                Canvas.ForceUpdateCanvases();
                foreach (var note in root.GetComponentsInChildren<RhythmNoteGraphic>())
                {
                    var mesh = note.canvasRenderer.GetMesh();
                    if (mesh.vertexCount == 0) continue;
                    Assert.That(mesh.bounds.size.x, Is.EqualTo(mesh.bounds.size.y).Within(.02));
                }
                Save("gameplay", size);
                yield return null;
            }
        }

        private static float CompositionHeight(Vector2Int size) => size.x >= size.y
            ? Mathf.Min(size.y, size.x * 941f / 1672f) : size.y;

        private void Resize(int width, int height)
        {
            camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); }
            target = new RenderTexture(width, height, 24);
            target.Create();
            camera.targetTexture = target;
            camera.orthographicSize = height * .5f;
            Canvas.ForceUpdateCanvases();
            game.SendMessage("RefreshLayout");
            Canvas.ForceUpdateCanvases();
        }

        private void ValidatePage(Vector2Int size, string name)
        {
            game.SendMessage("RefreshLayout");
            Canvas.ForceUpdateCanvases();
            // Screen-space camera graphics acquire their raycast depth when the camera renders.
            camera.Render();
            var content = (RectTransform)root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content");
            Rect bounds = ScreenBounds(content);
            Assert.That(bounds.width, Is.EqualTo(size.x).Within(1), name);
            Assert.That(bounds.height, Is.EqualTo(CompositionHeight(size)).Within(1), name);
            Assert.That(bounds.center.y, Is.EqualTo(size.y * .5f).Within(1), name);
            foreach (var selectable in content.GetComponentsInChildren<Selectable>())
            {
                Transform menuOverlay = content.Find("Menu overlay");
                if (menuOverlay != null && menuOverlay.gameObject.activeSelf && !selectable.transform.IsChildOf(menuOverlay)) continue;
                var scroll = selectable.GetComponentInParent<ScrollRect>();
                if (scroll != null && selectable.transform.IsChildOf(scroll.content))
                {
                    AssertInside(scroll.viewport, size);
                    // Clipped modules are reached by scrolling, not by shrinking their controls.
                    if (!ScreenBounds(scroll.viewport).Contains(ScreenBounds((RectTransform)selectable.transform).center)) continue;
                }
                else AssertInside(selectable.transform as RectTransform, size);
                if (!selectable.interactable) continue;
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera,
                    selectable.transform.TransformPoint(((RectTransform)selectable.transform).rect.center));
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
                bool hitControl = hits.Exists(hit => hit.gameObject == selectable.gameObject || hit.gameObject.transform.IsChildOf(selectable.transform));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(selectable.targetGraphic.rectTransform, point, camera, out Vector2 hitLocal);
                if (!hitControl) Save(name + "-failed", size);
                Assert.That(hitControl, Is.True, name + ": " + selectable.name + " at " + point + " in " + size +
                    ", camera=" + camera.pixelRect + ", screen=" + Screen.width + "x" + Screen.height +
                    ", depth=" + selectable.targetGraphic.depth + ", culled=" + selectable.targetGraphic.canvasRenderer.cull +
                    ", contains=" + RectTransformUtility.RectangleContainsScreenPoint(selectable.targetGraphic.rectTransform, point, camera) +
                    ", filter=" + selectable.targetGraphic.Raycast(point, camera) +
                    ", viewport=" + camera.ScreenToViewportPoint(point) +
                    ", display=" + Display.RelativeMouseAt(point) +
                    ", local=" + hitLocal + ", rect=" + selectable.targetGraphic.rectTransform.rect +
                    ", world=" + selectable.transform.position + ", scale=" + selectable.transform.lossyScale +
                    ", hits=" + string.Join(", ", hits.ConvertAll(hit => hit.gameObject.name)));
            }
            Save(name, size);
        }

        private Rect ScreenBounds(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector3 corner in corners)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void AssertInside(RectTransform rect, Vector2Int size)
        {
            Rect bounds = ScreenBounds(rect);
            Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(-1), rect.name);
            Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(-1), rect.name);
            Assert.That(bounds.xMax, Is.LessThanOrEqualTo(size.x + 1), rect.name);
            Assert.That(bounds.yMax, Is.LessThanOrEqualTo(size.y + 1), rect.name);
        }

        private void Save(string name, Vector2Int size)
        {
            string directory = Environment.GetEnvironmentVariable("GONGGAM_LAYOUT_CAPTURE");
            if (string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(directory, name + "-" + size.x + "x" + size.y + ".png"), image.EncodeToPNG());
            Object.Destroy(image);
        }
    }
}
