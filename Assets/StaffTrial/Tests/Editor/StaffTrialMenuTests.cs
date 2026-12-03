using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using InteractiveShowcase.FortuneTrial;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using InteractiveShowcase.Prototype4;
using InteractiveShowcase.Prototype5;
using InteractiveShowcase.Tests;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace InteractiveShowcase.StaffTrial.Tests
{
    public sealed class StaffTrialMenuTests
    {
        [UnityTest]
        public IEnumerator MouseSelectsFiveExperiencesAndReturnsToTheList()
        {
            PrototypeTestScene.Prepare();
            AssertPortAvailable(VisionSettings.Load().port);
            EditorSceneManager.OpenScene(StaffTrialMenu.ScenePath, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            yield return VerifyClicks();
        }

        private static IEnumerator VerifyClicks()
        {
            var menu = Object.FindFirstObjectByType<StaffTrialMenu>();
            Assert.That(menu, Is.Not.Null);
            var back = menu.transform.Find("BackToList").GetComponent<Button>();
            var buttons = menu.transform.Find("ModeList").GetComponentsInChildren<Button>();
            CollectionAssert.AreEqual(new[] { "Prototype2", "Prototype3", "Prototype4", "Prototype5", "FortuneTrial" },
                buttons.Select(button => button.name));
            Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(EventSystem.current.GetComponent<InputSystemUIInputModule>().leftClick, Is.Not.Null);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.True(Cursor.visible);
            Assert.False(back.gameObject.activeInHierarchy);

            int port = VisionSettings.Load().port;
            byte[] face = PrototypeTestScene.Face(.31f, .76f);
            using var sender = new UdpClient();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                foreach (var button in buttons)
                {
                    string path = $"Assets/{button.name}/Scenes/{button.name}.unity";
                    yield return Click(mouse, button);
                    yield return PrototypeTestScene.Until(sender, port, face,
                        () => SceneManager.GetActiveScene().path == path && back.gameObject.activeInHierarchy,
                        "Click opens " + path);
                    Assert.That(Object.FindObjectsByType<UdpVisionReceiver>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
                    Assert.False(button.gameObject.activeInHierarchy);
                    var scene = SceneManager.GetActiveScene();
                    if (scene.name == "FortuneTrial") yield return VerifyFortuneTrial(sender, port, mouse, scene, face);
                    else yield return PrototypeTestScene.Until(sender, port, face,
                            () => Responded(scene), "Face input starts " + button.name);

                    yield return Click(mouse, back);
                    yield return PrototypeTestScene.Until(sender, port, face,
                        () => button.gameObject.activeInHierarchy, "Back returns to the mode list");
                    Assert.False(SceneManager.GetSceneByPath(path).isLoaded);
                    Assert.False(back.gameObject.activeInHierarchy);
                    Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(StaffTrialMenu.ScenePath));
                    AssertPortAvailable(port);
                }
            }
            finally { InputSystem.RemoveDevice(mouse); }
        }

        private static bool Responded(Scene scene) => scene.name switch
        {
            "Prototype2" => PrototypeTestScene.Component<SlotController>(scene).StartCount == 1,
            "Prototype3" => PrototypeTestScene.Component<FortuneController>(scene).StartCount == 1,
            "Prototype4" => PrototypeTestScene.Component<DrawingController>(scene).State == DrawingState.Drawing,
            "Prototype5" => PrototypeTestScene.Component<GachaController>(scene).StartCount == 1,
            _ => false
        };

        private static IEnumerator VerifyFortuneTrial(UdpClient sender, int port, Mouse mouse, Scene scene, byte[] face)
        {
            var trial = PrototypeTestScene.Component<FortuneTrialController>(scene);
            var canvas = PrototypeTestScene.Component<Canvas>(scene);
            var speaker = trial.GetComponent<AudioSource>();
            var effectOption = canvas.transform.Find("ResultEffect").GetComponent<Button>();
            var volumeOption = canvas.transform.Find("Volume").GetComponent<Button>();
            var effectLabel = effectOption.GetComponentInChildren<TMP_Text>();
            var progress = canvas.transform.Find("FortunePanel/ProgressTrack/Progress").GetComponent<Image>();
            var marker = PrototypeTestScene.Component<CircleMarker>(scene);
            var decoration = PrototypeTestScene.Component<ResultDecoration>(scene);
            var result = canvas.transform.Find("FortunePanel/ResultText").GetComponent<TMP_Text>();
            Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));

            yield return Click(mouse, volumeOption);
            Assert.That(speaker.volume, Is.EqualTo(.5f));
            yield return Click(mouse, volumeOption);
            Assert.That(speaker.volume, Is.Zero);
            yield return Click(mouse, effectOption);
            Assert.That(effectLabel.text, Is.EqualTo("メダル演出"));
            yield return PrototypeTestScene.Until(sender, port, face, () => trial.State == SlotState.Qualifying,
                "First detection shows qualification");
            Assert.That(progress.fillAmount, Is.GreaterThan(0));
            yield return PrototypeTestScene.Until(sender, port, PrototypeTestScene.Absent, () => trial.State == SlotState.Idle,
                "Leaving during qualification cancels the start");
            Assert.That(progress.fillAmount, Is.Zero);
            Assert.That(trial.StartCount, Is.Zero);

            yield return PrototypeTestScene.Until(sender, port, face, () => trial.State == SlotState.Spinning, "Start the medal run");
            Assert.False(effectOption.interactable);
            yield return PrototypeTestScene.Until(sender, port, PrototypeTestScene.Absent,
                () => trial.ResultId != null, "A started round finishes even after the viewer leaves");
            Assert.That(result.text, Is.EqualTo(trial.ResultName));
            Assert.False(marker.enabled);
            Assert.False(progress.gameObject.activeInHierarchy);
            Assert.That(trial.StartCount, Is.EqualTo(1));
            Assert.False(speaker.isPlaying);
            yield return VerifyDecoration(sender, port, decoration, PrototypeTestScene.Absent);
            Assert.True(canvas.transform.Find("FortunePanel/CharacterArt/CharacterPlaceholder").gameObject.activeSelf);

            yield return PrototypeTestScene.Until(sender, port, PrototypeTestScene.Absent, () => trial.State == SlotState.Idle,
                "The next visitor may start");
            yield return Click(mouse, effectOption);
            Assert.That(effectLabel.text, Is.EqualTo("玉の演出"));
            yield return Click(mouse, volumeOption);
            Assert.That(speaker.volume, Is.EqualTo(.25f));
            yield return PrototypeTestScene.Until(sender, port, face, () => trial.ResultId != null, "Start and reveal a ball run");
            Assert.That(speaker.clip.name, Is.EqualTo("Reveal"));
            yield return VerifyDecoration(sender, port, decoration, face);
            yield return PrototypeTestScene.Until(sender, port, null, () => trial.State == SlotState.Offline,
                "Communication timeout clears the round");
            Assert.That(trial.ResultId, Is.Null);
            Assert.False(speaker.isPlaying);
            yield return PrototypeTestScene.Until(sender, port, face, () => trial.StartCount == 3, "The receiver can start again");
        }

        private static IEnumerator VerifyDecoration(UdpClient sender, int port, ResultDecoration decoration, byte[] packet)
        {
            yield return PrototypeTestScene.Until(sender, port, packet, () =>
            {
                Canvas.ForceUpdateCanvases();
                var mesh = decoration.canvasRenderer.GetMesh();
                return mesh != null && mesh.vertexCount > 0;
            }, "Result decoration generates geometry");
        }

        private static IEnumerator Click(Mouse mouse, Button button)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
        }

        private static void AssertPortAvailable(int port)
        {
            using var probe = new UdpClient(AddressFamily.InterNetwork);
            if (Application.platform == RuntimePlatform.WindowsEditor) probe.ExclusiveAddressUse = true;
            Assert.DoesNotThrow(() => probe.Client.Bind(new IPEndPoint(IPAddress.Loopback, port)));
        }

        [UnityTearDown]
        public IEnumerator Restore() => PrototypeTestScene.Restore();
    }
}
