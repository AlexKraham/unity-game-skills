---
name: unity-qa-release
description: "Verify and release Unity games: playtest QA, automated bot playtests in PlayMode tests, desktop and mobile viewport checks, batch-mode compile, test, capture and player builds, debug gating, build size review, screenshots, visual regression baselines, frame capture with measured pixel metrics and render counters, motion sequences, and release risk reports."
---

# Unity QA Release

Prove the game works the way a player will meet it, then prepare a shippable build with its known risks.

Resolve `<this-skill-dir>` and local references from the actual loaded skill file; resolve sibling skills beside it before using runner-discovered alternatives. Run the project tool against the game's Unity project folder.

## References

| File | Read it when |
| --- | --- |
| `references/release-checks.md` | mobile verification, player builds, performance evidence, or release-failure traps |
| `references/visual-test-harness.md` | screenshot baselines, visual regression, UI or generated-asset regression protection, motion sequences |
| `references/playtest-bot.md` | release-ready gameplay claims, difficulty and fairness checks, or a loop never driven by scripted input |

## Project tool

```bash
python3 <this-skill-dir>/scripts/unity_project.py compile --project .
python3 <this-skill-dir>/scripts/unity_project.py test --project . --platform playmode
python3 <this-skill-dir>/scripts/unity_project.py capture --project . --manifest artifacts/evidence.json --seed 42
python3 <this-skill-dir>/scripts/unity_project.py sequence --project . --state active-play --out artifacts/pass-1/motion
python3 <this-skill-dir>/scripts/unity_project.py compare --project . --manifest artifacts/evidence.json
python3 <this-skill-dir>/scripts/unity_project.py build --project . --target StandaloneOSX --output Builds/Game.app
```

Each command runs the Unity Editor in batch mode and takes its verdict from Unity's exit code and result files, not from log text. Exit codes: 0 passed, 1 failed, 2 usage or setup error, 4 the project is already open in an Editor. Logs and test results land in `artifacts/unity/`. Starter games carry the same tool as `Tools/unity_project.py`.

- **Editor.** The tool uses the Unity Hub install that matches `ProjectSettings/ProjectVersion.txt`; `--unity PATH` or `UNITY_EDITOR` selects another on purpose. The first run on a fresh checkout imports the project and takes minutes.
- **Open Editor.** Unity cannot open one project twice. When the user has the project open, run tests from its Test Runner or an editor bridge. For captures: `capture --prepare` (or `sequence --prepare`) writes the job, the open Editor runs the PlayMode test `GameSkills.Evidence.Tests.EvidenceCaptureRunner`, and `capture --collect` reads the reports. Do not close the user's Editor to free the project.
- **Tests.** `test` runs EditMode and PlayMode tests and leaves out the `Evidence` category, which is the capture runner. `--filter NAME` narrows by test, fixture, or namespace. Tests that render need `--graphics`.
- **Evidence scripts.** `capture`, `sequence`, and `build` need `Assets/GameSkills/Evidence/` in the project. Starter games have it. For any other game, copy this skill's `assets/evidence/` folder there, implement `IGameTestHooks` on the game's orchestrator, and call `GameTestHooks.Register` at startup; the contract is in `unity-game-director/references/evidence-manifest.md`.

## QA pass

For a complete game use the full pass below. For narrow edits select checks covering the affected behavior, states, and target viewports. Reuse valid specialist evidence from the same code revision; the lead owns one consolidated pass. Repeat only after relevant changes, failures, or unresolved concerns. An explicit desktop-only scope does not require adding mobile gameplay.

1. Run `compile`, then `test`. A compile error or a failing test is the result; fix it before capturing.
2. Declare the pass in `artifacts/evidence.json` and run `capture`. Every capture records errors and exceptions logged while it ran; a capture with any is a failure.
3. Open the screenshots. A passing line proves a non-blank, varied frame, not a good one.
4. Capture active play on each target viewport (desktop and mobile by default), not just the title screen.
5. Exercise the main input, objective progression, fail and retry, and whatever changed most recently: in a PlayMode test that feeds input (`references/playtest-bot.md`), and by hand in the Editor or a build when a person or a device bridge is available.
6. Check HUD text fit, safe areas, touch targets, and layout at each target aspect ratio.
7. When audio changed: SFX triggers, ambience loop start and stop, pause and restart cleanup, mute and volume, missing-clip errors, and that the build target's import settings load the clips.
8. Decide on visual baselines (`compare`). For premium, release-ready, UI-heavy, or generated-asset work they are usually worth it; say so either way.
9. Run the bot playtest for release-ready gameplay claims and report its numbers.
10. When animation or signature multi-phase VFX changed, record an unpaused `sequence` and inspect locomotion, clip transitions, feet, rig deformation, VFX anticipation → impact → aftermath timing, selective bloom readability, and attack/contact sync using `references/visual-test-harness.md`.

Screenshots alone do not cover gameplay changes.

## Capture

Declare the pass's viewport/state pairs in `artifacts/evidence.json` first, with a fresh run ID; the format and the test-hook contract are in `unity-game-director/references/evidence-manifest.md`. One command captures every declared pair in a single Editor run and prints one line per capture:

```text
PASS desktop active-play run=pass-1 gpu=hardware entropy=2.08 edges=0.084 contrast=69 dominant=0.48 budget=ok png=artifacts/pass-1/desktop-active-play.png
```

Open a report file only when its line needs more detail. Include all requested states; do not remove a failing slot to make the manifest pass. For a one-off check, `capture --state NAME [--mobile] [--out DIR]` captures a single view, and omitting `--state` captures the current view without touching game state.

A capture points the game's camera at a texture of the viewport size (desktop 1280×720, mobile 780×1688 portrait; `--desktop-size`, `--mobile-size`, and `1688x780` for a landscape phone game), so the camera aspect and every `CanvasScaler` lay out for that viewport. It applies the seed and state through the test hooks, pauses, and saves the frame the game drew. Limits to keep in mind:

- It runs in the Editor on this machine's GPU. It does not prove a device's performance, a build's shader set, or a real safe area; those need a build on the device (`references/release-checks.md`).
- Screen Space - Overlay canvases are drawn through the camera for the capture, so camera post-processing and full-screen effects also touch the HUD in the picture. In the game an overlay canvas is drawn after them.
- Render counters cover one frame: `drawCalls`, `setPassCalls`, `triangles`, `vertices`, and `batches`. `batches` counts static, dynamic, and instanced batches only; draws that go through the SRP Batcher are not batches, so 0 is normal in URP. Budget rows: draw calls 300 desktop / 150 mobile, SetPass calls 100 / 50, triangles 750k / 300k.
- `gpu=SOFTWARE` on a line means a software renderer drew the frame; its timings mean nothing and the picture may differ from a GPU's.

The metrics are the Measured Evidence for the visual scorecard in `unity-aaa-graphics-builder/references/visual-scorecard.md`. Over-budget rows need a documented tradeoff; a blank frame, a failed state, or a logged error exits non-zero.

## Release pass

Inspect Player Settings (product and company name, bundle identifier, version, icons, orientation), Build Settings scenes, and quality levels per platform → gate debug UI, logging, and test helpers → run `build` for each shipping target → run the built player on the target, not the Editor → review build size and the largest assets → document the build command, signing and store assumptions, and residual risks.

`build` writes `artifacts/build-report.json` (result, target, output path, size, duration, error count). `--development` keeps the debug overlay and profiler support; never ship it. Android, iOS, and WebGL need their build support modules installed with the Editor, and signing an iOS or Android release needs credentials the user supplies.

## Report

Lead with the result and unresolved defects. Put the detailed commands, manifest, captures, motion evidence, controls exercised, issues fixed, and build notes in the project's evidence report. Include the baseline decision and bot numbers when in scope. Return the artifact path to the lead; passing pixels and acknowledged state hooks do not establish aesthetic quality or successful gameplay by themselves.
