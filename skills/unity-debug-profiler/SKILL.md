---
name: unity-debug-profiler
description: "Debug and profile Unity 6 URP games: compile errors blocking Play mode, magenta or invisible scenes, black frames from post-processing or NaNs, camera and culling faults, runtime exceptions, missing references and asset loading, animation and avatar bugs, audio, Input System and touch input, timing and duplicate-bootstrap bugs, plus performance profiling of frame time, draw calls and batching, overdraw, GC allocations, memory, shader/VFX/post-processing cost, and build size. Use when diagnosing defects or optimizing frame times; not for greenfield feature authoring."
---

# Unity Debug Profiler

Find root causes and optimize measured bottlenecks without breaking playability.

Resolve `<this-skill-dir>` from the actual loaded skill file; resolve sibling skills beside it before runner-discovered alternatives.

Follow the changed behavior's scope. Reuse the lead's existing reproduction and evidence; verify the affected path after a fix. A passing focused check only needs broader testing when shared behavior changed or an unresolved risk warrants it. Return measurements and defects to the lead for the consolidated verification pass.

## Reference

`references/debug-playbook.md` — a symptom table, ordered triage for a blank or broken frame, asset, animation and audio loading, timing and physics, input and mobile, the profiling sequence and tools, and the `GetDiagnostics()` shape. Read it when debugging or profiling anything non-obvious.

## Debug

Reproduce first, where the user saw it: the same scene and game state, Play mode or a build, the same platform and quality level. Read the Unity Console, then `Editor.log` (or the `-logFile` of a batch run), and the player log when the failure is in a build. `python3 <unity-qa-release-skill-dir>/scripts/unity_project.py compile --project .` (starter games carry a copy at `Tools/unity_project.py`) surfaces compiler errors without opening the editor window; when the project is already open in an Editor, run the same check through the host's Unity editor bridge if one is available. Find the module that owns the failure (bootstrap, render pipeline assets, camera, scene, assets, animation, audio, input, physics, UI, or build settings), fix the root cause there, and retest the exact broken path. The playbook's triage order covers the common causes, such as a second bootstrap instance after a scene reload, a material whose shader is not in the active render pipeline, and input actions that were never enabled.

## Profile

Profile a development build on the target device when user-facing performance matters; the editor adds its own cost to every frame. Baseline one fixed scenario, pinned with the test hooks' `Seed(int)` and `SetState(string)`, classify the bottleneck (CPU main thread, draw submission, GPU fragment, GPU vertex, memory and GC, or load time and build size), change one thing, and re-measure the same scenario, confirming visuals and playability held. The playbook lists the tools, the metrics to baseline, and the optimizations in order of payoff.

## Report

Lead with the root cause or the measured bottleneck. Then files changed, baseline and post metrics, commands, screenshots, the broken path retested, and residual risks.
