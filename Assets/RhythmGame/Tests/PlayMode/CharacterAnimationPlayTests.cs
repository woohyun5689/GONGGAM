using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class CharacterAnimationPlayTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private RhythmGameController game;
        private ReferencePlayfieldView view;
        private GameplayCharacterView characters;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            root = new GameObject("Character animation integration test");
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, 0f);
            view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", Private).GetValue(game);
            characters = (GameplayCharacterView)typeof(ReferencePlayfieldView).GetField("characters", Private).GetValue(view);
            yield return null;
            Canvas.ForceUpdateCanvases();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            yield return null;
        }

        private void UseChart(params ChartNote[] notes)
        {
            typeof(RhythmGameController).GetField("chart", Private).SetValue(game, notes);
            view.CreateNotes(notes);
        }

        private void SetSongTime(double time) => typeof(RhythmGameController).GetField("startDsp", Private)
            .SetValue(game, AudioSettings.dspTime - time - (game.IsTutorial ? 0 : game.AudioOffsetMs / 1000.0));

        private void Tick(double time)
        {
            SetSongTime(time);
            game.SendMessage("Update");
            Canvas.ForceUpdateCanvases();
        }

        private Vector2 ScreenPoint(int lane)
        {
            Vector2 normalized = PerspectiveLaneGeometry.ReferenceToNormalized(new Vector2(
                PerspectiveLaneGeometry.PathX(lane, 850), 850));
            RectTransform content = view.Content;
            Vector2 local = new Vector2(content.rect.xMin + normalized.x * content.rect.width,
                content.rect.yMin + normalized.y * content.rect.height);
            return RectTransformUtility.WorldToScreenPoint(view.Canvas.worldCamera, content.TransformPoint(local));
        }

        [UnityTest]
        public IEnumerator SimultaneousLanesAndRapidTapsKeepIndependentReactions()
        {
            UseChart(new ChartNote(0, 2), new ChartNote(2, 2), new ChartNote(4, 2),
                new ChartNote(0, 2.08f), new ChartNote(1, 8));
            game.StartSong();
            yield return null;
            SetSongTime(2);
            game.PressLane(0);
            game.PressLane(2);
            game.PressLane(4);
            Tick(2.04);
            foreach (int lane in new[] { 0, 2, 4 })
                Assert.That(characters.PhaseAt(lane, 2.04), Is.EqualTo(CharacterAnimationPhase.Tap));
            Assert.That(characters.PhaseAt(1, 2.04), Is.EqualTo(CharacterAnimationPhase.Idle));
            SetSongTime(2.08);
            game.PressLane(0);
            Tick(2.23);
            Assert.That(characters.PhaseAt(0, 2.23), Is.EqualTo(CharacterAnimationPhase.Tap),
                "A second hit must restart its animation immediately, even during the first jump.");
            Assert.That(characters.PhaseAt(2, 2.23), Is.EqualTo(CharacterAnimationPhase.Idle),
                "A neighbouring lane's retrigger must not restart the centre character.");
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator HoldCheckpointsStayInHoldAndReleaseRecovers()
        {
            UseChart(new ChartNote(2, 2, 1), new ChartNote(2, 2.5f, 1), new ChartNote(2, 3, 1),
                new ChartNote(4, 8));
            game.StartSong();
            yield return null;
            SetSongTime(2);
            game.BeginPointer(711, ScreenPoint(2));
            Tick(2.22);
            Assert.That(characters.PhaseAt(2, 2.22), Is.EqualTo(CharacterAnimationPhase.Hold));
            Tick(2.49);
            Tick(2.5);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(2));
            Assert.That(characters.PhaseAt(2, 2.5), Is.EqualTo(CharacterAnimationPhase.Hold),
                "Continuity checkpoints are not fresh tap attacks.");
            Tick(3);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(3));
            Assert.That(characters.PhaseAt(2, 3.01), Is.EqualTo(CharacterAnimationPhase.Release));
            Tick(3.5);
            Assert.That(characters.PhaseAt(2, 3.5), Is.EqualTo(CharacterAnimationPhase.Idle));
        }

        [UnityTest]
        public IEnumerator PauseFreezesPoseAndRestartClearsAllLanes()
        {
            UseChart(new ChartNote(0, 2), new ChartNote(4, 2), new ChartNote(2, 8));
            game.StartSong();
            yield return null;
            SetSongTime(2);
            game.PressLane(0);
            game.PressLane(4);
            Tick(2.055);
            CharacterPose[] before = new CharacterPose[5];
            for (int lane = 0; lane < 5; lane++) before[lane] = characters.PoseAt(lane);
            game.PauseSong();
            yield return new WaitForSecondsRealtime(0.18f);
            for (int lane = 0; lane < 5; lane++) Assert.That(characters.PoseAt(lane), Is.EqualTo(before[lane]),
                "Pause must freeze the exact rendered pose, including idle breath and secondary motion.");
            game.ResumeSong();
            Tick(2.1);
            Assert.That(characters.PoseAt(0), Is.Not.EqualTo(before[0]));
            game.StartSong();
            for (int lane = 0; lane < 5; lane++)
                Assert.That(characters.PhaseAt(lane, game.SongTime), Is.EqualTo(CharacterAnimationPhase.Idle));
            game.ReturnToSelection();
            for (int lane = 0; lane < 5; lane++) Assert.That(characters.PoseAt(lane), Is.EqualTo(CharacterPose.Rest));
        }

        [UnityTest]
        public IEnumerator AnimatedArtworkDoesNotInterceptLaneInput()
        {
            UseChart(new ChartNote(0, 2), new ChartNote(1, 2), new ChartNote(2, 2),
                new ChartNote(3, 2), new ChartNote(4, 2), new ChartNote(0, 8));
            game.StartSong();
            yield return null;
            var layer = view.Content.Find("Animated characters");
            Assert.That(layer, Is.Not.Null);
            Assert.That(layer.GetComponentsInChildren<CharacterArtworkGraphic>().Length, Is.EqualTo(5));
            foreach (var graphic in layer.GetComponentsInChildren<Graphic>()) Assert.That(graphic.raycastTarget, Is.False);
            for (int lane = 0; lane < 5; lane++)
            {
                var hits = new List<RaycastResult>();
                view.Canvas.GetComponent<GraphicRaycaster>().Raycast(new PointerEventData(EventSystem.current)
                    { position = ScreenPoint(lane) }, hits);
                Assert.That(hits.Count, Is.GreaterThan(0));
                Assert.That(hits[0].gameObject.GetComponent<LaneTouchArea>()?.Lane, Is.EqualTo(lane));
                SetSongTime(2);
                game.BeginPointer(800 + lane, ScreenPoint(lane));
            }
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator RestPoseKeepsSourceUvAndGroundAnchorExact()
        {
            game.StartSong();
            yield return null;
            game.PauseSong();
            var layer = view.Content.Find("Animated characters");
            foreach (var graphic in layer.GetComponentsInChildren<CharacterArtworkGraphic>())
            {
                graphic.Pose = CharacterPose.Rest;
                Canvas.ForceUpdateCanvases();
                Mesh mesh = graphic.canvasRenderer.GetMesh();
                Assert.That(mesh.vertexCount, Is.GreaterThan(100));
                Vector3[] positions = mesh.vertices;
                Vector2[] uvs = mesh.uv;
                Rect rect = graphic.rectTransform.rect;
                Rect source = graphic.SourceRect;
                for (int i = 0; i < positions.Length; i++)
                {
                    float u = (positions[i].x - rect.xMin) / rect.width;
                    float v = (positions[i].y - rect.yMin) / rect.height;
                    Assert.That(uvs[i].x, Is.EqualTo((source.x + u * source.width) / graphic.Texture.width).Within(0.000001f));
                    Assert.That(uvs[i].y, Is.EqualTo(1 - (source.yMax - v * source.height) / graphic.Texture.height).Within(0.000001f));
                }
                Assert.That(positions[0].y, Is.EqualTo(rect.yMin).Within(0.0001f));
                Assert.That(mesh.bounds.size.x, Is.EqualTo(rect.width).Within(0.0001f));
                Assert.That(mesh.bounds.size.y, Is.EqualTo(rect.height).Within(0.0001f));
            }
        }

        [UnityTest]
        public IEnumerator EachLimbMovesIndependentlyWithoutChangingSourceUvs()
        {
            game.StartSong();
            yield return null;
            game.PauseSong();
            var layer = view.Content.Find("Animated characters");
            foreach (var graphic in layer.GetComponentsInChildren<CharacterArtworkGraphic>())
            {
                Assert.That(graphic.RigIndex, Is.InRange(0, 4), "Every gameplay character must use a front-facing rig.");
                graphic.Pose = CharacterPose.Rest;
                Canvas.ForceUpdateCanvases();
                Vector3[] rest = graphic.canvasRenderer.GetMesh().vertices;
                Vector2[] sourceUvs = graphic.canvasRenderer.GetMesh().uv;
                for (int channel = 0; channel < 6; channel++)
                {
                    CharacterPose pose = CharacterPose.Rest;
                    switch (channel)
                    {
                        case 0: pose.LeftArm = 18; break;
                        case 1: pose.RightArm = 18; break;
                        case 2: pose.LeftFoot = 4; break;
                        case 3: pose.RightFoot = 4; break;
                        case 4: pose.LeftFootSwing = 12; break;
                        case 5: pose.RightFootSwing = 12; break;
                    }
                    graphic.Pose = pose;
                    Canvas.ForceUpdateCanvases();
                    Mesh rendered = graphic.canvasRenderer.GetMesh();
                    Vector3[] moved = rendered.vertices;
                    Assert.That(rendered.uv, Is.EqualTo(sourceUvs), "Joint motion must keep source artwork coordinates fixed.");
                    float sameSideMovement = 0;
                    bool left = channel % 2 == 0;
                    for (int vertex = 0; vertex < moved.Length; vertex++)
                    {
                        Assert.That(float.IsNaN(moved[vertex].x) || float.IsNaN(moved[vertex].y) ||
                            float.IsInfinity(moved[vertex].x) || float.IsInfinity(moved[vertex].y), Is.False);
                        float u = (sourceUvs[vertex].x * graphic.Texture.width - graphic.SourceRect.x) / graphic.SourceRect.width;
                        float distance = Vector3.Distance(rest[vertex], moved[vertex]);
                        if (left ? u < 0.45f : u > 0.55f)
                            sameSideMovement = Mathf.Max(sameSideMovement, distance);
                        if (left ? u > 0.55f : u < 0.45f)
                            Assert.That(distance, Is.LessThan(0.0001f),
                                $"Rig {graphic.RigIndex}, channel {channel}: moving one limb must not pull the opposite limb.");
                    }
                    Assert.That(sameSideMovement, Is.GreaterThan(0.01f),
                        $"Rig {graphic.RigIndex}, channel {channel}: the requested limb must visibly move.");
                }
            }
        }

        [UnityTest]
        public IEnumerator ExpressionsStayIndependentAcrossCharactersAndPause()
        {
            game.StartSong();
            yield return null;
            game.PauseSong();
            var graphics = view.Content.Find("Animated characters").GetComponentsInChildren<CharacterArtworkGraphic>();
            var expected = new Vector4[graphics.Length];
            for (int lane = 0; lane < graphics.Length; lane++)
            {
                CharacterPose pose = CharacterPose.Rest;
                pose.Blink = lane * 0.2f;
                pose.Smile = 1 - lane * 0.17f;
                pose.MouthOpen = lane * 0.13f;
                pose.Frown = lane * 0.1f;
                pose.Gaze = (lane - 2) * 0.2f;
                graphics[lane].Pose = pose;
                expected[lane] = new Vector4(pose.Blink, pose.Smile, pose.MouthOpen, pose.Frown);
            }
            Canvas.ForceUpdateCanvases();
            yield return new WaitForSecondsRealtime(0.12f);
            for (int lane = 0; lane < graphics.Length; lane++)
            {
                Material rendered = graphics[lane].materialForRendering;
                Assert.That(rendered.HasProperty("_Expression"), Is.True);
                Assert.That(rendered.GetVector("_Expression"), Is.EqualTo(expected[lane]),
                    "Each character must keep its own expression, including while gameplay is paused.");
                Assert.That(rendered.GetFloat("_Gaze"), Is.EqualTo((lane - 2) * 0.2f).Within(0.0001f));
                if (lane > 0) Assert.That(rendered, Is.Not.SameAs(graphics[lane - 1].materialForRendering));
            }
        }

        [UnityTest]
        public IEnumerator GameplayUsesIdentityArtworkAndCharacterSpecificBlinkRegions()
        {
            game.StartSong();
            yield return null;
            game.PauseSong();
            Texture2D identity = Resources.Load<Texture2D>("Rhythm/Characters/IdentityBodies");
            Texture2D blink = Resources.Load<Texture2D>("Rhythm/Characters/IdentityBlink");
            Assert.That(identity, Is.Not.Null);
            Assert.That(blink, Is.Not.Null);
            var graphics = view.Content.Find("Animated characters").GetComponentsInChildren<CharacterArtworkGraphic>();
            int[] blinkModes = { 1, 2, 0, 2, 1 };
            Assert.That(graphics.Length, Is.EqualTo(blinkModes.Length));
            for (int lane = 0; lane < graphics.Length; lane++)
            {
                CharacterArtworkGraphic graphic = graphics[lane];
                Material rendered = graphic.materialForRendering;
                Assert.That(graphic.mainTexture, Is.SameAs(identity), "The original character faces must remain in the runtime artwork.");
                Assert.That(rendered.GetTexture("_BlinkTex"), Is.SameAs(blink));
                Assert.That(rendered.GetFloat("_BlinkMode"), Is.EqualTo(blinkModes[lane]),
                    "Ivory keeps its opaque sunglasses; glasses and open eyes use their own blink regions.");
                Assert.That(rendered.HasProperty("_EyeCount"), Is.False, "A procedural shared face must not replace character identity.");
                Assert.That(rendered.HasProperty("_FaceRect"), Is.False);
                Rect source = graphic.SourceRect;
                Vector4 expectedSource = new Vector4(source.x / identity.width, 1 - source.yMax / identity.height,
                    source.width / identity.width, source.height / identity.height);
                Assert.That(Vector4.Distance(rendered.GetVector("_SourceRect"), expectedSource), Is.LessThan(0.000001f));
                Vector4 blinkRect = rendered.GetVector("_BlinkRect");
                Assert.That(blinkRect.z, Is.GreaterThan(0));
                Assert.That(blinkRect.w, Is.GreaterThan(0));
                Assert.That(blinkRect.x, Is.InRange(0, 1));
                Assert.That(blinkRect.y, Is.InRange(0, 1));
                Assert.That(blinkRect.x + blinkRect.z, Is.LessThanOrEqualTo(1.000001f));
                Assert.That(blinkRect.y + blinkRect.w, Is.LessThanOrEqualTo(1.000001f));
                if (blinkModes[lane] > 0)
                {
                    Vector4 eye = rendered.GetVector("_EyeA");
                    Assert.That(eye.z, Is.GreaterThan(0));
                    Assert.That(eye.w, Is.GreaterThan(0));
                }
            }
        }

        [UnityTest]
        public IEnumerator OpaqueLimbTrianglesKeepTheirWindingThroughDanceExtremes()
        {
            game.StartSong();
            yield return null;
            game.PauseSong();
            // Read the source PNG separately; production artwork keeps its CPU copy disabled.
            var readable = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(readable.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,
                    "RhythmGame/Art/Resources/Rhythm/Characters/IdentityBodies.png"))), Is.True);
                var graphics = view.Content.Find("Animated characters").GetComponentsInChildren<CharacterArtworkGraphic>();
                var foldedPoses = new List<string>();
                foreach (var graphic in graphics)
                {
                    graphic.Pose = CharacterPose.Rest;
                    Canvas.ForceUpdateCanvases();
                    Mesh mesh = graphic.canvasRenderer.GetMesh();
                    Vector3[] rest = mesh.vertices;
                    Vector2[] uv = mesh.uv;
                    int[] triangles = mesh.triangles;
                    var opaqueTriangles = new List<int>();
                    for (int triangle = 0; triangle < triangles.Length; triangle += 3)
                    {
                        Vector2 center = (uv[triangles[triangle]] + uv[triangles[triangle + 1]] +
                            uv[triangles[triangle + 2]]) / 3;
                        if (readable.GetPixelBilinear(center.x, center.y).a > 0.6f) opaqueTriangles.Add(triangle);
                    }
                    Assert.That(opaqueTriangles.Count, Is.GreaterThan(100), "The fold check must cover the visible silhouette.");
                    var poses = new List<CharacterPose>();
                    foreach (float angle in new[] { -24f, 50f, 65f })
                    {
                        CharacterPose raised = CharacterPose.Rest;
                        raised.LeftArm = raised.RightArm = angle;
                        poses.Add(raised);
                    }
                    int lane = graphic.RigIndex;
                    var animation = new CharacterAnimationState();
                    poses.Add(animation.Evaluate(0.25, 120, lane));
                    animation.Hit(0.2);
                    poses.Add(animation.Evaluate(0.254, 120, lane));
                    animation.Reset();
                    animation.SetHolding(true, 0);
                    poses.Add(animation.Evaluate(0.25, 120, lane));
                    animation.SetHolding(false, 0.3);
                    poses.Add(animation.Evaluate(0.38, 120, lane));
                    animation.Miss(0.5);
                    poses.Add(animation.Evaluate(0.5, 120, lane));
                    for (int poseIndex = 0; poseIndex < poses.Count; poseIndex++)
                    {
                        graphic.Pose = poses[poseIndex];
                        Canvas.ForceUpdateCanvases();
                        Vector3[] posed = graphic.canvasRenderer.GetMesh().vertices;
                        float minimumAreaRatio = float.PositiveInfinity;
                        int worstTriangle = -1;
                        foreach (int triangle in opaqueTriangles)
                        {
                            int a = triangles[triangle], b = triangles[triangle + 1], c = triangles[triangle + 2];
                            float areaRatio = SignedArea(posed[a], posed[b], posed[c]) /
                                SignedArea(rest[a], rest[b], rest[c]);
                            if (areaRatio < minimumAreaRatio)
                            {
                                minimumAreaRatio = areaRatio;
                                worstTriangle = triangle / 3;
                            }
                        }
                        if (minimumAreaRatio <= 0)
                            foldedPoses.Add($"Rig {lane}, pose {poseIndex}, triangle {worstTriangle}, area ratio {minimumAreaRatio}");
                    }
                }
                Assert.That(foldedPoses, Is.Empty,
                    "Visible artwork triangles must keep their rest winding: " + string.Join("; ", foldedPoses));
            }
            finally { Object.Destroy(readable); }
        }

        private static float SignedArea(Vector3 a, Vector3 b, Vector3 c) =>
            (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        [UnityTest]
        public IEnumerator MenuAnimationAdvancesOncePerFrameAndPreservesHiddenOrSuspendedReactions()
        {
            var menus = (VideoFirstMenuView)typeof(RhythmGameController).GetField("menus", Private).GetValue(game);
            menus.ShowResults(new RhythmSession(new[] { new ChartNote(0, 1) }), 0);
            menus.Tick();
            float initial = menus.CharactersView.Elapsed;
            for (int i = 0; i < 5; i++) menus.Tick();
            Assert.That(menus.CharactersView.Elapsed, Is.EqualTo(initial),
                "Open and controller Update may both tick one rendered frame.");
            menus.SetPageVisible(false);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(menus.CharactersView.Elapsed, Is.EqualTo(initial),
                "The loading overlay must not consume the results celebration before it is visible.");
            menus.SetPageVisible(true);
            menus.Tick();
            Assert.That(menus.CharactersView.Elapsed, Is.EqualTo(initial),
                "The first visible tick must skip the delta accumulated while hidden.");
            yield return null;
            menus.Tick();
            Assert.That(menus.CharactersView.Elapsed, Is.GreaterThan(initial));
            float resumed = menus.CharactersView.Elapsed;
            menus.Suspend(true);
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.That(menus.CharactersView.Elapsed, Is.EqualTo(resumed));
            menus.Suspend(false);
            menus.Tick();
            Assert.That(menus.CharactersView.Elapsed, Is.EqualTo(resumed),
                "A focus-resume frame must preserve the exact suspended pose.");
            yield return null;
            menus.Tick();
            Assert.That(menus.CharactersView.Elapsed, Is.GreaterThan(resumed));
        }

        [UnityTest]
        public IEnumerator CaptureCharacterAnimationPreview()
        {
            string directory = Environment.GetEnvironmentVariable("GONGGAM_CHARACTER_CAPTURE");
            if (string.IsNullOrEmpty(directory)) yield break;
            Directory.CreateDirectory(directory);
            var menus = (VideoFirstMenuView)typeof(RhythmGameController).GetField("menus", Private).GetValue(game);
            var transition = (SceneTransitionView)typeof(RhythmGameController).GetField("transition", Private).GetValue(game);
            using (var capture = new CanvasCapture(view.Canvas, game, 1672, 941))
            {
                menus.ShowTitle();
                yield return new WaitForSecondsRealtime(0.16f);
                menus.CharactersView?.SetElapsedTime(0.8f);
                capture.Save(Path.Combine(directory, "menu-title.png"));
                menus.ShowSelection();
                yield return new WaitForSecondsRealtime(0.16f);
                menus.CharactersView?.ReactToSelection();
                menus.CharactersView?.SetElapsedTime(menus.CharactersView.Elapsed + 0.2f);
                capture.Save(Path.Combine(directory, "menu-selection.png"));
                var result = new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(1, 2) });
                result.TryHit(0, 1);
                result.TryHit(1, 2);
                menus.ShowResults(result, 1000000);
                yield return new WaitForSecondsRealtime(0.16f);
                menus.CharactersView?.SetElapsedTime(menus.CharactersView.Elapsed + 0.3f);
                capture.Save(Path.Combine(directory, "menu-results.png"));
                menus.SetPageVisible(false);
                transition.Show("플레이 준비", null);
                yield return new WaitForSecondsRealtime(0.16f);
                transition.CharactersView?.SetElapsedTime(0.5f);
                capture.Save(Path.Combine(directory, "menu-loading.png"));
                transition.Hide();
            }
            UseChart(new ChartNote(0, 0.45f), new ChartNote(1, 0.8f), new ChartNote(2, 1.35f),
                new ChartNote(3, 0.8f), new ChartNote(4, 0.45f));
            game.StartSong();
            yield return null;
            SetSongTime(0);
            game.PauseSong();
            game.SendMessage("Update");
            root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay").gameObject.SetActive(false);
            root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
            var previewNotes = new List<ChartNote>();
            for (int lane = 0; lane < 5; lane++) previewNotes.Add(new ChartNote(lane, 1));
            for (int lane = 0; lane < 5; lane++) previewNotes.Add(new ChartNote(lane, 2.1f, lane + 1));
            for (int lane = 0; lane < 5; lane++) previewNotes.Add(new ChartNote(lane, 3.3f, lane + 1));
            for (int lane = 0; lane < 5; lane++) previewNotes.Add(new ChartNote(lane, 4.3f));
            var previewSession = new RhythmSession(previewNotes);
            characters.Reset();
            using (var capture = new CanvasCapture(view.Canvas, game, 1672, 941))
            {
                capture.Save(Path.Combine(directory, "gameplay-rest.png"));
                characters.Root.gameObject.SetActive(false);
                capture.Save(Path.Combine(directory, "gameplay-floor-layout.png"));
                characters.Root.gameObject.SetActive(true);
            }
            using (var capture = new CanvasCapture(view.Canvas, game, 1280, 720))
            {
                for (int frame = 0; frame < 120; frame++)
                {
                    // Freeze a live attack for 0.6 seconds, then continue with the same song clock.
                    double time = frame < 84 ? frame / 20.0 : frame < 96 ? 4.2 : (frame - 12) / 20.0;
                    if (frame >= 16 && frame <= 32 && (frame - 16) % 4 == 0)
                        characters.React(new HitResult((frame - 16) / 4, Judgement.Perfect, 0), previewSession, time);
                    if (frame == 36 || frame == 82)
                        for (int lane = 0; lane < 5; lane++)
                            characters.React(new HitResult(lane, Judgement.Perfect, 0), previewSession, time);
                    if (frame == 42)
                        for (int lane = 0; lane < 5; lane++)
                        {
                            previewSession.Press(900 + lane, lane, time);
                            characters.React(new HitResult(5 + lane, Judgement.Perfect, 0), previewSession, time);
                        }
                    if (frame == 104)
                        for (int lane = 0; lane < 5; lane++)
                            characters.React(new HitResult(15 + lane, Judgement.Miss, 0), previewSession, time);
                    if (frame < 84 || frame >= 96) previewSession.Advance(time);
                    characters.Tick(previewSession, time, 120, frame < 84 || frame >= 96);
                    capture.Save(Path.Combine(directory, "frame-" + frame.ToString("D3") + ".png"));
                    if (frame == 10 || frame == 37 || frame == 54 || frame == 68 || frame == 85 || frame == 106)
                        capture.Save(Path.Combine(directory, new Dictionary<int, string> {
                            { 10, "idle" }, { 37, "tap" }, { 54, "hold" }, { 68, "release" }, { 85, "pause" }, { 106, "miss" }
                        }[frame] + ".png"));
                }
            }
            using (var capture = new CanvasCapture(view.Canvas, game, 900, 1200))
                capture.Save(Path.Combine(directory, "portrait.png"));

            // A pilot panel uses the exact runtime graphic, texture, material, and pose state.
            var source = characters.Root.Find("Character 1").GetComponent<CharacterArtworkGraphic>();
            var pilotRoot = new GameObject("Green character pilot", typeof(RectTransform), typeof(Canvas));
            pilotRoot.transform.SetParent(root.transform, false);
            var pilotCanvas = pilotRoot.GetComponent<Canvas>();
            pilotCanvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            var pilotRect = new GameObject("Original green artwork", typeof(RectTransform)).GetComponent<RectTransform>();
            pilotRect.SetParent(pilotRoot.transform, false);
            pilotRect.anchorMin = pilotRect.anchorMax = new Vector2(0.5f, 0.5f);
            pilotRect.sizeDelta = new Vector2(378 * source.SourceRect.width / source.SourceRect.height, 378);
            pilotRect.anchoredPosition = new Vector2(0, -8);
            var pilot = pilotRect.gameObject.AddComponent<CharacterArtworkGraphic>();
            pilot.Texture = source.Texture;
            pilot.SourceRect = source.SourceRect;
            pilot.RigIndex = source.RigIndex;
            pilot.FaceRect = source.FaceRect;
            var pilotMaterial = new Material(source.material);
            pilot.material = pilotMaterial;
            var pilotState = new CharacterAnimationState();
            view.Canvas.enabled = false;
            using (var capture = new CanvasCapture(pilotCanvas, game, 512, 512))
            {
                for (int frame = 0; frame < 120; frame++)
                {
                    double time = frame / 20.0;
                    if (frame == 20 || frame == 28 || frame == 36) pilotState.Hit(time);
                    if (frame == 44) pilotState.SetHolding(true, time);
                    if (frame == 70) pilotState.SetHolding(false, time);
                    if (frame == 86) pilotState.Miss(time);
                    pilot.Pose = pilotState.Evaluate(time, 120, 0);
                    capture.Save(Path.Combine(directory, "green-" + frame.ToString("D3") + ".png"));
                    if (frame == 10 || frame == 21 || frame == 55 || frame == 87)
                        capture.Save(Path.Combine(directory, new Dictionary<int, string> {
                            { 10, "green-idle" }, { 21, "green-tap" }, { 55, "green-hold" }, { 87, "green-miss" }
                        }[frame] + ".png"));
                }
            }
            Object.Destroy(pilotRoot);
            Object.Destroy(pilotMaterial);
            view.Canvas.enabled = true;

            // Close-ups of all five actual runtime rigs make individual joints and expressions reviewable.
            var closeupRoot = new GameObject("Five character close-up", typeof(RectTransform), typeof(Canvas));
            closeupRoot.transform.SetParent(root.transform, false);
            var closeupCanvas = closeupRoot.GetComponent<Canvas>();
            closeupCanvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            var closeups = new CharacterArtworkGraphic[5];
            var closeupMaterials = new Material[5];
            var closeupStates = new CharacterAnimationState[5];
            for (int lane = 0; lane < closeups.Length; lane++)
            {
                var original = characters.Root.Find("Character " + (lane + 1)).GetComponent<CharacterArtworkGraphic>();
                var rect = new GameObject("Rig " + lane, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(closeupRoot.transform, false);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0);
                float height = lane == 2 ? 400 : 240;
                rect.sizeDelta = new Vector2(height * original.SourceRect.width / original.SourceRect.height, height);
                rect.anchoredPosition = new Vector2((lane - 2) * 340, -200);
                var graphic = rect.gameObject.AddComponent<CharacterArtworkGraphic>();
                graphic.Texture = original.Texture;
                graphic.SourceRect = original.SourceRect;
                graphic.RigIndex = original.RigIndex;
                graphic.FaceRect = original.FaceRect;
                closeupMaterials[lane] = new Material(original.material);
                graphic.material = closeupMaterials[lane];
                closeups[lane] = graphic;
                closeupStates[lane] = new CharacterAnimationState();
            }
            view.Canvas.enabled = false;
            using (var capture = new CanvasCapture(closeupCanvas, game, 1800, 560))
            {
                for (int frame = 0; frame < 120; frame++)
                {
                    double time = frame / 20.0;
                    for (int lane = 0; lane < closeups.Length; lane++)
                    {
                        if (frame == 20 || frame == 28 || frame == 36) closeupStates[lane].Hit(time);
                        if (frame == 44) closeupStates[lane].SetHolding(true, time);
                        if (frame == 70) closeupStates[lane].SetHolding(false, time);
                        if (frame == 86) closeupStates[lane].Miss(time);
                        closeups[lane].Pose = closeupStates[lane].Evaluate(time, 120, lane);
                    }
                    capture.Save(Path.Combine(directory, "closeup-" + frame.ToString("D3") + ".png"));
                }
                foreach (string expression in new[] { "rest", "happy", "miss", "blink" })
                {
                    foreach (var graphic in closeups)
                    {
                        CharacterPose pose = CharacterPose.Rest;
                        if (expression == "happy") { pose.Smile = 1; pose.MouthOpen = 0.7f; }
                        if (expression == "miss") { pose.Frown = 1; pose.MouthOpen = 0.12f; }
                        if (expression == "blink") pose.Blink = 1;
                        graphic.Pose = pose;
                    }
                    capture.Save(Path.Combine(directory, "closeup-" + expression + ".png"));
                }
            }
            Object.Destroy(closeupRoot);
            foreach (var material in closeupMaterials) Object.Destroy(material);
            view.Canvas.enabled = true;
        }

        private sealed class CanvasCapture : IDisposable
        {
            private readonly Canvas canvas;
            private readonly GameObject cameraObject;
            private readonly Camera camera;
            private readonly RenderTexture target;
            private readonly Texture2D image;
            private readonly RenderMode originalMode;
            private readonly Camera originalCamera;

            public CanvasCapture(Canvas canvas, RhythmGameController game, int width, int height)
            {
                this.canvas = canvas;
                originalMode = canvas.renderMode;
                originalCamera = canvas.worldCamera;
                cameraObject = new GameObject("Animation verification camera", typeof(Camera));
                camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                target = new RenderTexture(width, height, 24);
                target.Create();
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                game.SendMessage("RefreshLayout");
                Canvas.ForceUpdateCanvases();
                image = new Texture2D(width, height, TextureFormat.RGB24, false);
            }

            public void Save(string path)
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(path, image.EncodeToPNG());
            }

            public void Dispose()
            {
                canvas.renderMode = originalMode;
                canvas.worldCamera = originalCamera;
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(image);
                Object.Destroy(cameraObject);
            }
        }
    }
}
