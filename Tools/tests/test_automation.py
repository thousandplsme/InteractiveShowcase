"""Stale evidence, failure cleanup and readiness checks; no camera or Unity required."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import build_evidence as evidence
import project_tasks as tasks


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.build, self.report, self.evidence = evidence.locations(self.root, 1, False)
        self.build.mkdir(parents=True)
        (self.build / "InteractiveShowcase.exe").write_bytes(b"fake exe for evidence tests")
        (self.build / "runtime.dll").write_bytes(b"fake assembly")
        evidence.save(self.report, dict(result="Succeeded", prototype=1, developmentBuild=False,
                                       scene="Assets/Prototype1/Scenes/Prototype1.unity"))
        self.source = dict(commit="abc", dirty=False, fingerprint="inputs", files={})
        self.mock = patch.object(evidence, "snapshot", side_effect=lambda *a, **k: dict(self.source))
        self.mock.start()
        self.addCleanup(self.mock.stop)

    def seal(self):
        evidence.begin(self.root, 1, False)
        evidence.finish(self.root, 1, False)

    def test_unchanged_build_is_accepted(self):
        self.seal()
        self.assertEqual("complete", evidence.validate(self.root, 1, False)["phase"])

    def test_legacy_build_requires_rebuild(self):
        with self.assertRaisesRegex(ValueError, "missing"):
            evidence.validate(self.root, 1, False)

    def test_failed_new_build_invalidates_old_success(self):
        self.seal()
        evidence.begin(self.root, 1, False)
        with self.assertRaisesRegex(ValueError, "incomplete"):
            evidence.validate(self.root, 1, False)

    def test_source_change_during_build_cannot_be_sealed(self):
        evidence.begin(self.root, 1, False)
        self.source["fingerprint"] = "new inputs"
        with self.assertRaisesRegex(ValueError, "changed during"):
            evidence.finish(self.root, 1, False)

    def test_stale_commit_is_rejected_even_with_identical_inputs(self):
        self.seal()
        self.source["commit"] = "new commit"
        with self.assertRaisesRegex(ValueError, "same clean commit"):
            evidence.validate(self.root, 1, False)

    def test_changed_inputs_are_rejected(self):
        self.seal()
        self.source["fingerprint"] = "changed config or scene"
        with self.assertRaisesRegex(ValueError, "inputs differ"):
            evidence.validate(self.root, 1, False)

    def test_changed_or_added_build_files_are_rejected(self):
        self.seal()
        (self.build / "runtime.dll").write_bytes(b"different")
        with self.assertRaisesRegex(ValueError, "files changed"):
            evidence.validate(self.root, 1, False)
        (self.build / "runtime.dll").write_bytes(b"fake assembly")
        (self.build / "extra.dll").write_bytes(b"extra")
        with self.assertRaisesRegex(ValueError, "files changed"):
            evidence.validate(self.root, 1, False)

    def test_changed_report_is_rejected(self):
        self.seal()
        self.report.write_text("{}")
        with self.assertRaisesRegex(ValueError, "report changed"):
            evidence.validate(self.root, 1, False)

    def test_dirty_release_is_rejected_before_build(self):
        self.source["dirty"] = True
        with self.assertRaisesRegex(ValueError, "Commit"):
            evidence.begin(self.root, 1, False)
        self.assertEqual("started", json.loads(self.evidence.read_text())["phase"])

    def test_failed_report_cannot_be_sealed(self):
        evidence.begin(self.root, 1, False)
        evidence.save(self.report, dict(result="Failed"))
        with self.assertRaisesRegex(ValueError, "report"):
            evidence.finish(self.root, 1, False)

    def test_generated_settings_restore_preserves_original_and_archives_generated(self):
        name = "Assets/Settings/PC_RPAsset.asset"
        path = self.root / name
        path.parent.mkdir(parents=True)
        original = b"  m_RenderScale: 1\r\n  m_PrefilterAlphaOutput: 0\r\n"
        generated = original.replace(b"AlphaOutput: 0", b"AlphaOutput: 1")
        path.write_bytes(original)
        self.source["files"][name] = evidence.digest(path)
        data = evidence.begin(self.root, 1, False)
        path.write_bytes(generated)
        evidence.restore_generated(self.root, 1, False)
        self.assertEqual(original, path.read_bytes())
        archived = self.root / "TestResults/build-backups" / data["runId"] / "generated" / name
        self.assertEqual(generated, archived.read_bytes())

    def test_unexpected_settings_edit_is_left_untouched(self):
        name = "Assets/Settings/PC_RPAsset.asset"
        path = self.root / name
        path.parent.mkdir(parents=True)
        path.write_bytes(b"  m_RenderScale: 1\n")
        self.source["files"][name] = evidence.digest(path)
        evidence.begin(self.root, 1, False)
        changed = b"  m_RenderScale: 2\n"
        path.write_bytes(changed)
        with self.assertRaisesRegex(ValueError, "Unexpected settings change"):
            evidence.restore_generated(self.root, 1, False)
        self.assertEqual(changed, path.read_bytes())


class RunnerTests(unittest.TestCase):
    def test_only_known_generated_settings_are_normalized(self):
        path = "Assets/Settings/PC_RPAsset.asset"
        original = b"  m_RenderScale: 1\n  m_PrefilterAlphaOutput: 0\n"
        generated = b"  m_RenderScale: 1\n  m_PrefilterAlphaOutput: 1\n"
        self.assertEqual(evidence.normalize_generated(path, original), evidence.normalize_generated(path, generated))
        self.assertNotEqual(evidence.normalize_generated(path, original),
                            evidence.normalize_generated(path, generated.replace(b"m_RenderScale: 1", b"m_RenderScale: 2")))

    def test_only_known_reload_dialog_is_retried(self):
        def status(title):
            return dict(errors=[dict(code="STATUS_BLOCKED_BY_DIALOG")],
                        data=dict(instances=[dict(blockedBy=dict(dialogs=[dict(title=title)]))]))
        self.assertTrue(tasks.transient_editor_status(status("Reloading Domain")))
        self.assertFalse(tasks.transient_editor_status(status("Save changes?")))
        self.assertFalse(tasks.transient_editor_status(dict(errors=[dict(code="UNAUTHORIZED")])))
        self.assertTrue(tasks.transient_editor_status(dict(errors=[dict(code="STATUS_PIPELINE_LOAD_PENDING")])))
        self.assertTrue(tasks.transient_editor_status(dict(errors=[dict(code="STATUS_NOT_READY")])))

    def test_readiness_requires_advancing_frames(self):
        process = Mock()
        process.poll.return_value = None
        with patch.object(tasks, "read_json", side_effect=[None, {"frame": 2}, {"frame": 2}, {"frame": 3}]), patch.object(tasks.time, "sleep"):
            self.assertEqual(3, tasks.wait_for_frames(process, Path("unused"), 1)["frame"])

    def test_frozen_frame_times_out(self):
        process = Mock()
        process.poll.return_value = None
        with patch.object(tasks, "read_json", return_value={"frame": 1}), patch.object(tasks.time, "sleep"), \
                patch.object(tasks.time, "monotonic", side_effect=[0, 0, .1, 2]):
            with self.assertRaisesRegex(TimeoutError, "readiness"):
                tasks.wait_for_frames(process, Path("unused"), 1)

    def test_player_exit_is_startup_failure(self):
        process = Mock()
        process.poll.return_value = 1
        with self.assertRaisesRegex(RuntimeError, "startup"):
            tasks.wait_for_frames(process, Path("unused"), 1)

    def test_cleanup_terminates_only_owned_process_and_escalates_if_needed(self):
        process = Mock()
        process.poll.return_value = None
        process.wait.side_effect = [subprocess.TimeoutExpired("owned", 5), 0]
        tasks.stop_owned(process)
        process.terminate.assert_called_once()
        process.kill.assert_called_once()

    def test_settings_mismatch_does_not_overwrite(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "config").mkdir()
            config = root / "config/vision.json"
            config.write_text(json.dumps(dict(cameraIndex=0, port=5006, mirrorX=False, flipY=True,
                                             smoothTime=.08, timeoutSeconds=.5)))
            before = config.read_bytes()
            with self.assertRaisesRegex(ValueError, "Synthetic profile"):
                tasks.check_synthetic_settings(root, 1)
            self.assertEqual(before, config.read_bytes())

    def test_custom_p1_durations_fail_preflight(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "config").mkdir()
            (root / "config/vision.json").write_bytes((tasks.ROOT / "config/vision.json").read_bytes())
            (root / "config/experience.json").write_text('{"detectionHoldSeconds":1,"greetingSeconds":0.5,"exitHoldSeconds":1}')
            with self.assertRaisesRegex(ValueError, "durations"):
                tasks.check_synthetic_settings(root, 1)


if __name__ == "__main__":
    unittest.main()
