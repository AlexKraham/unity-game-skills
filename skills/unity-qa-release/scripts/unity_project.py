#!/usr/bin/env python3
"""Compile, test, capture and build a Unity project from the command line.

Runs the Unity Editor in batch mode, so no Editor window is needed:

    python3 unity_project.py compile --project .
    python3 unity_project.py test    --project . [--platform playmode|editmode|all] [--filter NAME]
    python3 unity_project.py capture --project . --manifest artifacts/evidence.json [--seed N]
    python3 unity_project.py capture --project . --out artifacts/shots [--mobile] [--state NAME] [--run-id ID]
    python3 unity_project.py sequence --project . --state NAME --out artifacts/pass-1/motion [--frames 24] [--every 2]
    python3 unity_project.py compare --project . --manifest artifacts/evidence.json [--update]
    python3 unity_project.py build   --project . --target StandaloneOSX --output Builds/Game.app

The verdict comes from Unity's exit code and from the result files it writes,
never from log text alone. Unity cannot open one project twice: when the
project is already open in an Editor, `capture --prepare` (or `sequence
--prepare`) writes the job, the open Editor runs the capture test, and
`capture --collect` reads the reports.

`capture`, `sequence` and `build` need the GameSkills evidence scripts in the project
(Assets/GameSkills/Evidence). Starter games already have them.

Exit codes: 0 passed, 1 failed, 2 usage or setup error, 4 project already open.
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import uuid
import zlib
import xml.etree.ElementTree as ET
from pathlib import Path

EXIT_OK = 0
EXIT_FAILED = 1
EXIT_SETUP = 2
EXIT_PROJECT_OPEN = 4

IDENTIFIER = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$")
VIEWPORTS = {"desktop": (1280, 720), "mobile": (780, 1688)}
JOB_PATH = "artifacts/.capture-job.json"
RESULT_PATH = "artifacts/.capture-result.json"
BUILD_REPORT_PATH = "artifacts/build-report.json"
OUTPUT_DIR = "artifacts/unity"
CAPTURE_TEST = "GameSkills.Evidence.Tests.EvidenceCaptureRunner"
EVIDENCE_SCRIPT = "Assets/GameSkills/Evidence/EvidenceCapture.cs"
ALREADY_OPEN = re.compile(r"another Unity instance is running with this project open", re.IGNORECASE)
COMPILER_ERROR = re.compile(r"^(?P<where>\S.*?\(\d+,\d+\)): error (?P<code>CS\d+): (?P<text>.*)$")
BUILD_TARGETS = ("StandaloneOSX", "StandaloneWindows64", "StandaloneLinux64", "Android", "iOS", "WebGL")


class SetupError(Exception):
    """The request cannot run as given."""


def project_dir(value: str) -> Path:
    project = Path(value).expanduser().resolve()
    if not (project / "ProjectSettings" / "ProjectVersion.txt").is_file():
        raise SetupError(f"not a Unity project (no ProjectSettings/ProjectVersion.txt): {project}")
    return project


def editor_version(project: Path) -> str:
    text = (project / "ProjectSettings" / "ProjectVersion.txt").read_text(encoding="utf-8")
    match = re.search(r"^m_EditorVersion:\s*(\S+)", text, re.MULTILINE)
    if not match:
        raise SetupError("ProjectVersion.txt has no m_EditorVersion")
    return match.group(1)


def editor_candidates(version: str) -> list[str]:
    """Where Unity Hub installs an Editor of this version, per platform."""
    if sys.platform == "darwin":
        patterns = [f"/Applications/Unity/Hub/Editor/{version}*/Unity.app/Contents/MacOS/Unity"]
    elif os.name == "nt":
        roots = [os.environ.get("ProgramFiles", r"C:\Program Files"), os.environ.get("ProgramW6432", "")]
        patterns = [str(Path(root) / "Unity" / "Hub" / "Editor" / f"{version}*" / "Editor" / "Unity.exe") for root in roots if root]
    else:
        patterns = [str(Path.home() / "Unity" / "Hub" / "Editor" / f"{version}*" / "Editor" / "Unity")]
    found: list[str] = []
    for pattern in patterns:
        found.extend(sorted(glob.glob(pattern)))
    return found


def find_editor(project: Path, explicit: str | None) -> str:
    chosen = explicit or os.environ.get("UNITY_EDITOR")
    if chosen:
        if not Path(chosen).expanduser().is_file():
            raise SetupError(f"Unity editor not found at {chosen}")
        return str(Path(chosen).expanduser())
    version = editor_version(project)
    candidates = editor_candidates(version)
    if not candidates:
        raise SetupError(
            f"Unity {version} is not installed where Unity Hub puts it. Install that version, "
            "or pass --unity PATH (or set UNITY_EDITOR) to use another one on purpose."
        )
    return candidates[0]


def run_unity(editor: str, project: Path, name: str, arguments: list[str], timeout: float) -> tuple[int, Path, str]:
    """Run the Editor in batch mode. Returns (exit code, log path, log text)."""
    out_dir = project / OUTPUT_DIR
    out_dir.mkdir(parents=True, exist_ok=True)
    log_path = out_dir / f"{name}.log"
    if log_path.exists():
        log_path.unlink()
    command = [editor, "-batchmode", "-projectPath", str(project), "-logFile", str(log_path), *arguments]
    try:
        completed = subprocess.run(command, timeout=timeout, check=False)
        code = completed.returncode
    except subprocess.TimeoutExpired:
        print(f"Unity did not finish within {timeout:.0f}s; see {log_path}", file=sys.stderr)
        code = 124
    except OSError as exc:
        raise SetupError(f"cannot start Unity ({editor}): {exc}") from exc
    try:
        log = log_path.read_text(encoding="utf-8", errors="replace")
    except OSError:
        log = ""
    return code, log_path, log


def compiler_errors(log: str) -> list[str]:
    seen: list[str] = []
    for line in log.splitlines():
        match = COMPILER_ERROR.match(line.strip())
        if match:
            entry = f"{match['where']}: {match['code']}: {match['text']}"
            if entry not in seen:
                seen.append(entry)
    return seen


def project_open_failure(log: str, log_path: Path) -> int | None:
    if not ALREADY_OPEN.search(log):
        return None
    print(
        "The project is open in a Unity Editor, and Unity cannot open one project twice.\n"
        "Close that Editor, or use it: run the check from its Test Runner or your editor bridge.\n"
        "For captures: `capture --prepare`, run the PlayMode test "
        f"{CAPTURE_TEST} there, then `capture --collect`.\nLog: {log_path}",
        file=sys.stderr,
    )
    return EXIT_PROJECT_OPEN


def report_compile_failure(log: str, log_path: Path) -> bool:
    errors = compiler_errors(log)
    if not errors:
        return False
    print(f"FAIL compile: {len(errors)} compiler error(s)")
    for error in errors[:30]:
        print(f"  {error}")
    print(f"Log: {log_path}")
    return True


# --- compile ---------------------------------------------------------------


def command_compile(args: argparse.Namespace) -> int:
    project = project_dir(args.project)
    editor = find_editor(project, args.unity)
    code, log_path, log = run_unity(editor, project, "compile", ["-nographics", "-quit"], args.timeout)
    opened = project_open_failure(log, log_path)
    if opened is not None:
        return opened
    if report_compile_failure(log, log_path):
        return EXIT_FAILED
    if code != 0:
        print(f"FAIL compile: Unity exited with {code}. Log: {log_path}")
        return EXIT_FAILED
    print(f"PASS compile ({editor_version(project)}). Log: {log_path}")
    return EXIT_OK


# --- test ------------------------------------------------------------------


def read_test_results(path: Path) -> dict:
    """Totals and failures from a Unity Test Framework (NUnit 3) results file."""
    root = ET.parse(path).getroot()
    failures = []
    for case in root.iter("test-case"):
        if case.get("result") != "Failed":
            continue
        message = case.findtext("failure/message") or ""
        failures.append({"name": case.get("fullname") or case.get("name") or "?", "message": message.strip()})
    return {
        "result": root.get("result", ""),
        "total": int(root.get("total", 0)),
        "passed": int(root.get("passed", 0)),
        "failed": int(root.get("failed", 0)),
        "skipped": int(root.get("skipped", 0)),
        "failures": failures,
    }


def run_tests(editor: str, project: Path, platform: str, extra: list[str], timeout: float, graphics: bool) -> tuple[int, dict | None, Path, str]:
    results = project / OUTPUT_DIR / f"test-results-{platform}.xml"
    results.parent.mkdir(parents=True, exist_ok=True)
    if results.exists():
        results.unlink()
    # No -quit: with -runTests the Editor exits by itself, and -quit races the results file.
    arguments = ["-runTests", "-testPlatform", platform, "-testResults", str(results), *extra]
    if not graphics:
        arguments.insert(0, "-nographics")
    code, log_path, log = run_unity(editor, project, f"test-{platform}", arguments, timeout)
    summary = None
    if results.is_file():
        try:
            summary = read_test_results(results)
        except (ET.ParseError, ValueError, OSError):
            summary = None
    return code, summary, log_path, log


def command_test(args: argparse.Namespace) -> int:
    project = project_dir(args.project)
    editor = find_editor(project, args.unity)
    platforms = ["EditMode", "PlayMode"] if args.platform == "all" else ["EditMode" if args.platform == "editmode" else "PlayMode"]
    extra: list[str] = []
    if args.filter:
        extra += ["-testFilter", args.filter]
    # Capture runs are their own command; keep them out of ordinary test runs.
    extra += ["-testCategory", args.category or "!Evidence"]

    worst = EXIT_OK
    for platform in platforms:
        code, summary, log_path, log = run_tests(editor, project, platform, extra, args.timeout, args.graphics)
        opened = project_open_failure(log, log_path)
        if opened is not None:
            return opened
        if report_compile_failure(log, log_path):
            return EXIT_FAILED
        if summary is None:
            print(f"FAIL {platform}: Unity exited with {code} and wrote no readable results. Log: {log_path}")
            worst = EXIT_FAILED
            continue
        passed = code == 0 and summary["failed"] == 0 and summary["result"].startswith("Passed")
        if summary["total"] == 0 and code == 0:
            print(f"SKIP {platform}: no tests matched")
            continue
        print(
            f"{'PASS' if passed else 'FAIL'} {platform}: {summary['passed']} passed, {summary['failed']} failed, "
            f"{summary['skipped']} skipped of {summary['total']} (exit {code})"
        )
        for failure in summary["failures"][:20]:
            first_line = failure["message"].splitlines()[0] if failure["message"] else ""
            print(f"  {failure['name']}: {first_line}")
        if not passed:
            print(f"  Log: {log_path}")
            worst = EXIT_FAILED
    return worst


# --- capture ---------------------------------------------------------------


def check_identifier(value: object, label: str) -> str:
    if not isinstance(value, str) or not IDENTIFIER.match(value):
        raise SetupError(f"{label} must be 1-128 letters, digits, dots, underscores or hyphens, starting with a letter or digit")
    return value


def parse_size(value: str, label: str) -> tuple[int, int]:
    match = re.fullmatch(r"(\d{2,5})x(\d{2,5})", value)
    if not match:
        raise SetupError(f"{label} must look like 1280x720")
    return int(match.group(1)), int(match.group(2))


def manifest_captures(manifest: object) -> tuple[str, list[dict]]:
    """The run id and capture list of a version 1 evidence manifest."""
    if not isinstance(manifest, dict):
        raise SetupError("manifest must be a JSON object")
    run_id = check_identifier(manifest.get("runId"), "manifest runId")
    captures = manifest.get("captures")
    if not isinstance(captures, list) or not captures:
        raise SetupError("manifest requires a nonempty captures list")
    parsed = []
    for index, capture in enumerate(captures):
        if not isinstance(capture, dict):
            raise SetupError(f"capture {index} must be an object")
        mode, report = capture.get("mode"), capture.get("report")
        if mode not in VIEWPORTS:
            raise SetupError(f"capture {index} mode must be desktop or mobile")
        if "state" not in capture:
            raise SetupError(f"capture {index} requires state (a name or null)")
        state = capture["state"]
        if state is not None:
            check_identifier(state, f"capture {index} state")
        if not isinstance(report, str) or not report.endswith(".json"):
            raise SetupError(f"capture {index} report must be a .json path")
        parsed.append({"mode": mode, "state": state, "report": report})
    return run_id, parsed


def viewport_sizes(args: argparse.Namespace) -> dict[str, tuple[int, int]]:
    sizes = dict(VIEWPORTS)
    if args.desktop_size:
        sizes["desktop"] = parse_size(args.desktop_size, "--desktop-size")
    if args.mobile_size:
        sizes["mobile"] = parse_size(args.mobile_size, "--mobile-size")
    return sizes


def build_job(run_id: str, captures: list[dict], args: argparse.Namespace) -> dict:
    sizes = viewport_sizes(args)
    return {
        "jobId": uuid.uuid4().hex,
        "runId": run_id,
        "hasSeed": args.seed is not None,
        "seed": args.seed or 0,
        "settleFrames": args.settle_frames,
        "warmupFrames": args.warmup_frames,
        "scene": args.scene or "",
        "sequences": [],
        "captures": [
            {
                "mode": capture["mode"],
                "hasState": capture["state"] is not None,
                "state": capture["state"] or "",
                "width": sizes[capture["mode"]][0],
                "height": sizes[capture["mode"]][1],
                "report": capture["report"],
                "screenshot": re.sub(r"\.json$", ".png", capture["report"]),
            }
            for capture in captures
        ],
    }


def summary_line(report: dict) -> tuple[bool, str]:
    result = report.get("result") if isinstance(report.get("result"), dict) else {}
    errors = int(report.get("consoleErrorCount") or 0) + int(report.get("pageErrorCount") or 0)
    passed = result.get("ok") is True and errors == 0
    parts = ["PASS" if passed else "FAIL", str(report.get("mode")), report.get("requestedState") or "current-view"]
    if report.get("runId"):
        parts.append(f"run={report['runId']}")
    if result.get("error"):
        parts.append(f"error={result['error']}")
    elif result.get("ok") is not True:
        parts.append(f"reason={result.get('reason')}")
    if errors:
        parts.append(f"errors={errors}")
    gpu = report.get("gpu") or {}
    if gpu.get("renderer"):
        parts.append("gpu=SOFTWARE(fps-invalid)" if gpu.get("softwareRendered") else "gpu=hardware")
    metrics = result.get("metrics")
    if isinstance(metrics, dict):
        parts.append(
            f"entropy={metrics.get('colorEntropyBits')} edges={metrics.get('edgeDensity')} "
            f"contrast={(metrics.get('luminance') or {}).get('contrast')} dominant={metrics.get('dominantColorShare')}"
        )
    budget = result.get("renderBudget")
    if isinstance(budget, dict):
        over = [f"{row['metric']}:{row['actual']}>{row['limit']}" for row in budget.get("rows", []) if row.get("ok") is False]
        unknown = all(row.get("ok") is None for row in budget.get("rows", []))
        parts.append("budget=unmeasured" if unknown else f"over-budget={','.join(over)}" if over else "budget=ok")
    if report.get("screenshotPath"):
        parts.append(f"png={report['screenshotPath']}")
    return passed, " ".join(parts)


def collect_captures(project: Path, job: dict, as_json: bool) -> int:
    result_path = project / RESULT_PATH
    try:
        result = json.loads(result_path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        print(f"FAIL capture: no result at {result_path}; the capture test did not finish", file=sys.stderr)
        return EXIT_FAILED
    if result.get("jobId") != job["jobId"]:
        print("FAIL capture: the last finished capture run is not this job; run the capture test again", file=sys.stderr)
        return EXIT_FAILED

    all_passed = True
    reports = []
    for capture in job["captures"]:
        report_path = project / capture["report"] if not os.path.isabs(capture["report"]) else Path(capture["report"])
        try:
            report = json.loads(report_path.read_text(encoding="utf-8"))
        except (OSError, ValueError) as exc:
            print(f"FAIL {capture['mode']} {capture['state'] or 'current-view'} report unreadable: {exc}")
            all_passed = False
            continue
        if report.get("runId") != job["runId"]:
            print(f"FAIL {capture['mode']} {capture['state'] or 'current-view'} report is from another run: {report_path}")
            all_passed = False
            continue
        passed, line = summary_line(report)
        all_passed = all_passed and passed
        reports.append(report)
        if not as_json:
            print(line)
    for sequence in job.get("sequences", []):
        report_path = Path(sequence["directory"]) / "sequence.json"
        if not report_path.is_absolute():
            report_path = project / report_path
        label = f"sequence {sequence['mode']} {sequence['state'] or 'current-view'}"
        try:
            report = json.loads(report_path.read_text(encoding="utf-8"))
        except (OSError, ValueError) as exc:
            print(f"FAIL {label} report unreadable: {exc}")
            all_passed = False
            continue
        errors = int(report.get("consoleErrorCount") or 0) + int(report.get("pageErrorCount") or 0)
        passed = report.get("runId") == job["runId"] and report.get("ok") is True and errors == 0
        all_passed = all_passed and passed
        reports.append(report)
        if not as_json:
            detail = f"error={report['error']}" if report.get("error") else f"frames={len(report.get('frames', []))}"
            if errors:
                detail += f" errors={errors}"
            print(f"{'PASS' if passed else 'FAIL'} {label} run={report.get('runId')} {detail} sheet={report.get('contactSheet')}")
    if as_json:
        print(json.dumps(reports, indent=2))
    return EXIT_OK if all_passed else EXIT_FAILED


def command_capture(args: argparse.Namespace) -> int:
    project = project_dir(args.project)
    job_path = project / JOB_PATH

    if args.collect:
        try:
            job = json.loads(job_path.read_text(encoding="utf-8"))
        except (OSError, ValueError) as exc:
            raise SetupError(f"no prepared capture job at {job_path}: {exc}") from exc
        return collect_captures(project, job, args.json)

    require_evidence_scripts(project)

    single = [flag for flag, used in (("--out", args.out), ("--mobile", args.mobile), ("--state", args.state), ("--run-id", args.run_id)) if used]
    if args.manifest:
        if single:
            raise SetupError(f"--manifest declares each capture; remove {', '.join(single)}")
        manifest_path = Path(args.manifest).expanduser()
        if not manifest_path.is_absolute():
            manifest_path = project / manifest_path
        try:
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        except (OSError, ValueError) as exc:
            raise SetupError(f"cannot read manifest {manifest_path}: {exc}") from exc
        run_id, captures = manifest_captures(manifest)
    else:
        run_id = check_identifier(args.run_id or f"adhoc-{uuid.uuid4().hex[:8]}", "--run-id")
        state = check_identifier(args.state, "--state") if args.state else None
        mode = "mobile" if args.mobile else "desktop"
        out_dir = (args.out or "artifacts/captures").rstrip("/")
        captures = [{"mode": mode, "state": state, "report": f"{out_dir}/{mode}-{state or 'current-view'}.json"}]

    return run_capture_job(project, build_job(run_id, captures, args), args)


def run_capture_job(project: Path, job: dict, args: argparse.Namespace) -> int:
    job_path = project / JOB_PATH
    job_path.parent.mkdir(parents=True, exist_ok=True)
    job_path.write_text(json.dumps(job, indent=2) + "\n", encoding="utf-8")

    if args.prepare:
        print(f"Wrote {job_path} ({len(job['captures'])} capture(s), {len(job['sequences'])} sequence(s), run {job['runId']}).")
        print(f"In the open Editor, run the PlayMode test {CAPTURE_TEST}, then: capture --collect")
        return EXIT_OK

    editor = find_editor(project, args.unity)
    # Rendering needs a graphics device, so this run never passes -nographics.
    code, _summary, log_path, log = run_tests(editor, project, "PlayMode", ["-testFilter", CAPTURE_TEST], args.timeout, graphics=True)
    opened = project_open_failure(log, log_path)
    if opened is not None:
        return opened
    if report_compile_failure(log, log_path):
        return EXIT_FAILED
    status = collect_captures(project, job, args.json)
    if status != EXIT_OK:
        print(f"Unity exited with {code}. Log: {log_path}", file=sys.stderr)
    return status


def require_evidence_scripts(project: Path) -> None:
    if not (project / EVIDENCE_SCRIPT).is_file():
        raise SetupError(
            f"{EVIDENCE_SCRIPT} is missing. Copy the unity-qa-release skill's assets/evidence folder to "
            "Assets/GameSkills/Evidence first."
        )


def command_sequence(args: argparse.Namespace) -> int:
    project = project_dir(args.project)
    require_evidence_scripts(project)
    run_id = check_identifier(args.run_id or f"adhoc-{uuid.uuid4().hex[:8]}", "--run-id")
    state = check_identifier(args.state, "--state") if args.state else None
    if not 1 <= args.frames <= 240:
        raise SetupError("--frames must be between 1 and 240")
    if args.every < 1 or args.frame_rate < 1:
        raise SetupError("--every and --frame-rate must be at least 1")
    mode = "mobile" if args.mobile else "desktop"
    args.settle_frames = 0  # a sequence is never paused, so there is nothing to settle
    job = build_job(run_id, [], args)
    sizes = viewport_sizes(args)
    job["sequences"] = [{
        "mode": mode,
        "hasState": state is not None,
        "state": state or "",
        "width": sizes[mode][0],
        "height": sizes[mode][1],
        "frames": args.frames,
        "interval": args.every,
        "frameRate": args.frame_rate,
        "directory": args.out.rstrip("/"),
    }]
    args.json = False
    return run_capture_job(project, job, args)


# --- compare ---------------------------------------------------------------


def read_png(path: Path) -> tuple[int, int, int, bytes]:
    """Decode an 8-bit RGB or RGBA PNG. Returns (width, height, channels, pixels)."""
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"not a PNG: {path}")
    offset, header, compressed = 8, None, bytearray()
    while offset + 8 <= len(data):
        length, kind = struct.unpack(">I4s", data[offset:offset + 8])
        body = data[offset + 8:offset + 8 + length]
        if kind == b"IHDR":
            header = struct.unpack(">IIBBBBB", body)
        elif kind == b"IDAT":
            compressed += body
        elif kind == b"IEND":
            break
        offset += 12 + length
    if header is None:
        raise ValueError(f"PNG has no header: {path}")
    width, height, depth, color_type, _compression, _filter, interlace = header
    if depth != 8 or color_type not in (2, 6) or interlace != 0:
        raise ValueError(f"unsupported PNG (need 8-bit RGB or RGBA, not interlaced): {path}")
    channels = 3 if color_type == 2 else 4
    stride = width * channels
    raw = zlib.decompress(bytes(compressed))
    pixels = bytearray(stride * height)
    previous = bytearray(stride)
    position = 0
    for row in range(height):
        kind = raw[position]
        line = bytearray(raw[position + 1:position + 1 + stride])
        position += 1 + stride
        if kind == 1:
            for i in range(channels, stride):
                line[i] = (line[i] + line[i - channels]) & 255
        elif kind == 2:
            for i in range(stride):
                line[i] = (line[i] + previous[i]) & 255
        elif kind == 3:
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                line[i] = (line[i] + ((left + previous[i]) >> 1)) & 255
        elif kind == 4:
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                up = previous[i]
                up_left = previous[i - channels] if i >= channels else 0
                estimate = left + up - up_left
                d_left, d_up, d_corner = abs(estimate - left), abs(estimate - up), abs(estimate - up_left)
                nearest = left if d_left <= d_up and d_left <= d_corner else up if d_up <= d_corner else up_left
                line[i] = (line[i] + nearest) & 255
        elif kind != 0:
            raise ValueError(f"bad PNG filter {kind}: {path}")
        pixels[row * stride:(row + 1) * stride] = line
        previous = line
    return width, height, channels, bytes(pixels)


def diff_ratio(actual: Path, baseline: Path, channel_threshold: int) -> float:
    """The share of pixels whose colour differs by more than the threshold on any channel."""
    width, height, channels, pixels = read_png(actual)
    b_width, b_height, b_channels, b_pixels = read_png(baseline)
    if (width, height) != (b_width, b_height):
        raise ValueError(f"size changed: baseline {b_width}x{b_height}, capture {width}x{height}")
    different = 0
    for index in range(width * height):
        a, b = index * channels, index * b_channels
        if (abs(pixels[a] - b_pixels[b]) > channel_threshold
                or abs(pixels[a + 1] - b_pixels[b + 1]) > channel_threshold
                or abs(pixels[a + 2] - b_pixels[b + 2]) > channel_threshold):
            different += 1
    return different / (width * height)


def command_compare(args: argparse.Namespace) -> int:
    project = project_dir(args.project)
    manifest_path = Path(args.manifest).expanduser()
    if not manifest_path.is_absolute():
        manifest_path = project / manifest_path
    try:
        _run_id, captures = manifest_captures(json.loads(manifest_path.read_text(encoding="utf-8")))
    except (OSError, ValueError) as exc:
        raise SetupError(f"cannot read manifest {manifest_path}: {exc}") from exc
    baselines = Path(args.baselines).expanduser()
    if not baselines.is_absolute():
        baselines = project / baselines

    failed = False
    for capture in captures:
        name = f"{capture['mode']}-{capture['state'] or 'current-view'}"
        actual = Path(re.sub(r"\.json$", ".png", capture["report"]))
        if not actual.is_absolute():
            actual = project / actual
        baseline = baselines / f"{name}.png"
        if not actual.is_file():
            print(f"FAIL {name}: no capture at {actual}; run capture first")
            failed = True
            continue
        if args.update:
            baselines.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(actual, baseline)
            print(f"UPDATED {name}: {baseline}")
            continue
        if not baseline.is_file():
            print(f"FAIL {name}: no baseline at {baseline}; review the capture, then run compare --update")
            failed = True
            continue
        try:
            ratio = diff_ratio(actual, baseline, args.channel_threshold)
        except ValueError as exc:
            print(f"FAIL {name}: {exc}")
            failed = True
            continue
        passed = ratio <= args.max_diff_ratio
        failed = failed or not passed
        print(f"{'PASS' if passed else 'FAIL'} {name}: {ratio:.4%} of pixels differ (limit {args.max_diff_ratio:.4%})")
    return EXIT_FAILED if failed else EXIT_OK


# --- build -----------------------------------------------------------------


def command_build(args: argparse.Namespace) -> int:
    project = project_dir(args.project)
    if not (project / "Assets/GameSkills/Evidence/Editor/GameSkillsBuild.cs").is_file():
        raise SetupError("Assets/GameSkills/Evidence/Editor/GameSkillsBuild.cs is missing; install the evidence scripts first")
    editor = find_editor(project, args.unity)
    output = Path(args.output).expanduser()
    if not output.is_absolute():
        output = project / output
    report_path = project / BUILD_REPORT_PATH
    if report_path.exists():
        report_path.unlink()
    arguments = [
        "-buildTarget", args.target,
        "-executeMethod", "GameSkills.Evidence.Editor.GameSkillsBuild.BuildFromCommandLine",
        "-gameSkillsBuildTarget", args.target,
        "-gameSkillsBuildOutput", str(output),
    ]
    if args.development:
        arguments.append("-gameSkillsDevelopment")
    code, log_path, log = run_unity(editor, project, "build", arguments, args.timeout)
    opened = project_open_failure(log, log_path)
    if opened is not None:
        return opened
    if report_compile_failure(log, log_path):
        return EXIT_FAILED
    try:
        report = json.loads(report_path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        print(f"FAIL build: Unity exited with {code} and wrote no build report. Log: {log_path}")
        return EXIT_FAILED
    succeeded = code == 0 and report.get("succeeded") is True and output.exists()
    size_mb = (report.get("totalSizeBytes") or 0) / (1024 * 1024)
    print(
        f"{'PASS' if succeeded else 'FAIL'} build {args.target}: {report.get('result')} "
        f"{size_mb:.1f} MB in {report.get('totalSeconds', '?')}s, {report.get('errors', '?')} error(s) -> {output}"
    )
    if not succeeded:
        if report.get("error"):
            print(f"  {report['error']}")
        print(f"  Log: {log_path}")
    print(f"Report: {report_path}")
    return EXIT_OK if succeeded else EXIT_FAILED


# --- entry -----------------------------------------------------------------


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Compile, test, capture and build a Unity project in batch mode.")
    commands = parser.add_subparsers(dest="command", required=True)

    def common(sub: argparse.ArgumentParser, timeout: float) -> None:
        sub.add_argument("--project", default=".", help="Unity project folder (default: current folder)")
        sub.add_argument("--unity", help="path to the Unity editor binary (default: the Hub install matching the project, or UNITY_EDITOR)")
        sub.add_argument("--timeout", type=float, default=timeout, help=f"seconds before the run is stopped (default {timeout:.0f})")

    compile_parser = commands.add_parser("compile", help="import the project and report C# compiler errors")
    common(compile_parser, 1800)
    compile_parser.set_defaults(handler=command_compile)

    test_parser = commands.add_parser("test", help="run Unity Test Framework tests")
    common(test_parser, 3600)
    test_parser.add_argument("--platform", choices=("playmode", "editmode", "all"), default="all")
    test_parser.add_argument("--filter", help="test, fixture or namespace name to run")
    test_parser.add_argument("--category", help="test category filter (default: everything except Evidence)")
    test_parser.add_argument("--graphics", action="store_true", help="keep the graphics device (needed by tests that render)")
    test_parser.set_defaults(handler=command_test)

    capture_parser = commands.add_parser("capture", help="render screenshots and write evidence reports")
    common(capture_parser, 1800)
    capture_parser.add_argument("--manifest", help="version 1 evidence manifest that declares every capture")
    capture_parser.add_argument("--out", help="folder for a single capture (default artifacts/captures)")
    capture_parser.add_argument("--mobile", action="store_true", help="single capture: use the mobile viewport")
    capture_parser.add_argument("--state", help="single capture: game state to apply through the test hooks")
    capture_parser.add_argument("--run-id", help="single capture: run id written to the report")
    capture_parser.add_argument("--seed", type=int, help="seed passed to the game's Seed hook before each capture")
    capture_parser.add_argument("--scene", help='scene to load first (default: first scene in Build Settings; "-" keeps the open scene)')
    capture_parser.add_argument("--settle-frames", type=int, default=2, help="frames between applying a state and pausing (default 2)")
    capture_parser.add_argument("--warmup-frames", type=int, default=5, help="frames after the scene loads, before the first capture (default 5)")
    capture_parser.add_argument("--desktop-size", help="desktop viewport, default 1280x720")
    capture_parser.add_argument("--mobile-size", help="mobile viewport, default 780x1688 (portrait); use 1688x780 for a landscape game")
    capture_parser.add_argument("--prepare", action="store_true", help="write the capture job and stop, for a project open in an Editor")
    capture_parser.add_argument("--collect", action="store_true", help="read the reports of the prepared job after the open Editor ran it")
    capture_parser.add_argument("--json", action="store_true", help="print full reports instead of summary lines")
    capture_parser.set_defaults(handler=command_capture)

    sequence_parser = commands.add_parser("sequence", help="record an unpaused run as numbered frames and a contact sheet")
    common(sequence_parser, 1800)
    sequence_parser.add_argument("--out", required=True, help="output folder for frames, contact-sheet.png and sequence.json")
    sequence_parser.add_argument("--state", help="game state to apply through the test hooks before recording")
    sequence_parser.add_argument("--mobile", action="store_true", help="use the mobile viewport")
    sequence_parser.add_argument("--frames", type=int, default=24, help="frames to save (default 24, at most 240)")
    sequence_parser.add_argument("--every", type=int, default=2, help="save every Nth rendered frame (default 2)")
    sequence_parser.add_argument("--frame-rate", type=int, default=60, help="simulated frames per second while recording (default 60)")
    sequence_parser.add_argument("--run-id", help="run id written to the report")
    sequence_parser.add_argument("--seed", type=int, help="seed passed to the game's Seed hook first")
    sequence_parser.add_argument("--scene", help='scene to load first (default: first scene in Build Settings; "-" keeps the open scene)')
    sequence_parser.add_argument("--warmup-frames", type=int, default=5, help="frames after the scene loads, before recording (default 5)")
    sequence_parser.add_argument("--desktop-size", help="desktop viewport, default 1280x720")
    sequence_parser.add_argument("--mobile-size", help="mobile viewport, default 780x1688")
    sequence_parser.add_argument("--prepare", action="store_true", help="write the job and stop, for a project open in an Editor")
    sequence_parser.set_defaults(handler=command_sequence)

    compare_parser = commands.add_parser("compare", help="compare a manifest's captures with saved baseline images")
    compare_parser.add_argument("--project", default=".", help="Unity project folder (default: current folder)")
    compare_parser.add_argument("--manifest", required=True, help="evidence manifest whose captures are compared")
    compare_parser.add_argument("--baselines", default="Tests/Baselines", help="baseline folder (default Tests/Baselines)")
    compare_parser.add_argument("--update", action="store_true", help="save the current captures as the new baselines")
    compare_parser.add_argument("--max-diff-ratio", type=float, default=0.002, help="share of pixels allowed to differ (default 0.002)")
    compare_parser.add_argument("--channel-threshold", type=int, default=12, help="per-channel difference that counts as changed, 0-255 (default 12)")
    compare_parser.set_defaults(handler=command_compare)

    build_parser_ = commands.add_parser("build", help="build a player and write artifacts/build-report.json")
    common(build_parser_, 7200)
    build_parser_.add_argument("--target", required=True, choices=BUILD_TARGETS)
    build_parser_.add_argument("--output", required=True, help="output path, as the target expects (an .app, .exe, .apk or folder)")
    build_parser_.add_argument("--development", action="store_true", help="development build (keeps render counters and the debug overlay)")
    build_parser_.set_defaults(handler=command_build)
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    try:
        return args.handler(args)
    except SetupError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return EXIT_SETUP


if __name__ == "__main__":
    sys.exit(main())
