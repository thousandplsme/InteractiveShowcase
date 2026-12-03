using System.Collections;
using System.Linq;
using System.Net.Sockets;
using InteractiveShowcase.Tests;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace InteractiveShowcase.Prototype4.Tests
{
    public sealed class DrawingSceneTests
    {
        private const string ScenePath = "Assets/Prototype4/Scenes/Prototype4.unity";

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void D04_MappedMarkerKeepsDirectionAndTrailClipsAtEdges(bool mirror, bool flip)
        {
            var drawing = new GameObject("Drawing", typeof(RectTransform), typeof(DrawingTrailGraphic));
            var cursor = new GameObject("Cursor", typeof(RectTransform));
            try
            {
                var graphic = drawing.GetComponent<DrawingTrailGraphic>();
                var rect = graphic.rectTransform;
                rect.sizeDelta = new Vector2(400, 200);
                rect.localPosition = new Vector3(60, 30);
                graphic.Bind(new DrawingTrail(DrawingSettings.Load()));
                cursor.transform.position = rect.TransformPoint(FaceFollower.MapPosition(rect.rect, .25f, .75f, mirror, flip));
                var point = graphic.MarkerPosition(cursor.GetComponent<RectTransform>());
                Assert.AreEqual(new Vector2(mirror ? 100 : -100, flip ? -50 : 50), point);
                Assert.AreEqual(new Vector2(194, -94), graphic.ClampPoint(new Vector2(999, -999)));
            }
            finally
            {
                Object.DestroyImmediate(cursor);
                Object.DestroyImmediate(drawing);
            }
        }

        [Test]
        public void D04_SavedSceneHasDrawingBindingsAndFont()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var controller = new SerializedObject(PrototypeTestScene.Component<DrawingController>(scene));
                foreach (string field in new[] { "receiver", "marker", "graphic", "instruction" })
                    Assert.NotNull(controller.FindProperty(field).objectReferenceValue, field);
                var marker = PrototypeTestScene.Component<CircleMarker>(scene);
                var graphic = PrototypeTestScene.Component<DrawingTrailGraphic>(scene);
                Assert.AreSame(marker.GetComponentInParent<Canvas>(true), graphic.GetComponentInParent<Canvas>(true));
                Assert.Less(graphic.transform.GetSiblingIndex(), marker.transform.GetSiblingIndex());
                Assert.False(graphic.raycastTarget);
                var font = ((TMP_Text)controller.FindProperty("instruction").objectReferenceValue).font;
                Assert.True(font.HasCharacters(DrawingController.Offline + DrawingController.Invite + DrawingController.Drawing
                    + DrawingController.Privacy, out uint[] _, false, false));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [UnityTest]
        public IEnumerator D05_ActualUdpDrawsFadesAndRecovers()
        {
            PrototypeTestScene.Prepare();
            yield return new EnterPlayMode();
            yield return VerifyDrawing();
        }

        private static IEnumerator VerifyDrawing()
        {
            var clone = PrototypeTestScene.Clone(ScenePath, out int port);
            yield return null;
            var graphic = clone.GetComponentInChildren<DrawingTrailGraphic>();
            var controller = clone.GetComponentInChildren<DrawingController>();
            var receiver = clone.GetComponentInChildren<UdpVisionReceiver>();
            var marker = clone.GetComponentInChildren<CircleMarker>(true);
            var trail = graphic.Trail;
            using var sender = new UdpClient();
            byte[] left = PrototypeTestScene.Face(.25f, .25f);
            byte[] right = PrototypeTestScene.Face(.7f, .7f);
            byte[] far = PrototypeTestScene.Face(.92f, .15f);
            byte[] absent = PrototypeTestScene.Absent;

            yield return PrototypeTestScene.Until(sender, port, left, () => controller.State == DrawingState.Qualifying, "Start qualifying");
            Assert.Zero(trail.Count);
            yield return PrototypeTestScene.Until(sender, port, left, () => trail.Count > 0, "First point");
            Assert.AreEqual(DrawingState.Drawing, controller.State);
            Assert.AreEqual(graphic.MarkerPosition(marker.rectTransform), trail[0].Position);

            yield return PrototypeTestScene.Until(sender, port, right, () => trail.Count >= 3, "Smoothed marker draws a path");
            Assert.True(trail[1].JoinsPrevious);
            Canvas.ForceUpdateCanvases();
            var mesh = graphic.canvasRenderer.GetMesh();
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.vertexCount, Is.GreaterThan(20));
            var rect = graphic.rectTransform.rect;
            Assert.True(mesh.vertices.All(vertex => vertex.x >= rect.xMin - .01f && vertex.x <= rect.xMax + .01f &&
                vertex.y >= rect.yMin - .01f && vertex.y <= rect.yMax + .01f));

            yield return PrototypeTestScene.Until(sender, port, absent, () => receiver.State == UdpVisionReceiver.ReceptionState.NoFace, "NoFace received");
            int count = trail.Count;
            double shortPause = Time.realtimeSinceStartupAsDouble + .15;
            yield return PrototypeTestScene.Until(sender, port, absent, () => Time.realtimeSinceStartupAsDouble >= shortPause, "Brief face loss");
            Assert.AreEqual(count, trail.Count);
            Assert.False(marker.gameObject.activeSelf);
            yield return PrototypeTestScene.Until(sender, port, far, () => trail.Count > count, "Reentry starts a stroke");
            Assert.False(trail[count].JoinsPrevious);

            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == DrawingState.Idle, "Normal exit");
            Assert.That(trail.Count, Is.GreaterThan(0), "Ink must linger after normal exit");
            yield return PrototypeTestScene.Until(sender, port, absent, () => trail.Count == 0, "Ink expires");

            yield return PrototypeTestScene.Until(sender, port, left, () => trail.Count > 0, "Ready to draw again");
            graphic.enabled = false;
            Assert.Zero(trail.Count);
            graphic.enabled = true;
            yield return PrototypeTestScene.Until(sender, port, far, () => trail.Count > 0, "Graphic resumes with fresh ink");
            yield return PrototypeTestScene.Until(sender, port, null, () => controller.State == DrawingState.Offline, "UDP timeout");
            Assert.Zero(trail.Count);

            yield return PrototypeTestScene.Until(sender, port, far, () => trail.Count > 0, "Fresh ink after timeout");
            Assert.False(trail[0].JoinsPrevious);
            controller.enabled = false;
            Assert.Zero(trail.Count);
            Assert.Null(graphic.Trail);
        }

        [UnityTearDown]
        public IEnumerator Restore() => PrototypeTestScene.Restore();
    }
}
