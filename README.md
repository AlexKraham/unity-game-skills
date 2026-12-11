# Unity Game Skills

Self-contained Codex, Claude Code, and Antigravity skills for building playable, polished Unity games. Install the skills, then ask your agent to use `unity-game-director`; the director routes gameplay, graphics, AAA VFX, UI, asset generation, audio, debugging, and release verification without requiring users to choose every specialist skill manually.

The package includes the runtime materials agents need: `SKILL.md` files, references, helper scripts, a drop-in C# and HLSL VFX kit, and a complete Unity 6 URP starter project bundled inside the relevant skill folders. Starter games ship with deterministic test hooks, a seeded random generator, PlayMode tests with a bot that plays the loop, and a command-line tool that compiles, tests, captures screenshots with measured metrics, and builds players in a batch-mode Editor, so agents can verify their own work end to end.

One shared pack of ten skills serves Codex, Claude Code, and Antigravity. The director preserves your scope and art direction, uses specialist guidance automatically, delegates independent work when the runner supports it, and scales verification to the change. Full games get a complete production pass; a small HUD fix stays a small HUD fix. No particular model or paid API key is required.

This is a Unity port of [majidmanzarpour/threejs-game-skills](https://github.com/majidmanzarpour/threejs-game-skills) by [Majid Manzarpour](https://x.com/majidmanzarpour) (MIT). The workflow, design guidance, scorecard, and asset pipelines come from that pack; the starter project, VFX kit, capture tooling, and engine guidance were rewritten for Unity.

## Requirements

- **Unity 6.** The starter project is pinned to Unity 6000.5.4f1 (URP 17.5, Input System 1.19, Unity Test Framework 1.7). Install that Editor through Unity Hub, or pass another Unity 6 Editor to the project tool with `--unity PATH` or `UNITY_EDITOR`; a newer Editor upgrades the project when it first opens it.
- **Python 3.9 or newer** for the helper scripts. They use the standard library only.
- Build support modules (Android, iOS, WebGL, Windows, Linux) for the platforms you want players built for.

Without a Unity Editor an agent can still write design and code, but nothing can be compiled, played, or captured.

## Install

Install all skills for Codex:

```bash
npx skills add AlexKraham/unity-game-skills --skill '*' -a codex -g -y
```

Install all skills for Claude Code:

```bash
npx skills add AlexKraham/unity-game-skills --skill '*' -a claude-code -g -y
```

Install all skills for Antigravity:

```bash
npx skills add AlexKraham/unity-game-skills --skill '*' -a antigravity -g -y
```

If your installed `skills` CLI does not support one of these targets, install from a cloned checkout instead: `./install.sh --codex` for Codex, `./install.sh --claude` for Claude Code, `./install.sh --antigravity` for Antigravity, or `./install.sh --all` for Codex and Claude.

For local development from a cloned checkout:

```bash
./install.sh --codex
./install.sh --claude
./install.sh --antigravity
./install.sh --all
```

The local installer copies `skills/` into the selected agent skills directory. It skips same-named skills unless you pass `--force`, and it never removes unrelated user skills unless `--prune-managed` is explicitly requested.

```bash
./install.sh --codex --force
```

## Use The Skills

After installing, open Codex, Claude Code, or Antigravity in an empty project folder, or in an existing Unity project you want to improve. Then prompt the agent with the outcome you want and name the director skill:

```text
Use unity-game-director to build a premium futuristic tower defense game from scratch.
Automatically use the relevant gameplay, graphics, VFX, UI, asset generation, audio, debug,
and QA skills. Build a playable loop first, then iterate until it passes compile, tests,
desktop and mobile captures, UI, performance, and release checks.
```

All runners share the same `SKILL.md` files and auto-discover the skills once installed; the prompt above works in any of them:

- **Claude Code** reads skills from `~/.claude/skills` and routes from each `SKILL.md` description. Invoke the director with `/unity-game-director`, or just name it in a prompt — it loads the sibling skills itself.
- **Codex** discovers global skills in `~/.agents/skills` through the public install above. Each skill's `agents/openai.yaml` supplies its display name and a short `$skill-name` kickoff prompt. Use `$unity-game-director` or name it naturally. The checkout's local `--codex` installer also supports the legacy `~/.codex/skills` location; avoid installing duplicate copies in both roots.
- **Antigravity** discovers global skills in `~/.gemini/config/skills` (via the public install above or `./install.sh --antigravity`) and workspace skills in `.agents/skills`. Name `unity-game-director` in your prompt — it activates via progressive disclosure and loads sibling skills automatically.

The agent should:

- Load `unity-game-director` first for broad game work.
- Load sibling skills phase-by-phase for gameplay systems, AAA graphics, AAA VFX, UI, debug/profile, QA/release, 3D generation, image generation, and audio generation when the request calls for them.
- Create the bundled Unity starter project when starting from an empty folder.
- Create or update the game code in your project.
- Establish art direction, gameplay camera scale, and a representative playable scene before expanding levels or asset families.
- For substantial builds, preserve constraints, completed work, pending asset jobs, and next actions in a compact project note so corrections do not restart completed generation.
- Run checks appropriate to the change: full games include a clean compile, PlayMode tests with real input, player builds, screenshots with pixel metrics on supported viewports, and motion evidence when animated models matter.
- Put detailed evidence and the premium visual scorecard in a project artifact; keep the final answer focused on what works and remaining risks.

Users generally should not need to run the starter or QA helper scripts directly. Those scripts are packaged so the skills can use them as part of the workflow.

Unity cannot open one project twice. The command-line tool needs the project closed in the Editor; when you have it open, the agent works through that Editor (its console, its Test Runner, or an editor bridge if your host provides one) and uses the tool's prepare/collect pair for captures.

Background tools, subagents, native async execution, user-steering delivery, and reasoning settings depend on the host. Installing these skills does not enable an API feature or change your model settings. When delegation is unavailable, the agent works directly.

## Optional API Keys

The core skills work without paid API keys. When keys are genuinely missing or credits are exhausted, the director continues with procedural/local assets and reports the affected limitation. Temporary failures trigger bounded recovery of the existing job, not an immediate downgrade or duplicate paid submission. Explicitly procedural or no-external-service requests remain procedural. Add keys only when you want the agent to generate external models, images, or audio.

Never commit API keys or put them in game code, scenes, or anything that ships in a build. These skills use provider APIs from local agent tooling, then save generated assets into your game project.

| Provider | Skill | Environment variable | Use cases | Key setup |
| --- | --- | --- | --- | --- |
| Tripo API | `unity-3d-generator` | `TRIPO_API_KEY` | Tripo v3 text/image/multiview to 3D (`H3.5` / `v3.5`, `P2`, `v3.1`), game-ready GLB/FBX hero models, vehicles, props, buildings, weapons, retexturing (`v3.5`), rigging (`v3.0`/`v2.5`), animation retargeting, decimation, mesh conversion. | [Tripo quick start](https://platform.tripo3d.ai/docs/quick-start) and [Tripo API overview](https://www.tripo3d.ai/api). |
| Gemini image API | `unity-image-generator` | `GEMINI_API_KEY` | Concept art, image-to-3D source images, texture references, decals, skies, backgrounds, icons, logos, GUI art, title/menu art. | [Gemini API key docs](https://ai.google.dev/gemini-api/docs/api-key) and [Google AI Studio keys](https://aistudio.google.com/app/apikey). |
| ElevenLabs API | `unity-audio-generator` | `ELEVENLABS_API_KEY` | SFX, music tracks and loops, ambience loops, UI sounds, announcer lines, dialogue TTS, voice conversion, audio cleanup, game audio manifests. | [ElevenLabs quickstart](https://elevenlabs.io/docs/eleven-api/quickstart) and [API authentication](https://elevenlabs.io/docs/api-reference/authentication). |
| fal.ai | all three generators (`fal_asset.py`) | `FAL_KEY` | Alternate route for images, background removal, image/text-to-3D meshes (GLB), SFX, music, and speech; `run --model` reaches any other model fal hosts. | [fal authentication](https://fal.ai/docs/model-apis/authentication). |
| Higgsfield developer API | `unity-image-generator` (`higgsfield_image.py`) | `HF_KEY` as `key_id:key_secret`, or `HF_API_KEY` + `HF_API_SECRET` | Image generation. Higgsfield's 3D and audio models are not in its developer API; use the Higgsfield connector for those. | [Higgsfield console](https://console.higgsfield.ai). |

Set keys in your shell profile, then restart your terminal.

macOS/Linux with `zsh` or `bash`:

```bash
export TRIPO_API_KEY="..."
export GEMINI_API_KEY="..."
export ELEVENLABS_API_KEY="..."
export FAL_KEY="..."
export HF_KEY="key_id:key_secret"
```

For `zsh`, put those lines in `~/.zshrc` or `~/.zprofile`. For `bash`, put them in `~/.bashrc` or `~/.bash_profile`.

Windows PowerShell, current terminal session only:

```powershell
$env:TRIPO_API_KEY = "..."
$env:GEMINI_API_KEY = "..."
$env:ELEVENLABS_API_KEY = "..."
```

Windows PowerShell, persistent for your user account:

```powershell
[Environment]::SetEnvironmentVariable("TRIPO_API_KEY", "...", "User")
[Environment]::SetEnvironmentVariable("GEMINI_API_KEY", "...", "User")
[Environment]::SetEnvironmentVariable("ELEVENLABS_API_KEY", "...", "User")
```

After setting persistent Windows variables, restart your terminal, Codex, Claude Code, or Antigravity so the agent process can see the new environment.

The director skill includes a credential probe that sources common shell profiles before deciding a key is missing. Run it from wherever you installed the skills:

```bash
# Claude Code
bash ~/.claude/skills/unity-game-director/scripts/probe_asset_credentials.sh
# Codex
bash ~/.agents/skills/unity-game-director/scripts/probe_asset_credentials.sh
# Antigravity
bash ~/.gemini/config/skills/unity-game-director/scripts/probe_asset_credentials.sh
```

It prints `TRIPO_API_KEY=SET|MISSING` (and the same for Gemini, ElevenLabs, fal.ai, and Higgsfield) without ever printing key values. Host generation tools, such as a Unity editor bridge or the Higgsfield connector, need no shell key; `skills/unity-game-director/references/asset-providers.md` gives the routing order across all of them.

Provider notes:

- Tripo is optional but useful for high-value 3D surfaces that procedural code alone rarely makes premium: hero vehicles, bosses, weapons, buildings, creatures, props, and textured GLB/FBX assets.
- Gemini image generation is optional but useful before Tripo image-to-3D and for high-quality texture, sky, icon, logo, decal, and GUI sources.
- ElevenLabs is optional but useful for making games feel finished through interaction SFX, music, ambience, UI feedback, voice, and cleanup.
- Google also supports `GOOGLE_API_KEY`, but these skills standardize on `GEMINI_API_KEY` for clarity.
- Use provider-side key restrictions and quotas where available. ElevenLabs documents endpoint scopes, credit quotas, and secret-key handling; Google recommends environment variables and is migrating Gemini users toward auth keys.

## Best Entry Points

- Use `unity-game-director` for complete games, major upgrades, premium polish, release-ready work, or anything broad.
- Use `unity-gameplay-systems` for mechanics, architecture, input, camera, physics, scoring, objectives, and game feel.
- Use `unity-aaa-graphics-builder` when screenshots look basic or the game needs stronger models, materials, lighting, world detail, surface shaders, or render polish.
- Use `unity-aaa-vfx-builder` for AAA combat, ability, spell, weapon, explosion, shield, trail, boost, or environmental VFX, depth-softened particles, custom VFX shaders, and optical impact post-passes.
- Use `unity-game-ui-designer` for HUDs, menus, overlays, responsive layout, safe areas, icons, touch controls, and text fit.
- Use `unity-debug-profiler` for compile errors, black or magenta screens, runtime exceptions, loading issues, input and mobile bugs, performance, draw calls, triangles, textures, and memory.
- Use `unity-qa-release` for batch-mode compile and tests, captures with pixel metrics and render counters, visual baselines, motion sequences, bot playtests, player builds, and release risk reports.
- Use `unity-3d-generator` for text/image-to-3D models, texture, rigging, animation, conversion, and GLB/FBX game assets imported into Unity.
- Use `unity-image-generator` for Gemini-generated concepts, image-to-3D inputs, textures, decals, skies, backgrounds, icons, logos, GUI art, and title/menu art.
- Use `unity-audio-generator` for ElevenLabs SFX, music, ambience, UI sounds, voice/TTS, voice conversion, cleanup, and Unity audio integration.

For most user-facing game requests, start with `unity-game-director` and let it pull in the specialists.

## What Good Usage Looks Like

For a new game:

```text
Use unity-game-director to create a AAA-inspired hover racing game from scratch.
Make it playable, add premium track visuals, vehicle feel, HUD, SFX hooks, desktop and
mobile controls, and run the full verification pass before reporting done.
```

For visual upgrades:

```text
Use unity-game-director to upgrade this Unity game from prototype visuals to
premium quality. Use the AAA graphics, AAA VFX, UI, image, 3D, audio, debug,
and QA skills as needed. Include the visual scorecard and evidence from active-play
screenshots.
```

For AAA combat or ability VFX:

```text
Use unity-aaa-vfx-builder to upgrade this game's spells, weapons, and impact effects
with distinct 3D silhouettes, anticipation -> impact -> aftermath choreography,
depth-softened particles, selective HDR bloom, and motion verification.
```

For an existing broken game:

```text
Use unity-game-director to debug and finish this Unity game. First get it compiling and running,
then improve gameplay feel, UI, graphics, performance, and release verification until
the remaining risks are explicit.
```

For asset-heavy games:

```text
Use unity-game-director to build a premium space dogfight game. Use unity-image-generator
for concepts, skies, decals, icons, and GUI art; use unity-3d-generator for hero ships
and weapons when credentials are available; use unity-audio-generator for SFX and
ambience. If generation is blocked, report the credential probe output and fallback plan.
```

## Expected Evidence

For a complete game, the skills should gather evidence before claiming success. Narrow edits use the affected subset, not an unrelated full release audit:

- a clean compile and passing EditMode and PlayMode tests
- a capture of each declared viewport/state: a nonblank frame, no errors or exceptions logged while it ran, and measured metrics (colour entropy, edge density, luminance contrast, render counters against budget rows)
- supported-viewport checks (desktop and mobile by default)
- a player build for the target platform, with its build report
- interaction check for the main control path
- game design brief, core loop contract, and level/encounter plan for broad game creation
- performance snapshot when graphics, assets, shaders, or post-processing changed
- technical art budget target-vs-actuals when premium graphics changed
- UI text-fit, overlap, safe-area, and touch-target checks when UI changed
- visual scorecard with measured evidence for premium, AAA, showcase, or less-basic claims
- visual baseline decision (screenshot baselines added/extended/skipped) for release-ready visual QA
- bot playtest metrics for release-ready gameplay claims
- generated asset paths and task IDs, or the credential probe output, when external assets are in scope
- short unpaused frame sequences for animated models and signature multi-phase VFX: rig deformation, clip transitions, foot sliding, anticipation → impact → aftermath timing, and attack/contact sync
- a current-run manifest declaring required viewport/state captures and artifact paths, with acknowledged states and a matching run ID

Premium/AAA claims should not rely on a static scene, placeholder cubes, generic stat-card HUDs, or unverified screenshots. The game should have an active playable loop and a filled visual scorecard.

## Skill System

- `unity-game-director`: main entrypoint for complete game builds: scope and quality bar, phase-gated specialist routing, bounded delegation, continuity notes, asset recovery, current-run evidence.
- `unity-gameplay-systems`: playable loop, architecture, game design and level design, mechanics, entities, controls, camera, physics, and game feel (hitstop, screenshake, easing, impact feedback).
- `unity-aaa-graphics-builder`: visual scorecard with calibration anchors, technical art budgets, URP material and shader cookbook, asset architecture, models, materials, lighting, render polish.
- `unity-aaa-vfx-builder`: real-time AAA game VFX: 5-beat choreography, anti-circle 3D topology diversity, depth-softened particles and contact rims from URP's depth texture, procedural noise/flowmap textures, dynamic trails/lightning, bone-anchored cast/muzzle anticipation, and an optical impact renderer feature.
- `unity-game-ui-designer`: HUDs, menus, overlays, canvas scaling, icons, safe areas, touch controls, UI states (uGUI and UI Toolkit).
- `unity-debug-profiler`: compile, scene, runtime, and render bugs, mobile bugs, performance profiling, render counters.
- `unity-qa-release`: batch-mode compile, tests, captures with measured metrics, visual baselines, motion sequences, bot playtests, player builds, release risk report.
- `unity-3d-generator`: Tripo API text/image-to-3D, texture, auto-rig, animation, conversion, download, checkpoint/resume, staged inspection, and Unity import guidance.
- `unity-image-generator`: Gemini image generation for concepts, textures, decals, skies, icons, GUI art, and image-to-3D inputs.
- `unity-audio-generator`: ElevenLabs-backed SFX, music, ambience, UI sounds, voice/TTS, voice conversion, cleanup, and Unity audio integration.

## Packaged Resources

Installed skills are self-contained. They do not depend on root docs, root scaffolds, root prompts, or root checklists.

- `skills/`: the full public package. Each skill owns its required `SKILL.md`, `references/`, `scripts/`, and `assets/`.
- `skills/unity-gameplay-systems/assets/unity-urp-game/`: the packaged Unity 6 URP starter project, copied by `scripts/create_unity_game.py` when starting from an empty folder. One scene, a small playable arena game built from code, test hooks (`IGameTestHooks`), a seeded random generator, PlayMode tests including a bot playtest, and `Tools/unity_project.py`.
- `skills/unity-aaa-vfx-builder/assets/vfx-kit/`: drop-in C# and HLSL VFX kit (namespace `GameSkills.Vfx`): scrubbable timelines, procedural noise, flowmap, smoke, and glint textures, parametric VFX meshes, camera-facing lightning and trails, NaN-safe depth-softened URP shaders, and the `ImpactPostFeature` renderer feature.
- `skills/unity-qa-release/scripts/unity_project.py`: `compile`, `test`, `capture`, `sequence`, `compare`, and `build` in a batch-mode Editor, with verdicts from exit codes and result files. `capture --manifest` renders every declared viewport/state in one Editor run and prints one summary line per capture.
- `skills/unity-qa-release/assets/evidence/`: the capture, render counter, pixel metric, and build-report scripts for a game that did not start from the starter (copy to `Assets/GameSkills/Evidence/`).
- `skills/unity-aaa-graphics-builder/assets/scorecard-anchors/`: calibration reference screenshots for the visual scorecard (from the original pack; they show the quality levels, not Unity output).
- `skills/unity-game-director/scripts/check_evidence.py`: `--manifest` validates a declared capture set and run ID without scanning historical reports. The legacy `--report` interface checks cited artifact files, and a claimed player build against its build report, but cannot prove freshness or complete capture coverage. Neither replaces visual inspection or gameplay tests.
- `skills/unity-game-director/scripts/probe_asset_credentials.sh`: prints `KEY=SET|MISSING` for all five providers, sourcing the shell profile the agent process does not inherit.
- `scripts/`: local validation helpers for maintainers.
- `install.sh`: local installer for working on this checkout.

## Maintainer Checks

Validate this workflow repository:

```bash
npm run check:scripts
npm run validate:skills
npm run test:helpers
```

None of these needs Unity or any npm dependency; `npm` only names the commands in `package.json`. The helper tests drive `unity_project.py` against a stand-in Editor binary and mock every provider.

The starter's `Tools/unity_project.py` and `Assets/GameSkills/Evidence/` are the source of the copies in `unity-qa-release`. After changing either, run `npm run sync:unity`; a test fails when the copies differ.

Checks that need a real Editor are run by hand against a freshly created starter:

```bash
python3 skills/unity-gameplay-systems/scripts/create_unity_game.py ../my-unity-game
cd ../my-unity-game
python3 Tools/unity_project.py test --project .
python3 Tools/unity_project.py capture --project . --state active-play
python3 Tools/unity_project.py capture --project . --state touch-controls --mobile
python3 Tools/unity_project.py build --project . --target StandaloneOSX --output Builds/Game.app --development
```

## What Has Been Verified

On macOS (Apple Silicon, Metal) with Unity 6000.5.4f1:

- The starter project imports, compiles without errors or warnings, and passes its PlayMode tests in a batch-mode Editor.
- `capture`, `sequence`, and `compare` produce desktop and mobile screenshots, reports the evidence checker accepts, frame sequences with a contact sheet, and baseline comparisons.
- A macOS development player builds from the starter.
- The VFX kit compiles, and every kit mesh, shader, and the impact renderer feature renders in the Editor without shader errors.

Not verified: Windows and Linux Editors, the built player's behavior at runtime, Android, iOS, and WebGL builds, and the VFX kit's shaders inside a player build. C# samples in the feel, physics, and graphics references were compiled against Unity's assemblies (URP types against stand-ins), not run; shader samples in the references were checked against URP's source but not compiled.

The [manifest reference](skills/unity-game-director/references/evidence-manifest.md) documents capture paths and the state-hook contract. The [workflow evaluation scenarios](skills/unity-game-director/references/workflow-evaluations.md) compare observable behavior with fixed prompts, seeds, environments, and model settings. Helper tests use mocked provider responses without spending credits; passing them is not a claim of improved visual quality.

The shared orchestration policy incorporates [OpenAI's model guidance](https://developers.openai.com/api/docs/guides/latest-model?model=gpt-6-astra) on instruction conflicts, delegation, momentum, and proportionate checks. [Native async tools](https://developers.openai.com/api/docs/guides/async-tool-calling) and [steering](https://developers.openai.com/api/docs/guides/steering) remain hosting-application capabilities, not requirements of this pack.

## License

MIT. See [LICENSE](LICENSE).
