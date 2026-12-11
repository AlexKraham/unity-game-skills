# Agent Instructions

This repo contains agent workflow assets for Unity game development: a Unity port of `threejs-game-skills`. For broad requests to build, upgrade, polish, or finish a Unity game, start from `skills/unity-game-director/SKILL.md` — it routes work across the specialist skills (gameplay, AAA graphics, AAA VFX, UI, debug/profile, QA/release, 3D/image/audio generation). The user should not have to name every specialist skill. Asset provider routing lives in `skills/unity-game-director/references/asset-providers.md`.

The same ten skills serve Codex, Claude Code, and Antigravity. The user's requested scope, art style, constraints, and prior decisions take precedence over skill defaults. Use the runner's available tools.

## Coordination

- The lead owns scope, shared interfaces, integration, and one consolidated verification pass. Delegate independent work when it improves quality or saves time, normally to at most two workers with separate file ownership and explicit outputs. One focused independent review is useful for substantial gameplay, graphics, VFX, or animation changes. Continue directly when delegation tools are unavailable.
- Load specialist skills and their references phase-by-phase as each phase begins rather than dumping every reference upfront; narrow changes load only affected skills and references.
- For substantial builds, keep `artifacts/game-progress.md` current with intent, constraints, completed work, pending task IDs/checkpoints, defects, and next actions. Apply user corrections to pending work and preserve completed assets.

## Default Technical Stack

- Unity 6 (6000.x), C#, Universal Render Pipeline, Input System, Unity Test Framework. The starter project in `skills/unity-gameplay-systems/assets/unity-urp-game/` is pinned to one Editor version in its `ProjectSettings/ProjectVersion.txt`.
- UI: uGUI for HUDs built from code and world-space UI, UI Toolkit for menu-heavy screens. See `skills/unity-game-ui-designer/references/ui-patterns.md`.
- Physics: distance and overlap checks for arcade triggers, `CharacterController` for characters, PhysX rigidbodies when the game needs real simulation. See `skills/unity-gameplay-systems/references/unity-physics.md` when physics is in scope.
- A `GameTuning` object and a debug overlay for local tuning; profiler counters and the Profiler for frame diagnostics when performance matters.
- The command line is the default way to act on a project: `Tools/unity_project.py` runs the Editor in batch mode. An Editor the user has open, or an editor bridge the host provides, takes its place for that project, because Unity cannot open one project twice.

## Working On This Repo

- The starter's `Tools/unity_project.py` and `Assets/GameSkills/Evidence/` are the source of the copies under `skills/unity-qa-release/`. Change the starter, then run `python3 scripts/sync_unity_copies.py`.
- Keep every `.meta` file in the starter with its asset; skill copies meant to be dropped into other projects (`assets/evidence/`, `assets/vfx-kit/`) ship without them.
- `npm run check:scripts`, `npm run validate:skills`, and `npm run test:helpers` need neither Unity nor npm packages. Anything that claims a starter or kit change works needs a run in a real Editor; say which Editor version it ran on, or that it did not run.

## Quality Bar

The full bar lives in `skills/unity-game-director/SKILL.md`. In short:

- A playable loop comes first — a static scene is not done. Broad game creation starts from a design brief, core loop contract, and level plan.
- The user's own words set the scope. A small arcade game is not a request for the premium pipeline; "premium", "AAA", "polished", "release-ready", or "less basic" is, and at that bar a first playable slice is not finished.
- Premium claims use the 10-category scorecard in `skills/unity-aaa-graphics-builder/references/visual-scorecard.md` with its anchors and the capture reports' measured metrics: no category below 2, average at least 2.3.
- With keys set, premium hero surfaces get generated assets unless the user explicitly chose procedural art or restricted external generation. Run `skills/unity-game-director/scripts/probe_asset_credentials.sh` before assuming anything about keys. Classify failures and recover accepted tasks before falling back; follow `skills/unity-game-director/references/asset-recovery.md`.
- Establish the art direction, camera scale, and representative playable scene before expanding content. Asset counts come from the genre and design brief.
- Generic stat-card HUDs, cube obstacles, and skyline boxes are prototype placeholders unless the user asked for that style.
- Aspect-ratio handling, and touch input when mobile is a target, belong in the first implementation path, not a final afterthought.

## Evidence

For complete games: a clean compile, passing tests, and active-play captures for the target viewports with `python3 Tools/unity_project.py capture --project . --manifest artifacts/evidence.json` (starter games) or `skills/unity-qa-release/scripts/unity_project.py`. Animated work also needs motion evidence (`sequence`). Small edits receive targeted verification; do not repeat unchanged suites without a new concern.

`skills/unity-game-director/scripts/check_evidence.py <project> --manifest <manifest.json>` verifies the declared viewport/state captures from the current run. The format lives in `skills/unity-game-director/references/evidence-manifest.md`. Legacy `--report` checks file existence but cannot prove current-run coverage or visual quality.
