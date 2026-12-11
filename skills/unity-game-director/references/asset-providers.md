# Asset Providers

Which service generates which kind of asset, what each one needs, and the order to try them in. Read this before the first external generation of a session and whenever a provider is missing or blocked.

Every provider is optional. The user's explicit provider choice, a procedural-only brief, or a no-external-services brief overrides everything here.

## Find out what is available

```bash
bash <director-skill-dir>/scripts/probe_asset_credentials.sh
```

It prints one `KEY=SET|MISSING` line per provider, in this order, and never prints a value:

| Line | Provider | Where the key comes from |
| --- | --- | --- |
| `TRIPO_API_KEY` | Tripo | platform.tripo3d.ai |
| `GEMINI_API_KEY` | Google Gemini image API | aistudio.google.com |
| `ELEVENLABS_API_KEY` | ElevenLabs | elevenlabs.io |
| `FAL_KEY` | fal.ai | fal.ai dashboard, API preset |
| `HF_KEY` | Higgsfield developer API | console.higgsfield.ai, as `key_id:key_secret` (or `HF_API_KEY` plus `HF_API_SECRET`) |

Then check the host for generation tools. They need no key in the shell and are a separate route:

- **Unity editor bridge** (MCP for Unity): `generate_model`, `generate_image`, `generate_audio`. Keys live in the editor's own store, and results import straight into `Assets/`. Call each tool's `list_providers` action to see what is configured.
- **Higgsfield connector**: `generate_image`, `generate_3d`, `generate_audio`, with `models_explore` to choose a model. It spends the user's Higgsfield credits; use its cost preflight before a batch.

Report the probe output and the host tools you found together, so a missing shell key is not mistaken for no route at all.

## Routing

Use the first route in each row that is available. Move to the next only when the earlier one is unavailable or wrong for the asset, not because one request failed (see `asset-recovery.md`).

| Asset | First choice | Then | Notes |
| --- | --- | --- | --- |
| Rigged, animated character or creature | Tripo (`unity-3d-generator`, `character-pipeline`) | Higgsfield connector `generate_3d` with its rigging model | Only Tripo has the checkpointed rig, validate, retarget pipeline. fal has no rigging route here. |
| Static hero mesh: vehicle, weapon, building, prop | Tripo (`text`, `image`) | fal (`fal_asset.py text3d`, `image3d`) · editor bridge `generate_model` · Higgsfield connector `generate_3d` | Tripo exports FBX, which Unity imports natively. fal and Higgsfield return GLB, which needs a glTF importer in the project. |
| Concept art, image-to-3D source, texture, PBR map set, sky, decal, icon, GUI art | Gemini (`unity-image-generator`, `generate_image.py`) | fal (`fal_asset.py image`) · editor bridge `generate_image` · Higgsfield (`higgsfield_image.py`, or its connector) | Gemini's edit mode produces pixel-aligned normal and roughness maps from an albedo. Higgsfield's default model is tuned for photographic people and scenes; pick another of its models for game art. |
| Transparent cutout: sprite, foliage card, icon | Gemini `--transparent` | Any image route, then `fal_asset.py rembg` | `rembg` gives a true alpha matte when a model only keyed the background by prompt. |
| Sound effect, UI sound, ambience bed | ElevenLabs (`unity-audio-generator`, `sfx`) | fal (`fal_asset.py sfx`) · editor bridge `generate_audio` · Higgsfield connector `generate_audio` | fal's default SFX endpoint runs the ElevenLabs model, so it is the closest substitute. |
| Music loop or stinger | ElevenLabs (`music`) | fal (`fal_asset.py music`) · editor bridge · Higgsfield connector | Only ElevenLabs takes a section-by-section composition plan. fal's default music model has no duration input. |
| Announcer or dialogue line | ElevenLabs (`tts`) | fal (`fal_asset.py tts`) · Higgsfield connector | Voice conversion and noise isolation are ElevenLabs only. |
| Anything another model does better | fal (`fal_asset.py run --model ...`) | | fal hosts many third-party models behind one key. Read the model's API page for its inputs first. |

## Rules that hold for every provider

- Keys stay in the environment or the host's store. Never write one into a script argument that gets logged, a checkpoint, a report, a Unity asset, or game code. Generation is a tooling step; the built game never calls a provider.
- A submission costs money. No helper retries one. `fal_asset.py` and `higgsfield_image.py` exit with code 3 when they cannot tell whether a submission was accepted; reconcile it in the provider's request history before sending another.
- Pass `--checkpoint artifacts/<name>-job.json` on anything slow or expensive. The accepted request is recorded before the wait starts, and `resume` finishes it without paying again.
- Host tools return a job id. Record it in `artifacts/game-progress.md` the same way as a task id, and poll with the tool's own status action.
- Mixing providers inside one asset family shows. Generate a family's concepts, and then its meshes, through one provider where possible, and compare the first result of a second provider against the first provider's before continuing.
- Model ids and inputs change. When a default is rejected as unknown, read the provider's current model page and pass `--model` and `--input`; do not guess a newer id.
