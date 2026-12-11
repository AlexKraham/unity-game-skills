# Debug And Profile Playbook

Ordered triage for blank or broken frames, runtime errors, asset, animation and audio loading, timing/collision/input failures, mobile bugs, and performance work. API names below were checked against Unity 6000.5, URP 17, and Input System 1.19; confirm them in the project's own versions before relying on one that looks unfamiliar.

## Contents

- Symptom matrix · Triage order · Blank or bad frame · Asset loading · Animation · Audio · Loop, timing, physics · Input and mobile · Profiling order · Profiling tools · Optimizations · Diagnostics

## Quick Symptom → Root Cause → First Check

Scan this table before deep debugging — these account for most stubborn Unity/URP failures:

| Symptom | Likely Root Cause | First Check |
| --- | --- | --- |
| Play mode will not start, or a batch run aborts before the game runs | **Compile errors**: nothing runs until every script compiles | First red error in the Console; `unity_project.py compile` |
| Batch command exits at once without compiling or testing | **Project already open in an Editor**, which holds the project lock | Run the check through the host's Unity editor bridge, or close the Editor |
| Meshes render magenta | **Shader not in the active render pipeline** (a Built-in material under URP), a shader compile error, or **no URP asset assigned** so URP shaders have no pipeline | `GraphicsSettings.currentRenderPipeline` is not null; the material's shader is a URP one (`Universal Render Pipeline/Lit`) |
| Correct in the editor, magenta or missing in a build | **Shader or variant stripped**: found only through `Shader.Find`, or used only by materials created in code | Reference the shader or a material from a serialized field or asset; the Always Included Shaders list in Graphics settings |
| Black frame only when post-processing is on, or when one effect or angle enters view | **NaN poisoning the HDR chain**: an unguarded `pow` with a negative base, a zero-length normalize, or a divide by zero in a custom shader, spread by bloom | Turn off the camera's `renderPostProcessing`; turn on its Stop NaNs option (`stopNaN`); guard the shader math |
| Scene view shows the level, Game view shows only the clear color | **Camera**: culling mask excludes the objects' layer, clip planes, a leftover `targetTexture`, or an overlay camera missing from the base camera's stack | The camera's `cullingMask`, `nearClipPlane`/`farClipPlane`, `targetTexture`, and its stack |
| Build opens on an empty or wrong scene | **Scene missing from the build's scene list**, or listed after another | `EditorBuildSettings.scenes` (the Build Profiles scene list) |
| Empty world and no errors | **Bootstrap did not run**: starter games build their scene from code at startup | Log the bootstrap entry point; count spawned roots in the Hierarchy |
| Everything happens twice, or speeds up, after a restart | **Second bootstrap or singleton** created by a scene reload, or static state surviving because domain reload is disabled | Count instances of the bootstrap type; search for statics with no reset |
| Character flips face-down or holds a T-pose when clips play | **Avatar not configured**, or a Generic rig fed humanoid clips | `unity-3d-generator/references/unity-integration.md`, "Rigs and animation" |
| Clicks, drags, or aim dead over part of the screen | **A UI graphic swallowing pointer input** | `raycastTarget` off on non-interactive graphics; `PickingMode.Ignore` on UI Toolkit containers |
| Keyboard, gamepad, or touch does nothing | **Input actions never enabled**, or Active Input Handling set to the other input system | `InputAction.enabled`; Player settings, Active Input Handling |
| Smooth in the editor, slow on the device (or the reverse) | **Measured in the wrong place**: editor overhead, another GPU, vsync, a batch capture run | Profile a development build on the target device |

## Triage order

1. Reproduce where the user saw it: the same scene and state, Play mode or a build, the same platform and quality level. Pin the run with the test hooks: `Seed(int)` for a deterministic run, `SetState(string)` to jump to the broken state.
2. Read the Unity Console, earliest error first; later errors are often consequences. In a batch run read the `-logFile` output (the editor's own log is `Editor.log`); for a build read the player log, whose path `Application.consoleLogPath` returns.
3. Confirm the code under suspicion is the code running: `python3 <unity-qa-release-skill-dir>/scripts/unity_project.py compile --project .` passes, and a build under test was made after the change.
4. Identify the owning module (`Core` bootstrap, `Entities`, `Systems`, render pipeline assets, `camera`, `vfx/post`, `assets` and import settings, `animation`, `audio`, `input`, `physics`, `Hud`, build settings).
5. Fix the root cause in the owning module and retest the exact broken path; rerun `unity_project.py test` when the fix touched tested behavior.

## Blank or bad frame — check in order

1. **Compile & startup**: Console free of compiler errors; no exception during startup (an exception stops the rest of that method, so everything after it never spawns).
2. **Scene & bootstrap**: the scene is in the build's scene list; the bootstrap ran exactly once; the objects it creates exist and are active in the Hierarchy.
3. **Render pipeline**: a URP asset is assigned in Graphics settings (`GraphicsSettings.defaultRenderPipeline`) and not overridden by a wrong or empty one on the active quality level (`QualitySettings.renderPipeline`). With no pipeline asset the project renders with the Built-in pipeline and URP materials fail.
4. **Camera**: one enabled base camera; `cullingMask` includes the objects' layers; clip planes bracket the scene at its real scale; `rect` covers the screen; `targetTexture` is empty unless intended; overlay cameras are in the base camera's `cameraStack`.
5. **Post & HDR**: toggle `renderPostProcessing` on the camera (or the Rendering Debugger's Post-processing override). If the frame returns, look for NaNs from custom shaders, and for a volume with extreme exposure or color adjustments.
6. **Materials & lights**: no magenta; a main light and ambient or environment lighting exist for lit shaders; surface type, render face, and alpha are what the asset intends; renderers are enabled and at a sane scale.
7. **Resolution**: the frame survives a change of Game view aspect, orientation, and URP `renderScale`; UI and camera framing follow `Screen.safeArea` on devices with cutouts.

## Asset loading

Missing references first: a field showing Missing or None in the Inspector, a prefab that lost its script, or a `.meta` file that was not committed (a new GUID breaks every reference to the asset). Then how the asset is reached:

- **Serialized references** are the default and the only path Unity tracks into a build automatically.
- **`Resources.Load`** returns null, without an error, for a wrong path, a path with a file extension, a type mismatch, or an asset outside a `Resources` folder. Everything under `Resources` ships in the build whether used or not.
- **Addressables**: a key that does not exist fails the load with `InvalidKeyException`; check `AsyncOperationHandle.Status` and the operation's exception rather than assuming success; content must be built for the player; every loaded handle needs a matching `Addressables.Release`, or the asset stays in memory.
- **Async state**: a loading UI, a visible error fallback, and no gameplay that assumes the asset already arrived.
- Works in the editor and fails in a build: the asset was reached by string or path only, was stripped, or its platform import settings differ.

For generated or imported models, the format, scale, axes, materials, and intake checklist are in `unity-3d-generator/references/unity-integration.md`: file size, triangle and material counts, pivot, bounds, texture sizes, clip names — and whether generated download URLs were saved before they expired.

## Animation

Rig and avatar faults (humanoid mapping, Generic rigs fed humanoid clips, clip names from batched retargets, root motion that disagrees with movement code) are covered in `unity-3d-generator/references/unity-integration.md`. Beyond the rig: the `Animator` has a controller and the right avatar · state names and cached hashes match the controller · transitions are not waiting on exit time · `cullingMode` is not stopping an off-screen character whose animation drives gameplay · `updateMode` suits a game that pauses with `Time.timeScale` · `applyRootMotion` agrees with whichever system moves the character.

## Audio

Import settings and the runtime manager are in `unity-audio-generator/references/audio-workflows.md`. When something is silent or wrong: exactly one active `AudioListener` · the source routes to a mixer group and that group's exposed volume is not at the floor · `AudioListener.pause` or a paused time scale is not holding the source · a 3D source (`spatialBlend` 1) is within range of the listener · a streamed or background-loaded clip finished loading before play (`AudioClip.loadState`) · SFX triggers are event-driven, not per-frame · ambience and music loops stop on pause, restart, and scene unload instead of stacking · mute and volume reach every group · on WebGL builds, no sound until the first user input.

## Loop, timing, physics

Order within a frame: `FixedUpdate` zero or more times with a physics step after each, then `Update`, then animation, then `LateUpdate`, then rendering. Most timing bugs are code in the wrong one.

- Physics forces and `Rigidbody` movement belong in `FixedUpdate`; per-frame logic and input reads in `Update`; cameras and anything that follows an animated or moved object in `LateUpdate`.
- One-shot input (`WasPressedThisFrame`) read in `FixedUpdate` is missed on frames with no fixed step and repeated on frames with two. Read it in `Update` and hand the intent to the fixed step.
- `Time.deltaTime` is the frame interval in `Update` and the fixed step inside `FixedUpdate`; `Time.fixedDeltaTime` is the fixed step everywhere. Movement not multiplied by a delta is frame-rate dependent; a pointer delta multiplied by one is scaled twice.
- `Time.timeScale` 0 stops scaled time and the fixed step. Pause menus, UI animation, and anything that must run while paused use `Time.unscaledDeltaTime`. A restart from the pause menu must restore the time scale.
- `Time.maximumDeltaTime` caps the delta after a hitch; without a sane cap a long frame tunnels objects or runs a burst of fixed steps.
- Order between scripts is undefined unless set: Script Execution Order in Project settings or `[DefaultExecutionOrder]`. A system reading state another system writes in the same callback needs an explicit order or an explicit call.
- More than one instance: a bootstrap or singleton that survives with `DontDestroyOnLoad` while a scene reload creates another, or a restart that rebuilds the code-built scene without tearing down the old one. Both double every update and every event.
- Domain reload disabled (Enter Play Mode settings, `EnterPlayModeOptions.DisableDomainReload`): static fields and static event subscribers survive from the previous Play session. Reset them in a method marked `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`.
- Restart cleans up entities, event subscriptions, coroutines, pooled objects, effects, audio loops, and the time scale.

Physics: a body moved through its `Transform` skips collision — use forces, velocity, or `Rigidbody.MovePosition` · jitter between physics and rendering is fixed with `Rigidbody.interpolation`, not by moving the camera into `FixedUpdate` · collision proxies vs visual meshes; collider scale, rotation, offset · the layer collision matrix allows the pair · trigger callbacks need a `Rigidbody` on one side and `isTrigger` on the collider · high-speed tunneling and spawn overlap; continuous `collisionDetectionMode` only where needed · kinematic platforms move the body, not just the mesh · one owner creates and destroys bodies.

## Input and mobile

- **Actions enabled.** An `InputAction`, map, or asset created in code or loaded from an asset reference starts disabled; call `Enable()`. The project-wide actions asset and a `PlayerInput` component's default map are enabled for you. Check `enabled` before debugging bindings.
- **Active Input Handling** (Player settings) must include the Input System package. Set to the new system only, legacy `UnityEngine.Input` calls throw; set to legacy only, actions never fire.
- **UI module.** The `EventSystem` needs the Input System's `InputSystemUIInputModule`; the legacy standalone module fails under the new input handling. Exactly one `EventSystem`.
- **UI swallowing input.** A full-screen graphic with `raycastTarget` on takes pointer input before the game sees it. Gameplay that reads the pointer checks `EventSystem.current.IsPointerOverGameObject()`.
- **Action maps.** Gameplay and UI maps both live while a menu is open, so Submit also jumps; or the gameplay map never re-enabled after the menu closed.
- **Touch.** `OnScreenStick` and `OnScreenButton` need a `Canvas`, an `EventSystem`, and actions bound to the control they report as. A stick that snaps back mid-drag is `PlayerInput` switching control schemes; set `useIsolatedInputActions`. Simulate touch in the editor with the Device Simulator view or the Input Debugger's "Simulate Touch Input From Mouse or Pen" option; the Input Debugger also shows live devices and which actions are enabled.
- Controls stuck down after pause, a state change, or the app losing focus · safe-area insets and orientation change · touch targets too small at the device's real DPI · desktop input still working after touch controls were added · UI controls emit intents rather than duplicating simulation rules.

## Profiling order

Measure a development build on the target device when user-facing performance matters. The editor adds its own windows, checks, and scripts to every frame, and a batch capture run is not a performance measurement.

1. Fix the scenario: build type, device tier, resolution and URP `renderScale`, quality level, scene and game state (`Seed(int)`, `SetState(string)`), camera view, and frame cap. With vsync or `Application.targetFrameRate` capping the rate, compare frame time in milliseconds, not FPS.
2. Baseline: CPU main-thread and render-thread time, GPU time, draw calls, batches, SetPass calls, triangles, GC allocation per frame, memory by category (textures, meshes, render textures, audio, managed heap), build size and its largest assets. Add imported model sizes, clips, and texture dimensions when generated 3D was added; body and collider counts and physics step cost when physics changed.
3. Classify the bottleneck — CPU main thread (scripts, physics, animation, UI canvas rebuilds, GC) · draw submission (draw calls, SetPass calls, broken batches, too many unique materials) · GPU fragment (overdraw, post-processing, resolution, transparent particles) · GPU vertex (triangles, shadow casters, skinned meshes) · memory (textures, render textures, leaked runtime objects, managed heap growth) · load time and build size. A quick split: if lowering `renderScale` drops frame time, the cost is fragment-side; if the main thread is mostly waiting on the frame to present, the GPU or vsync is the limit, not scripts.
4. Apply one optimization, re-measure the same scenario, then check for visual and playability regression.

## Profiling tools

- **Unity Profiler** (CPU Usage, GPU Usage, Rendering, and Memory modules). Attach it to a development build (`BuildOptions.Development`, `BuildOptions.ConnectWithProfiler`). The CPU timeline shows which thread is busy; the hierarchy view sorted by GC allocation finds per-frame garbage. GPU timings depend on the platform's graphics API supporting them.
- **Deep profiling** instruments every method call and slows the game enough to distort the numbers. Use it to find who calls or allocates inside an already narrowed scope, and time the result with it off. In a build it needs `BuildOptions.EnableDeepProfilingSupport`. A `ProfilerMarker` around suspect code is cheaper and stays accurate.
- **Frame Debugger** steps through the frame draw by draw and states why a draw could not batch with the previous one. Use it for draw-call and batching causes, unexpected passes, and "what drew this pixel".
- **Rendering Debugger** (Window > Analysis > Rendering Debugger; also at runtime in development builds). Its Overdraw Mode shows stacked transparents and particles; its Post-processing, MSAA, and HDR overrides isolate a feature's cost without editing assets.
- **Memory Profiler package** (`com.unity.memoryprofiler`). Take a snapshot on the device, play, restart, and take another; memory that does not return to the first snapshot's level after a restart is a leak. Compare two snapshots to name the objects.
- **In-game counters.** `ProfilerRecorder` reads profiler counters in a build without the Profiler attached; `FrameTimingManager` (`CaptureFrameTimings`, then `GetLatestTimings`) gives CPU and GPU frame times in milliseconds (`FrameTiming.cpuFrameTime`, `gpuFrameTime`), and needs frame timing stats enabled in Player settings outside development builds.
- **Build size.** The `BuildReport` returned by a build has `summary.totalSize` and `packedAssets`, with per-asset sizes when built with `BuildOptions.DetailedBuildReport`. The log of the build (the `-logFile` of a batch `unity_project.py build`) also lists included assets by size.

## Optimizations, roughly in order of payoff

SRP Batcher on (`useSRPBatcher`) with compatible shaders and few variants · GPU instancing (`enableInstancing`, or `Graphics.RenderMeshInstanced`) for repeated detail; static batching for scenery that never moves · shared meshes, materials, and textures (`sharedMaterial`; reading `Renderer.material` instantiates a copy) · object pools (`ObjectPool<T>`) for effects, bullets, pickups, debris · culling: far plane, occlusion culling, `LODGroup` for background props and world kits · lower `renderScale` or an adaptive resolution on weak devices · cheaper shadows (shorter `shadowDistance`, fewer cascades, smaller `mainLightShadowmapResolution`, fewer casters) · fewer post-processing overrides and camera stack layers · texture compression for the platform, mipmaps, `maxTextureSize`, sprite atlases · no per-frame allocations: strings built for unchanged HUD text, LINQ and closures in update loops, component lookups every frame · UI: nested canvases for elements that change, raycast targets off · simpler colliders, sleeping bodies, a tighter layer collision matrix, pooled bodies · release what code created: destroy runtime materials, meshes, and render textures, release Addressables handles, and call `Resources.UnloadUnusedAssets` at scene boundaries.

Before deleting hero readability, try `unity-3d-generator` face limits, smart low-poly decimation, conversion, or a lower texture quality variant.

## Diagnostics

Starter games register an `IGameTestHooks` with `GameSkills.Evidence.GameTestHooks.Register(...)`. Its `GetDiagnostics()` is the one place tools and tests read the running game from, and it reports:

- the frame count and elapsed time,
- the score, its target, the complete flag, and the current game state,
- the player's position and speed,
- any named values the game adds with `Set(name, value)` (enemy counts, pool sizes, active effects).

A capture report adds what the frame cost: `result.renderCounters` has `drawCalls`, `batches`, `setPassCalls`, `triangles`, and `vertices` for one frame, and `result.renderBudget` compares them with the tier's limits.

Read it at the pinned scenario before and after a change instead of adding ad hoc logging. The same hooks set the scenario up: `Seed(int)`, `SetState(string)`, `SetPausedForScreenshot(bool)`, `SetReducedMotion(bool)`, and `HideDebugUi(bool)`. The starter's `DebugTools` overlay (editor and development builds, F1) is for live tuning, not evidence.

Render counters come from profiler counters, which any project can read. Counter names changed across Unity 6 releases: 6000.5 has no "Draw Calls Count" or "Batches Count" total and publishes one counter per draw path instead ("Standard Draw Calls Count", "SRP Batcher Draw Calls Count", "Static Batches Count", and so on), so check `Valid` before trusting a recorder. `RenderCounters.cs` in the evidence scripts sums the per-path counters when the total is missing; copy it rather than hard-coding a name.

```csharp
using Unity.Profiling;

ProfilerRecorder setPassCalls, triangles, gcAlloc;

void OnEnable()
{
    setPassCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
    triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
    gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
}

void OnDisable()
{
    setPassCalls.Dispose(); triangles.Dispose(); gcAlloc.Dispose();
}
```

Read `LastValue` once per frame, and check `Valid` first: a counter the platform or build type does not provide reads as zero, which is "not measured", not "free". Counters taken in the editor can include the editor's own rendering, so compare like with like.

Physics-heavy games add the fixed timestep, body and collider counts, awake bodies, and how many bodies use continuous collision detection.

## Recurring mistakes

Guessing without reproducing · profiling the editor instead of a development build on the device · reading FPS under a frame cap instead of frame time · trusting timings taken with deep profiling on · stripping visual detail before checking render scale, post, shadows, batching, culling · restyling the HUD when the camera or the pipeline asset is the real bug · adding touch controls without testing release on pause and safe areas · ignoring Console errors because the frame looks fine · static state that works on the first Play and breaks on the second · shipping an imported model without checking scale, pivot, collision, clips, texture memory, or mobile cost.
