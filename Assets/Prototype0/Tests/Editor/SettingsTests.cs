using System;
using NUnit.Framework;

namespace InteractiveShowcase.Tests
{
    public sealed class SettingsTests
    {
        [Serializable] private sealed class ContractCase { public string name; public bool valid; public string json; }
        [Serializable] private sealed class ContractCases { public ContractCase[] cases; }

        public static System.Collections.IEnumerable SharedContractCases()
        {
            string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "../Tools/tests/fixtures/vision-settings.json");
            var fixture = UnityEngine.JsonUtility.FromJson<ContractCases>(System.IO.File.ReadAllText(path));
            foreach (var item in fixture.cases)
                yield return new TestCaseData(item.json, item.valid).SetName("SharedSettingsContract_" + item.name);
        }

        [TestCaseSource(nameof(SharedContractCases))]
        public void SharedPythonContract(string json, bool valid)
        {
            if (!valid) { Assert.Throws<FormatException>(() => VisionSettings.Parse(json)); return; }
            var parsed = VisionSettings.Parse(json);
            var expected = UnityEngine.JsonUtility.FromJson<VisionSettings>(json);
            Assert.AreEqual(expected.port, parsed.port);
            Assert.AreEqual(expected.cameraIndex, parsed.cameraIndex);
            Assert.AreEqual(expected.mirrorX, parsed.mirrorX);
            Assert.AreEqual(expected.flipY, parsed.flipY);
            Assert.AreEqual(expected.smoothTime, parsed.smoothTime);
            Assert.AreEqual(expected.timeoutSeconds, parsed.timeoutSeconds);
        }

        private const string Good = "{\"cameraIndex\":0,\"port\":5005,\"mirrorX\":true,\"flipY\":true,\"smoothTime\":0.08,\"timeoutSeconds\":0.5}";

        [Test]
        public void LoadsSharedDefaultsAndOverrides()
        {
            var defaults = VisionSettings.Load();
            Assert.AreEqual(5005, defaults.port);
            Assert.IsTrue(defaults.mirrorX);
            var custom = VisionSettings.Parse(Good.Replace("5005", "5006").Replace("\"mirrorX\":true", "\"mirrorX\":false"));
            Assert.AreEqual(5006, custom.port);
            Assert.IsFalse(custom.mirrorX);
            Assert.AreEqual(.08f, custom.smoothTime);
        }

        [TestCase("{}")]
        [TestCase("[]")]
        [TestCase("garbage")]
        public void RejectsIncompleteSettings(string json)
        {
            Assert.Throws<FormatException>(() => VisionSettings.Parse(json));
        }

        [TestCase("5005", "true")]
        [TestCase("5005", "0")]
        [TestCase("5005", "5005.0")]
        [TestCase("5005", "65536")]
        [TestCase("0.08", "NaN")]
        [TestCase("0.08", "0")]
        [TestCase("0.5", "1e99")]
        [TestCase("\"mirrorX\":true", "\"mirrorX\":0")]
        [TestCase("\"cameraIndex\":0", "\"cameraIndex\":-1")]
        [TestCase("\"flipY\":true", "\"host\":true")]
        [TestCase("\"port\":5005", "\"port\":5005,\"port\":5006")]
        public void RejectsInvalidTypesRangesAndDuplicateFields(string from, string to)
        {
            Assert.Throws<FormatException>(() => VisionSettings.Parse(Good.Replace(from, to)));
        }
    }
}
