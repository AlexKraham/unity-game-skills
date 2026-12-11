# Release Checks

What to check beyond the QA pass in this skill's `SKILL.md`, and the traps that repeatedly ship broken games.

Apply the full list for a release or a complete game. For a narrow change select the affected behavior and shared risks, and reuse the lead's checks from the same code/asset revision. Mobile checks apply when mobile is a supported target. Changes to animated models need the motion pass in `visual-test-harness.md`.

## Mobile

- Touch controls emit game intents, not just visual press states.
- Finger release, cancel, and app pause cannot leave a control stuck down.
- Safe areas respected (`Screen.safeArea`); touch targets reachable and separated.
- Orientation settings match the design; rotation and resolution changes preserve camera framing and HUD.
- Render scale, quality level, and frame time acceptable on the mobile tier, with `Application.targetFrameRate` set on purpose.
- Desktop input still works unless it was intentionally removed.
- The Editor and its Device Simulator show layout only. Touch feel, thermal behavior, and frame time need a build on a real device.

## Player build

- A build for each shipping target succeeds, and the built player is the thing actually tested.
- Build Settings lists every scene the game loads, with the first scene first.
- Every shader a material needs is in the build: referenced from a material asset, or under Always Included Shaders. A shader found only by `Shader.Find` at runtime is stripped and renders magenta.
- Assets loaded by name are in a `Resources` folder or an Addressables group; nothing loads from a path that exists only in the Editor.
- Debug overlay, diagnostics, verbose logging, and test shortcuts are gated on `Debug.isDebugBuild` or removed; the shipped build is not a development build.
- Scripting backend, target architectures, and minimum OS version match the store's requirements (IL2CPP and ARM64 for Android and iOS stores).
- Managed code stripping does not remove types reached only by reflection; add a `link.xml` when it does.
- Build size and the largest assets reviewed (the Editor log lists them after a build); textures and audio use platform compression on purpose.
- No API keys in scripts, scenes, `Resources`, `StreamingAssets`, or checked-in settings. Generation keys never ship.
- Bundle identifier, version, build number, icons, and splash set. Signing, provisioning, and store upload documented as steps for the user.

## Performance evidence

When draw calls, asset counts, shaders, shadows, or post-processing changed: draw calls, SetPass calls, triangles, texture memory; frame time where available; render scale, MSAA, shadow distance and cascades, Volume overrides; fixed timestep, rigidbody and collider counts, triggers, and continuous-collision bodies when physics changed. Measure during active gameplay, not the idle view, and compare before/after when performance work was the request. Capture counters come from the Editor; frame time and memory claims come from a development build on the target device.

## Traps

These are the failures that actually reach players:

- Play mode tested, player build shipped untested.
- A shader, scene, or asset that exists in the Editor and is missing from the build.
- Debug UI visible to players, or a development build shipped.
- Mobile UI passes a screenshot but the controls do not work.
- The capture ran against a different scene or project than the one being shipped.
- Physics looks right on screen while colliders, triggers, layers, or restart cleanup were never exercised.
- Screenshots are title or idle views rather than active play.
- A capture was labeled with a requested state that its hook never applied, or old reports were reused as current-run evidence.
- A premium claim with no scorecard and no render counters.
- Works at the Editor's frame rate, breaks at a device's: movement or timers tied to frames instead of delta time.
- A generation API key or a temporary provider URL left in the project.
