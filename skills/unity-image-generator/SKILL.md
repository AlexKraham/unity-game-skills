---
name: unity-image-generator
description: "Generate and edit 2D image assets for Unity games with Gemini, fal.ai, or Higgsfield: concept sheets, image-to-3D inputs, textures and PBR map sets, sky and background plates, decals, sprites, logos, icons, GUI art, title and menu art, and marketing stills, plus the Unity texture import settings each needs. Use for 2D asset creation, image editing, or background removal; not for runtime procedural VFX noise/flowmaps (unity-aaa-vfx-builder) or 3D mesh generation (unity-3d-generator)."
---

# Unity Image Generator

The 2D layer for Unity games: concepts, textures, decals, sprites, UI art, and the source images that feed `unity-3d-generator` for image-to-3D.

Resolve `<this-skill-dir>` from the actual loaded skill file. Resolve sibling skills beside it first, then use the runner's discovered paths. Do not mix installed versions or assume a particular home directory.

## When to use

- Image-to-3D references: characters, creatures, buildings, ships, cars, weapons, props, pickups, terrain modules.
- Texture and material references: terrain, road, rock, sand, metal, sci-fi panels, trim sheets, decals, hazard labels, signs.
- Environment plates: skies, backdrops, city horizons, nebulas, menu backgrounds, parallax layers.
- UI art: logos, faction marks, icons, item cards, ability badges, cockpit decals, GUI panels, title art.
- Editing an existing image: style variants, cleanup, palette alignment, concept refinement.

For premium graphics work with generation in scope, generate the high-value 2D surfaces rather than defaulting to untextured materials and flat-color UI. Respect explicitly procedural art and external-service restrictions. Choose assets from the game's design, not a fixed quota of logos, skies, or icons.

## Providers

| Provider | Script | Key | Reach for it when |
| --- | --- | --- | --- |
| Gemini (default) | `scripts/generate_image.py` | `GEMINI_API_KEY` | Textures, pixel-aligned PBR maps, native alpha cutouts, edits of an existing image, upscales |
| fal.ai | `scripts/fal_asset.py image`, `rembg` | `FAL_KEY` | Gemini is unavailable, a true alpha matte is needed (`rembg`), or another hosted model suits the asset (`run --model`) |
| Higgsfield | `scripts/higgsfield_image.py` | `HF_KEY` | The user works in Higgsfield, or wants one of its image models |
| Host tools | Unity editor bridge `generate_image`; Higgsfield connector `generate_image` | held by the host | The host exposes them; the editor bridge imports the result into `Assets/` for you |

`unity-game-director/references/asset-providers.md` has the full routing order and the rules shared by every provider. Use one provider for a family of assets so its style stays consistent.

## API keys

`generate_image.py` reads `--api-key` or `GEMINI_API_KEY`. Keys never go in skill files, game code, Unity assets, or reports.

```bash
uv run <this-skill-dir>/scripts/generate_image.py probe             # GEMINI_API_KEY=SET|MISSING
uv run <this-skill-dir>/scripts/generate_image.py probe --validate  # verifies key + model access (no image credits)
```

Keys defined only in a shell profile can be absent from the process env. If the plain probe unexpectedly prints MISSING, use `unity-game-director/scripts/probe_asset_credentials.sh`, which sources the profile and probes every provider at once. `fal_asset.py probe` and `higgsfield_image.py probe` print `FAL_KEY=SET|MISSING` and `HF_KEY=SET|MISSING`.

## Models and Aspect Ratios

> **Preview retirement:** `gemini-3-pro-image-preview` and `gemini-3.1-flash-image-preview` were shut down on June 25, 2026. Use the stable GA models below.

| Model (`--model`) | Best for | Resolutions (`--resolution`) |
| --- | --- | --- |
| `gemini-nano-banana-3` *(default — Nano Banana 3)* | Seamless photorealistic PBR textures, pixel-aligned normal/roughness/AO/height maps (`--thinking-level high`), native RGBA alpha cutouts (`--transparent`), hero concepts, skies, 8K upscale (`--task upscale`), crisp typography | `512px`, `1K`, `2K` *(default)*, `4K`, `8K`, or custom `WxH` |
| `gemini-nano-banana-2.1` | Fast previous-gen Nano Banana alternative | `512px`, `1K`, `2K`, `4K` |
| `gemini-3-pro-image` | Legacy Pro image generation/editing | `1K`, `2K`, `4K` |
| `gemini-3.1-flash-image` | Fast low-cost batch variations and wide banners/trim sheets (`1:4`, `4:1`, `1:8`, `8:1`) | `512px`, `1K`, `2K`, `4K` |
| `gemini-3.1-flash-lite-image` | Rapid draft icons and concept exploration | `512px`, `1K`, `2K` |

Recommended `--aspect-ratio` by asset role: `1:1` for textures, PBR maps, decals, icons, and single-prop 3D inputs · `3:4` for full-body T-pose character sheets · `16:9` or `21:9` for skies, horizon plates, and menu backgrounds · `4:1` for trim sheets and HUD banners (custom `WxH` pixel `--resolution` cannot be combined with `--aspect-ratio`).

## Gemini commands

Run from the Unity project root so output lands in it:

```bash
# Default uses gemini-nano-banana-3 (2K):
uv run <this-skill-dir>/scripts/generate_image.py \
  --prompt "your image description" --filename Assets/Art/Concepts/output.png \
  --aspect-ratio 1:1 --resolution 2K

# Native transparent RGBA PNG cutout (foliage clusters, icons, decals, HUD badges):
uv run <this-skill-dir>/scripts/generate_image.py \
  --transparent --aspect-ratio 1:1 --resolution 2K \
  --prompt "lush Japanese autumn maple branch cluster with serrated crimson leaves on dark twigs, macro photography" \
  --filename Assets/Art/Textures/maple_cluster.png

# Pixel-aligned PBR tangent-space normal map from an existing albedo texture:
uv run <this-skill-dir>/scripts/generate_image.py \
  --input-image Assets/Art/Textures/stone_albedo.png \
  --thinking-level high --resolution 2K \
  --prompt "Convert this exact texture into a pixel-aligned OpenGL tangent-space RGB normal map (+X red right, +Y green up, +Z blue out, flat neutral #8080FF). Match every stone edge, crack, bevel, and grain pore strictly 1:1 with zero layout shift." \
  --filename Assets/Art/Textures/stone_normal.png

# Pixel-aligned grayscale PBR roughness / ambient occlusion map:
uv run <this-skill-dir>/scripts/generate_image.py \
  --input-image Assets/Art/Textures/stone_albedo.png \
  --thinking-level high --resolution 2K \
  --prompt "Convert this exact texture into a pixel-aligned linear grayscale PBR roughness map (dark = wet/glossy puddles, bright = rough dry stone and moss). Match every stone, puddle, and mortar seam strictly 1:1 with zero layout shift." \
  --filename Assets/Art/Textures/stone_roughness.png

# Wide panoramic sky/horizon plate:
uv run <this-skill-dir>/scripts/generate_image.py \
  --aspect-ratio 21:9 --resolution 4K \
  --prompt "wide moonlit mountain shrine valley backdrop plate, readable horizon, no foreground subject" \
  --filename Assets/Art/Textures/sky-backdrop.png

# Upscale an approved texture or splash plate (up to 4K/8K):
uv run <this-skill-dir>/scripts/generate_image.py \
  --input-image Assets/Art/Textures/hero.png --task upscale --resolution 4K \
  --prompt "Preserve exact details while crispening fine micro-texture and grain." \
  --filename Assets/Art/Textures/hero_4k.png
```

*Note: Native `image_config.background` / `image_config.task` fields are enabled on Vertex AI; on Gemini Developer API (`v1beta`), `generate_image.py` automatically retries with prompt-guided transparency if `v1beta` rejects those fields. For strict alpha cutouts on `v1beta`, pairing Nano Banana 3 with a uniform solid `#FFFFFF` or `#00FF00` studio key prompt yields razor-clean downstream alpha mattes.*

Resolution: `512px` / `1K` for quick concepts, icons, and drafts · `2K` *(default)* for production references, image-to-3D, seamless PBR textures, PBR normal/roughness/AO maps, foliage cutouts, UI panels · `4K` / `8K` for hero splash art, master panoramas, and upscaled sky plates.

## Prompt patterns

Image-to-3D reference:
> Create a clean 3D-generation reference image of [asset]. Centered single object, full object visible, plain light background, readable silhouette, clear material zones, game-ready [genre/style], no motion blur, no cropped parts, no text.

Riggable character or creature:
> Create a full-body [T-pose / A-pose / side-view creature] reference for 3D rigging: [details]. Symmetric stance, visible hands/feet/limbs, plain background, readable costume and anatomy layers, no weapon fused to hands.

Texture or material (albedo + matched PBR maps):
> Albedo: Create a seamless tileable game PBR albedo texture for [surface]. Orthographic flat top-down view, even diffuse overcast lighting, clear material variation, no perspective, no baked strong directional shadows, [style details].
> Normal map (`--input-image albedo.png --thinking-level high`): Generate a pixel-aligned OpenGL tangent-space RGB normal map (+X red right, +Y green up, +Z blue out, flat neutral #8080FF) for this exact texture. Keep every feature strictly aligned 1:1 with zero warping or cropping.
> Roughness / AO map (`--input-image albedo.png --thinking-level high`): Generate a pixel-aligned grayscale PBR [roughness|ambient occlusion] map for this exact texture ([dark = wet/glossy, bright = rough matte | dark = deep crevices, white = exposed surfaces]). Strictly 1:1 aligned.

Transparent botanical / cutout sprite (`--transparent` PNG):
> Create a photorealistic isolated studio cutout of [foliage cluster / prop / decal] on a native transparent background. Generous clear margin around all edges, crisp fine silhouettes, even diffuse lighting, no drop shadow, no cropping, no text.

Logo, icon, or UI art:
> Create a crisp game UI [logo/icon/badge/panel] for [faction/item/ability]. Transparent-friendly silhouette, high contrast at small size, [genre styling], no tiny unreadable text.

Sky or background:
> Create a wide game background plate of [environment]. Layered depth, readable horizon, [time/weather/style], suitable behind a real-time 3D scene, no foreground subject.

## fal.ai and Higgsfield commands

```bash
# Text to image on fal (default model in `fal_asset.py --help`):
python3 <this-skill-dir>/scripts/fal_asset.py image \
  --prompt "your image description" --aspect-ratio 1:1 --resolution 2K \
  --out Assets/Art/Concepts/output.png

# True alpha cutout from any image:
python3 <this-skill-dir>/scripts/fal_asset.py rembg \
  --image Assets/Art/Concepts/badge.png --out Assets/Art/UI/badge.png

# Any other fal image model, with that model's own inputs:
python3 <this-skill-dir>/scripts/fal_asset.py run --model fal-ai/flux/dev \
  --input prompt="your image description" --input image_size=square_hd --out-dir Assets/Art/Concepts

# Higgsfield developer API (default model in `higgsfield_image.py generate --help`):
python3 <this-skill-dir>/scripts/higgsfield_image.py generate \
  --prompt "your image description" --aspect-ratio 16:9 --resolution 1080p \
  --out Assets/Art/Concepts/output.png
```

Both take `--checkpoint artifacts/<name>-job.json` and `--no-wait`, then `resume CHECKPOINT`. Both pass `--input key=value` through to the model untouched, so read the model's API page before using a non-default `--model`. `fal_asset.py` inlines a local `--image`; `higgsfield_image.py --image` uploads it first. Each saves the file in the format the model returned and says so when that differs from the name you asked for.

Higgsfield's default model is tuned for photographic people and scenes. For stylized game art choose another model from its catalog, or use Gemini or fal. Its 3D and audio models are not in the developer API; they are reachable only through the Higgsfield connector.

## Unity integration

Save concepts and image-to-3D sources under `Assets/Art/Concepts/` (or outside `Assets/` when nothing in the game references them); textures, decals, sprites, and GUI sources under the project's existing art folders. Hand image-to-3D sources to `unity-3d-generator` by path.

A generated PNG is a source file. Unity builds the runtime texture from it, so set the importer instead of converting files by hand, and commit the `.meta` file:

| Asset | `TextureImporter` settings |
| --- | --- |
| Albedo / base color | Default type, `sRGBTexture` on, `wrapMode` Repeat for tileables |
| Normal map | `textureType` `NormalMap`; generated maps here are OpenGL convention (+Y up), which Unity expects |
| Roughness, AO, height, masks | Default type, `sRGBTexture` off. URP Lit reads smoothness, so invert a roughness map or pack it into the metallic map's alpha |
| UI art, icons, sprites | `textureType` `Sprite`, `alphaIsTransparency` on, `mipmapEnabled` off, compression checked at real size |
| Sky or background plate | `wrapMode` Clamp, `maxTextureSize` matched to how large it appears on screen |

Set `maxTextureSize` and per-platform compression from the game's memory budget; a 4K source does not need a 4K runtime texture. Images are a tooling step and are never fetched by the running game.

Inspect the image before spending on image-to-3D or dependent variants. Check how runtime images look in the game under its lighting, not just that the file was written. Preserve useful existing images when the user changes requirements, and update the project note instead of regenerating everything.

## Recovery

For coordinated games use `unity-game-director/references/asset-recovery.md`. Missing credentials or exhausted credits permit an honest local alternative; a transient error does not. Distinguish invalid input and authentication from service failures. Do not blindly retry an uncertain paid generation: preserve existing files and reconcile the provider result first. `generate_image.py` has no task resume; the fal and Higgsfield helpers resume a checkpointed request with `resume`. Continue independent game work while only the dependent image work is blocked.

## Report

Provider and model, prompt and purpose, output path, resolution, import settings applied, whether it was used directly, edited further, or handed to `unity-3d-generator`, and any remaining work such as compression, material assignment, alpha cleanup, or sprite atlas packing.
