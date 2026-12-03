"""Read one saved validation run; never execute tests or read source snapshots into output."""
import argparse
import json
from pathlib import Path
import re


def read_json(path):
    try:
        return json.loads(Path(path).read_text(encoding="utf-8-sig"))
    except (OSError, ValueError):
        return None


def failure_category(report):
    """Routing hints, not proof of the underlying defect. Preserve the original failure."""
    if report.get("passed"):
        return "passed"
    message = report.get("failure", "").lower()
    if report.get("cleanupErrors"):
        return "cleanup"
    if "keyboardinterrupt" in message:
        return "interrupted"
    if "sources changed" in message or "inputs changed" in message:
        return "source-drift"
    if any(word in message for word in ("permission", "winerror", "cli missing", "venv", "environment failed")):
        return "environment"
    if any(word in message for word in ("compilation failed", "c# compilation", "successful compilation")):
        return "compilation"
    if any(word in message for word in ("editor", "recompile", "preflight", "isolation")):
        return "editor-precondition"
    if "unity tests failed" in message or "python-tests failed" in message:
        return "application-test"
    if "tool-tests failed" in message:
        return "tooling-test"
    if any(word in message for word in ("evidence", "sealed", "checksum", "profile requires", "durations")):
        return "integrity-or-profile"
    if "startup" in message or "readiness" in message:
        return "player-startup"
    if "scenario" in message:
        return "player-scenario"
    return "unknown"


def summarize(directory):
    directory = Path(directory)
    report = read_json(directory / "report.json")
    if report is None:
        raise ValueError("Missing or invalid report.json: " + str(directory))
    before, after = report.get("source", {}), report.get("sourceAfter", {})
    changed = None
    if "files" in before and "files" in after:
        changed = sorted(name for name in set(before["files"]) | set(after["files"])
                         if before["files"].get(name) != after["files"].get(name))
    result = dict(run=directory.name, task=report.get("task"), prototype=report.get("prototype"),
                  passed=report.get("passed", False), phase=report.get("phase"),
                  elapsedSeconds=report.get("elapsedSeconds"), category=failure_category(report),
                  changedFiles=changed, failure=report.get("failure"),
                  failedSteps=[step.get("name") for step in report.get("steps", []) if not step.get("passed")],
                  report=str(directory / "report.json"))
    for name in ("tool-tests", "python-tests"):
        log = directory / (name + ".log")
        if log.is_file():
            # Test totals are at the end. Avoid loading full tracebacks just to find the count.
            with log.open("rb") as stream:
                stream.seek(0, 2)
                stream.seek(max(0, stream.tell() - 8192))
                tail = stream.read().decode("utf-8", errors="replace")
            matches = re.findall(r"Ran (\d+) tests? in", tail)
            if matches:
                result[name] = dict(total=int(matches[-1]), passed=bool(re.search(r"(?m)^OK\s*$", tail)))
    tests = read_json(directory / "unity-tests.json")
    if tests:
        result["unityTests"] = tests.get("summary")
    scenarios = read_json(directory / "observed/report.json")
    if scenarios:
        result["scenarios"] = dict(passed=scenarios.get("passed"), checks=len(scenarios.get("checks", [])))
    if "playerStopped" in report:
        result["playerStopped"] = report["playerStopped"]
    return result


def select_run(root, name):
    root = Path(root).resolve()
    if name == "latest":
        candidates = sorted(p.parent for p in root.glob("*/report.json"))
        if not candidates:
            raise ValueError("No completed run reports found.")
        return candidates[-1]
    candidate = (root / name).resolve()
    if candidate.parent != root:
        raise ValueError("Select a run ID directly under TestResults/runs.")
    return candidate


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", default="latest")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1] / "TestResults/runs"
    try:
        print(json.dumps(summarize(select_run(root, args.run)), ensure_ascii=True))
    except (OSError, ValueError) as error:
        parser.exit(1, str(error) + "\n")


if __name__ == "__main__":
    main()
