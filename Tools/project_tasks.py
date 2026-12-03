"""One entry for camera-free checks, Unity tests, builds, and isolated Player validation."""
import argparse
import contextlib
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import time
import uuid
import xml.etree.ElementTree as ET

from build_evidence import ROOT, digest, locations, save, snapshot, validate
from task_report import failure_category, select_run, summarize


QUICK_CHECKS = {
    "repository": ["Tools/audit_repository.py"],
    "tool-tests": ["-m", "unittest", "discover", "-s", "Tools/tests", "-v"],
    "python-tests": ["-m", "unittest", "discover", "-s", "vision/tests", "-v"],
    "environment": ["vision/doctor.py", "--no-pause"],
}


def read_json(path):
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError):
        return None


def check_synthetic_settings(build, prototype):
    # These are deliberately default-profile tests, not tests of every supported setting.
    sys.path.insert(0, str(ROOT / "vision"))
    from settings import load_settings
    settings = load_settings(build / "config/vision.json")
    required = dict(mirrorX=True, flipY=True, smoothTime=.08, timeoutSeconds=.5)
    if any(settings[key] != value for key, value in required.items()):
        raise ValueError("Synthetic profile requires mirrorX/flipY=true, smoothTime=.08, timeoutSeconds=.5. Settings were not changed.")
    if prototype == 1:
        expected = dict(detectionHoldSeconds=1, greetingSeconds=2, exitHoldSeconds=1)
        if read_json(build / "config/experience.json") != expected:
            raise ValueError("P1 synthetic profile requires durations 1/2/1. Settings were not changed.")
    return settings


def stop_owned(process):
    if process is not None and process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=5)


def transient_editor_status(response):
    codes = {item.get("code") for item in response.get("errors", [])}
    if codes and codes <= {"STATUS_NO_INSTANCES", "STATUS_ALL_UNREACHABLE", "STATUS_TIMEOUT",
                           "STATUS_PIPELINE_LOAD_PENDING", "STATUS_NOT_READY"}:
        return True
    if codes == {"STATUS_BLOCKED_BY_DIALOG"}:
        dialogs = [dialog.get("title") for item in (response.get("data") or {}).get("instances", [])
                   for dialog in item.get("blockedBy", {}).get("dialogs", [])]
        return bool(dialogs) and all(title in {"Reloading Domain", "Running managed callbacks"} for title in dialogs)
    return False


def wait_for_frames(process, path, timeout):
    deadline = time.monotonic() + timeout
    previous = None
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError("Player exited during startup; inspect player.log.")
        status = read_json(path)
        if status and isinstance(status.get("frame"), int):
            if status.get("errors", 0):
                raise RuntimeError("Player reported errors during startup; inspect player.log.")
            if previous is not None and status["frame"] > previous:
                return status
            previous = status["frame"]
        time.sleep(.1)
    raise TimeoutError("Player readiness timeout: no advancing probe frames. Scenario tests did not start.")


class Tasks:
    def __init__(self, args):
        self.args = args
        self.directory = ROOT / "TestResults" / "runs" / (datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ-") + uuid.uuid4().hex[:8])
        self.directory.mkdir(parents=True)
        temporary = self.directory / "temp"
        temporary.mkdir()
        self.report = dict(schemaVersion=1, task=args.task, prototype=args.prototype,
                           startedUtc=datetime.now(timezone.utc).isoformat(), python=sys.version,
                           source=snapshot(), passed=False, steps=[])
        self.env = dict(os.environ, PYTHONDONTWRITEBYTECODE="1", PYTHONIOENCODING="utf-8",
                        TEMP=str(temporary), TMP=str(temporary))
        self.unity = shutil.which("unity")

    def progress(self, message):
        if self.args.verbose:
            print(message, flush=True)

    def run(self, name, command, timeout=180, unity_json=False):
        self.progress("START " + name)
        started = time.monotonic()
        entry = dict(name=name, passed=False)
        self.report["steps"].append(entry)
        log = self.directory / (name + ".log")
        try:
            with log.open("w", encoding="utf-8") as stream:
                result = subprocess.run([str(item) for item in command], cwd=ROOT, env=self.env,
                                        stdout=stream, stderr=subprocess.STDOUT, timeout=timeout, check=False)
            entry["exitCode"] = result.returncode
            if result.returncode:
                raise RuntimeError(f"{name} failed ({result.returncode}); see {log}")
            if unity_json:
                response = read_json(log)
                if not response or response.get("success") is not True:
                    raise RuntimeError(f"{name}: invalid or unsuccessful Unity response; see {log}")
                nested = (response.get("data") or {}).get("result")
                if isinstance(nested, dict) and nested.get("success") is False:
                    raise RuntimeError(f"{name}: Unity command failed; see {log}")
                entry["notifications"] = response.get("notifications", [])
                for notice in entry["notifications"]:
                    self.progress("Unity notice: " + notice.get("message", str(notice)))
            entry["passed"] = True
        finally:
            entry["elapsedSeconds"] = round(time.monotonic() - started, 3)
            self.progress(f"END {name}: {entry['elapsedSeconds']}s, passed={entry['passed']}")

    def cli(self, name, command, parameters=(), timeout=60):
        if not self.unity:
            raise RuntimeError("Unity CLI missing. Install it before Unity tasks.")
        return self.run(name, [self.unity, "command", *command, "--project-path", ROOT,
                              "--caller", "plugin", "--skill", "unity-cli", "--format", "json",
                              "--timeout", str(timeout), "--", *parameters], timeout + 20, unity_json=True)

    def ready(self):
        if not self.unity:
            raise RuntimeError("Unity CLI missing.")
        self.wait_editor("editor-ready")
        self.cli("editor-preflight", ["script", "run", "Tools/ValidationEditor.cs"], ["--entry", "ValidationEditor.Check"])
        self.cli("recompile", ["script", "recompile"])
        deadline = time.monotonic() + 120
        while time.monotonic() < deadline:
            status = read_json(ROOT / "Temp/pipeline_recompile_status.json")
            if status and status.get("status") in ("completed", "up_to_date"):
                if status.get("failed"):
                    raise RuntimeError("C# compilation failed; inspect Temp/pipeline_recompile_status.json.")
                break
            time.sleep(2)
        else:
            raise TimeoutError("C# compilation did not complete.")
        self.wait_editor("compiled-editor-ready")
        self.cli("compile-status", ["script", "recompile_status"])
        result = read_json(self.directory / "compile-status.log")["data"]["result"]
        if result.get("failed") or result.get("compilationFailed") or result.get("status") not in ("completed", "up_to_date"):
            raise RuntimeError("Editor did not confirm a successful compilation.")

    def wait_editor(self, name):
        started = time.monotonic()
        entry = dict(name=name, passed=False, attempts=0)
        self.report["steps"].append(entry)
        self.progress("START " + name)
        try:
            while time.monotonic() - started < 60:
                entry["attempts"] += 1
                remaining = max(.1, 60 - (time.monotonic() - started))
                result = subprocess.run([self.unity, "status", "--project-path", str(ROOT), "--until-ready",
                                         "--timeout", str(max(1, min(10, int(remaining)))), "--format", "json"], cwd=ROOT,
                                        capture_output=True, encoding="utf-8", errors="replace", timeout=min(25, remaining))
                (self.directory / f"{name}-{entry['attempts']}.log").write_text(result.stdout + result.stderr, encoding="utf-8")
                response = json.loads(result.stdout)
                if result.returncode == 0 and response.get("success") is True:
                    candidates = (response.get("data") or {}).get("instances", [])
                    if not any(os.path.normcase(os.path.normpath(item.get("projectPath", item.get("project", ""))))
                               == os.path.normcase(str(ROOT)) and item.get("state") == "ready" for item in candidates):
                        raise RuntimeError("The requested project did not report ready.")
                    entry["passed"] = True
                    return
                if not transient_editor_status(response):
                    raise RuntimeError("Editor precondition failed; inspect " + name + " logs.")
                remaining = 60 - (time.monotonic() - started)
                if remaining > 0:
                    time.sleep(min(2 ** min(entry["attempts"], 3), 8, remaining))
            raise TimeoutError("Editor did not become ready within 60 seconds.")
        finally:
            entry["elapsedSeconds"] = round(time.monotonic() - started, 3)
            self.progress(f"END {name}: {entry['elapsedSeconds']}s, passed={entry['passed']}")

    def quick(self):
        for name in QUICK_CHECKS:
            self.check(name)

    def check(self, name):
        self.run(name, [sys.executable, "-B", *QUICK_CHECKS[name]])

    def unity_tests(self):
        self.ready()
        parameters = ["--args", json.dumps([str(self.directory)])]
        status_path = ROOT / "Temp/pipeline_test_status.json"
        before = status_path.stat().st_mtime_ns if status_path.exists() else None
        complete = False
        requested = False
        try:
            self.cli("test-isolation", ["script", "run", "Tools/ValidationEditor.cs"],
                     ["--entry", "ValidationEditor.BeginTests", *parameters])
            requested = True
            self.cli("unity-tests-start", ["test", "run"],
                     ["--mode", "editor", "--filter", getattr(self.args, "test_filter", "InteractiveShowcase"), "--async_tests", "true"])
            deadline = time.monotonic() + 240
            while time.monotonic() < deadline:
                status = read_json(status_path)
                fresh = status_path.exists() and status_path.stat().st_mtime_ns != before
                if fresh and status and status.get("status") in ("completed", "failed", "cancelled"):
                    save(self.directory / "unity-tests.json", status)
                    complete = True
                    summary = status.get("summary", {})
                    if (status["status"] != "completed" or summary.get("total", 0) == 0
                            or summary.get("passed") != summary.get("total")):
                        raise RuntimeError("Unity tests failed or skipped; inspect unity-tests.xml and unity-tests.json.")
                    xml = ET.parse(self.directory / "unity-tests.xml").getroot()
                    if xml.get("result") != "Passed" or int(xml.get("total", "0")) != summary["total"]:
                        raise RuntimeError("Unity XML result does not agree with the test summary.")
                    return
                time.sleep(2)
            raise TimeoutError("Unity tests timed out; see the per-run logs.")
        finally:
            cleanup_errors = []
            if (self.directory / "editor-state.json").is_file():
                if requested and not complete:
                    try:
                        self.cli("unity-tests-cancel", ["test", "cancel"])
                    except Exception as error:
                        cleanup_errors.append(str(error))
                try:
                    self.wait_editor("test-stop-ready")
                    self.cli("test-play-stop", ["editor.playmode", "stop"])
                except Exception as error:
                    cleanup_errors.append(str(error))
                try:
                    self.wait_editor("test-editor-ready")
                    self.cli("test-restore", ["script", "run", "Tools/ValidationEditor.cs"],
                             ["--entry", "ValidationEditor.EndTests", *parameters])
                except Exception as error:
                    cleanup_errors.append(str(error))
            if cleanup_errors:
                self.report["cleanupErrors"] = cleanup_errors
                raise RuntimeError("Test cleanup incomplete; editor-state.json preserves the original scene setup.")

    def build(self):
        self.ready()
        method = ("BuildPrototype1" if self.args.prototype else "Build") + ("Release" if self.args.release else "")
        self.cli("build", ["script", "run", "Tools/BuildWindows.cs"],
                 ["--entry", "Prototype0WindowsBuild." + method, "--timeout", "600"], timeout=600)
        build, report, evidence = locations(ROOT, self.args.prototype, not self.args.release)
        validate(ROOT, self.args.prototype, not self.args.release)
        shutil.copy2(report, self.directory / "build.json")
        shutil.copy2(evidence, self.directory / "build-evidence.json")

    def e2e(self):
        evidence = validate(ROOT, self.args.prototype, True)
        build, _, _ = locations(ROOT, self.args.prototype, True)
        settings = check_synthetic_settings(build, self.args.prototype)
        save(self.directory / "build-evidence.json", evidence)
        # Run a disposable copy so the authored and built config never need restoration.
        player = self.directory / "player"
        shutil.copytree(build, player, ignore=shutil.ignore_patterns("*.pdb", "*.log", "*_BackUpThisFolder_ButDontShipItWithYourGame", "*_BurstDebugInformation_DoNotShip"))
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as reservation:
            reservation.bind(("127.0.0.1", 0))
            settings["port"] = reservation.getsockname()[1]
        save(player / "config/vision.json", settings)
        self.report["effectiveVisionSettings"] = settings
        observed = self.directory / "observed"
        observed.mkdir()
        save(observed / "command.json", dict(id=0, mode="idle", expectedFace=False, x=.5, y=.5))
        flag = "--experience-validation-dir" if self.args.prototype else "--vision-validation-dir"
        process = None
        try:
            process = subprocess.Popen([str(player / "InteractiveShowcase.exe"), flag, str(observed),
                                        "-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540",
                                        "-logFile", str(observed / "player.log")], cwd=player,
                                       creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            started = time.monotonic()
            wait_for_frames(process, observed / "status.json", self.args.startup_timeout)
            self.report["playerReadySeconds"] = round(time.monotonic() - started, 3)
            # Run the scenario controller here so its finally block owns/cleans its sender,
            # including on Ctrl+C. Each scenario already has a bounded deadline.
            from validate_experience import ExperienceValidation
            from validate_pipeline import PipelineValidation
            scenario = (ExperienceValidation if self.args.prototype else PipelineValidation)(observed, settings["port"])
            self.progress("START player-scenarios")
            with (self.directory / "player-scenarios.log").open("w", encoding="utf-8") as log, contextlib.redirect_stdout(log):
                scenario_result = scenario.run(self.args.soak_seconds)
            if scenario_result != 0:
                raise RuntimeError("Player scenarios failed; inspect observed/report.json.")
            if not (read_json(observed / "report.json") or {}).get("passed"):
                raise RuntimeError("Player scenario report missing or failed.")
        finally:
            stop_owned(process)
            self.report["playerStopped"] = process is None or process.poll() is not None

    def package(self):
        self.run("package", [sys.executable, "-B", ROOT / "Tools/package_release.py",
                             "--prototype", str(self.args.prototype), "--version", self.args.version])
        self.run("package-check", [sys.executable, "-B", ROOT / "Tools/verify_package.py",
                                   ROOT / "dist" / f"InteractiveShowcase-{self.args.version}.zip"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("task", choices=("quick", "unity", "build", "e2e", "full", "package", "report", *QUICK_CHECKS))
    parser.add_argument("--prototype", type=int, choices=(0, 1), default=1)
    parser.add_argument("--test-filter", default="InteractiveShowcase", help="Unity test name filter; defaults to all project tests.")
    parser.add_argument("--release", action="store_true")
    parser.add_argument("--version")
    parser.add_argument("--soak-seconds", type=int, default=0)
    parser.add_argument("--startup-timeout", type=int, default=90)
    parser.add_argument("--verbose", action="store_true", help="Show progress; full logs are always saved.")
    parser.add_argument("--run", default="latest", help="Saved run ID for the read-only report task.")
    args = parser.parse_args()
    if args.soak_seconds < 0 or args.startup_timeout <= 0:
        parser.error("Durations must be nonnegative; startup timeout must be positive.")
    if args.release and args.task != "build":
        parser.error("--release is only for the build task.")
    if args.task == "package" and not args.version:
        parser.error("package requires --version.")
    if args.task == "report":
        try:
            print(json.dumps(summarize(select_run(ROOT / "TestResults/runs", args.run)), ensure_ascii=True))
        except (OSError, ValueError) as error:
            parser.exit(1, str(error) + "\n")
        return 0
    tasks = Tasks(args)
    started = time.monotonic()
    try:
        operations = {"quick": tasks.quick, "unity": tasks.unity_tests, "build": tasks.build,
                      "e2e": tasks.e2e, "package": tasks.package}
        for task in (("quick", "unity", "build", "e2e") if args.task == "full" else (args.task,)):
            tasks.report["phase"] = task
            if task in QUICK_CHECKS:
                tasks.check(task)
            else:
                operations[task]()
        after = snapshot()
        tasks.report["sourceAfter"] = after
        if after["fingerprint"] != tasks.report["source"]["fingerprint"]:
            raise RuntimeError("Sources changed during validation; inspect changes and rerun affected checks.")
        tasks.report["passed"] = True
    except (Exception, KeyboardInterrupt) as error:
        tasks.report["failure"] = str(error) or type(error).__name__
        tasks.progress(tasks.report["failure"])
    finally:
        tasks.report["elapsedSeconds"] = round(time.monotonic() - started, 3)
        tasks.report["failureCategory"] = failure_category(tasks.report)
        save(tasks.directory / "report.json", tasks.report)
        print(json.dumps(summarize(tasks.directory), ensure_ascii=True), flush=True)
    return 0 if tasks.report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
