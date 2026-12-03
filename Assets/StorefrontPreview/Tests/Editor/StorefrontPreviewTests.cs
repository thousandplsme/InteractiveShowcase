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
using Phase = InteractiveShowcase.StorefrontPreview.StorefrontPreviewController.Phase;

namespace InteractiveShowcase.StorefrontPreview.Tests
{
    public sealed class StorefrontPreviewTests
    {
        [Test]
        public void SavedSceneHasBindingsAndJapaneseGlyphs()
        {
            var scene = EditorSceneManager.OpenPreviewScene(StorefrontPreviewController.ScenePath);
            try
            {
                var controller = PrototypeTestScene.Component<StorefrontPreviewController>(scene);
                var fields = new SerializedObject(controller);
                foreach (string name in new[] { "receiver", "headline", "hint", "figure", "halo", "greetingSparkles" })
                    Assert.NotNull(fields.FindProperty(name).objectReferenceValue, name);

                var texts = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TMP_Text>(true)).ToArray();
                Assert.AreEqual(3, texts.Length);
                string content = string.Concat(StorefrontPreviewController.InviteTitle, StorefrontPreviewController.InviteHint,
                    StorefrontPreviewController.GreetingTitle, StorefrontPreviewController.GreetingHint,
                    StorefrontPreviewController.OfflineTitle, StorefrontPreviewController.OfflineHint,
                    StorefrontPreviewController.Privacy).Replace("\n", "");
                foreach (var text in texts)
                    Assert.True(text.font.HasCharacters(content, out uint[] missing, false, false),
                        "Missing glyphs: " + string.Join(", ", missing ?? System.Array.Empty<uint>()));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [UnityTest]
        public IEnumerator UdpShowsInvitationAndGreetingAndRecovers()
        {
            PrototypeTestScene.Prepare();
            yield return new EnterPlayMode();
            yield return VerifyGreeting();
        }

        private static IEnumerator VerifyGreeting()
        {
            var clone = PrototypeTestScene.Clone(StorefrontPreviewController.ScenePath, out int port);
            yield return null;
            Assert.IsTrue(clone != null, "The isolated scene clone remains loaded.");
            var controller = clone.GetComponentInChildren<StorefrontPreviewController>();
            var receiver = clone.GetComponentInChildren<UdpVisionReceiver>();
            var fields = new SerializedObject(controller);
            var headline = (TMP_Text)fields.FindProperty("headline").objectReferenceValue;
            var figure = (RectTransform)fields.FindProperty("figure").objectReferenceValue;
            var sparkles = (RectTransform)fields.FindProperty("greetingSparkles").objectReferenceValue;
            using var sender = new UdpClient();
            var found = PrototypeTestScene.Face(.42f, .56f);
            var absent = PrototypeTestScene.Absent;

            Assert.AreEqual(Phase.Offline, controller.State);
            Assert.AreEqual(StorefrontPreviewController.OfflineTitle, headline.text);
            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == Phase.Invite, "Invitation");
            Assert.AreEqual(StorefrontPreviewController.InviteTitle, headline.text);
            Assert.False(sparkles.gameObject.activeSelf);

            yield return PrototypeTestScene.Until(sender, port, found, () => controller.State == Phase.Greeting, "Greeting");
            Assert.AreEqual(StorefrontPreviewController.GreetingTitle, headline.text);
            Assert.True(sparkles.gameObject.activeSelf);
            float y = figure.anchoredPosition.y;
            yield return PrototypeTestScene.Until(sender, port, found,
                () => Mathf.Abs(figure.anchoredPosition.y - y) > 8, "Visible character motion");

            yield return PrototypeTestScene.Until(sender, port, absent,
                () => receiver.State == UdpVisionReceiver.ReceptionState.NoFace, "Brief missed detection");
            Assert.AreEqual(Phase.Greeting, controller.State);
            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == Phase.Invite, "Normal exit");
            Assert.False(sparkles.gameObject.activeSelf);

            yield return PrototypeTestScene.Until(sender, port, found, () => controller.State == Phase.Greeting, "Second greeting");
            yield return PrototypeTestScene.Until(sender, port, null, () => controller.State == Phase.Offline, "UDP timeout");
            Assert.False(sparkles.gameObject.activeSelf);
            yield return PrototypeTestScene.Until(sender, port, found, () => controller.State == Phase.Greeting, "Reconnect");
        }

        [UnityTearDown]
        public IEnumerator Restore() => PrototypeTestScene.Restore();
    }
}
