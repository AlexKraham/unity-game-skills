---
name: unity-game-ui-designer
description: "Design premium Unity game UI in uGUI or UI Toolkit: HUDs, menus, overlays, pause/win/lose screens, settings, icon controls, touch UI, gamepad focus, typography, canvas scaling, safe areas, text fit, and UI/world cohesion. Use for HUD and overlay layout or styling; not for 3D scene rendering, shaders, or VFX (unity-aaa-graphics-builder, unity-aaa-vfx-builder)."
---

# Unity Game UI Designer

Make game UI intentional, readable, responsive, and specific to the genre.

Resolve `<this-skill-dir>` from the actual loaded skill file; resolve sibling skills beside it before runner-discovered alternatives.

Preserve the user's requested scope and style. For a narrow HUD fix, retain the existing design and check the changed state and target viewports. For a complete UI pass, use the full workflow below. Mobile input is required when mobile is a target, not because a desktop-only game has UI.

## Reference

`references/ui-patterns.md` — hierarchy and required states, HUD zones, menus and gamepad focus, choosing uGUI or UI Toolkit, touch controls, canvas scaling, safe areas and text fit, style cohesion, state wiring, and the Unity traps that hide a HUD from captures or swallow input. Read it before designing HUDs, menus, overlays, touch controls, or responsive layout.

Load `unity-image-generator` when logos, icons, GUI art, faction marks, menu backgrounds, or 2D HUD sprites would raise the quality. `unity-3d-generator` only for genuine 3D menu objects and diegetic props, not flat HUD elements.

## Workflow

1. Capture desktop and mobile screenshots of what exists: `python3 <unity-qa-release-skill-dir>/scripts/unity_project.py capture --project . --manifest artifacts/evidence.json` (starter games carry a copy at `Tools/unity_project.py`). Confirm the HUD is in the shots; the reference explains why an overlay UI can be missing from one.
2. Inventory the UI states: gameplay, pause, settings, fail and retry, win or milestone, loading, touch controls.
3. Set the hierarchy: survival and status, then objective, then feedback, then flavor.
4. Replace utility stat cards with authored clusters, meters, badges, icons, alerts, and modal states, in the UI system the project already uses (the starter game's `Hud` is uGUI built from code).
5. Use corner and edge anchors, one canvas scaling rule, a safe-area root, text-fit bounds, and highlighted/pressed/selected/disabled states.
6. Wire UI to game state and events rather than duplicating game rules inside UI code; touch controls and buttons feed the same Input System actions and commands as keyboard and gamepad.
7. Check text fit and overlap with the longest likely values, safe areas, physical touch-target size, gamepad focus, and real state changes on both viewports.

## What goes wrong

A generic dashboard of stat cards · UI covering the player, threats, or the next decision · text that shifts and clips on mobile · decorative panels that reduce readability · touch controls that look right but emit no intents · a menu a gamepad cannot enter because nothing is selected · a HUD that is on screen in Play mode and absent from the evidence capture.

## Report

UI intent and states covered, files changed, target-viewport screenshots, text-fit and overlap findings, safe-area and touch-target evidence where applicable, and remaining risks. Feed these results into the lead's consolidated pass rather than rerunning unchanged game-wide checks.
