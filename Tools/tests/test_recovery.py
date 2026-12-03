"""Real process interruption in a disposable directory; no Unity/Player is started."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import build_evidence as evidence
from project_tasks import stop_owned


class RecoveryTests(unittest.TestCase):
    def test_forced_worker_exit_restores_all_known_settings_but_never_seals_build(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            pairs = {
                evidence.GENERATED_SETTINGS[0]: (
                    "  components:\n  - {fileID: -7750755424749557576}\n",
                    "  components:\n  worldOffset:\n    m_OverrideState: 1\n    m_Value: {x: 0, y: 0, z: 0}\n"),
                evidence.GENERATED_SETTINGS[1]: ("  m_RenderScale: 1\n  m_PrefilterAlphaOutput: 0\n",
                                                 "  m_RenderScale: 1\n  m_PrefilterAlphaOutput: 1\n"),
                evidence.GENERATED_SETTINGS[2]: ("    m_RuntimeSettings:\n      m_List: []\n",
                                                 "    m_RuntimeSettings:\n      m_List:\n      - rid: 123\n"),
                evidence.GENERATED_SETTINGS[3]: (
                    "  preloadedAssets: []\n  m_BuildTargetBatching: []\n",
                    "  preloadedAssets:\n  - {fileID: -944628639613478452, guid: 052faaac586de48259a63d0c4782560b, type: 3}\n"
                    "  m_BuildTargetBatching:\n  - m_BuildTarget: Standalone\n    m_StaticBatching: 1\n    m_DynamicBatching: 0\n"),
            }
            run_id = "a" * 32
            hashes = {}
            for name, (before, after) in pairs.items():
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(before.encode())
                hashes[name] = evidence.digest(path)
                backup = root / "TestResults/build-backups" / run_id / name
                backup.parent.mkdir(parents=True, exist_ok=True)
                backup.write_bytes(path.read_bytes())
            _, _, report = evidence.locations(root, 1, True)
            evidence.save(report, dict(schemaVersion=1, phase="started", runId=run_id,
                                      prototype=1, developmentBuild=True, source=dict(files=hashes)))
            payload = root / "changes.json"
            payload.write_text(json.dumps({k: v[1] for k, v in pairs.items()}), encoding="utf-8")
            worker = (
                "import json,time;from pathlib import Path;"
                "root=Path('.');d=json.loads(Path('changes.json').read_text(encoding='utf-8'));"
                "[(root/k).write_bytes(v.encode()) for k,v in d.items()];"
                "Path('ready').write_text('ready');time.sleep(60)"
            )
            process = subprocess.Popen([sys.executable, "-B", "-c", worker], cwd=root,
                                       creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            try:
                deadline = time.monotonic() + 10
                while not (root / "ready").exists():
                    if process.poll() is not None or time.monotonic() > deadline:
                        self.fail("Worker did not reach the interruption checkpoint")
                    time.sleep(.05)
            finally:
                stop_owned(process)
            self.assertIsNotNone(process.poll())
            restored = evidence.restore_generated(root, 1, True)
            self.assertEqual(set(pairs), set(restored["restoredGeneratedSettings"]))
            for name, (before, after) in pairs.items():
                self.assertEqual(before.encode(), (root / name).read_bytes())
                archived = root / "TestResults/build-backups" / run_id / "generated" / name
                self.assertEqual(after.encode(), archived.read_bytes())
            self.assertEqual("started", restored["phase"])
            with self.assertRaisesRegex(ValueError, "incomplete"):
                evidence.validate(root, 1, True)


if __name__ == "__main__":
    unittest.main()
