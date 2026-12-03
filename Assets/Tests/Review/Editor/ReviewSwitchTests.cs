using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using InteractiveShowcase.Prototype3;
using InteractiveShowcase.Prototype4;
using InteractiveShowcase.Prototype5;
using InteractiveShowcase.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace InteractiveShowcase.Review.Tests
{
    public sealed class ReviewSwitchTests
    {
        private const string P3 = "Assets/Prototype3/Scenes/Prototype3.unity";
        private const string P4 = "Assets/Prototype4/Scenes/Prototype4.unity";
        private const string P5 = "Assets/Prototype5/Scenes/Prototype5.unity";
        private const string SenderPid = "InteractiveShowcase.Review.SenderPid";
        private const string SenderStarted = "InteractiveShowcase.Review.SenderStarted";
        private const string SenderFlag = "InteractiveShowcase.Review.SenderFlag";

        [UnityTest]
        public IEnumerator OneSenderSurvivesThreePlaySessionsAndPortIsReleased()
        {
            PrototypeTestScene.Prepare();
            AssertPortFree();
            StartSender();

            OpenScene(P3);
            yield return new EnterPlayMode();
            yield return CheckPlaying(P3);
            yield return new ExitPlayMode();
            AssertPortFree();

            OpenScene(P4);
            yield return new EnterPlayMode();
            yield return CheckPlaying(P4);
            yield return new ExitPlayMode();
            AssertPortFree();

            OpenScene(P5);
            yield return new EnterPlayMode();
            yield return CheckPlaying(P5);
            yield return new ExitPlayMode();
            AssertPortFree();
        }

        private static void OpenScene(string path)
        {
            using var sender = GetSender();
            Assert.That(sender, Is.Not.Null, "The same sender must still be running in Edit mode.");
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var receiver = PrototypeTestScene.Component<UdpVisionReceiver>(scene);
            Assert.True(new SerializedObject(receiver).FindProperty("useSharedSettings").boolValue, path);
        }

        private static IEnumerator CheckPlaying(string path)
        {
            using var sender = GetSender();
            Assert.That(sender, Is.Not.Null, "The same sender must still be running in Play mode.");
            var scene = SceneManager.GetActiveScene();
            Assert.AreEqual(path, scene.path);
            var receiver = PrototypeTestScene.Component<UdpVisionReceiver>(scene);
            Assert.AreEqual(VisionSettings.Load().port, receiver.Port);

            Func<bool> started;
            if (path == P3)
            {
                var fortune = PrototypeTestScene.Component<FortuneController>(scene);
                started = () => fortune.StartCount == 1;
            }
            else if (path == P4)
            {
                var drawing = PrototypeTestScene.Component<DrawingTrailGraphic>(scene);
                started = () => drawing.Trail != null && drawing.Trail.Count > 0;
            }
            else
            {
                var gacha = PrototypeTestScene.Component<GachaController>(scene);
                started = () => gacha.StartCount == 1;
            }

            double deadline = Time.realtimeSinceStartupAsDouble + 12;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (receiver.TryGetFace(out var packet) && packet.x == .137f && packet.y == .823f &&
                    packet.size == .314f && started())
                {
                    Assert.False(sender.HasExited);
                    yield break;
                }
                yield return null;
            }
            Assert.Fail($"{path} did not start from the synthetic sender. Receiver state: {receiver.State}.");
        }

        private static void AssertPortFree()
        {
            int port = VisionSettings.Load().port;
            using var probe = new UdpClient(AddressFamily.InterNetwork);
            if (Application.platform == RuntimePlatform.WindowsEditor) probe.ExclusiveAddressUse = true;
            try { probe.Client.Bind(new IPEndPoint(IPAddress.Loopback, port)); }
            catch (SocketException error) { Assert.Fail($"UDP port {port} was not available: {error.SocketErrorCode}."); }
        }

        private static void StartSender()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string python = Path.Combine(root, "vision/.venv", Application.platform == RuntimePlatform.WindowsEditor
                ? "Scripts/python.exe" : "bin/python");
            string script = Path.Combine(root, "Tools/tests/review_switch_sender.py");
            Assert.True(File.Exists(python), "Set up the project Python environment first.");
            string flag = Path.Combine(root, "Temp", $"review-sender-{Guid.NewGuid():N}.run");
            File.WriteAllText(flag, "");
            SessionState.SetString(SenderFlag, flag);
            var options = new ProcessStartInfo(python, FormattableString.Invariant($"-B \"{script}\" {VisionSettings.Load().port} \"{flag}\""))
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var sender = Process.Start(options);
            Assert.That(sender, Is.Not.Null);
            SessionState.SetString(SenderStarted, sender.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture));
            SessionState.SetInt(SenderPid, sender.Id);
        }

        private static Process GetSender()
        {
            int pid = SessionState.GetInt(SenderPid, 0);
            if (pid == 0) return null;
            Process process;
            try { process = Process.GetProcessById(pid); }
            catch (ArgumentException) { return null; }
            if (!process.HasExited && process.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) ==
                SessionState.GetString(SenderStarted, "")) return process;
            process.Dispose();
            return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            string flag = SessionState.GetString(SenderFlag, "");
            if (flag.Length > 0) File.Delete(flag);
            SessionState.EraseString(SenderFlag);
            bool senderStopped;
            using (var sender = GetSender())
                senderStopped = sender == null || sender.WaitForExit(3000);
            SessionState.EraseInt(SenderPid);
            SessionState.EraseString(SenderStarted);
            yield return PrototypeTestScene.Restore();
            Assert.True(senderStopped, "The synthetic sender did not exit after its run flag was removed.");
        }
    }
}
