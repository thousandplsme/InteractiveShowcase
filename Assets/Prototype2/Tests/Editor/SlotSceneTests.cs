using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace InteractiveShowcase.Prototype2.Tests
{
    public sealed class SlotSceneTests
    {
        const string ScenePath = "Assets/Prototype2/Scenes/Prototype2.unity";
        const string RestoreKey = "InteractiveShowcase.P2.Restore";
        const string Face = "{\"faceDetected\":true,\"x\":0.25,\"y\":0.75,\"size\":0.3}";
        const string Absent = "{\"faceDetected\":false}";
        [System.Serializable] private sealed class SavedScenes { public SceneSetup[] scenes; }

        [Test]
        public void T11_SavedSceneGlyphsAndReferences()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                int texts = 0, controllers = 0;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var c in root.GetComponentsInChildren<SlotController>(true))
                    {
                        controllers++;
                        var serialized = new SerializedObject(c);
                        foreach (string field in new[] { "receiver", "marker", "instruction", "symbol", "message" })
                            Assert.NotNull(serialized.FindProperty(field).objectReferenceValue, field);
                    }
                    foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                    {
                        texts++;
                        Assert.NotNull(text.GetComponent<CanvasRenderer>());
                        Assert.NotNull(text.font.material.shader);
                        string content = SlotController.Invite + SlotController.StartingText + SlotController.ResultText
                            + SlotController.OfflineText + SlotController.ExitText + SlotController.Privacy + string.Concat(SlotController.Symbols);
                        Assert.True(text.font.HasCharacters(content, out uint[] missing, false, false));
                        var rect = text.rectTransform;
                        Assert.Greater(rect.anchorMax.x, rect.anchorMin.x);
                        Assert.Greater(rect.anchorMax.y, rect.anchorMin.y);
                        foreach (var size in new[] { new Vector2(1920,1080), new Vector2(1366,768), new Vector2(1280,800) })
                        {
                            string value = text.name == "Message" ? SlotController.ResultText : text.name == "Symbol" ? "★" : text.text;
                            Vector2 preferred = text.GetPreferredValues(value) * Mathf.Sqrt(size.x / 1920f * size.y / 1080f);
                            Vector2 available = Vector2.Scale(rect.anchorMax - rect.anchorMin, size);
                            Assert.LessOrEqual(preferred.x, available.x, text.name);
                            Assert.LessOrEqual(preferred.y, available.y, text.name);
                        }
                    }
                }
                Assert.AreEqual(4, texts); Assert.AreEqual(1, controllers);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void CloneScene(int port)
        {
            var preview = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var container = new GameObject("Isolated P2"); container.SetActive(false);
                SceneManager.MoveGameObjectToScene(container, preview);
                foreach (var root in preview.GetRootGameObjects())
                    if (root != container) root.transform.SetParent(container.transform, true);
                var clone = Object.Instantiate(container);
                SceneManager.MoveGameObjectToScene(clone, SceneManager.GetActiveScene());
                foreach (var receiver in clone.GetComponentsInChildren<UdpVisionReceiver>(true))
                {
                    var serialized = new SerializedObject(receiver);
                    serialized.FindProperty("useSharedSettings").boolValue = false;
                    serialized.FindProperty("port").intValue = port;
                    serialized.FindProperty("timeoutSeconds").floatValue = .15f;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                clone.SetActive(true);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        private static IEnumerator Pump(UdpClient sender, int port, double seconds, string payload)
        {
            double end = Time.realtimeSinceStartupAsDouble + seconds;
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            do { sender.Send(bytes, bytes.Length, "127.0.0.1", port); yield return null; }
            while (Time.realtimeSinceStartupAsDouble < end);
            yield return null;
        }

        [UnityTest]
        public IEnumerator T10_T12_ActualUdpAndPresentation()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) Assert.False(SceneManager.GetSceneAt(i).isDirty);
            SessionState.SetString(RestoreKey, JsonUtility.ToJson(new SavedScenes { scenes = EditorSceneManager.GetSceneManagerSetup() }));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            int port;
            using (var reservation = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = ((IPEndPoint)reservation.Client.LocalEndPoint).Port;
            CloneScene(port); yield return null;
            var controller = Object.FindFirstObjectByType<SlotController>();
            var marker = Object.FindFirstObjectByType<CircleMarker>(FindObjectsInactive.Include);
            Directory.CreateDirectory("TestResults/prototype2");
            string path = Path.GetFullPath("TestResults/prototype2/fast-settings.json");
            File.WriteAllText(path, JsonUtility.ToJson(new SlotSettings { detectionHoldSeconds=.1, startingSeconds=.1,
                spinSeconds=.6, resultSeconds=.3, exitHoldSeconds=.15, idleIntervalSeconds=.15,
                fastIntervalSeconds=.05, slowIntervalSeconds=.1 }));
            controller.Initialize(path);
            bool background = Application.runInBackground;
            float scale = Time.timeScale;
            Application.runInBackground = true; Time.timeScale = 0;
            using (var sender = new UdpClient())
            {
                try
                {
                    yield return Pump(sender, port, .25, Absent);
                    Assert.AreEqual(SlotState.Idle, controller.State); Assert.Zero(controller.StartCount);
                    yield return Pump(sender, port, .25, Face);
                    Assert.AreEqual(SlotState.Spinning, controller.State); Assert.True(marker.isActiveAndEnabled);
                    Vector2 point = marker.rectTransform.anchoredPosition;
                    Assert.Greater(point.x, 0); Assert.Less(point.y, 0);
                    yield return Pump(sender, port, .4, Absent);
                    Assert.AreEqual(SlotState.Spinning, controller.State); Assert.False(marker.isActiveAndEnabled);
                    yield return Pump(sender, port, .2, Face);
                    Assert.AreEqual(SlotState.Result, controller.State); Assert.AreEqual("★", controller.DisplayedSymbol);
                    Assert.AreEqual(SlotController.ResultText, controller.DisplayedMessage);
                    foreach (var text in Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
                    { text.ForceMeshUpdate(); if (text.text.Length > 0) Assert.Greater(text.textInfo.meshInfo[0].vertexCount, 0); }
                    yield return Pump(sender, port, .5, Face);
                    Assert.AreEqual(SlotState.AwaitExit, controller.State); Assert.AreEqual(1, controller.StartCount);
                    Assert.AreEqual("", controller.DisplayedMessage);
                    yield return Pump(sender, port, .25, Absent);
                    Assert.AreEqual(SlotState.Idle, controller.State);
                    yield return Pump(sender, port, .25, Face);
                    Assert.AreEqual(2, controller.StartCount);
                    // Stop transmissions without a final NoFace: actual receive timeout.
                    double end = Time.realtimeSinceStartupAsDouble + .3;
                    while (Time.realtimeSinceStartupAsDouble < end) yield return null;
                    Assert.AreEqual(SlotState.Offline, controller.State); Assert.False(marker.isActiveAndEnabled);
                    Assert.AreEqual("", controller.DisplayedMessage);
                    yield return Pump(sender, port, .25, Absent);
                    Assert.AreEqual(SlotState.Idle, controller.State);
                    controller.enabled = false; yield return null; controller.enabled = true;
                    Assert.Zero(controller.StartCount);
                    // One complete cycle with production durations, including a normal exit.
                    yield return Pump(sender, port, 4.6, Face);
                    Assert.AreEqual(SlotState.Result, controller.State); Assert.AreEqual(1, controller.StartCount);
                    Assert.AreEqual("★", controller.DisplayedSymbol);
                    yield return Pump(sender, port, 3.1, Absent);
                    Assert.AreEqual(SlotState.Idle, controller.State); Assert.AreEqual("", controller.DisplayedMessage);
                    LogAssert.Expect(LogType.Error, "Prototype 2 settings unavailable: FileNotFoundException");
                    controller.Initialize(path + ".missing");
                    yield return Pump(sender, port, .25, Face);
                    Assert.False(controller.SettingsValid); Assert.AreEqual(SlotState.Offline, controller.State);
                    Assert.True(marker.isActiveAndEnabled); Assert.AreEqual("", controller.DisplayedMessage);
                }
                finally { Time.timeScale = scale; Application.runInBackground = background; }
            }
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
            string json = SessionState.GetString(RestoreKey, "");
            SessionState.EraseString(RestoreKey);
            if (json.Length > 0)
            {
                var saved = JsonUtility.FromJson<SavedScenes>(json).scenes;
                if (saved.Length > 0 && !string.IsNullOrEmpty(saved[0].path)) EditorSceneManager.RestoreSceneManagerSetup(saved);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
