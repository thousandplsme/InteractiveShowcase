using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using InteractiveShowcase.Prototype2;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace InteractiveShowcase.Prototype3.Tests
{
    public sealed class FortuneSceneTests
    {
        private const string ScenePath = "Assets/Prototype3/Scenes/Prototype3.unity";
        private const string RestoreKey = "InteractiveShowcase.P3.Restore";
        private static readonly byte[] Face = Encoding.UTF8.GetBytes("{\"faceDetected\":true,\"x\":0.25,\"y\":0.75,\"size\":0.3}");
        private static readonly byte[] Absent = Encoding.UTF8.GetBytes("{\"faceDetected\":false}");
        [System.Serializable] private sealed class SavedScenes { public SceneSetup[] scenes; }

        [Test]
        public void O05_SavedSceneHasBindingsJapaneseGlyphsAndRoomForResults()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var roots = scene.GetRootGameObjects();
                var controller = roots.SelectMany(root => root.GetComponentsInChildren<FortuneController>(true)).Single();
                Assert.False(roots.Any(root => root.GetComponentInChildren<SlotController>(true) != null));
                var references = new SerializedObject(controller);
                foreach (string field in new[] { "receiver", "marker", "instruction", "display", "message" })
                    Assert.NotNull(references.FindProperty(field).objectReferenceValue, field);
                var center = (TMP_Text)references.FindProperty("display").objectReferenceValue;
                var message = (TMP_Text)references.FindProperty("message").objectReferenceValue;
                var header = (TMP_Text)references.FindProperty("instruction").objectReferenceValue;
                var labels = roots.SelectMany(root => root.GetComponentsInChildren<TMP_Text>(true)).ToArray();
                Assert.AreEqual(4, labels.Length);
                Assert.False(center.gameObject.activeSelf);
                Assert.False(message.gameObject.activeSelf);

                var results = FortuneSettings.Load().Results.Select(result => result.Name);
                foreach (var label in labels)
                {
                    Assert.NotNull(label.GetComponent<CanvasRenderer>(), label.name);
                    Assert.NotNull(label.font.material.shader, label.name);
                    Assert.AreSame(label.font.material, label.fontSharedMaterial, label.name);
                    var scaler = label.GetComponentInParent<UnityEngine.UI.CanvasScaler>(true);
                    Assert.NotNull(scaler, label.name);
                    var rect = label.rectTransform;
                    var span = rect.anchorMax - rect.anchorMin;
                    Assert.Greater(span.x, 0, label.name);
                    Assert.Greater(span.y, 0, label.name);
                    IEnumerable<string> texts;
                    if (label == center) texts = SlotController.Symbols.Concat(results);
                    else if (label == message) texts = new[] { SlotController.StartingText };
                    else if (label == header) texts = new[] { SlotController.Invite, SlotController.OfflineText, SlotController.ExitText };
                    else texts = new[] { label.text };
                    foreach (string value in texts)
                    {
                        Assert.True(label.font.HasCharacters(value, out uint[] missing, false, false),
                            $"{label.name}: {value} (missing: {missing?.Length ?? 0})");
                        foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1366, 768), new Vector2(1280, 800) })
                        {
                            var reference = scaler.referenceResolution;
                            float width = size.x / reference.x;
                            float height = size.y / reference.y;
                            float scale = Mathf.Pow(width, 1 - scaler.matchWidthOrHeight) * Mathf.Pow(height, scaler.matchWidthOrHeight);
                            Vector2 preferred = label.GetPreferredValues(value) * scale;
                            Vector2 available = Vector2.Scale(span, size);
                            Assert.LessOrEqual(preferred.x, available.x, $"{label.name}: {value}");
                            Assert.LessOrEqual(preferred.y, available.y, $"{label.name}: {value}");
                        }
                    }
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [UnityTest]
        public IEnumerator O03_O06_RealUdpDisplaysAllFortunesAndRecovers()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) Assert.False(SceneManager.GetSceneAt(i).isDirty);
            SessionState.SetString(RestoreKey, JsonUtility.ToJson(new SavedScenes { scenes = EditorSceneManager.GetSceneManagerSetup() }));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return VerifyPlayback();
        }

        // Keep the injected draw's captured variables inside Play mode's reloaded domain.
        private static IEnumerator VerifyPlayback()
        {
            int port;
            using (var reservation = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = ((IPEndPoint)reservation.Client.LocalEndPoint).Port;
            var clone = CloneScene(port);
            yield return null;
            var controller = clone.GetComponentInChildren<FortuneController>();
            var marker = clone.GetComponentInChildren<CircleMarker>(true);
            var references = new SerializedObject(controller);
            var label = (TMP_Text)references.FindProperty("display").objectReferenceValue;
            var status = (TMP_Text)references.FindProperty("message").objectReferenceValue;
            Assert.True(controller.SettingsValid);
            var tickets = new[] { 0, 10, 70, 99 };
            int draws = 0;
            controller.Initialize(drawTicket: total =>
            {
                Assert.AreEqual(100, total);
                return tickets[draws++];
            });

            float previousScale = Time.timeScale;
            Time.timeScale = 0;
            try
            {
                using var sender = new UdpClient();
                yield return Until(sender, port, Absent, controller, SlotState.Idle);
                Assert.Zero(draws);
                yield return Until(sender, port, Face, controller, SlotState.Starting);
                Assert.True(status.gameObject.activeSelf);
                Assert.AreEqual(SlotController.StartingText, status.text);
                Assert.True(marker.isActiveAndEnabled);
                yield return Until(sender, port, Face, controller, SlotState.Spinning);
                Assert.Contains(controller.DisplayedText, SlotController.Symbols);

                // A real NoFace packet during spinning must still produce the same draw.
                yield return Until(sender, port, Absent, controller, SlotState.Result);
                AssertResult(controller, label, status, "daikichi", "大吉");
                Assert.False(marker.isActiveAndEnabled);
                yield return Until(sender, port, Absent, controller, SlotState.Idle);
                Assert.AreEqual(1, draws);

                yield return Until(sender, port, Face, controller, SlotState.Result);
                AssertResult(controller, label, status, "chukichi", "中吉");
                yield return Until(sender, port, Face, controller, SlotState.AwaitExit);
                Assert.AreEqual(2, draws);
                yield return Until(sender, port, Absent, controller, SlotState.Idle);

                yield return Until(sender, port, Face, controller, SlotState.Result);
                AssertResult(controller, label, status, "shokichi", "小吉");
                yield return Until(sender, port, null, controller, SlotState.Offline);
                Assert.IsEmpty(controller.DisplayedText);
                Assert.Null(controller.SelectedId);
                Assert.False(marker.isActiveAndEnabled);
                Assert.AreEqual(3, draws);

                yield return Until(sender, port, Face, controller, SlotState.Qualifying);
                Assert.AreEqual(3, draws);
                yield return Until(sender, port, Face, controller, SlotState.Starting);
                Assert.AreEqual("shokichi", controller.SelectedId);
                Assert.AreEqual(4, draws);
                Assert.AreEqual(draws, controller.StartCount);
            }
            finally { Time.timeScale = previousScale; }
        }

        private static void AssertResult(FortuneController controller, TMP_Text label, TMP_Text status, string id, string name)
        {
            Assert.AreEqual(id, controller.SelectedId);
            Assert.AreEqual(name, controller.DisplayedText);
            Assert.False(status.gameObject.activeSelf);
            label.ForceMeshUpdate();
            Assert.AreEqual(name.Length, label.textInfo.characterCount);
            for (int i = 0; i < name.Length; i++) Assert.True(label.textInfo.characterInfo[i].isVisible, name);
        }

        private static GameObject CloneScene(int port)
        {
            var preview = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var container = new GameObject("Isolated P3");
                container.SetActive(false);
                SceneManager.MoveGameObjectToScene(container, preview);
                foreach (var root in preview.GetRootGameObjects())
                    if (root != container) root.transform.SetParent(container.transform, true);
                var clone = Object.Instantiate(container);
                SceneManager.MoveGameObjectToScene(clone, SceneManager.GetActiveScene());
                var receiver = new SerializedObject(clone.GetComponentInChildren<UdpVisionReceiver>(true));
                receiver.FindProperty("useSharedSettings").boolValue = false;
                receiver.FindProperty("port").intValue = port;
                receiver.FindProperty("timeoutSeconds").floatValue = .5f;
                receiver.ApplyModifiedPropertiesWithoutUndo();
                clone.SetActive(true);
                return clone;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        private static IEnumerator Until(UdpClient sender, int port, byte[] payload, FortuneController controller, SlotState expected)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 9;
            while (controller.State != expected && Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (payload != null) sender.Send(payload, payload.Length, "127.0.0.1", port);
                yield return null;
            }
            Assert.AreEqual(expected, controller.State, $"At draw {controller.StartCount}: {controller.DisplayedText}");
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
            string json = SessionState.GetString(RestoreKey, "");
            SessionState.EraseString(RestoreKey);
            if (json.Length == 0) yield break;
            var saved = JsonUtility.FromJson<SavedScenes>(json).scenes;
            if (saved.Length > 0 && !string.IsNullOrEmpty(saved[0].path)) EditorSceneManager.RestoreSceneManagerSetup(saved);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
