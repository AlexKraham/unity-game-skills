#!/usr/bin/env python3
"""Create a Unity 6 URP game from the packaged starter project.

    python3 create_unity_game.py ./my-game [--name "My Game"] [--company "Studio"] [--force]

The starter is a complete Unity project: one scene, a code-built arena with a
playable collect-everything loop, the evidence capture scripts, PlayMode tests
and Tools/unity_project.py. Unity builds its Library folder on first open,
which takes a few minutes.
"""

from __future__ import annotations

import argparse
import re
import shutil
import sys
from pathlib import Path

# Unity regenerates these; run output stays with the project that produced it.
EXCLUDE_DIRS = {"Library", "Temp", "Logs", "obj", "UserSettings", "Builds", "Build", "artifacts", "__pycache__"}
EXCLUDE_FILES = {".DS_Store"}
STARTER = "unity-urp-game"


def starter_dir() -> Path:
    return Path(__file__).resolve().parents[1] / "assets" / STARTER


def ignore(_directory: str, names: list[str]) -> set[str]:
    return {name for name in names if name in EXCLUDE_DIRS or name in EXCLUDE_FILES}


def default_name(target: Path) -> str:
    words = re.split(r"[\s._-]+", target.resolve().name.strip())
    return " ".join(word[:1].upper() + word[1:] for word in words if word) or "Unity Game"


def yaml_scalar(value: str) -> str:
    """A value safe on one line of a Unity settings file."""
    if re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9 _.-]*", value) and not value.endswith(" "):
        return value
    return "'" + value.replace("'", "''") + "'"


def set_setting(settings: Path, key: str, value: str) -> None:
    text = settings.read_text(encoding="utf-8")
    pattern = re.compile(rf"^(\s*{re.escape(key)}:).*$", re.MULTILINE)
    if not pattern.search(text):
        raise SystemExit(f"{settings} has no {key} line")
    settings.write_text(pattern.sub(lambda match: f"{match.group(1)} {yaml_scalar(value)}", text, count=1), encoding="utf-8")


def editor_version(project: Path) -> str:
    text = (project / "ProjectSettings" / "ProjectVersion.txt").read_text(encoding="utf-8")
    match = re.search(r"^m_EditorVersion:\s*(\S+)", text, re.MULTILINE)
    return match.group(1) if match else "unknown"


def create_game(target: Path, name: str | None, company: str | None, force: bool) -> None:
    source = starter_dir()
    if not (source / "ProjectSettings" / "ProjectVersion.txt").is_file():
        raise SystemExit(f"Starter project not found: {source}")
    for label, value in (("--name", name), ("--company", company)):
        if value is not None and (not value.strip() or "\n" in value or "\r" in value):
            raise SystemExit(f"{label} must be one nonempty line")
    if target.exists() and not target.is_dir():
        raise SystemExit(f"Target is not a folder: {target}")
    if target.exists() and any(target.iterdir()) and not force:
        raise SystemExit(f"Target is not empty: {target}\nUse --force to copy into it anyway.")

    target.mkdir(parents=True, exist_ok=True)
    shutil.copytree(source, target, dirs_exist_ok=True, ignore=ignore)

    settings = target / "ProjectSettings" / "ProjectSettings.asset"
    product = (name or default_name(target)).strip()
    set_setting(settings, "productName", product)
    if company:
        set_setting(settings, "companyName", company.strip())

    print(f"Created Unity game \"{product}\" at {target.resolve()} (Unity {editor_version(target)}, URP).")
    print("Open the folder in Unity Hub, or check it from the command line:")
    print(f"  python3 Tools/unity_project.py test --project \"{target}\"")
    print("The first run imports the project and takes a few minutes.")


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="Create a Unity 6 URP game from the packaged starter project.")
    parser.add_argument("target", help="Target folder to create or populate.")
    parser.add_argument("--name", help="Product name shown to players (default: from the folder name).")
    parser.add_argument("--company", help="Company name in Player Settings (default: DefaultCompany).")
    parser.add_argument("--force", action="store_true", help="Copy into a non-empty target folder.")
    args = parser.parse_args(argv)

    create_game(Path(args.target).expanduser(), args.name, args.company, args.force)
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
