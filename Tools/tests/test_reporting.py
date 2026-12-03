"""Routing and concise output must not convert failed or incomplete runs into success."""
import argparse
import contextlib
import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import project_tasks as tasks
from task_report import failure_category, select_run, summarize
from audit_efficiency import sample


class ReportingTests(unittest.TestCase):
    def test_managed_reload_waits_but_unknown_dialogs_still_stop(self):
        def response(titles):
            return dict(errors=[dict(code="STATUS_BLOCKED_BY_DIALOG")], data=dict(instances=[
                dict(blockedBy=dict(dialogs=[dict(title=title) for title in titles]))]))
        self.assertTrue(tasks.transient_editor_status(response(["Running managed callbacks"])))
        self.assertTrue(tasks.transient_editor_status(response(["Reloading Domain", "Running managed callbacks"])))
        self.assertFalse(tasks.transient_editor_status(response(["Running managed callbacks", "Save Scene"])))
        self.assertFalse(tasks.transient_editor_status(response([])))

    def test_usage_sampler_exports_metadata_only_and_ignores_counter_resets(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "sample.jsonl"
            records = [dict(timestamp="2026-10-28T00:00:00Z", type="response_item",
                            payload=dict(type="function_call", name="exec", arguments="PRIVATE CONTENT"))]
            records += [dict(timestamp=f"2026-10-28T00:00:0{i+1}Z", type="event_msg",
                             payload=dict(type="token_count", info=dict(total_token_usage=dict(input_tokens=value))))
                        for i, value in enumerate([100, 120, 10])]
            path.write_text("\n".join(json.dumps(r) for r in records), encoding="utf-8")
            result = sample(path, 1048576)
            self.assertNotIn("PRIVATE CONTENT", json.dumps(result))
            self.assertEqual({"exec": 1}, result["toolCallsWithinSample"])
            self.assertEqual(1, len(result["usageIntervalsWithinSample"]))
            self.assertEqual(20, result["usageIntervalsWithinSample"][0]["tokens"]["input_tokens"])

    def test_categories_keep_safety_and_editor_failures_separate_from_application(self):
        for message, expected in (
            ("Sources changed during validation", "source-drift"),
            ("Editor precondition failed", "editor-precondition"),
            ("Unity tests failed or skipped", "application-test"),
            ("C# compilation failed", "compilation"),
            ("unrecognized failure", "unknown"),
        ):
            with self.subTest(message=message):
                self.assertEqual(expected, failure_category(dict(passed=False, failure=message)))

    def test_summary_preserves_failure_and_only_lists_changed_paths(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            data = dict(passed=False, task="unity", failure="Sources changed during validation",
                        source=dict(files={"a": "before", "removed": "hash"}),
                        sourceAfter=dict(files={"a": "after", "added": "hash"}), steps=[])
            (root / "report.json").write_text(json.dumps(data), encoding="utf-8")
            result = summarize(root)
            self.assertFalse(result["passed"])
            self.assertEqual(["a", "added", "removed"], result["changedFiles"])
            self.assertNotIn("source", result)
            with self.assertRaises(ValueError):
                select_run(root, "../outside")

    def test_single_check_does_not_invoke_other_checks_and_saves_child_output(self):
        with tempfile.TemporaryDirectory() as directory:
            args = argparse.Namespace(task="repository", prototype=1, verbose=False)
            with patch.object(tasks, "ROOT", Path(directory)), patch.object(tasks, "snapshot", return_value={}):
                runner = tasks.Tasks(args)
            calls = []
            def fake_run(command, **kwargs):
                calls.append(command)
                kwargs["stdout"].write("detail kept in log\n")
                return subprocess.CompletedProcess(command, 0)
            output = io.StringIO()
            with patch.object(tasks.subprocess, "run", side_effect=fake_run), contextlib.redirect_stdout(output):
                runner.check("repository")
            self.assertEqual(1, len(calls))
            self.assertEqual("Tools/audit_repository.py", calls[0][-1])
            self.assertEqual("", output.getvalue())
            self.assertIn("detail kept", (runner.directory / "repository.log").read_text(encoding="utf-8"))

    def test_failed_child_is_not_success_and_details_stay_in_log(self):
        with tempfile.TemporaryDirectory() as directory:
            args = argparse.Namespace(task="tool-tests", prototype=1, verbose=False)
            with patch.object(tasks, "ROOT", Path(directory)), patch.object(tasks, "snapshot", return_value={}):
                runner = tasks.Tasks(args)
            with patch.object(tasks.subprocess, "run", return_value=subprocess.CompletedProcess([], 1)):
                with self.assertRaises(RuntimeError):
                    runner.check("tool-tests")
            self.assertFalse(runner.report["steps"][0]["passed"])
            self.assertEqual(1, runner.report["steps"][0]["exitCode"])

    def test_editor_transient_wait_backs_off_and_stops_when_ready(self):
        with tempfile.TemporaryDirectory() as directory:
            args = argparse.Namespace(task="unity", prototype=1, verbose=False)
            with patch.object(tasks, "ROOT", Path(directory)), patch.object(tasks, "snapshot", return_value={}):
                runner = tasks.Tasks(args)
            responses = [
                dict(success=False, errors=[dict(code="STATUS_PIPELINE_LOAD_PENDING")]),
                dict(success=False, errors=[dict(code="STATUS_NOT_READY")]),
                dict(success=True, data=dict(instances=[dict(projectPath=str(tasks.ROOT), state="ready")])),
            ]
            completed = [subprocess.CompletedProcess([], 0 if r["success"] else 6, json.dumps(r), "") for r in responses]
            with patch.object(tasks.subprocess, "run", side_effect=completed) as command, patch.object(tasks.time, "sleep") as sleep:
                runner.wait_editor("test-ready")
            self.assertEqual([2, 4], [call.args[0] for call in sleep.call_args_list])
            self.assertEqual(3, command.call_count)
            self.assertTrue(runner.report["steps"][0]["passed"])


if __name__ == "__main__":
    unittest.main()
