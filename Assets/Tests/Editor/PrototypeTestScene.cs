using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace InteractiveShowcase.Tests
{
    public static class PrototypeTestScene
    {
        private const string RestoreKey = "InteractiveShowcase.PrototypeTestScene.Restore";
        [Serializable] private sealed class SavedScenes { public SceneSetup[] scenes; }

        public static readonly byte[] Absent = Encoding.UTF8.GetBytes("{\"faceDetected\":false}");
        public static byte[] Face(float x, float y) => Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"{{\"faceDetected\":true,\"x\":{x},\"y\":{y},\"size\":0.3}}"));

        public static void Prepare()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) Assert.False(SceneManager.GetSceneAt(i).isDirty);
            SessionState.SetString(RestoreKey, JsonUtility.ToJson(new SavedScenes { scenes = EditorSceneManager.GetSceneManagerSetup() }));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        public static T Component<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        public static GameObject Clone(string path, out int port)
        {
            using (var reservation = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = ((IPEndPoint)reservation.Client.LocalEndPoint).Port;

            var preview = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var container = new GameObject("Isolated prototype");
                container.SetActive(false);
                SceneManager.MoveGameObjectToScene(container, preview);
                foreach (var root in preview.GetRootGameObjects())
                    if (root != container) root.transform.SetParent(container.transform, true);

                var clone = UnityEngine.Object.Instantiate(container);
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

        public static IEnumerator Until(UdpClient sender, int port, byte[] payload, Func<bool> reached, string description, double timeout = 9)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + timeout;
            while (!reached() && Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (payload != null) sender.Send(payload, payload.Length, "127.0.0.1", port);
                yield return null;
            }
            Assert.True(reached(), description);
        }

        public static IEnumerator Restore()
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
