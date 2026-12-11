# Bot Playtest

Automated playtests drive the game through scripted input and measure whether it actually plays: objective progression, player responsiveness, softlock windows, and an error-free run. A game that renders beautifully but cannot be progressed by a scripted sweep is not release-ready. Use this for release-ready gameplay claims and difficulty/fairness verification; a capture proves the game renders, the bot proves it plays.

## Prerequisites

- The game implements `IGameTestHooks` and registers it (`GameTestHooks.Register`): at least `Seed(int)`, `SetState(string)`, and `GetDiagnostics()` reporting frame, score or objective, complete/fail state, and player position. Starter games ship all of it; the contract is in the director's `references/evidence-manifest.md`.
- All gameplay randomness goes through the seeded generator (`Game.Core.SeededRandom` in starter games), otherwise bot numbers are noise.
- Input reaches gameplay through an interface the test can replace (`IGameInput` in starter games), or through Input System test devices.

## Setup

Starter games carry a working bot as `Assets/Game/Tests/GameSmokeTests.cs` (`BotCollectsEveryPickup`). It replaces the game's input with a scripted one that steers toward the nearest pickup, fixes the timestep with `Time.captureFramerate = 60` so a run is the same on a fast and a slow machine, and asserts the run completes inside a frame budget. Copy the pattern and adapt the script:

```bash
python3 <unity-qa-release-skill-dir>/scripts/unity_project.py test --project . --platform playmode --filter Bot
```

An endless runner bot holds forward and switches lanes on a cadence; an arena game sweeps the play space; a tower defense bot places on a build pad and starts waves. Game-specific states (a `boss` state, a late wave) can set up later situations through `SetState`, but exercise the actual controls separately so hooks cannot hide broken input.

Two ways to feed input, and what each proves:

| Route | Proves | Misses |
| --- | --- | --- |
| Replace `IGameInput` with a scripted implementation | game logic, progression, softlocks, fairness | the bindings from devices to intents |
| Input System test fixture (`InputTestFixture`: add a virtual `Keyboard`, `Gamepad`, or `Touchscreen`, then `Press`, `Set`, `BeginTouch`) | the bindings and on-screen controls too | nothing a device would add except feel |

Use the first for the bot, and add one binding test per control scheme with the second. The fixture lives in the Input System's test assembly: the test assembly references `Unity.InputSystem.TestFramework`, and the package is listed under `testables` in `Packages/manifest.json`.

## Metrics And What They Mean

Assert on these, and log them so the run's numbers reach the report:

- Frames advanced: the loop survived the whole run; a stall is a crash or a frozen loop.
- Distance travelled: input responsiveness; near zero under held input means a broken input path.
- Score gained and the frame of the first score: objective progression and how quickly a naive player finds it. If a scripted sweep never scores, the objective is unreachable, unreadable, or broken.
- Softlock windows: sampling windows where frames advanced but held input produced neither motion nor progress. Repeated windows indicate stuck-on-geometry, dead input states, or unrecovered fail states.
- Time to first fail (games with fail states): add a scripted "reckless" run that seeks hazards, and assert the fail state triggers and the retry path restores play. A game that cannot be failed has no pressure, and a fail state that cannot be retried is a release blocker.
- Errors: the Unity Test Framework fails a test when an error or exception is logged. Leave that on; do not blanket-ignore logs to get a green run.

## Batch-Mode Caveats

- A fixed `Time.captureFramerate` makes simulated time independent of wall time. Frame counts from such a run say nothing about frame rate.
- Batch-mode tests in the Editor measure Editor performance on this machine. Frame time, memory, and load time claims need a development build on the target device with the Profiler (`unity-debug-profiler`).
- Tests that render need a graphics device: run them with `--graphics`. Without it the Editor starts with no renderer and cameras draw nothing.
- PlayMode tests share one Editor process. Reset static state, `Time.timeScale`, and `Time.captureFramerate` in teardown so one test cannot change the next.

## Difficulty And Fairness Signals

For games with fail states, run the bot at two skill levels (for example a reaction delay of 0 and 18 frames between decisions) and compare survival time and score. If the delayed bot survives as long as the fast one, difficulty pressure is decorative; if even the fast script cannot survive the first threat, the opening is unfair. Report both runs when difficulty tuning is in scope.

## Reporting

Include in the QA evidence: the test results file (`artifacts/unity/test-results-PlayMode.xml`), the logged numbers (frames, score progression, distance, softlock windows), the seed used, and pass/fail per assertion. Report the bot playtest decision like the baseline decision: added / extended / skipped with reason.
