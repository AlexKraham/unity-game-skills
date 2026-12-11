# Visual Test Harness

Screenshot baselines are worth adding when the visual state is valuable enough to protect and deterministic enough to compare — not for every prototype.

**Add or extend** when the user asked for premium/AAA/showcase/release-ready quality, when HUD or text fit has regressed before, when imported assets must be proven visible in-game, when a signature scene is worth protecting, or when every release needs desktop/mobile active-play evidence. For a narrow fix, protect the affected state; do not re-run unrelated release coverage just because the existing game is premium.

**Defer** for exploratory prototypes, intentionally random scenes that cannot be seeded quickly, and images dominated by particles or noise where a loose threshold would hide the actual assertion. If the only question is "is the frame non-blank", `capture` already answers it. Say which way you went and why.

## States worth capturing

Two to five high-value states: `active-play` on desktop (player, objective, threat, reward, HUD all visible), `active-play` or a touch-controls state on mobile, `pause-or-settings` (layout, safe areas, text fit), `fail-or-retry`, and `hero-asset` (imported or generated asset in real lighting at real camera distance).

Title-only screenshots are only useful when title/menu work is the change.

## Determinism contract

Starter games ship a working implementation in `Assets/Game/Core/ArenaGame.cs` (it implements `IGameTestHooks`), registered by `GameBootstrap`, with a seeded generator in `Assets/Game/Core/SeededRandom.cs`. Keep the hooks real as the game evolves: a capture of a named state fails when no hooks are registered, because silent no-op hooks capture a live animating scene and then every rerun differs. Other games implement the same interface from this skill's `assets/evidence/GameTestHooks.cs`:

```csharp
public sealed class MyGame : IGameTestHooks
{
    public void Seed(int seed) => m_Random.Reseed((uint)seed);

    public IEnumerator SetState(string name)
    {
        if (!k_States.Contains(name)) throw new ArgumentException("Unknown test state: " + name);
        yield return LoadAssetsFor(name);   // wait for anything the state needs
        EnterState(name);                   // build it fully before returning
    }

    public void SetPausedForScreenshot(bool paused) => m_Paused = paused;
    public void SetReducedMotion(bool enabled) => m_ReducedMotion = enabled;
    public void HideDebugUi(bool hidden) => m_DebugTools.SetHidden(hidden);
    public GameDiagnostics GetDiagnostics() => new GameDiagnostics { frame = m_Frame, state = m_State, score = m_Score };
}
```

The example's helpers are project-owned implementations, not placeholders to copy as no-ops. The acknowledgement and pause rules are in the director's `references/evidence-manifest.md`; baselines use the same contract.

A capture follows this order: hide debug UI, turn reduced motion on, seed, apply and await the state, let it settle for `--settle-frames`, pause, then save the frame. So for a stable picture the game must, while paused or in reduced motion: stop simulation and state transitions, hold particles and noise at a seeded time, disable camera shake, hitstop, and time-driven post, and keep rendering. Anything driven by `Time.time` or unscaled time that the hooks do not freeze will differ between runs.

## Baselines

```bash
python3 <unity-qa-release-skill-dir>/scripts/unity_project.py capture --project . --manifest artifacts/evidence.json --seed 42
python3 <unity-qa-release-skill-dir>/scripts/unity_project.py compare --project . --manifest artifacts/evidence.json --update
python3 <unity-qa-release-skill-dir>/scripts/unity_project.py compare --project . --manifest artifacts/evidence.json
```

`compare` reads the screenshots of the manifest's captures and compares each with `Tests/Baselines/<mode>-<state>.png` (`--baselines DIR` to keep them elsewhere). It needs no Editor run. `--update` saves the current captures as the baselines: look at each picture first, because an update accepts whatever is there. Commit the baselines.

A pixel counts as changed when any colour channel differs by more than `--channel-threshold` (default 12 of 255); the comparison fails when more than `--max-diff-ratio` of pixels changed (default 0.002). Keep the ratio low for stable UI and menu states, raise it slightly for scenes with antialiasing or post-processing variation, never so high that a real layout or asset failure slips through. A changed viewport size always fails.

Baselines belong to the machine class that made them: a different GPU, graphics API, or Unity version can shift antialiasing and tonemapping by more than the threshold. Regenerate them on the machine that runs the comparison, and say which machine made them.

For assertions a picture cannot make (an object is on screen, a panel is inside the safe area, a label is not truncated), write a PlayMode test against the scene: `Camera.WorldToViewportPoint` for visibility, `RectTransform.GetWorldCorners` against `Screen.safeArea` for layout, the text component's preferred size against its rect for fit.

## Asset visibility

For generated or imported assets, assert the asset is loaded or present in diagnostics, capture it in active gameplay rather than a showroom, and check scale, orientation, bounds, material readability, and collision proxy. Provider URLs and API keys stay out of baseline paths and the project.

## Motion Evidence

For substantial animated gameplay, rig, or clip changes, record a short unpaused sequence at the real gameplay camera:

```bash
python3 <unity-qa-release-skill-dir>/scripts/unity_project.py sequence --project . --state active-play \
  --out artifacts/pass-1/motion --frames 36 --every 2 --seed 42 --run-id pass-1
```

It applies the state, then lets the game run with a fixed timestep (`--frame-rate`, default 60 simulated frames per second) and saves every `--every`th frame: `frame-000.png` onward, one `contact-sheet.png` with all of them in reading order, and `sequence.json` with each frame's time and diagnostics. 36 frames at every 2nd frame covers 1.2 seconds; cover at least one complete relevant motion cycle, locomotion start/stop and clip crossfades, plus attack/impact/recovery when combat is present. A sequence starts from a state and plays without input: to record a move, add a state that begins it, or drive it from the game's own scripted input. Read the contact sheet first and open single frames where it shows a problem. The paused `capture` cannot stand in for this pass.

Inspect for frozen rigs, collapsing or stretching limbs, foot sliding relative to world displacement, root-motion double application, snapping transitions, looping attacks, and hit/contact events that disagree with the visible motion. Note clip names, durations, Animator state changes, and event times alongside observed defects. Test active movement and interruption through real input in a PlayMode test, not only a forced pose. Rigid-body-only games need checks of their actual physics/motion, not an invented skeleton audit.

For signature multi-phase VFX (`unity-aaa-vfx-builder`), also record an unpaused cast/trigger sequence and verify anticipation → impact → aftermath readability, selective bloom restraint (no full-screen blowout or HDR `NaN` blackouts), clean depth-softened floor/wall contacts, and that `SetReducedMotion(true)` suppresses impact frames.

Declare motion files with the current-run capture manifest described in the director's `references/evidence-manifest.md` (list the contact sheet under `artifacts`). File existence alone cannot establish good motion. Keep the detailed visual decision, states covered, commands, paths, thresholds, motion findings, and flake risks in the lead's consolidated evidence artifact.
