# Current-Run Evidence

The manifest declares what one verification pass must capture. It checks coverage and file existence, not artistic quality, gameplay correctness, or whether an acknowledged state was implemented faithfully. Inspect the pictures, exercise real input, and check motion when animation matters.

## Declare the Capture Set

Choose states and viewports from the change before capturing. A full desktop/mobile game needs active play in both plus relevant failure, late-game, or stress states. A narrow desktop HUD fix can use only the affected desktop state. Do not drop a required entry because its capture failed. Use a fresh run ID and output directory when code or assets change; never relabel old reports as new evidence.

Write `artifacts/evidence.json` in the game project:

```json
{
  "version": 1,
  "runId": "pass-1",
  "captures": [
    {
      "mode": "desktop",
      "state": "active-play",
      "report": "artifacts/pass-1/desktop-active-play.json"
    },
    {
      "mode": "mobile",
      "state": "active-play",
      "report": "artifacts/pass-1/mobile-active-play.json"
    }
  ],
  "artifacts": ["Assets/Art/Models/hero.glb", "artifacts/pass-1/motion/contact-sheet.png"]
}
```

`captures` must be nonempty, with distinct viewport/state pairs and report paths. `mode` is `desktop` or `mobile`. `state` is an exact hook state or explicitly `null` for an uncontrolled current-view capture; null does not prove active play or a boss encounter. Run IDs and state names use letters, digits, dots, underscores, and hyphens. `artifacts` is optional: declare only files this change actually requires. All relative paths resolve from the game project, not the manifest directory. Absolute paths and spaces are supported; project-relative paths are more portable.

## Capture and Check

From the project, with the project closed in the Editor:

```bash
python3 Tools/unity_project.py capture --project . --manifest artifacts/evidence.json --seed 42
python3 <director-skill-dir>/scripts/check_evidence.py . --manifest artifacts/evidence.json
```

Games that did not start from the starter use `<unity-qa-release-skill-dir>/scripts/unity_project.py` and need that skill's `assets/evidence/` folder copied to `Assets/GameSkills/Evidence/`. With the project open in an Editor, use `capture --prepare`, run the PlayMode test `GameSkills.Evidence.Tests.EvidenceCaptureRunner` in that Editor, then `capture --collect`.

The capture writes each report to its declared path, with the screenshot beside it (same name, `.png`), and prints one summary line per capture. The desktop viewport is 1280×720 and the mobile viewport 780×1688 (a portrait phone); `--desktop-size` and `--mobile-size` change them, and a landscape phone game uses `--mobile-size 1688x780`. It loads the first scene in Build Settings unless `--scene` names another.

## Test hooks

The game implements `GameSkills.Evidence.IGameTestHooks` and registers it once at startup with `GameTestHooks.Register(hooks)`:

| Member | Contract |
| --- | --- |
| `void Seed(int seed)` | Reseeds every source of gameplay randomness. Applied before the state when `--seed` is given. |
| `IEnumerator SetState(string name)` | Builds the named state completely before it finishes: loads what it needs, places entities, sets score and phase. Throws for a name it does not know. |
| `void SetPausedForScreenshot(bool paused)` | Stops simulation and state transitions at once while rendering continues. |
| `void SetReducedMotion(bool enabled)` | Suppresses camera shake, hitstop, impact frames, and other time-driven flourishes. |
| `void HideDebugUi(bool hidden)` | Hides debug overlays and tuning windows. |
| `GameDiagnostics GetDiagnostics()` | Frame, elapsed time, state name, score and target, complete flag, player position and speed, plus named values the game adds with `Set(name, value)`. |

A named capture calls `SetState(name)` and waits for it. A missing registration, an unknown state, or an exception fails that capture; there is no acknowledgement to fake, so implement real project states. The capture then waits the settle frames, pauses, and saves the frame. Its report records `state`, `requestedState`, `appliedState`, and `runId` alongside diagnostics, pixel metrics, render counters with budget rows, GPU and Unity details, the screenshot path, and every error or exception logged while it ran (`consoleErrors`, `pageErrors`).

The checker reads only declared reports and verifies run ID, viewport, state fields, a successful nonblank capture, absence of recorded errors, and nontrivial artifact files. Historical reports elsewhere are ignored. Motion sequences belong in `artifacts`, but their animation quality still needs visual inspection. Tests, input, audio, collision, and performance require their own observations; this file checker cannot prove those ran.

## Reports and Legacy Use

Put detailed findings in `artifacts/final-evidence.md` and keep the user-facing close-out concise. Markdown artifact links may be absolute or project-relative; use angle brackets for paths with spaces or parentheses, such as `[motion](<artifacts/pass-1/hero motion/contact-sheet.png>)`.

Without `--manifest`, `check_evidence.py --report <report.md>` only checks that cited files exist and cannot prove freshness or capture coverage; add `--manifest` to scope it to the declared set. A report that says a player build was made is also checked against `artifacts/build-report.json`, which `unity_project.py build` writes, and the build output that file names.
