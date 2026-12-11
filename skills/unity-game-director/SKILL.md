---
name: unity-game-director
description: "Entrypoint for building, upgrading, and finishing Unity games. Routes work across the nine sibling unity-* skills for gameplay, graphics, AAA VFX, UI, 3D/image/audio generation, debugging, and release. Use for any request to build, upgrade, polish, or ship a Unity game as a whole, from a small arcade prototype to a premium release."
---

# Unity Game Director

Own the end-to-end game outcome: a playable loop first, then the visual and interface depth the request actually asked for, then evidence from the running game that it works.

## Scope

The user's own words set the bar. "Make a small arcade game" is not a request for the full premium pipeline — build the good version of what was asked and stop. "Premium", "AAA", "polished", "high-fidelity", "showcase", "release-ready", or "less basic" *is* that request, and at that bar a first playable slice is not done. "Less basic" specifically means the current visual level was rejected; treat it as the premium bar.

The user's scope, art style, constraints, and prior decisions override skill defaults. A narrow edit to a premium game remains a narrow edit. Make routine implementation calls yourself and complete authorized work before seeking a decision that only affects a later step. Ask only when a missing choice materially changes the requested result; continue independent work meanwhile. Until the requested bar is met, don't end a turn with a summary that announces the next step, an offer to continue, or a list of decisions that don't block the work; take the next step instead. End the turn when the work is done, or when only the user can unblock it.

## Working style

Say in one sentence what you're about to do before your first tool call. While working, give a short update when you finish a phase, find something important, or change direction. Lead the final response with the outcome.

The lead owns shared interfaces, integration, and the final verification pass. Use available delegation tools for independent work that saves time or improves quality: asset generation alongside gameplay, or isolated UI work after the intent/state interface is defined. Normally use a lead plus up to two workers. Give each worker a task, separate file ownership, input/output contract, and acceptance criteria. Keep the immediate blocking integration work with the lead.

For substantial gameplay, graphics, or animation changes, one focused independent review can catch missed defects. Supply raw captures/code and the relevant rubric; ask for concrete defects rather than endorsement of the lead's score. Resolve findings without recursive review cycles. When delegation tools are absent, work directly.

Report what you ran and what you saw. If you couldn't run something, say that instead.

## Sibling skills

Use the actual loaded skill directory as `<director-skill-dir>`. Resolve siblings through `../<skill>/SKILL.md` there. If absent, use the runner's discovered skill path, then a matching repo `skills/` directory or the active runner's install location (`~/.agents/skills` for Codex, `~/.claude/skills` for Claude Code, `~/.gemini/config/skills` for Antigravity, legacy `~/.codex/skills` last). Resolve references relative to the selected skill; avoid mixing installed versions.

| Phase | Owns | Skill |
| --- | --- | --- |
| 1. Loop & feel | Design brief, core loop, levels, entities, input, camera, physics, hitstop/shake | `unity-gameplay-systems` |
| 2. World & look | Hero/world models, PBR material kits, lighting, surface shaders, budgets, scorecard | `unity-aaa-graphics-builder` |
| 3. Signature VFX | Combat/ability/weapon/explosion/shield VFX, soft particles, trails, optical impact post | `unity-aaa-vfx-builder` |
| 4. Interface | HUD, menus, overlays, responsive and touch UI | `unity-game-ui-designer` |
| 5. Triage & perf | Compile errors, blank or magenta frames, render/shader/NaN/runtime bugs, mobile input, profiling | `unity-debug-profiler` |
| 6. QA & ship | Batch-mode compile and tests, captures with pixel metrics, motion sequences, bot playtest, player builds | `unity-qa-release` |
| Asset: 3D | Generated characters, vehicles, weapons, buildings, rigs, animation | `unity-3d-generator` |
| Asset: 2D | Concepts, textures, skies, logos, icons, GUI art, image-to-3D inputs | `unity-image-generator` |
| Asset: Audio | SFX, music, ambience, UI sounds, announcer and dialogue | `unity-audio-generator` |

**Phase-gated loading (do not dump every skill into context upfront):**
- **Complete games / broad upgrades:** Load `unity-gameplay-systems` first to establish the design brief and playable loop (kick off async 3D/image/audio generation early when external assets are in scope). Load `unity-aaa-graphics-builder` at Phase 2, `unity-aaa-vfx-builder` when combat/ability/impact/environmental VFX enter scope, `unity-game-ui-designer` once game state is stable, `unity-debug-profiler` on defects or bottlenecks, and `unity-qa-release` for verification and release. Read each skill's reference files only when that task begins.
- **Narrow edits:** Load only the affected specialist(s) and exact reference row(s), preserving unrelated systems.
- Record actual loaded resources when reporting skill use; a phase label is not a skill invocation.

## Working in the Unity project

A game is a Unity project folder (`Assets/`, `Packages/`, `ProjectSettings/`). Two ways to act on it, and they do not mix on one project at the same moment:

- **Batch mode (default).** `Tools/unity_project.py` in starter games, or the copy in `unity-qa-release`, runs the Editor without a window to compile, test, capture, and build. It needs the project closed.
- **An open Editor.** When the user has the project open, or the host exposes an editor bridge (tools that run menu items, tests, or C# in the running Editor), work through that Editor: edit files, let it recompile, read its console, run tests from its Test Runner. The project tool then reports exit code 4 instead of running; use its `capture --prepare` / `capture --collect` pair for evidence. Never close or restart the user's Editor without asking.

Edit scripts, shaders, and text assets as files. Create scenes, prefabs, materials, and settings assets through Editor code (a script under an `Editor` folder run with `-executeMethod`, or the bridge), not by hand-writing their YAML. Every asset has a `.meta` file holding its identity: keep each one with its asset, commit them, and never copy an asset together with its `.meta` to make a duplicate. `Library/`, `Temp/`, `Logs/`, and `UserSettings/` are generated and stay out of version control.

## Continuity and early quality

Start broad builds with the gameplay design brief, core-loop contract, and level plan. Define art direction, camera scale, and hero/readability targets early. Launch useful asset jobs while implementing the loop, then assess a representative playable scene with the real assets before multiplying levels, waves, or enemy variants. Inspect concepts and generated model previews before their dependent generation or rigging stages.

For substantial tasks maintain `artifacts/game-progress.md`: current intent and constraints, decisions, completed work, pending jobs with task IDs/checkpoint paths, remaining defects, and next actions. Re-read it after an interruption. A correction updates affected work; a status question does not replace the build objective. Preserve completed assets and mark obsolete pending outputs instead of accidentally spending again.

Use available background tool sessions or submit/status/download commands to keep independent work moving.

## The bar for premium work

Every visible surface that exists in the design is authored, not just the hero: player, obstacles and enemies, interactables, ground and world kit, HUD and menu states, lighting and materials, feel, and target-device performance. Unrefined primitives, empty arenas, box skylines, generic stat-card HUDs, and glow-or-fog-only detail are prototype placeholders unless the user explicitly chose that style. Interpret the scorecard through the genre rather than adding unrelated content.

Score the result with the 10-category scorecard in `unity-aaa-graphics-builder/references/visual-scorecard.md`, using its anchors and the capture reports' measured metrics rather than a personal rubric. Premium means no category below 2 and an average of at least 2.3.

## Asset sourcing

```bash
bash <director-skill-dir>/scripts/probe_asset_credentials.sh
```

When external generation is in scope, run it before assuming anything about keys. It sources the user's shell profile, which the agent process usually does not inherit, and prints `KEY=SET|MISSING` for each provider: Tripo, Gemini, ElevenLabs, fal.ai, and Higgsfield. Also check whether the host exposes generation tools (a Unity editor bridge, a Higgsfield connector); those need no shell key. Explicitly procedural or no-external-service work does not need a credential probe.

With keys set, premium hero surfaces get generated assets: player, boss, creature, vehicle, ship, weapon, signature building. Respect an explicit procedural-only style or external-generation restriction. Procedural kits handle repeated props, decals, collision proxies, and instanced volume. Premium active gameplay includes event-driven audio.

Read `references/asset-providers.md` to choose a provider for each asset and to find the next route when one is unavailable. Read `references/asset-recovery.md` when sourcing external assets or recovering a job; it classifies each failure and says when a local fallback is allowed. Continue independent work meanwhile.

## Verification ownership

The lead consolidates specialist results into one check set appropriate to the change. Full games need a clean compile, passing tests, a player build for the target platform, real-input progression and retry, target-viewport captures, render counters, and the premium scorecard when requested. Small edits need affected behavior/layout checks. Repeat checks only after relevant changes, failures, or unresolved concerns. For animated models or signature multi-phase VFX, include unpaused motion captures covering anticipation, transitions, impact/contact timing, and aftermath — not only stills.

## Getting started and checking output

```bash
python3 <unity-gameplay-systems-skill-dir>/scripts/create_unity_game.py ./my-game
python3 ./my-game/Tools/unity_project.py test --project ./my-game
python3 ./my-game/Tools/unity_project.py capture --project ./my-game --manifest artifacts/evidence.json --seed 42
python3 <director-skill-dir>/scripts/check_evidence.py ./my-game --manifest artifacts/evidence.json
```

The starter needs the Unity 6 Editor version named in its `ProjectSettings/ProjectVersion.txt`, installed through Unity Hub (or another Unity 6 Editor passed with `--unity`); the first run imports the project and takes minutes. If no Unity Editor is installed, say so and stop at code and design work: nothing can be compiled, played, or captured without one.

Before capturing, read `references/evidence-manifest.md` and declare the expected viewport/state pairs for this pass. The checker verifies only that set and its run ID. Its result establishes artifact coverage, not aesthetic quality or gameplay correctness. When maintaining the pack itself, use `references/workflow-evaluations.md` for behavioral comparisons.

## Final response

Lead with what was built, whether it works, how to open and play it (project path, scene, controls, any build produced), and remaining limitations. For substantial builds put the design artifacts, asset task IDs/paths, captures and motion evidence, render and physics counts, tests, and scorecard in `artifacts/final-evidence.md` and link it. For narrow edits report only affected behavior and checks. Describe what ran and was observed; do not substitute a completion claim for missing evidence.
