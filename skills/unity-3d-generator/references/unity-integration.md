# Unity Integration

Use this after `unity-3d-generator` generates or post-processes a model. API names below were checked against Unity 6000.5; confirm them in the project's own editor version before relying on one that looks unfamiliar.

## Pick the format for the project

| Output | Use it when | What Unity needs |
| --- | --- | --- |
| FBX | Default for anything rigged or animated, and for any project without a glTF importer | Nothing: `ModelImporter` handles it |
| GLB | The project already has a glTF importer, or the provider only returns GLB (fal, Higgsfield) | The `com.unity.cloud.gltfast` package (check `Packages/manifest.json`), or a conversion to FBX |
| OBJ | Static geometry as a last resort | Nothing, but no rig, no PBR set |

Tripo converts on request: `unity_3d_asset.py postprocess --type conversion --input TASK_ID --format FBX`. To convert a GLB from another provider, use Blender headless (import glTF, export FBX) and inspect the result; do not add a package to the user's project just to load one file without saying so.

Do not download into `Assets/` while the editor is mid-compile or in Play mode. Write the files, then let the editor import them (`AssetDatabase.Refresh()`), and read the console for importer errors before using the asset.

## Where files go

Follow the project's existing layout. In an empty project:

```
Assets/Art/Models/<asset>/        model file, extracted textures, materials, prefab
Assets/Art/Concepts/              source images (exclude from builds; nothing references them)
artifacts/                        job checkpoints and previews, outside Assets/
```

Checkpoints and provider previews stay outside `Assets/` so Unity does not import them. Commit the `.meta` file with every asset: it carries the import settings below.

## Import settings

Set these on the `ModelImporter` (Inspector, a preset, or an `AssetPostprocessor`) instead of fixing the model in the scene:

- **Scale.** Generated meshes arrive at arbitrary size. Decide the asset's height in meters from the game's camera scale, then set `globalScale` (and check `useFileScale`) so the prefab root keeps scale 1. Do not ship a scaled root transform.
- **Axes and pivot.** Request a bottom-center pivot from the provider (`--pivot-to-center-bottom` on Tripo conversion). Use `bakeAxisConversion` when a root rotation of -90 on X appears after import.
- **Materials.** Generated files carry Standard-style PBR textures. Extract textures next to the model, then build a material on the project's render pipeline shader (URP Lit in a URP project) and assign albedo, normal, and the metallic/smoothness map. A magenta mesh means the material uses a shader the pipeline does not have. Mark normal maps as `TextureImporterType.NormalMap`; leave `sRGBTexture` on for albedo and off for data maps.
- **Mesh.** Turn `isReadable` off unless code reads vertices. Leave `addCollider` off: collision uses primitive or simplified proxies, never the visual mesh. Set `meshCompression` only after checking silhouettes.
- **Budget.** Check triangle and material counts in the import preview against the game's budget. Decimate at the provider (`--face-limit`, `postprocess --type decimate`) and reimport; do not ship a multi-million-triangle generation because it looked fine in the editor.

## Rigs and animation

- **Humanoids.** Set `animationType` to `ModelImporterAnimationType.Human` and let Unity build the avatar. Open the avatar configuration once: every required bone must be mapped and the T-pose enforced. A humanoid avatar retargets any other humanoid clip in the project, so a Tripo rig can play clips from another library without a retarget job. Request `--spec unity` (or `mixamo`) on the rig when the clips will come from outside Tripo.
- **Creatures and anything non-biped.** Use `ModelImporterAnimationType.Generic` and set the root node. Clips only play on the skeleton they were authored for.
- **Tripo preset animations** need a `--spec tripo` rig; that requirement is on the provider side and is documented in `api-notes.md`. Import the retargeted FBX as its own model file sharing the character's avatar ("Copy From Other Avatar").
- **Clip names.** A batched GLB retarget names its clips `NlaTrack`, `NlaTrack.001`, … in request order. Rename them in the importer's clip list (`clipAnimations`, starting from `defaultClipAnimations`) by index against the order you requested. FBX takes carry real names.
- **Looping.** Set `loopTime` on locomotion and idle clips. Check the loop match indicators in the clip inspector; a red indicator means a visible pop.
- **Root motion.** Never retarget with `animate_in_place=true` (see `api-notes.md`). Keep the baked root motion in the file and decide per clip in Unity:
  - Code-driven movement (a `CharacterController` or physics body moves the character): on the clip, bake XZ root position into the pose (`lockRootPositionXZ`), usually with `keepOriginalPositionXZ`, and bake rotation (`lockRootRotation`). Leave Y unbaked on jumps so the height curve survives. Turn `Animator.applyRootMotion` off.
  - Animation-driven movement: leave the clip unbaked and turn `applyRootMotion` on.
- **Degenerate rigs.** A humanoid clip that moves only a few bones in the preview means the auto-rig failed upstream. Fix the rig at the provider (`validate-rig`), not with avatar masks.
- **Playback.** Drive clips from an `AnimatorController`. Cross-fade with `Animator.CrossFadeInFixedTime` and cache state hashes with `Animator.StringToHash`. An `AnimatorOverrideController` swaps a character's clip set without duplicating the state machine.

## Prefab

Wrap the imported model in a prefab that the game owns: model as a child, collision proxy, `Animator` with controller and avatar, sockets (hand, muzzle, blade tip) as empty children that VFX and audio attach to. Gameplay code references the prefab, never the model file, so a regenerated model replaces the child without breaking references.

## Intake checklist

Report these for each imported asset:

- File size, triangle count, mesh count, material count, texture count and sizes.
- Height in meters at root scale 1, pivot position, bounds.
- Materials rendering correctly under the game's lighting, in a build target's quality tier, not only in the editor.
- Collision proxy separate from the visual mesh.
- Clip names, lengths, loop flags, and the root motion choice per clip.
- Frame time and draw calls in the representative scene before and after adding the asset.

## Common fixes

- Too large or small: change `globalScale` and reimport. Do not scale the instance.
- Lying on its back or face: `bakeAxisConversion`, or fix the axis at provider conversion.
- Magenta: the material's shader is not in the active render pipeline; assign the pipeline's Lit shader and re-link textures.
- Too dark or washed out: an albedo imported as linear, or a data map imported as sRGB.
- Slides while walking: root motion setting and movement code disagree; pick one of the two modes above.
- Character face-down after applying external clips: the avatar was not configured, or a Generic rig is being fed humanoid clips.
- Too expensive: lower the face limit at the provider, reduce texture size with `maxTextureSize` on the texture importer, and reimport.
