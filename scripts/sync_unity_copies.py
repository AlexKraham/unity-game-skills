#!/usr/bin/env python3
"""Refresh the QA skill's copies of files the starter project owns.

The starter project is the source: its Tools/unity_project.py and its
Assets/GameSkills/Evidence scripts are the versions verified in Unity. The
unity-qa-release skill ships the same files so a game that did not start from
the starter can add them. Run this after changing either; a test fails when
the copies differ.

    python3 scripts/sync_unity_copies.py [--check]
"""

from __future__ import annotations

import filecmp
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
STARTER = ROOT / "skills/unity-gameplay-systems/assets/unity-urp-game"
QA = ROOT / "skills/unity-qa-release"
SKIPPED_SUFFIXES = {".meta"}
SKIPPED_NAMES = {".DS_Store"}


def pairs() -> list[tuple[Path, Path]]:
    """(source, copy) for every file the QA skill mirrors."""
    found = [(STARTER / "Tools/unity_project.py", QA / "scripts/unity_project.py")]
    evidence = STARTER / "Assets/GameSkills/Evidence"
    for source in sorted(evidence.rglob("*")):
        if source.is_file() and source.suffix not in SKIPPED_SUFFIXES and source.name not in SKIPPED_NAMES:
            found.append((source, QA / "assets/evidence" / source.relative_to(evidence)))
    return found


def stale() -> list[str]:
    problems = [
        f"differs from the starter: {copy.relative_to(ROOT)}"
        for source, copy in pairs()
        if not copy.is_file() or not filecmp.cmp(source, copy, shallow=False)
    ]
    expected = {copy for _source, copy in pairs()}
    for copy in sorted((QA / "assets/evidence").rglob("*")):
        if copy.is_file() and copy.name not in SKIPPED_NAMES and copy not in expected:
            problems.append(f"has no source in the starter: {copy.relative_to(ROOT)}")
    return problems


def main(argv: list[str]) -> int:
    if "--check" in argv:
        problems = stale()
        for problem in problems:
            print(problem)
        return 1 if problems else 0
    for source, copy in pairs():
        copy.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, copy)
    leftovers = [line for line in stale() if line.startswith("has no source")]
    for line in leftovers:
        print(f"{line} (not removed; delete it yourself if it is obsolete)")
    print(f"Synced {len(pairs())} file(s) into {QA.relative_to(ROOT)}.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
