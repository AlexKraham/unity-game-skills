---
name: unity-gameplay-systems
description: "Build and iterate playable Unity game systems: starter project, architecture, design briefs, core loops, level and encounter design, entities, input, camera, collision and physics, scoring, objectives, and kinesthetic game feel (hitstop, trauma shake, FOV punch, squash-stretch). Use for first playable slices, new Unity 6 URP projects, mechanics, physics, and feel; not for custom 3D VFX shaders (unity-aaa-vfx-builder) or art/lighting passes (unity-aaa-graphics-builder)."
---

# Unity Gameplay Systems

Create or evolve a playable Unity game loop with clear ownership, responsive controls, deterministic update order, and a space that shapes player decisions.

Resolve `<this-skill-dir>` and local references from the actual loaded skill file; resolve sibling skills beside it before using runner-discovered alternatives.

## References

| File | Read it when |
| --- | --- |
| `references/game-feel.md` | tuning feel, juice, impact, hitstop, screenshake, or claiming polished gameplay |
| `references/genre-design.md` | designing levels, arenas, tracks, waves, holes, puzzles, encounters, or difficulty curves |
| `references/unity-physics.md` | adding or changing physics, collision-heavy gameplay, vehicles, rolling balls, character controllers, triggers, moving platforms |

## Start here

```bash
python3 <this-skill-dir>/scripts/create_unity_game.py ./my-game
python3 ./my-game/Tools/unity_project.py test --project ./my-game
```

The first command copies `assets/unity-urp-game/` and sets the product name (`--name`, `--company`). `--force` copies into a non-empty folder, overwriting files that collide with the starter and leaving everything else in place. The second imports the project in a batch-mode Editor and runs its PlayMode tests; the first import takes a few minutes.

The starter is a Unity 6 project (URP, Input System, uGUI, Unity Test Framework) with one scene and a small playable game built from code:

| Path | Holds |
| --- | --- |
| `Assets/Scenes/Main.unity` | one `Game` object with `GameBootstrap`; ambient light and fog settings |
| `Assets/Game/Core/` | `GameBootstrap` (the only `MonoBehaviour` that ticks), `ArenaGame` (state, update order, test hooks), `GameInput`, `GameEvents`, `GameTuning`, `SeededRandom`, mesh and material helpers |
| `Assets/Game/Entities/` | `Player`, `Pickup` |
| `Assets/Game/Systems/` | `Arena` (camera rig, light, post-processing volume, floor), `CameraRig`, `CollisionSystem`, `Hud`, `AudioSystem`, `DebugTools` |
| `Assets/Game/Tests/` | PlayMode tests: states, seeded reset, pause, and a bot that plays the loop to completion |
| `Assets/Game/Editor/ProjectSetup.cs` | `Game > Repair Project Setup`: recreates the pipeline asset, base materials, and scene if they are lost |
| `Assets/GameSkills/Evidence/` | capture, render counters, pixel metrics, and the test-hook contract used by `unity-qa-release` |
| `Tools/unity_project.py` | `compile`, `test`, `capture`, `sequence`, `compare`, `build` in a batch-mode Editor |

Rename `ArenaGame` and replace the arena, entities, and states with the real game; keep the shape: one orchestrator that owns state and calls each system in a fixed order from `Tick(deltaTime, unscaledDeltaTime)`.

Unity cannot open one project twice. When the project is open in an Editor, run tests from its Test Runner or an editor bridge instead of `Tools/unity_project.py`, which reports the conflict with exit code 4.

## Design first

For broad game creation or a substantial design change, write three short artifacts or update the existing ones. A narrow mechanic fix uses the existing design and preserves unrelated systems:

**Design brief.** Player promise (the fantasy in one sentence) · target feeling · primary verb · secondary verbs · what the player repeats every 5–30 seconds · what changes across 1–5 minutes · how they lose, learn, and restart · what is rewarded and what creates risk · what a better player does differently · how the next decision is communicated · non-goals for this slice.

**Core loop contract.** `Player does [verb] to achieve [objective] while [pressure] creates risk; success gives [reward], failure causes [cost/retry].` Then prove each clause in code: the verb is mapped to real input, the objective is visible in world or HUD, pressure exists inside the first playable minute, reward changes state rather than only visuals, failure teaches what happened, and restart is fast enough to invite another attempt.

**Level or encounter plan.** Spatial format · what the camera can and cannot see · player start, first decision, first threat, first reward · landmarks · how challenge escalates every 20–60 seconds or per wave/hole/lap · recovery beats · how hazards are telegraphed · which pieces are modular or parameterized.

"Explore a cool scene" is not a design brief. A brief needs decisions, pressure, feedback, and consequence.

## Build

1. Inspect existing structure, assembly definitions, packages, loop, input, camera, entities, state, UI, diagnostics.
2. Keep small ownership boundaries: `Core`, `Entities`, `Systems`, `Tests`, with art under `Assets/Art/` and one assembly definition per boundary that needs its own references.
3. Implement in playable increments — input, state, entity, collision, feedback, HUD and audio hooks, diagnostics — so something is playable at every step.
   Establish one representative encounter at the intended camera scale with the actual hero and feedback before expanding content. Enemy, reward, and prop variety should serve the genre's decisions, not a universal asset quota.
4. Tune feel: movement, acceleration, camera follow and FOV, hitstop, impact feedback, cooldowns, difficulty, restart.
5. Keep hot paths allocation-free (no per-frame `new`, LINQ, or string building; reuse lists) and update order explicit: gameplay runs from the orchestrator's `Tick`, not from scattered `Update` methods whose order Unity chooses.
6. Route all gameplay randomness through `Game.Core.SeededRandom`, never `UnityEngine.Random` or `System.Random`, so `Seed(int)` reproduces a run.
7. Keep the test hooks real as states are added: `SetState(string)` builds each named state and throws for an unknown name, and `GetDiagnostics()` reports what a bot needs to judge progress. The contract is in `unity-game-director/references/evidence-manifest.md`.

Read input through `IGameInput` intents (`Move`, `DashHeld`, and whatever the game adds), not device calls inside entities; touch controls, a gamepad, and a test bot then drive the same code. The starter defines its Input System actions in code; move them to an `.inputactions` asset when rebinding or many action maps are needed.

Scene objects built from code are quick to change and diff. Move to prefabs and authored scenes when artists place content by hand or when generated models, animation controllers, and level art arrive; `GameBootstrap` then finds or instantiates them instead of constructing primitives.

For coordinated work, define input intents, entity/asset interfaces, and events before delegating independent modules. Report changed behavior and local checks to the lead, who owns the consolidated verification pass. When a user changes requirements, update the existing brief and pending tasks instead of restarting completed work.

Gameplay code raises typed events on `GameEvents` (cast, impact, pickup, boost, hit, fail); `unity-aaa-vfx-builder` consumes them for layered 3D/optical VFX and `unity-audio-generator` produces the synced runtime audio matrix.

## Stack

Unity 6 (6000.x), C#, Universal Render Pipeline, Input System, uGUI for the HUD, Unity Test Framework. The starter is pinned to the Editor version in `ProjectSettings/ProjectVersion.txt`; `Tools/unity_project.py` looks for that version under Unity Hub and takes `--unity PATH` (or `UNITY_EDITOR`) to use another on purpose. `GameTuning` holds live-tuned constants and `DebugTools` shows them (F1 in the Editor and development builds). Physics choice, timestep, and collider strategy follow `references/unity-physics.md` — kinematic movement with distance or overlap checks until the game needs real simulation, then PhysX rigidbodies stepped in `FixedUpdate`.

Unity generates a `.meta` file beside every asset. Commit them, and move or rename assets with their `.meta` (in the Editor, or with both files together) so references in scenes and prefabs survive.

## What goes wrong

A static demo instead of a playable loop · mechanics bolted onto a scene that was built first · a core loop described but never proven through real input, pressure, reward, and fail/retry · a track or arena that decorates rather than shapes decisions · a mechanic that compiles but no input can trigger · camera and controls that lag or hide the next decision · state changes that never reach UI, audio, or VFX · abstractions built before any mechanic needed them · gameplay spread across `Update` methods so order changes between runs · a material that renders in the Editor and turns magenta in a build because its shader was only found by name at runtime (reference it from a material asset, as `Resources/Materials` does).

## Report

Behavior and controls, the three design artifacts for broad builds, architecture choices and tuned values, changed files, and what you saw when you played it. Note the physics approach, timestep, and collider strategy when physics is in scope.
