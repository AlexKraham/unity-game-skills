#!/usr/bin/env python3
"""Stand-in for the Unity Editor binary in tests of unity_project.py.

It understands the arguments the tool passes and writes the files a real
batch-mode run would: the log, a test results file, capture reports, a build
report. FAKE_UNITY_MODE selects a failure to simulate.
"""

import json
import os
import struct
import sys
import zlib
from pathlib import Path


def value(args, flag):
    return args[args.index(flag) + 1] if flag in args else None


def png(width, height, color):
    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)
    row = b"\x00" + bytes(color) * width
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(row * height)) + chunk(b"IEND", b""))


def write_results(path, passed, failed):
    total = passed + failed
    cases = "".join(f'<test-case fullname="Game.Tests.Passing{i}" result="Passed"/>' for i in range(passed))
    cases += "".join(
        f'<test-case fullname="Game.Tests.Failing{i}" result="Failed"><failure><message>expected 1 but was 2\nmore</message></failure></test-case>'
        for i in range(failed)
    )
    result = "Failed" if failed else "Passed"
    Path(path).write_text(
        f'<?xml version="1.0"?><test-run result="{result}" total="{total}" passed="{passed}" failed="{failed}" skipped="0">{cases}</test-run>',
        encoding="utf-8",
    )


def run_capture(project, mode):
    job = json.loads((project / "artifacts/.capture-job.json").read_text(encoding="utf-8"))
    for capture in job["captures"]:
        state = capture["state"] if capture["hasState"] else None
        failed = mode == "capture-blank"
        shot = project / capture["screenshot"]
        shot.parent.mkdir(parents=True, exist_ok=True)
        shot.write_bytes(png(capture["width"] // 20, capture["height"] // 20, (40, 90, 160)) + b"\0" * 1024)
        report = {
            "runId": "stale-run" if mode == "capture-stale" else job["runId"],
            "mode": capture["mode"], "state": state, "requestedState": state, "appliedState": state,
            "viewport": {"width": capture["width"], "height": capture["height"]},
            "gpu": {"renderer": "Fake GPU", "softwareRendered": False},
            "result": {
                "ok": not failed, "reason": "low-variance" if failed else "nonblank",
                "metrics": {"colorEntropyBits": 2.5, "edgeDensity": 0.1, "luminance": {"contrast": 80}, "dominantColorShare": 0.4},
                "renderBudget": {"rows": [
                    {"metric": "drawCalls", "actual": 400 if mode == "capture-over-budget" else 60, "limit": 300,
                     "ok": mode != "capture-over-budget"},
                ]},
            },
            "screenshotPath": capture["screenshot"],
            "consoleErrors": ["NullReferenceException"] if mode == "capture-errors" else [], "pageErrors": [],
            "consoleErrorCount": 1 if mode == "capture-errors" else 0, "pageErrorCount": 0,
        }
        (project / capture["report"]).write_text(json.dumps(report), encoding="utf-8")
    for sequence in job["sequences"]:
        folder = project / sequence["directory"]
        folder.mkdir(parents=True, exist_ok=True)
        frames = [{"file": f"frame-{i:03d}.png", "time": i / 30} for i in range(sequence["frames"])]
        (folder / "sequence.json").write_text(json.dumps({
            "kind": "sequence", "runId": job["runId"], "mode": sequence["mode"], "ok": True,
            "contactSheet": sequence["directory"] + "/contact-sheet.png", "frames": frames,
            "consoleErrorCount": 0, "pageErrorCount": 0,
        }), encoding="utf-8")
    if mode != "capture-crash":
        (project / "artifacts/.capture-result.json").write_text(json.dumps({"jobId": job["jobId"]}), encoding="utf-8")


def main():
    args = sys.argv[1:]
    mode = os.environ.get("FAKE_UNITY_MODE", "")
    project = Path(value(args, "-projectPath"))
    log = Path(value(args, "-logFile"))
    record = os.environ.get("FAKE_UNITY_ARGS")
    if record:
        with open(record, "a", encoding="utf-8") as handle:
            handle.write(json.dumps(args) + "\n")

    if mode == "project-open":
        log.write_text("It looks like another Unity instance is running with this project open.\n", encoding="utf-8")
        return 1
    if mode == "compile-error":
        log.write_text(
            "Assets/Game/Core/ArenaGame.cs(12,5): error CS0103: The name 'missing' does not exist in the current context\n"
            "Assets/Game/Core/ArenaGame.cs(12,5): error CS0103: The name 'missing' does not exist in the current context\n",
            encoding="utf-8",
        )
        return 1
    log.write_text("fake unity ran\n", encoding="utf-8")

    if "-runTests" in args:
        if value(args, "-testFilter") == "GameSkills.Evidence.Tests.EvidenceCaptureRunner":
            run_capture(project, mode)
            write_results(value(args, "-testResults"), 1, 0)
            return 0
        if mode == "no-results":
            return 3
        failed = 2 if mode == "tests-fail" else 0
        passed = 0 if mode == "no-tests" else 3
        write_results(value(args, "-testResults"), passed, failed)
        return 2 if failed else 0

    if "-executeMethod" in args:
        output = Path(value(args, "-gameSkillsBuildOutput"))
        succeeded = mode != "build-fail"
        if succeeded:
            output.mkdir(parents=True, exist_ok=True)
            (output / "player.bin").write_bytes(b"player" * 100)
        report = project / "artifacts/build-report.json"
        report.parent.mkdir(parents=True, exist_ok=True)
        report.write_text(json.dumps({
            "result": "Succeeded" if succeeded else "Failed", "succeeded": succeeded,
            "target": value(args, "-gameSkillsBuildTarget"), "outputPath": str(output),
            "totalSizeBytes": 600 * 1024 * 1024, "totalSeconds": 12.5, "errors": 0 if succeeded else 3,
            "development": "-gameSkillsDevelopment" in args,
        }), encoding="utf-8")
        return 0 if succeeded else 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
