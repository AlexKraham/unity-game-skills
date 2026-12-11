---
name: unity-audio-generator
description: "Generate, convert, clean, and integrate audio for Unity games with ElevenLabs, fal.ai, or host generation tools: sound effects, looping ambience, music tracks and loops (menu, gameplay, boss, victory/defeat stingers), UI sounds, impact/weapon/vehicle audio, creature and boss stingers, announcer and dialogue TTS, voice conversion from a scratch performance, voice cleanup, audio manifests, and Unity AudioSource, AudioMixer, and import-setting integration."
---

# Unity Audio Generator

Game-ready audio for Unity projects: SFX, music, voice work, cleanup, and runtime integration. Primary provider: ElevenLabs. fal.ai and host generation tools cover SFX, music, and speech when it is unavailable.

Resolve `<this-skill-dir>` from the actual loaded skill file. Resolve sibling skills beside it first, then use the runner's discovered paths. Do not mix installed versions or assume a particular home directory.

## Reference

`references/audio-workflows.md` — the audio matrix, prompt patterns, generation, music, and voice strategy, Unity import settings and audio manager shape, and runtime failure modes. Read it before planning a game's audio, generating a batch, wiring runtime playback, or converting voices.

## When to use

SFX (jumps, hits, weapons, explosions, pickups, collisions, UI clicks) · music (menu and gameplay loops, boss themes, intensity layers, win/lose stingers) · ambience (wind, rain, city bed, engine hum, room tone, arena beds) · voice (announcer barks, boss lines, tutorial prompts, menu narration) · voice conversion from a scratch performance when timing and acting matter · cleanup and isolation before conversion or final use · Unity integration with import settings, looping, manifests, mixer groups, and pause/resume.

Audio is not cosmetic for a premium game. Build an audio matrix from the events the game actually has; do not add dialogue, weapons, music, or ambience layers just to fill categories. Respect explicit silent, procedural-audio, accessibility, and external-service constraints. A narrow sound fix does not need a new soundtrack.

## Providers

| Provider | Script | Key | Covers |
| --- | --- | --- | --- |
| ElevenLabs (default) | `scripts/unity_audio_asset.py` | `ELEVENLABS_API_KEY` | SFX, loops, music with composition plans, TTS, voice conversion, isolation |
| fal.ai | `scripts/fal_asset.py sfx`, `music`, `tts` | `FAL_KEY` | SFX (the ElevenLabs model, hosted by fal), music, speech; any other hosted audio model through `run --model` |
| Host tools | Unity editor bridge `generate_audio`; Higgsfield connector `generate_audio` | held by the host | SFX and music; the editor bridge imports the clip into `Assets/` for you |

`unity-game-director/references/asset-providers.md` has the routing order. Voice conversion and isolation exist only on ElevenLabs. Higgsfield's developer API has no audio endpoint, so it is reachable only through its connector.

## API keys

`unity_audio_asset.py` reads `--api-key` or `ELEVENLABS_API_KEY`; `fal_asset.py` reads `FAL_KEY`. Keys never go in skill files, game code, Unity assets, or reports.

```bash
python3 <this-skill-dir>/scripts/unity_audio_asset.py probe   # ELEVENLABS_API_KEY=SET|MISSING
```

Keys defined only in a shell profile can be absent from the process env; `unity-game-director/scripts/probe_asset_credentials.sh` sources the profile and probes every provider at once. `fal_asset.py probe` prints `FAL_KEY=SET|MISSING`.

Add `--validate` to call `GET /user` and confirm the key actually works (prints `VALID_USER=...`) when a key is present but generation fails. A valid key can still be blocked by credit or plan limits, which surface as an `HTTP 4xx` from a real generation attempt — report that as a plan blocker rather than a missing key.

## ElevenLabs commands

Run from the Unity project root:

```bash
python3 <this-skill-dir>/scripts/unity_audio_asset.py sfx \
  --prompt "tight futuristic boost pickup, bright transient, short sparkling tail, arcade racing game" \
  --duration 1.2 --prompt-influence 0.65 --out Assets/Audio/SFX/boost-pickup.mp3

python3 <this-skill-dir>/scripts/unity_audio_asset.py sfx \
  --prompt "seamless cyber resort ambience, distant surf, soft neon transformer hum, gentle crowd bed" \
  --duration 12 --loop --prompt-influence 0.45 --out Assets/Audio/Ambience/cyber-resort-loop.mp3

python3 <this-skill-dir>/scripts/unity_audio_asset.py music \
  --prompt "driving synthwave race loop, 128 BPM, punchy analog bass, bright arpeggios, steady energy with no intro or fade-out, designed to loop" \
  --duration 60 --instrumental --out Assets/Audio/Music/race-loop.mp3

python3 <this-skill-dir>/scripts/unity_audio_asset.py tts \
  --text "Perfect shot." --voice-id JBFqnCBsd6RMkjVDRZzb --out Assets/Audio/Voice/perfect-shot.mp3

python3 <this-skill-dir>/scripts/unity_audio_asset.py isolate \
  --input artifacts/audio-source/noisy-boss-line.wav --out Assets/Audio/Voice/boss-line-clean.mp3

python3 <this-skill-dir>/scripts/unity_audio_asset.py voice-change \
  --input artifacts/audio-source/scratch-boss-line.wav --voice-id JBFqnCBsd6RMkjVDRZzb \
  --remove-background-noise --out Assets/Audio/Voice/boss-line-final.mp3
```

## fal.ai commands

```bash
python3 <this-skill-dir>/scripts/fal_asset.py sfx \
  --prompt "tight futuristic boost pickup, bright transient, short sparkling tail" \
  --duration 1.2 --prompt-influence 0.65 --out Assets/Audio/SFX/boost-pickup.mp3

python3 <this-skill-dir>/scripts/fal_asset.py music \
  --prompt "driving synthwave race loop, 128 BPM, punchy analog bass, steady energy, no intro or fade-out" \
  --checkpoint artifacts/race-loop-job.json --out Assets/Audio/Music/race-loop.wav

python3 <this-skill-dir>/scripts/fal_asset.py tts \
  --text "Perfect shot." --out Assets/Audio/Voice/perfect-shot.mp3
```

fal's SFX model takes 0.5 to 22 seconds, so longer ambience beds need ElevenLabs or a stitched loop. Its default music model has no duration input and returns WAV; the helper saves the format the model returned and says so when that differs from `--out`. Defaults and overrides are in `fal_asset.py --help`; `run --model ... --input key=value` reaches any other audio model fal hosts.

## Defaults

- **SFX (`eleven_text_to_sound_v3`):** `mp3_44100_128`, `0.1–30s` (typically `0.5–2.5s`), prompt influence `0.55–0.8`. (`eleven_text_to_sound_v2` retires March 1, 2027.)
- **UI:** `0.15–0.8s`, high prompt influence, transients kept clear.
- **Ambience:** `8–30s` with `--loop`, prompt influence `0.3–0.55`.
- **Music (`music_v2_5`):** explicit `music_v2_5` default (or `music_v2`; `music_v1` retires January 31, 2027). Supports `--prompt` (`--duration 3–600s`, `--instrumental`) or `--plan FILE` with chunk/section `composition_plan` JSON (`--seed` applies to plan mode). Higher-tier plans can request `--output-format mp3_48000_192`. See `references/audio-workflows.md` → Music Strategy for chunk-based seamless loops.
- **Voice (`eleven_v4`):** expressive flagship across 90+ languages with inline audio tags (`[whispers]`, `[laughs]`, `[shouts]`) — do not pass `--style` with `eleven_v4`/`eleven_v4_turbo` (use inline tags, or `--model-id eleven_multilingual_v2` if you need the legacy style slider). Use `voice-change` (`eleven_multilingual_sts_v2`; omit deprecated `--optimize-streaming-latency`) when scratch acting timing matters, and `isolate` noisy speech first. Run `models` (`GET /v1/models`) to inspect plan-available IDs.
- **Runtime:** generate into the Unity project, set import settings per category, and play through `AudioSource`s routed to `AudioMixer` groups (`references/audio-workflows.md`). For multi-phase spells/abilities authored with `unity-aaa-vfx-builder`, align discrete SFX cues (anticipation, release, impact, tail) to the effect's timeline beats rather than fixed delays. Follow the project's asset/version-control policy; do not commit or publish unless asked. No API keys in game code.

## Recovery and Coordination

For coordinated games use `unity-game-director/references/asset-recovery.md`. Preserve outputs and the audio trigger mapping before retrying work. Distinguish missing credentials, permissions, exhausted credits, invalid input, and transient service failures. Reconcile an uncertain paid request before resubmitting; the ElevenLabs commands are one-shot and do not resume; `fal_asset.py` resumes a checkpointed request with `resume`. Keep independent gameplay work moving and provide a local/synthesized fallback with honest limitations when genuinely blocked.

Listen to a representative effect or line before generating a batch. Test it through its real game event, then give the lead paths and local playback findings for one consolidated QA pass.

## Report

Provider and model per file, generated and processed file paths, the prompts, composition plans, text, source files, voice IDs, durations, loop flags and formats behind them, import settings, the runtime trigger mapping and mixer groups, and any remaining gaps or plan limits.
