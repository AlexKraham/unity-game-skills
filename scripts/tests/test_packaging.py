"""Installed resources work without repository-root helpers or configuration."""

import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SKILLS = ROOT / "skills"
NAMES = {
    "unity-game-director",
    "unity-gameplay-systems",
    "unity-aaa-graphics-builder",
    "unity-aaa-vfx-builder",
    "unity-game-ui-designer",
    "unity-debug-profiler",
    "unity-qa-release",
    "unity-3d-generator",
    "unity-image-generator",
    "unity-audio-generator",
}
NOISE = {".DS_Store", "__pycache__", "node_modules", "dist", "artifacts", "test-results"}


class PackagingTests(unittest.TestCase):
    def test_ten_skill_package_and_required_resources(self):
        self.assertEqual(NAMES, {entry.parent.name for entry in SKILLS.glob("*/SKILL.md")})
        for name in sorted(NAMES):
            with self.subTest(openai_yaml=name):
                self.assertTrue((SKILLS / name / "agents/openai.yaml").is_file())
        for relative in (
            "unity-gameplay-systems/assets/threejs-vite-game/package.json",
            "unity-gameplay-systems/scripts/create_threejs_game.py",
            "unity-aaa-vfx-builder/references/vfx-architecture.md",
            "unity-aaa-vfx-builder/references/vfx-shaders-and-textures.md",
            "unity-aaa-vfx-builder/references/vfx-geometry-and-motion.md",
            "unity-aaa-vfx-builder/assets/vfx-kit/index.ts",
            "unity-aaa-vfx-builder/assets/vfx-kit/VfxTimeline.ts",
            "unity-aaa-vfx-builder/assets/vfx-kit/ProceduralVfxTextures.ts",
            "unity-aaa-vfx-builder/assets/vfx-kit/VfxGeometry.ts",
            "unity-aaa-vfx-builder/assets/vfx-kit/VfxShaders.ts",
            "unity-aaa-vfx-builder/assets/vfx-kit/ImpactPostPass.ts",
            "unity-qa-release/scripts/inspect-threejs-canvas.mjs",
            "unity-game-director/references/asset-recovery.md",
            "unity-game-director/references/asset-providers.md",
            "unity-3d-generator/references/unity-integration.md",
            "unity-3d-generator/scripts/fal_asset.py",
            "unity-image-generator/scripts/fal_asset.py",
            "unity-image-generator/scripts/higgsfield_image.py",
            "unity-audio-generator/scripts/fal_asset.py",
            "unity-game-director/references/evidence-manifest.md",
            "unity-game-director/references/workflow-evaluations.md",
        ):
            with self.subTest(path=relative):
                self.assertTrue((SKILLS / relative).is_file())

    def test_no_generated_noise_in_package(self):
        self.assertEqual([], [str(path.relative_to(SKILLS)) for path in SKILLS.rglob("*") if path.name in NOISE])

    def test_repo_skill_validator_passes(self):
        process = subprocess.run(
            [sys.executable, "-B", str(ROOT / "scripts/validate_skills.py"), str(SKILLS)],
            cwd=ROOT,
            text=True,
            capture_output=True,
        )
        self.assertEqual(0, process.returncode, process.stdout + process.stderr)
        for name in sorted(NAMES):
            self.assertIn(f"OK   {name}", process.stdout)

    def test_installed_scaffold_creator_is_self_contained(self):
        with tempfile.TemporaryDirectory(prefix="threejs-package-") as directory:
            temp = Path(directory)
            installed = temp / "installed/unity-gameplay-systems"
            shutil.copytree(SKILLS / installed.name, installed)
            game = temp / "My Game"
            process = subprocess.run(
                [sys.executable, "-B", str(installed / "scripts/create_threejs_game.py"), str(game)],
                cwd=temp,
                text=True,
                capture_output=True,
            )
            self.assertEqual(0, process.returncode, process.stdout + process.stderr)
            self.assertEqual("my-game", json.loads((game / "package.json").read_text())["name"])
            self.assertEqual(
                (SKILLS / "unity-qa-release/scripts/inspect-threejs-canvas.mjs").read_bytes(),
                (game / "scripts/inspect-threejs-canvas.mjs").read_bytes(),
            )
            self.assertTrue((game / "tests/visual-regression.template.ts").is_file())
            self.assertTrue((game / "src/vite-env.d.ts").is_file())

    def test_installed_helper_clis_do_not_need_repo_root(self):
        with tempfile.TemporaryDirectory(prefix="threejs-cli-") as directory:
            temp = Path(directory)
            for name, executable, relative in (
                ("unity-game-director", sys.executable, "scripts/check_evidence.py"),
                ("unity-3d-generator", sys.executable, "scripts/unity_3d_asset.py"),
                ("unity-audio-generator", sys.executable, "scripts/unity_audio_asset.py"),
                ("unity-image-generator", sys.executable, "scripts/generate_image.py"),
                ("unity-image-generator", sys.executable, "scripts/fal_asset.py"),
                ("unity-image-generator", sys.executable, "scripts/higgsfield_image.py"),
                ("unity-3d-generator", sys.executable, "scripts/fal_asset.py"),
                ("unity-audio-generator", sys.executable, "scripts/fal_asset.py"),
                ("unity-qa-release", "node", "scripts/inspect-threejs-canvas.mjs"),
            ):
                with self.subTest(skill=name, script=relative):
                    installed = temp / name
                    if not installed.exists():
                        shutil.copytree(SKILLS / name, installed)
                    process = subprocess.run(
                        [executable, str(installed / relative), "--help"],
                        cwd=temp,
                        text=True,
                        capture_output=True,
                    )
                    self.assertEqual(0, process.returncode, process.stdout + process.stderr)
                    self.assertIn("usage", process.stdout.lower())


if __name__ == "__main__":
    unittest.main()
