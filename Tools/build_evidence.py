"""Bind a Unity build to its inputs and distributable bytes. Standard library only."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[1]
BUILD_INPUTS = ("Assets", "Packages", "ProjectSettings", "config", "Tools/BuildWindows.cs", "Tools/build_evidence.py")
GENERATED_SETTINGS = ("Assets/Settings/DefaultVolumeProfile.asset", "Assets/Settings/PC_RPAsset.asset",
                      "Assets/Settings/UniversalRenderPipelineGlobalSettings.asset", "ProjectSettings/ProjectSettings.asset")


def normalize_generated(name, content):
    """Only observed Unity 6000.3/URP build-generated fields; other edits stay significant."""
    text = content.decode("utf-8").replace("\r\n", "\n")
    if name.endswith("/PC_RPAsset.asset"):
        return re.sub(r"(?m)^  m_Prefilter\w+: \d+\n", "", text)
    if name.endswith("/UniversalRenderPipelineGlobalSettings.asset"):
        return re.sub(r"(?m)^    m_RuntimeSettings:\n      m_List:(?: \[\])?(?:\n      - rid: \d+)*", "", text)
    if name.endswith("/DefaultVolumeProfile.asset"):
        for block in ("  worldOffset:\n    m_OverrideState: 1\n    m_Value: {x: 0, y: 0, z: 0}\n",
                      "  filter:\n    m_OverrideState: 1\n    m_Value: 0\n",
                      "  - {fileID: -7750755424749557576}\n", "  - {fileID: -5139089513906902183}\n"):
            text = text.replace(block, "")
    if name == "ProjectSettings/ProjectSettings.asset":
        text = text.replace("  preloadedAssets:\n  - {fileID: -944628639613478452, guid: 052faaac586de48259a63d0c4782560b, type: 3}\n", "  preloadedAssets: []\n")
        text = text.replace("  m_BuildTargetBatching:\n  - m_BuildTarget: Standalone\n    m_StaticBatching: 1\n    m_DynamicBatching: 0\n", "  m_BuildTargetBatching: []\n")
    return text


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def git(root, *args):
    return subprocess.check_output(["git", *args], cwd=root)


def snapshot(root=ROOT, build_only=False):
    names = git(root, "ls-files", "-co", "--exclude-standard", "-z", "--",
                *(BUILD_INPUTS if build_only else ())).decode("utf-8").split("\0")
    files = {name: digest(root / name) if (root / name).is_file() else None
             for name in sorted(set(names) - {""})}
    fingerprint = hashlib.sha256(json.dumps(files, sort_keys=True, ensure_ascii=True).encode()).hexdigest()
    return dict(commit=git(root, "rev-parse", "HEAD").decode().strip(),
                dirty=bool(git(root, "status", "--porcelain")), fingerprint=fingerprint,
                files=files)


def distribution_files(build):
    """The same selection is used when sealing and packaging a build."""
    for path in sorted(build.rglob("*")):
        relative = path.relative_to(build)
        if any(part.endswith(("_BurstDebugInformation_DoNotShip", "_BackUpThisFolder_ButDontShipItWithYourGame"))
               for part in relative.parts):
            continue
        if path.is_file() and path.suffix.lower() not in (".pdb", ".log"):
            yield path


def locations(root, prototype, development):
    build = root / "Builds" / f"WindowsPrototype{prototype}{'' if development else 'Release'}"
    reports = root / "TestResults" / ("prototype1" if prototype else "")
    stem = "windows-build" if development else "windows-release-build"
    return build, reports / (stem + ".json"), reports / (stem + "-evidence.json")


def save(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(data, indent=2), encoding="utf-8")
    temporary.replace(path)


def begin(root, prototype, development):
    build, report, evidence = locations(root, prototype, development)
    source = snapshot(root, build_only=True)
    data = dict(schemaVersion=1, phase="started", runId=uuid.uuid4().hex,
                startedUtc=datetime.now(timezone.utc).isoformat(), prototype=prototype,
                developmentBuild=development, source=source)
    # Invalidate any old success before a build can overwrite any output.
    save(evidence, data)
    if not development and source["dirty"]:
        raise ValueError("Commit the sources before a release build; development builds allow dirty sources.")
    backup = root / "TestResults/build-backups" / data["runId"]
    for name in GENERATED_SETTINGS:
        if (root / name).is_file():
            target = backup / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes((root / name).read_bytes())
    return data


def restore_generated(root, prototype, development):
    _, _, evidence = locations(root, prototype, development)
    data = json.loads(evidence.read_text(encoding="utf-8"))
    if data.get("phase") != "started" or not re.fullmatch(r"[0-9a-f]{32}", data.get("runId", "")):
        raise ValueError("No active build snapshot to restore.")
    backup = root / "TestResults/build-backups" / data["runId"]
    pending = []
    for name in GENERATED_SETTINGS:
        expected = data["source"]["files"].get(name)
        if expected is None or digest(root / name) == expected:
            continue
        original = backup / name
        if not original.is_file() or digest(original) != expected:
            raise ValueError("Missing original settings backup: " + name)
        before, after = original.read_bytes(), (root / name).read_bytes()
        if normalize_generated(name, before) != normalize_generated(name, after):
            raise ValueError("Unexpected settings change; left untouched: " + name)
        pending.append((name, before, after))
    # Validate all changes before restoring any; archive the generated bytes for diagnosis.
    changes = {}
    for name, before, after in pending:
        if (root / name).read_bytes() != after:
            raise ValueError("Settings changed concurrently; left untouched: " + name)
        generated = backup / "generated" / name
        generated.parent.mkdir(parents=True, exist_ok=True)
        generated.write_bytes(after)
        (root / name).write_bytes(before)
        changes[name] = dict(before=hashlib.sha256(before).hexdigest(), generated=hashlib.sha256(after).hexdigest())
    data["restoredGeneratedSettings"] = changes
    save(evidence, data)
    return data


def finish(root, prototype, development):
    build, report, evidence = locations(root, prototype, development)
    data = json.loads(evidence.read_text(encoding="utf-8"))
    current = snapshot(root, build_only=True)
    if data["phase"] != "started" or current["fingerprint"] != data["source"]["fingerprint"] or current["commit"] != data["source"]["commit"]:
        raise ValueError("Build inputs changed during the build; evidence remains incomplete. Inspect changes and rebuild.")
    summary = json.loads(report.read_text(encoding="utf-8-sig"))
    expected_scene = f"Assets/Prototype{prototype}/Scenes/Prototype{prototype}.unity"
    if (summary.get("result") != "Succeeded" or summary.get("prototype", 0) != prototype
            or summary.get("developmentBuild") != development or summary.get("scene") != expected_scene):
        raise ValueError("The build report does not match the requested successful build.")
    if not (build / "InteractiveShowcase.exe").is_file():
        raise ValueError("Build executable missing.")
    data.update(phase="complete", finishedUtc=datetime.now(timezone.utc).isoformat(),
                reportSha256=digest(report),
                artifacts={p.relative_to(build).as_posix(): digest(p) for p in distribution_files(build)})
    save(evidence, data)
    return data


def validate(root, prototype, development):
    build, report, evidence = locations(root, prototype, development)
    if not evidence.is_file():
        raise ValueError("Build evidence missing. Rebuild with Tools/BuildWindows.cs.")
    data = json.loads(evidence.read_text(encoding="utf-8"))
    if (data.get("schemaVersion") != 1 or data.get("phase") != "complete"
            or data.get("prototype") != prototype or data.get("developmentBuild") != development):
        raise ValueError("Build evidence is incomplete or belongs to another target.")
    current = snapshot(root, build_only=True)
    if current["fingerprint"] != data["source"]["fingerprint"]:
        raise ValueError("Build inputs differ from the sealed build. Rebuild first.")
    if not development and (current["dirty"] or data["source"]["dirty"] or current["commit"] != data["source"]["commit"]):
        raise ValueError("Release requires the same clean commit at build and packaging time.")
    if digest(report) != data["reportSha256"]:
        raise ValueError("Build report changed after sealing.")
    actual = {p.relative_to(build).as_posix(): digest(p) for p in distribution_files(build)}
    if not actual or actual != data["artifacts"]:
        raise ValueError("Build files changed after sealing. Rebuild first.")
    return data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("begin", "restore", "finish", "check"))
    parser.add_argument("--prototype", type=int, choices=(0, 1), required=True)
    parser.add_argument("--development", action="store_true")
    args = parser.parse_args()
    try:
        action = {"begin": begin, "restore": restore_generated, "finish": finish, "check": validate}[args.action]
        data = action(ROOT, args.prototype, args.development)
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        parser.exit(1, str(error) + "\n")
    print(json.dumps(dict(phase=data["phase"], runId=data["runId"], source=data["source"]["fingerprint"])))


if __name__ == "__main__":
    main()
