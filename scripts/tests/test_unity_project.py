"""The Unity project tool, driven against a stand-in Editor binary."""

import importlib.util
import json
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "skills/unity-qa-release/scripts/unity_project.py"
FAKE = Path(__file__).resolve().parent / "fake_unity.py"
SPEC = importlib.util.spec_from_file_location("unity_project", TOOL)
tool = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(tool)
sys.path.insert(0, str(FAKE.parent))
import fake_unity  # noqa: E402


@unittest.skipIf(os.name == "nt", "the stand-in Editor is a POSIX script")
class UnityProjectToolTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="unity-tool-")
        self.addCleanup(self.temp.cleanup)
        root = Path(self.temp.name)
        self.project = root / "My Game"
        (self.project / "ProjectSettings").mkdir(parents=True)
        (self.project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.5.4f1\n")
        (self.project / "Assets/GameSkills/Evidence").mkdir(parents=True)
        (self.project / "Assets/GameSkills/Evidence/EvidenceCapture.cs").write_text("// present\n")
        (self.project / "Assets/GameSkills/Evidence/Editor").mkdir()
        (self.project / "Assets/GameSkills/Evidence/Editor/GameSkillsBuild.cs").write_text("// present\n")
        self.unity = root / "Unity"
        self.unity.write_text(f"#!/bin/sh\nexec \"{sys.executable}\" \"{FAKE}\" \"$@\"\n")
        self.unity.chmod(self.unity.stat().st_mode | stat.S_IXUSR)
        self.args_log = root / "unity-args.jsonl"

    def run_tool(self, *arguments, mode="", unity=True):
        env = {**os.environ, "FAKE_UNITY_MODE": mode, "FAKE_UNITY_ARGS": str(self.args_log)}
        env.pop("UNITY_EDITOR", None)
        command = [sys.executable, "-B", str(TOOL), *arguments, "--project", str(self.project)]
        if unity:
            command += ["--unity", str(self.unity)]
        return subprocess.run(command, capture_output=True, text=True, env=env)

    def unity_calls(self):
        return [json.loads(line) for line in self.args_log.read_text().splitlines()]

    def manifest(self, captures=None, run_id="pass-1"):
        captures = captures or [
            {"mode": "desktop", "state": "active-play", "report": "artifacts/pass-1/desktop-active-play.json"},
            {"mode": "mobile", "state": None, "report": "artifacts/pass-1/mobile-current.json"},
        ]
        path = self.project / "artifacts/evidence.json"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps({"version": 1, "runId": run_id, "captures": captures}))
        return path

    # --- setup and compile

    def test_not_a_unity_project_is_a_setup_error(self):
        process = subprocess.run([sys.executable, "-B", str(TOOL), "compile", "--project", self.temp.name],
                                 capture_output=True, text=True)
        self.assertEqual(2, process.returncode)
        self.assertIn("not a Unity project", process.stderr)

    def test_missing_editor_is_a_setup_error(self):
        process = subprocess.run(
            [sys.executable, "-B", str(TOOL), "compile", "--project", str(self.project), "--unity", "/no/such/Unity"],
            capture_output=True, text=True)
        self.assertEqual(2, process.returncode)
        self.assertIn("not found", process.stderr)

    def test_compile_passes_and_runs_headless(self):
        process = self.run_tool("compile")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("PASS compile", process.stdout)
        call = self.unity_calls()[0]
        self.assertIn("-batchmode", call)
        self.assertIn("-nographics", call)
        self.assertIn("-quit", call)

    def test_compile_errors_are_listed_once(self):
        process = self.run_tool("compile", mode="compile-error")
        self.assertEqual(1, process.returncode)
        self.assertIn("1 compiler error(s)", process.stdout)
        self.assertIn("ArenaGame.cs(12,5): CS0103", process.stdout)

    def test_project_open_in_an_editor_has_its_own_exit_code(self):
        for command in (["compile"], ["test"], ["capture", "--state", "active-play"],
                        ["build", "--target", "WebGL", "--output", "Builds/web"]):
            with self.subTest(command=command[0]):
                process = self.run_tool(*command, mode="project-open")
                self.assertEqual(4, process.returncode, process.stdout + process.stderr)
                self.assertIn("cannot open one project twice", process.stderr)

    # --- tests

    def test_test_run_reports_totals_and_excludes_capture_runs(self):
        process = self.run_tool("test", "--platform", "playmode")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("PASS PlayMode: 3 passed, 0 failed", process.stdout)
        call = self.unity_calls()[0]
        self.assertEqual("!Evidence", call[call.index("-testCategory") + 1])
        self.assertNotIn("-quit", call, "-quit races the results file")
        self.assertIn("-nographics", call)

    def test_all_platforms_and_graphics_flag(self):
        process = self.run_tool("test", "--graphics", "--filter", "Bot")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        calls = self.unity_calls()
        self.assertEqual(["EditMode", "PlayMode"], [call[call.index("-testPlatform") + 1] for call in calls])
        self.assertTrue(all("-nographics" not in call and "Bot" in call for call in calls))

    def test_failing_tests_fail_and_name_the_failures(self):
        process = self.run_tool("test", "--platform", "editmode", mode="tests-fail")
        self.assertEqual(1, process.returncode)
        self.assertIn("FAIL EditMode: 3 passed, 2 failed", process.stdout)
        self.assertIn("Game.Tests.Failing0: expected 1 but was 2", process.stdout)

    def test_no_results_file_is_a_failure_and_no_tests_is_a_skip(self):
        process = self.run_tool("test", "--platform", "playmode", mode="no-results")
        self.assertEqual(1, process.returncode)
        self.assertIn("wrote no readable results", process.stdout)
        process = self.run_tool("test", "--platform", "playmode", mode="no-tests")
        self.assertEqual(0, process.returncode)
        self.assertIn("SKIP PlayMode", process.stdout)

    def test_stale_results_are_not_read_as_this_runs_verdict(self):
        self.assertEqual(0, self.run_tool("test", "--platform", "playmode").returncode)
        process = self.run_tool("test", "--platform", "playmode", mode="no-results")
        self.assertEqual(1, process.returncode, process.stdout)

    # --- capture

    def test_manifest_capture_writes_job_and_summarizes_each_report(self):
        self.manifest()
        process = self.run_tool("capture", "--manifest", "artifacts/evidence.json", "--seed", "42")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        lines = process.stdout.strip().splitlines()
        self.assertEqual(2, len(lines))
        self.assertTrue(lines[0].startswith("PASS desktop active-play run=pass-1 gpu=hardware entropy=2.5"), lines[0])
        self.assertIn("budget=ok", lines[0])
        self.assertTrue(lines[1].startswith("PASS mobile current-view"), lines[1])
        job = json.loads((self.project / "artifacts/.capture-job.json").read_text())
        self.assertTrue(job["hasSeed"])
        self.assertEqual(42, job["seed"])
        self.assertEqual([(1280, 720), (780, 1688)], [(c["width"], c["height"]) for c in job["captures"]])
        self.assertEqual([True, False], [c["hasState"] for c in job["captures"]])
        self.assertEqual("artifacts/pass-1/desktop-active-play.png", job["captures"][0]["screenshot"])
        call = self.unity_calls()[0]
        self.assertNotIn("-nographics", call, "rendering needs a graphics device")
        self.assertIn("GameSkills.Evidence.Tests.EvidenceCaptureRunner", call)

    def test_capture_output_satisfies_the_evidence_checker(self):
        self.manifest()
        self.assertEqual(0, self.run_tool("capture", "--manifest", "artifacts/evidence.json").returncode)
        checker = ROOT / "skills/unity-game-director/scripts/check_evidence.py"
        process = subprocess.run([sys.executable, "-B", str(checker), str(self.project),
                                  "--manifest", "artifacts/evidence.json"], capture_output=True, text=True)
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)

    def test_single_capture_and_viewport_overrides(self):
        process = self.run_tool("capture", "--state", "boss", "--mobile", "--out", "artifacts/shots",
                                "--run-id", "adhoc-1", "--mobile-size", "1688x780")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("PASS mobile boss run=adhoc-1", process.stdout)
        capture = json.loads((self.project / "artifacts/.capture-job.json").read_text())["captures"][0]
        self.assertEqual((1688, 780, "artifacts/shots/mobile-boss.json"),
                         (capture["width"], capture["height"], capture["report"]))

    def test_failed_captures_fail_the_run(self):
        self.manifest()
        for mode, text in (("capture-blank", "reason=low-variance"), ("capture-errors", "errors=1"),
                           ("capture-stale", "from another run"), ("capture-crash", "capture test")):
            with self.subTest(mode=mode):
                process = self.run_tool("capture", "--manifest", "artifacts/evidence.json", mode=mode)
                self.assertEqual(1, process.returncode, process.stdout + process.stderr)
                self.assertIn(text, process.stdout + process.stderr)

    def test_over_budget_is_reported_but_not_fatal(self):
        self.manifest()
        process = self.run_tool("capture", "--manifest", "artifacts/evidence.json", mode="capture-over-budget")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("over-budget=drawCalls:400>300", process.stdout)

    def test_bad_manifests_and_flag_mixes_are_setup_errors(self):
        for captures in ([{"mode": "tablet", "state": None, "report": "a.json"}],
                         [{"mode": "desktop", "report": "a.json"}],
                         [{"mode": "desktop", "state": "bad state", "report": "a.json"}],
                         [{"mode": "desktop", "state": None, "report": "a.txt"}]):
            with self.subTest(captures=captures):
                self.manifest(captures)
                self.assertEqual(2, self.run_tool("capture", "--manifest", "artifacts/evidence.json").returncode)
        self.manifest()
        self.assertEqual(2, self.run_tool("capture", "--manifest", "artifacts/evidence.json", "--mobile").returncode)
        self.assertEqual(2, self.run_tool("capture", "--state", "a", "--desktop-size", "wide").returncode)
        self.assertFalse(self.args_log.exists(), "Unity must not start for a request that cannot run")

    def test_capture_needs_the_evidence_scripts(self):
        (self.project / "Assets/GameSkills/Evidence/EvidenceCapture.cs").rename(self.project / "moved.cs")
        process = self.run_tool("capture", "--state", "active-play")
        self.assertEqual(2, process.returncode)
        self.assertIn("assets/evidence", process.stderr)

    def test_prepare_then_collect_for_an_open_editor(self):
        self.manifest()
        process = self.run_tool("capture", "--manifest", "artifacts/evidence.json", "--prepare", unity=False)
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("EvidenceCaptureRunner", process.stdout)
        self.assertFalse(self.args_log.exists())
        self.assertEqual(1, self.run_tool("capture", "--collect", unity=False).returncode, "nothing ran yet")
        fake_unity.run_capture(self.project, "")
        process = self.run_tool("capture", "--collect", unity=False)
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertEqual(2, len(process.stdout.strip().splitlines()))

    # --- sequence

    def test_sequence_writes_a_job_and_reports_frames(self):
        process = self.run_tool("sequence", "--state", "active-play", "--out", "artifacts/pass-1/motion/",
                                "--frames", "12", "--every", "3", "--run-id", "pass-1", "--seed", "7")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("PASS sequence desktop active-play run=pass-1 frames=12", process.stdout)
        job = json.loads((self.project / "artifacts/.capture-job.json").read_text())
        self.assertEqual([], job["captures"])
        sequence = job["sequences"][0]
        self.assertEqual(("artifacts/pass-1/motion", 12, 3, 60, 1280, 720),
                         (sequence["directory"], sequence["frames"], sequence["interval"], sequence["frameRate"],
                          sequence["width"], sequence["height"]))
        self.assertEqual(2, self.run_tool("sequence", "--out", "x", "--frames", "500").returncode)

    # --- compare

    def write_png(self, relative, color, size=(64, 36)):
        path = self.project / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(fake_unity.png(size[0], size[1], color))

    def test_compare_needs_baselines_then_detects_change(self):
        self.manifest([{"mode": "desktop", "state": "active-play", "report": "artifacts/pass-1/desktop-active-play.json"}])
        shot = "artifacts/pass-1/desktop-active-play.png"
        self.write_png(shot, (40, 90, 160))
        compare = ("compare", "--manifest", "artifacts/evidence.json")
        process = self.run_tool(*compare, unity=False)
        self.assertEqual(1, process.returncode)
        self.assertIn("no baseline", process.stdout)
        self.assertEqual(0, self.run_tool(*compare, "--update", unity=False).returncode)
        self.assertTrue((self.project / "Tests/Baselines/desktop-active-play.png").is_file())
        process = self.run_tool(*compare, unity=False)
        self.assertEqual(0, process.returncode, process.stdout)
        self.assertIn("PASS desktop-active-play: 0.0000%", process.stdout)

        self.write_png(shot, (44, 94, 164))
        self.assertEqual(0, self.run_tool(*compare, unity=False).returncode, "within the channel threshold")
        self.write_png(shot, (200, 90, 160))
        process = self.run_tool(*compare, unity=False)
        self.assertEqual(1, process.returncode)
        self.assertIn("100.0000% of pixels differ", process.stdout)
        self.write_png(shot, (40, 90, 160), size=(32, 18))
        process = self.run_tool(*compare, unity=False)
        self.assertEqual(1, process.returncode)
        self.assertIn("size changed", process.stdout)
        self.assertFalse(self.args_log.exists(), "compare never starts Unity")

    def test_png_reader_handles_every_filter_type(self):
        import struct
        import zlib
        width, height = 5, 5
        rows = [bytes((x * 40 + y * 9 + c * 3) % 256 for x in range(width) for c in range(3)) for y in range(height)]

        def paeth(a, b, c):
            p = a + b - c
            pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
            return a if pa <= pb and pa <= pc else b if pb <= pc else c

        raw = bytearray()
        previous = bytes(width * 3)
        for kind, row in enumerate(rows):
            raw.append(kind)
            for i, byte in enumerate(row):
                left = row[i - 3] if i >= 3 else 0
                up = previous[i]
                corner = previous[i - 3] if i >= 3 else 0
                predicted = (0, left, up, (left + up) >> 1, paeth(left, up, corner))[kind]
                raw.append((byte - predicted) & 255)
            previous = row

        def chunk(name, body):
            return struct.pack(">I", len(body)) + name + body + struct.pack(">I", zlib.crc32(name + body) & 0xFFFFFFFF)

        path = self.project / "filters.png"
        path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
                         + chunk(b"IDAT", zlib.compress(bytes(raw))) + chunk(b"IEND", b""))
        self.assertEqual((width, height, 3, b"".join(rows)), tool.read_png(path))

    # --- build

    def test_build_passes_arguments_and_reads_the_report(self):
        process = self.run_tool("build", "--target", "Android", "--output", "Builds/android", "--development")
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        self.assertIn("PASS build Android: Succeeded 600.0 MB", process.stdout)
        call = self.unity_calls()[0]
        self.assertEqual("Android", call[call.index("-buildTarget") + 1])
        self.assertIn("GameSkills.Evidence.Editor.GameSkillsBuild.BuildFromCommandLine", call)
        self.assertIn("-gameSkillsDevelopment", call)
        self.assertEqual(str(self.project.resolve() / "Builds/android"), call[call.index("-gameSkillsBuildOutput") + 1])

    def test_failed_build_fails_and_stale_report_is_not_trusted(self):
        self.assertEqual(0, self.run_tool("build", "--target", "WebGL", "--output", "Builds/web").returncode)
        process = self.run_tool("build", "--target", "WebGL", "--output", "Builds/web2", mode="build-fail")
        self.assertEqual(1, process.returncode)
        self.assertIn("FAIL build WebGL: Failed", process.stdout)
        self.assertEqual(2, self.run_tool("build", "--target", "PS5", "--output", "x").returncode)


class StarterCopyTests(unittest.TestCase):
    def test_starter_and_skill_copies_are_identical(self):
        process = subprocess.run([sys.executable, "-B", str(ROOT / "scripts/sync_unity_copies.py"), "--check"],
                                 capture_output=True, text=True)
        self.assertEqual(0, process.returncode, "run scripts/sync_unity_copies.py\n" + process.stdout)

    def test_budget_limits_in_docs_match_the_capture_code(self):
        source = (ROOT / "skills/unity-qa-release/assets/evidence/EvidenceCapture.cs").read_text()
        for needle in ('("drawCalls", 300L), ("setPassCalls", 100L), ("triangles", 750000L)',
                       '("drawCalls", 150L), ("setPassCalls", 50L), ("triangles", 300000L)'):
            self.assertIn(needle, source)
        table = (ROOT / "skills/unity-aaa-graphics-builder/references/technical-art.md").read_text()
        for row in ("| Draw calls (`drawCalls`) | <= 300 | <= 150 |", "| SetPass calls (`setPassCalls`) | <= 100 | <= 50 |",
                    "| Triangles (`triangles`) | <= 750k | <= 300k |"):
            self.assertIn(row, table)

    def test_viewports_match_between_tool_and_docs(self):
        self.assertEqual({"desktop": (1280, 720), "mobile": (780, 1688)}, tool.VIEWPORTS)
        manifest_doc = (ROOT / "skills/unity-game-director/references/evidence-manifest.md").read_text()
        self.assertIn("1280×720", manifest_doc)
        self.assertIn("780×1688", manifest_doc)


if __name__ == "__main__":
    unittest.main()
