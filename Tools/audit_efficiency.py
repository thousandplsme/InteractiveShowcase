"""Bounded metadata-only usage sampling for explicitly selected local Codex sessions."""
import argparse
from collections import Counter
from datetime import datetime, timezone
import json
import os
from pathlib import Path


def sample(path, limit):
    with path.open("rb") as stream:
        stream.seek(0, 2)
        size = stream.tell()
        offset = max(0, size - limit)
        stream.seek(offset)
        raw = stream.read(limit)
    lines = raw.splitlines()
    if offset:
        lines = lines[1:]  # Never interpret a partial JSON record.
    calls, contexts, checkpoints = Counter(), [], []
    output_characters = 0
    timestamps = []
    for line in lines:
        try:
            record = json.loads(line)
        except (ValueError, UnicodeDecodeError):
            continue
        payload = record.get("payload", {})
        timestamp = record.get("timestamp")
        if timestamp:
            timestamps.append(timestamp)
        if record.get("type") == "turn_context":
            contexts.append(dict(timestamp=timestamp, turn=payload.get("turn_id"), model=payload.get("model"),
                                 effort=payload.get("effort", payload.get("reasoning_effort"))))
        if record.get("type") == "response_item":
            kind = payload.get("type")
            if kind in ("function_call", "custom_tool_call"):
                calls[payload.get("name", "unknown")] += 1
            elif kind in ("function_call_output", "custom_tool_call_output"):
                output = payload.get("output", "")
                output_characters += len(output) if isinstance(output, str) else len(json.dumps(output))
        if record.get("type") == "event_msg" and payload.get("type") == "token_count" and payload.get("info"):
            checkpoints.append(dict(timestamp=timestamp, **payload["info"]))
    latest = checkpoints[-1] if checkpoints else None
    deltas = []
    for previous, current in zip(checkpoints, checkpoints[1:]):
        before, after = previous.get("total_token_usage", {}), current.get("total_token_usage", {})
        delta = {key: after[key] - before[key] for key in after if key in before}
        if not any(value < 0 for value in delta.values()) and any(delta.values()):
            deltas.append(dict(fromUtc=previous["timestamp"], toUtc=current["timestamp"], tokens=delta))
    return dict(fileName=path.name, bytesRead=len(raw), tailOnly=offset > 0,
                sampledFromUtc=min(timestamps) if timestamps else None,
                sampledToUtc=max(timestamps) if timestamps else None,
                toolCallsWithinSample=dict(calls), toolOutputCharactersWithinSample=output_characters,
                turnContextsWithinSample=contexts, latestUsage=latest, usageIntervalsWithinSample=deltas)


def run_summary(root):
    rows = []
    for path in sorted((root / "TestResults/runs").glob("*/report.json")):
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        rows.append(dict(run=path.parent.name, task=data.get("task"), phase=data.get("phase"),
                         startedUtc=data.get("startedUtc"), elapsedSeconds=data.get("elapsedSeconds"),
                         passed=data.get("passed"), failure=data.get("failure"),
                         stepCount=len(data.get("steps", []))))
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--thread", action="append", required=True, help="Exact thread UUID, repeat for selected comparisons")
    parser.add_argument("--tail-bytes", type=int, default=1048576)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    import re
    if not 0 < args.tail_bytes <= 2097152 or any(not re.fullmatch(r"[0-9a-f-]{36}", thread) for thread in args.thread):
        parser.error("Use exact thread UUIDs and a positive tail limit <= 2 MiB.")
    sessions = Path(os.environ["USERPROFILE"]) / ".codex/sessions"
    candidates = {thread: [] for thread in args.thread}
    # Filename inventory only. No other session contents are opened.
    for path in sessions.rglob("*.jsonl"):
        for thread in args.thread:
            if path.stem.endswith(thread):
                candidates[thread].append(path)
    result = dict(schemaVersion=1, collectedUtc=datetime.now(timezone.utc).isoformat(),
                  notes=["Cumulative token counters include replayed/cache input; not unique context or billed credits.",
                         "Tool counts and character lengths cover only complete records in the bounded tail.",
                         "Intervals are counter differences, not causal allocation to implementation/test/reporting.",
                         "No chat prose, tool arguments, credential values, or raw tool outputs are exported."],
                  sessions={thread: [sample(path, args.tail_bytes) for path in paths] for thread, paths in candidates.items()},
                  validationRuns=run_summary(Path(__file__).resolve().parents[1]))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(dict(output=str(args.output), sessionFiles=sum(map(len, candidates.values())),
                          runs=len(result["validationRuns"]))))


if __name__ == "__main__":
    main()
