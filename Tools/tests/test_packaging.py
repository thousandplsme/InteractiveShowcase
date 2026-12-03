"""Exercise packaging and its verifier with a synthetic release, without Unity or Git writes."""
import contextlib
import hashlib
import io
import json
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import build_evidence as evidence
import package_release
import verify_package


class PackageTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        build, report, _ = evidence.locations(self.root, 0, False)
        for name, content in {
            "InteractiveShowcase.exe": b"synthetic executable",
            "UnityPlayer.dll": b"synthetic player",
            "InteractiveShowcase_Data/Managed/InteractiveShowcase.Runtime.dll": b"synthetic runtime",
            "config/vision.json": (evidence.ROOT / "config/vision.json").read_bytes(),
        }.items():
            target = build / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
        names = ["StartShowcase.cmd", "StartVision.cmd", "StartVisionPreview.cmd", "SetupVision.cmd",
                 "CheckEnvironment.cmd", "Tools/SetupVision.ps1", "docs/distribution.md",
                 "docs/third-party.md", "config/vision.json"]
        names += ["vision/" + name for name in ("main.py", "face_detector.py", "udp_sender.py", "settings.py",
                  "setup_environment.py", "doctor.py", "run_vision.cmd", "requirements.txt", "requirements-lock.txt")]
        for name in names:
            target = self.root / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(evidence.ROOT / name, target)
        source = dict(commit="fixture-commit", dirty=False, fingerprint="fixture", files={})
        for mocker in (patch.object(evidence, "snapshot", return_value=source),
                       patch.object(package_release, "ROOT", self.root),
                       patch.object(package_release.subprocess, "check_output",
                                    side_effect=lambda command, **kw: "fixture-commit\n" if command[1] == "rev-parse" else "")):
            mocker.start()
            self.addCleanup(mocker.stop)
        evidence.save(report, dict(result="Succeeded", prototype=0, developmentBuild=False,
                                   scene="Assets/Prototype0/Scenes/Prototype0.unity", unityVersion="fixture"))
        evidence.begin(self.root, 0, False)
        evidence.finish(self.root, 0, False)
        with patch.object(sys, "argv", ["package_release.py", "--version", "0.0.0-test"]), contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(0, package_release.main())
        self.archive = self.root / "dist/InteractiveShowcase-0.0.0-test.zip"

    def verify(self):
        output = io.StringIO()
        with patch.object(sys, "argv", ["verify_package.py", str(self.archive)]), contextlib.redirect_stdout(output):
            self.assertEqual(0, verify_package.main())
        return json.loads(output.getvalue())

    def test_generated_package_preserves_build_correspondence(self):
        result = self.verify()
        self.assertTrue(result["passed"])
        self.assertTrue(result["sourceBuildVerified"])

    def test_valid_zip_checksums_cannot_hide_mismatched_build_evidence(self):
        with zipfile.ZipFile(self.archive) as archive:
            contents = {name: archive.read(name) for name in archive.namelist()}
        manifest_name = self.archive.stem + "/manifest.json"
        manifest = json.loads(contents[manifest_name])
        manifest["buildEvidence"]["source"]["commit"] = "another-commit"
        contents[manifest_name] = json.dumps(manifest).encode()
        with zipfile.ZipFile(self.archive, "w") as archive:
            for name, content in contents.items():
                archive.writestr(name, content)
        self.archive.with_suffix(".zip.sha256").write_text(evidence.digest(self.archive) + "  " + self.archive.name)
        with self.assertRaisesRegex(RuntimeError, "source/build evidence mismatch"):
            self.verify()


if __name__ == "__main__":
    unittest.main()
