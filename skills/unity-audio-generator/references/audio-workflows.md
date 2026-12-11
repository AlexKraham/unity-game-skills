# Unity Audio Workflows

Use this reference before generating or integrating audio for a game.

## Audio Planning

Create an audio matrix before generating files:

| Category | Required events | Asset count | Loop? | Runtime group |
| --- | --- | ---: | --- | --- |
| UI | hover, confirm, cancel, pause, fail | 3-8 | no | ui |
| Movement | jump, dash, boost, landing, drift | 3-10 | sometimes | sfx |
| Interaction | pickup, hit, shield, score, checkpoint | 4-12 | no | sfx |
| Threat | enemy attack, warning, impact, boss cue | 4-12 | no | sfx |
| Ambience | room tone, wind, engines, crowd, weather | 1-4 | yes | ambience |
| Music | menu, gameplay, boss, win/lose stingers | 1-5 | tracks yes, stingers no | music |
| Voice | announcer, boss, tutorial, combat barks | optional | no | voice |

For a first premium pass, fill the rows the game's events actually produce — typically an ambience loop, the core UI actions, and each primary gameplay event.

Music and voice are optional; add a gameplay loop when the genre and pacing benefit from a score, and voice when the design benefits from dialogue or callouts. An explicit no-music or silent brief wins.

## Prompting

Good prompts specify source, transient, tail, mix density, genre, and gameplay use:

```text
short [event] sound for [game genre], [material/source], clear transient, [tail length], no music, no voice, readable under gameplay mix
```

Examples:

- `short shield absorb impact for sci-fi boss fight, glassy plasma hit, bright transient, low sub thump, 0.8s tail, no music, no voice`
- `looping abandoned cathedral ambience for dark fantasy arena, distant wind through stone arches, subtle torch crackle, no melody, seamless loop`
- `tiny premium menu confirm click, soft mechanical latch, warm sparkle tail, no harsh beep`

Avoid prompts that are only mood words (`epic`, `AAA`, `cool`). Name the gameplay event.

## Generation Strategy

- Generate short SFX individually instead of one long mixed file.
- Make loops deliberately with `--loop`; test them looping in the game.
- Avoid music inside SFX prompts unless the user asked for music.
- Keep UI sounds quieter and shorter than gameplay SFX.
- Generate variants for high-frequency events to avoid repetition.
- Normalize in the game through volume groups, not by editing every file manually during early iteration.

## Music Strategy

Default to **`music_v2_5`** (or `music_v2`; **`music_v1` retires January 31, 2027** and is still the server fallback if `model_id` is omitted, so always pass it explicitly). On eligible subscription tiers, `--output-format mp3_48000_192` upgrades music fidelity over `mp3_44100_128`.

Music prompts name genre, tempo (BPM), key instrumentation, energy curve, and the game moment: `tense orchestral boss theme, 140 BPM, low brass ostinato, taiko hits, relentless energy, no intro, loopable, instrumental`. Use `--instrumental` unless the user wants vocals, since vocals compete with SFX and dialogue.

- Gameplay and menu loops: 30–90s. In prompt mode, ask for constant energy with no intro, outro, or fade so the ends meet.
- Stingers (victory, defeat, level-up, boss reveal): 3–8s, not looped.
- Sectioned tracks & seamless loops (`--plan`): `music_v2` and `music_v2_5` support chunk-based `composition_plan` JSONs (up to 30 ordered chunks/sections with `duration_ms`, `positive_styles`, `negative_styles`, and optional audio-reference + "glue" chunks to bridge loop seams cleanly; section durations are strictly enforced by default). Plans also accept `--seed` for reproducible regeneration.
- Intensity layers (explore → combat): generate matching variants from the same prompt with one changed energy term, then crossfade them from game state.
- Keep the music group below SFX in the mix; duck it under dialogue, and during hitstop or big impacts.

Listen to the loop seam in game before generating variants. If it clicks or jumps, trim the file to a beat boundary, or crossfade two `AudioSource`s scheduled with `PlayScheduled`, rather than regenerating blindly. MP3 adds silence at the ends, so a seamless loop should be imported from WAV or OGG.

## Voice Strategy

Use TTS (`eleven_v4` default, or `eleven_v4_turbo` / `eleven_v3` / `eleven_flash_v2_5` / `eleven_multilingual_v2`) when the line can be generated from text and exact acting is less important. With `eleven_v4` and `eleven_v3`, direct performance inline with audio tags (`[whispers]`, `[laughs]`, `[shouts]`, `[sighs]`) rather than using `--style` (the `style` slider is unsupported on `eleven_v4*`). Run `unity_audio_asset.py models` (`GET /v1/models`) to verify available model IDs on your plan.

Use voice-change (`eleven_multilingual_sts_v2`, omitting deprecated `--optimize-streaming-latency`) when:

- The user or agent can record a scratch performance.
- Timing, breaths, laughter, anger, fear, or delivery need to be preserved.
- A boss, announcer, narrator, or character line needs stronger acting than text prompt alone.

Clean noisy scratch recordings with `isolate` before conversion unless `voice-change --remove-background-noise` is sufficient.

Do not generate or convert voices that imply impersonation of a real private person. For characters, describe a fictional voice style or use a licensed/available voice ID.

## Unity Import Settings

A generated file is a source asset; set the `AudioImporter` per category and commit the `.meta` file. Convert an MP3 to WAV before import when it must loop seamlessly.

| Category | Load type | Compression | Notes |
| --- | --- | --- | --- |
| Short SFX and UI (under about 2 s) | `DecompressOnLoad` | `ADPCM` or `PCM` | Lowest latency; `forceToMono` for positional sounds |
| Longer SFX and voice lines | `CompressedInMemory` | `Vorbis` | Trades a little CPU for memory |
| Music and long ambience | `Streaming` | `Vorbis` | `loadInBackground` on; never `DecompressOnLoad` for a minute-long track |

Set these through `AudioImporter.defaultSampleSettings` (`loadType`, `compressionFormat`, `quality`) or the Inspector, with platform overrides where the game's memory budget needs them.

## Runtime Integration

Use one small audio manager instead of scattered `AudioSource.Play` calls once a game has more than a few sounds:

- One `AudioMixer` with groups `Master`, `SFX`, `UI`, `Ambience`, `Voice`, `Music`. Route every source through `AudioSource.outputAudioMixerGroup`. Expose each group's volume and drive it with `AudioMixer.SetFloat` (in decibels) for settings and for ducking music under dialogue and big impacts.
- Reference clips from a manifest asset (a `ScriptableObject` mapping event ids to clips and variant pools), not by string path, so a regenerated file keeps its references.
- One-shots go through a pooled `AudioSource` with `PlayOneShot`; vary `pitch` slightly and rotate variants on high-frequency events. Add cooldowns so the same loud clip never triggers every frame.
- Ambience and music use dedicated looping sources (`loop = true`). Crossfade between two music sources instead of hard-cutting, and start beat-critical clips with `PlayScheduled` against `AudioSettings.dspTime`.
- Positional sounds set `spatialBlend` to 1; UI and music stay at 0.
- Pause with the game: `AudioListener.pause` silences everything except sources marked `ignoreListenerPause`, which is how pause-menu UI sounds keep playing.
- Stop and release looping sources when a scene unloads or a run restarts.

### Timeline-Synced VFX & Ability Audio

When pairing with `unity-aaa-vfx-builder` multi-phase effects (cast anticipation, release, impact, aftermath), drive audio from the same effect timeline rather than coroutine delays:

- Author discrete short cues per beat (`charge`, `launch`, `impact`, `tail`) or one beat-aligned cue sheet of id and time pairs.
- Fire each cue once when the previous effect time was before the cue and the current effect time has reached it.
- On pause, reset, ability switch, or a timeline scrub that jumps backwards, stop the ability's active sources and reset the cue cursor so scrubbing never stacks overlapping audio.
- During hitstop or slow motion, scale the source's `pitch` with the time scale, and duck ambience and music on major impact frames.

## Runtime failure modes

Ambience or music loops stacking after a scene reload or restart · audible clicks at a music loop seam, often from MP3 padding · music masking gameplay SFX · a long track imported as `DecompressOnLoad` and spiking memory · sources playing straight to the listener and ignoring the mixer's volume settings · a hitch on first play because a clip was not preloaded · on WebGL builds, no sound until the first user input.
