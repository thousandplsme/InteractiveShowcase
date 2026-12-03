using System.Collections;
using System.Linq;
using System.Net.Sockets;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Tests;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace InteractiveShowcase.Prototype5.Tests
{
    public sealed class GachaSceneTests
    {
        private const string ScenePath = "Assets/Prototype5/Scenes/Prototype5.unity";

        [Test]
        public void G04_SavedSceneHasBindingsAndRoomForAllArtAndLabels() => VerifySavedScene(null);

        internal static void VerifySavedScene(string settingsPath)
        {
            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var controller = PrototypeTestScene.Component<GachaController>(scene);
                var references = new SerializedObject(controller);
                foreach (string field in new[] { "receiver", "marker", "artwork", "instruction", "caption", "rarity" })
                    Assert.NotNull(references.FindProperty(field).objectReferenceValue, field);
                var art = (UnityEngine.UI.Image)references.FindProperty("artwork").objectReferenceValue;
                var header = (TMP_Text)references.FindProperty("instruction").objectReferenceValue;
                var caption = (TMP_Text)references.FindProperty("caption").objectReferenceValue;
                var rarity = (TMP_Text)references.FindProperty("rarity").objectReferenceValue;
                var privacy = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TMP_Text>(true))
                    .Single(label => label.name == "Privacy");
                Assert.True(art.preserveAspect);
                Assert.False(art.raycastTarget);
                Assert.False(art.gameObject.activeSelf);
                Assert.Greater(art.rectTransform.anchorMin.y, caption.rectTransform.anchorMax.y);
                Assert.Greater(caption.rectTransform.anchorMin.y, rarity.rectTransform.anchorMax.y);
                var artSpan = art.rectTransform.anchorMax - art.rectTransform.anchorMin;
                var results = GachaSettings.Load(settingsPath).Results;
                foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1366, 768), new Vector2(1280, 800) })
                {
                    Vector2 artBounds = Vector2.Scale(artSpan, size);
                    Assert.That(Mathf.Min(artBounds.x, artBounds.y), Is.GreaterThanOrEqualTo(300f));
                    AssertFits(header, GachaController.Invite, size);
                    AssertFits(header, SlotController.OfflineText, size);
                    AssertFits(header, SlotController.ExitText, size);
                    AssertFits(caption, SlotController.StartingText, size);
                    AssertFits(privacy, SlotController.Privacy, size);
                    foreach (var result in results)
                    {
                        AssertFits(caption, result.Name, size);
                        if (result.Rarity.Length > 0) AssertFits(rarity, result.Rarity, size);
                    }
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void AssertFits(TMP_Text label, string text, Vector2 size)
        {
            Assert.True(label.font.HasCharacters(text, out uint[] _, false, false), text);
            Assert.AreSame(label.font.material, label.fontSharedMaterial, text);
            var scaler = label.GetComponentInParent<UnityEngine.UI.CanvasScaler>(true);
            float scale = Mathf.Pow(size.x / scaler.referenceResolution.x, 1 - scaler.matchWidthOrHeight)
                * Mathf.Pow(size.y / scaler.referenceResolution.y, scaler.matchWidthOrHeight);
            Vector2 preferred = label.GetPreferredValues(text) * scale;
            Vector2 available = Vector2.Scale(label.rectTransform.anchorMax - label.rectTransform.anchorMin, size);
            Assert.LessOrEqual(preferred.x, available.x, text);
            Assert.LessOrEqual(preferred.y, available.y, text);
        }

        [UnityTest]
        public IEnumerator G03_G04_ActualUdpDisplaysAllResultsAndRestarts()
        {
            PrototypeTestScene.Prepare();
            yield return new EnterPlayMode();
            yield return VerifyPlayback(null);
        }

        internal static IEnumerator VerifyPlayback(string settingsPath)
        {
            var settings = GachaSettings.Load(settingsPath);
            if (settingsPath != null && !System.IO.File.Exists("config/prototype5.json"))
                LogAssert.Expect(LogType.Error, "Prototype 5 settings unavailable: FileNotFoundException");
            var clone = PrototypeTestScene.Clone(ScenePath, out int port);
            yield return null;
            var controller = clone.GetComponentInChildren<GachaController>();
            var references = new SerializedObject(controller);
            var art = (UnityEngine.UI.Image)references.FindProperty("artwork").objectReferenceValue;
            var caption = (TMP_Text)references.FindProperty("caption").objectReferenceValue;
            var rarity = (TMP_Text)references.FindProperty("rarity").objectReferenceValue;
            var results = settings.Results;
            var tickets = new[] { 0, results[0].Weight, results[0].Weight + results[1].Weight, 0 };
            int draws = 0;
            controller.Initialize(settingsPath, drawTicket: total =>
            {
                Assert.AreEqual(settings.Lottery.TotalWeight, total);
                return tickets[draws++];
            });

            using var sender = new UdpClient();
            byte[] face = PrototypeTestScene.Face(.25f, .75f);
            byte[] absent = PrototypeTestScene.Absent;
            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == SlotState.Idle, "Idle after first packet");
            Assert.Zero(draws);
            var idleArt = art.sprite;
            Assert.NotNull(idleArt);
            yield return PrototypeTestScene.Until(sender, port, absent, () => art.sprite != idleArt, "Idle changes art");
            Assert.False(caption.gameObject.activeSelf);
            Assert.False(rarity.gameObject.activeSelf);

            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.Starting, "Start reaction");
            Assert.AreEqual(SlotController.StartingText, caption.text);
            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.Spinning, "Spin after start");
            Assert.False(caption.gameObject.activeSelf);
            Assert.NotNull(art.sprite);
            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == SlotState.Result, "Normal face exit completes");
            AssertResult(results[0], controller, art, caption, rarity);
            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == SlotState.Idle, "Return to idle");
            Assert.AreEqual(1, draws);

            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.Result, "Second result");
            AssertResult(results[1], controller, art, caption, rarity);
            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.AwaitExit, "Remain awaiting exit");
            Assert.AreEqual(2, draws);
            yield return PrototypeTestScene.Until(sender, port, absent, () => controller.State == SlotState.Idle, "Rearm on exit");

            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.Result, "Third result");
            AssertResult(results[2], controller, art, caption, rarity);
            yield return PrototypeTestScene.Until(sender, port, null, () => controller.State == SlotState.Offline, "Receiver timeout");
            Assert.False(art.gameObject.activeSelf);
            Assert.Null(art.sprite);
            Assert.False(caption.gameObject.activeSelf);
            Assert.False(rarity.gameObject.activeSelf);
            Assert.Null(controller.SelectedId);

            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.Qualifying, "Qualify again after disconnect");
            Assert.AreEqual(3, draws);
            yield return PrototypeTestScene.Until(sender, port, face, () => controller.State == SlotState.Starting, "Draw again after recovery");
            Assert.AreEqual(results[0].Id, controller.SelectedId);
            Assert.AreEqual(4, draws);
            Assert.AreEqual(draws, controller.StartCount);
        }

        private static void AssertResult(GachaSettings.Result result, GachaController controller, UnityEngine.UI.Image art, TMP_Text caption, TMP_Text rarity)
        {
            Assert.AreEqual(result.Id, controller.SelectedId);
            Assert.True(art.isActiveAndEnabled);
            Assert.AreSame(result.Art, art.sprite);
            Canvas.ForceUpdateCanvases();
            var mesh = art.canvasRenderer.GetMesh();
            Assert.NotNull(mesh);
            Assert.That(mesh.vertexCount, Is.GreaterThanOrEqualTo(4));
            Assert.That(mesh.bounds.size.x, Is.EqualTo(mesh.bounds.size.y).Within(.1f));
            AssertDrawn(caption, result.Name);
            if (result.Rarity.Length > 0) AssertDrawn(rarity, result.Rarity);
            else Assert.False(rarity.gameObject.activeSelf);
        }

        private static void AssertDrawn(TMP_Text label, string value)
        {
            Assert.True(label.isActiveAndEnabled);
            Assert.AreEqual(value, label.text);
            label.ForceMeshUpdate();
            Assert.AreEqual(value.Length, label.textInfo.characterCount);
            for (int i = 0; i < value.Length; i++)
                if (!char.IsWhiteSpace(value[i])) Assert.True(label.textInfo.characterInfo[i].isVisible, value);
        }

        [UnityTearDown]
        public IEnumerator Restore() => PrototypeTestScene.Restore();
    }

    public sealed class GachaFixtureTests
    {
        private const string FixturePath = "Assets/Prototype5/Tests/Editor/Fixtures/gacha-test.json";

        [Test]
        public void G04_FixtureSavedSceneAndFont() => GachaSceneTests.VerifySavedScene(FixturePath);

        [UnityTest]
        public IEnumerator G03_G04_FixtureUdpDisplaysAllResultsAndRestarts()
        {
            PrototypeTestScene.Prepare();
            yield return new EnterPlayMode();
            yield return GachaSceneTests.VerifyPlayback(FixturePath);
        }

        [UnityTearDown]
        public IEnumerator Restore() => PrototypeTestScene.Restore();
    }
}
