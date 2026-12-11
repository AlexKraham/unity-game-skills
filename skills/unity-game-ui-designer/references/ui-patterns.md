# Game UI Patterns

Build the game interface, not an app dashboard. API names below were checked against Unity 6000.5, uGUI 2.x, and Input System 1.19; confirm them in the project's own versions before relying on one that looks unfamiliar.

## Hierarchy and states

Order: survival/status → objective/progress → immediate feedback → flavor. Reach for meters, icons, reticles, badges, alert strips, cooldown rings, inventory slots, minimaps, diegetic labels, and compact clusters before generic stat cards. UI stays outside the play path and clear of threats, pickups, the player, and the next decision, and it carries the world's art direction through material cues, color roles, icon shapes, and motion.

Inventory the states before designing: gameplay HUD, pause/resume, settings (audio/accessibility) when useful, fail/retry, win or milestone, loading/empty/error when assets load async, touch controls when mobile is in scope, and debug UI gated separately. A premium game has more than one HUD state.

Where an icon, affordance, or direct interaction can carry the meaning, use it instead of text explaining an obvious control.

## HUD composition

Zones: top-left for objective, wave, distance, timer, route · top-right for score, currency, combo, inventory, pause · bottom corners for touch movement and action controls · center-top or near-player for short event banners, combos, warnings · near-world for diegetic prompts, target markers, offscreen indicators.

- Fixed-width numeric containers for score, timer, ammo, speed, health, best — values that change width shift layout mid-play. Give the label a fixed rect, and use TextMeshPro's monospace rich-text tag or a font with tabular figures so digits do not jitter.
- Icons plus short labels for unfamiliar resources; meter fills for quantities read at a glance (an `Image` of type `Filled` driven by `fillAmount`, radial for cooldown rings).
- Consistent alert colors across danger, reward, shield, boost, objective, disabled.
- Brief state animation: count-up, meter fill, pulse, slide, snap, ring cooldown.
- Never stack multiple large banners over the play path.

## Menus and overlays

Primary action first (resume, retry, continue, next), then secondary (settings, quit, restart, level select). Restrained panels with meaningful geometry, borders, ticks, glow accents, and material cues — not nested cards or a marketing hero layout inside a game. Icon buttons for pause, sound, restart, fullscreen, settings. Highlighted, pressed, selected, and disabled states on everything interactive. Debug panels stay out of player UI: the starter game's `DebugTools` is an IMGUI overlay shown only in the editor and development builds, toggled with F1.

Gamepad and keyboard reach every menu:

- uGUI: one `EventSystem` carrying the Input System's `InputSystemUIInputModule` (not the legacy standalone module). Navigation only moves from a selected element, so when a menu opens select its primary action with `EventSystem.SetSelectedGameObject` (or set `firstSelectedGameObject`), and when it closes return selection to what opened it. `Selectable.navigation` in automatic mode suits simple columns and grids; switch a control to `Navigation.Mode.Explicit` when automatic picks the wrong neighbor.
- Style the `Selected` state as clearly as the pointer's `Highlighted` state: it is the gamepad's cursor. A pointer click on empty space clears selection by default; turn `deselectOnBackgroundClick` off on the input module when the menu must stay navigable.
- UI Toolkit: style `:hover`, `:active`, `:focus`, and `:disabled` in USS, and call `Focus()` on the primary button when the screen opens. In Unity 6 the project-wide actions' UI map drives UI Toolkit navigation without an input module.
- While a menu is open, gameplay ignores its actions (switch the action map or gate on game state) so Submit does not also jump or fire.
- A pause that sets `Time.timeScale` to 0 freezes anything animated on scaled time. Drive menu motion from `Time.unscaledDeltaTime`, or set the menu's `Animator` to `AnimatorUpdateMode.UnscaledTime`.

## Choosing uGUI or UI Toolkit

Use the system the project already has; two systems on one screen means two scaling rules, two safe-area fixes, and two input paths.

- **uGUI** — `Canvas`, `RectTransform` anchors, Layout Groups, TextMeshPro; every element is a GameObject. Pick it for HUDs built from code, world-space and diegetic UI, per-element animation and shader effects, and on-screen touch controls. The starter game's `Hud` is uGUI built from code, with legacy `Text` and the built-in font so it does not depend on TextMeshPro's essential resources being imported; move its labels to TextMeshPro for shipping text.
- **UI Toolkit** — UXML structure, USS styles, a `UIDocument` component pointing at a `PanelSettings` asset. Pick it for menu-heavy games: settings, inventories, long lists, flex layout, and styles shared across many screens.

## Touch controls

- Use the Input System's `OnScreenStick` and `OnScreenButton` on uGUI elements under a `Canvas` with an `EventSystem`. Each has a control path (`<Gamepad>/leftStick`, `<Gamepad>/buttonSouth`) and reports as that control on a virtual device, so the actions that already read keyboard and gamepad receive touch. The touch UI emits real intents; no gameplay code reads the UI. The actions need a binding for the control the widget reports as.
- Stick feel: `movementRange` sets travel; `behaviour` chooses a fixed origin or `ExactPositionWithDynamicOrigin`, a floating stick that starts where the thumb lands inside `dynamicOriginRange`.
- A `PlayerInput` that auto-switches control schemes cancels in-flight input on a device switch, which snaps the stick back to center mid-drag. Set `useIsolatedInputActions` on the stick.
- Release is the failure to test: a control left held after pause, death, a state change, or the app losing focus. Disabling an on-screen control resets its control to the default value, so hide controls by disabling them.
- Keep the input module's pointer behavior on its multi-touch default so the stick and a button work at the same time.
- Size targets physically, not in pixels: about 9 mm, never under 7 mm, with gaps wide enough to prevent mispresses. A canvas unit's physical size varies per device, so convert through `Canvas.scaleFactor` and `Screen.dpi` (which can report 0; fall back to a sane default).
- Controls sit inside the safe area, clear of HUD warnings and the play path, and show only when touch is the active input.
- Test in the editor with the Device Simulator view, or the Input Debugger's "Simulate Touch Input From Mouse or Pen" option.

## Responsive constraints

Stable dimensions come from anchors, one scaling rule, fixed icon slots, and fixed-width numerals.

- **Scaling.** uGUI: a `CanvasScaler` with `uiScaleMode` set to `ScaleWithScreenSize`, a `referenceResolution` equal to the design frame, and `screenMatchMode` `MatchWidthOrHeight`. `matchWidthOrHeight` is 0 to follow width, 1 to follow height: portrait UI follows width, landscape HUDs follow height or 0.5 when both tablets and wide phones are targets. UI Toolkit: `PanelSettings.scaleMode` set to `PanelScaleMode.ScaleWithScreenSize` with its own `referenceResolution` and `match`.
- **Anchors.** Anchor each cluster to its zone's corner or edge (`anchorMin`/`anchorMax`), never to the center with large offsets; stretch anchors for bars that span an edge. Layout Groups (`HorizontalLayoutGroup`, `VerticalLayoutGroup`, `GridLayoutGroup`, with `LayoutElement` sizes) suit menus and slot rows; give values that change every frame a fixed rect instead, since a size change re-runs the group's layout.
- **Safe areas.** `Screen.safeArea` is a pixel rect. Put one full-screen root `RectTransform` under the canvas, set its `anchorMin` and `anchorMax` to the safe rect divided by the screen size with zero offsets, and reapply when the safe area or resolution changes (rotation). HUD clusters live under that root; full-bleed backgrounds and dimmers stay outside it. In UI Toolkit, convert the insets to panel coordinates (`RuntimePanelUtils.ScreenToPanel`) and set them as padding on the root element. Check with the Device Simulator view, which draws the device's cutouts; the plain Game view reports the whole screen as safe, so a phone-sized shot proves fit, not insets.
- **Text fit.** On TextMeshPro text, bound auto-sizing tightly (`enableAutoSizing` with `fontSizeMin` close to `fontSizeMax`) so sibling labels do not end up at visibly different sizes, and fix the size outright for values that change every frame. Choose `overflowMode` on purpose (`TextOverflowModes.Ellipsis` for names and descriptions; plain overflow only where nothing sits beside the text) and set `textWrappingMode`. `isTextOverflowing` and `isTextTruncated` make fit assertable in a test.
- Check desktop, laptop, narrow tablet, and phone, using the longest likely values — high score, long labels, multi-digit timers, the longest localized string. Nothing clipped, overlapping, unreadably small, or shifting as values change; menus stay reachable on every viewport.

## Style and cohesion

Match the genre: arcade racers need speed and status readability, fighters need health/round/impact hierarchy, exploration needs inventory and objective clarity. A limited status palette over neutral surfaces. Connect UI motifs to world decals, faction marks, vehicle panels, pickups, and hazards. One-note purple/blue gradient UI needs a reason from the game world. Unless the art direction calls for them, also avoid these app-UI defaults, which read as generic in a game: default white rounded-rectangle sprites and stock button tints, cream or off-white panels, italic accent words in titles, numbered "01/02/03" section labels, monospace text labels (tabular numerals for changing values are still right), and pill-shaped buttons. After the first pass, check which default styles crept in and replace them with motifs from the world.

## Generated 2D assets

`unity-image-generator` covers what code-built rects and stock sprites cannot: faction logos, team crests, title marks; pickup/ability/weapon/inventory/achievement/objective icons; hazard signs, decals, lane glyphs, cockpit labels, item badges; menu, loading, and background plates; GUI material references such as glass panels, metal frames, holographic strips, parchment, tactical screens.

Import them for UI: texture type `TextureImporterType.Sprite`, mipmaps off for screen-space UI, and for panels and frames a 9-slice border (`spriteBorder`, or the Sprite Editor) drawn by an `Image` of type `Sliced` so corners keep their shape at any size. Author single-color icons in white and tint them with the status palette. Pack HUD sprites into a `SpriteAtlas` so the HUD batches. Check gradients and glows after platform compression before accepting a panel.

`unity-3d-generator` is for UI that needs a real 3D object — rotating character preview, vehicle garage, weapon inspect, trophy, diorama, diegetic menu prop.

## State wiring

UI reads from a single source of truth and dispatches intents rather than mutating simulation internals. The HUD subscribes to the game's state and events, unsubscribes when it is disabled or destroyed, and redraws from current state when it is enabled, so nothing is stale after a restart. Buttons raise the same commands the input actions do (pause, retry, confirm); they never change score, health, or timers themselves. It updates on pause, restart, resolution, orientation, mute, fail/win, score, health, boost, combo, inventory, and accessibility changes. Set a text only when its value changed, which also avoids a string allocation every frame.

Each UI state must be reachable through the game's test hooks (`IGameTestHooks`): `SetState(string)` puts the game in the state to capture, `SetPausedForScreenshot(bool)` holds the frame, `SetReducedMotion(bool)` exercises the reduced-motion variant, and `HideDebugUi(bool)` removes the debug overlay from the shot. A state the hooks cannot reach is a state nobody will capture.

## Unity UI traps

- **Missing from the capture.** The capture tool renders cameras into a texture, and a uGUI canvas in Screen Space - Overlay mode is not part of any camera's render. The tool switches overlay canvases to Screen Space - Camera for the shot, and a UI Toolkit screen overlay needs its panel rendered to a texture (`PanelSettings.targetTexture`). When UI evidence matters, prefer Screen Space - Camera canvases (`Canvas.worldCamera` set, `planeDistance` inside the camera's clip range) and open the capture to confirm the HUD is in it.
- **Post-processing on the HUD.** A Screen Space - Camera canvas is drawn by its camera, so that camera's bloom, tonemapping, and color grading apply to it. If the HUD blooms or shifts color, draw it from an overlay camera in the URP camera stack with post-processing off.
- **Raycast pass-through.** Every `Graphic` starts as a raycast target, so a full-screen container or transparent `Image` swallows clicks, drags, and aim meant for the world. Turn `raycastTarget` off on everything that is not interactive, including text; in UI Toolkit set `pickingMode` to `PickingMode.Ignore` on layout containers. Pointer-driven gameplay checks `EventSystem.current.IsPointerOverGameObject()` so a tap on a button does not also fire.
- **Invisible is not inactive.** A `CanvasGroup` faded to alpha 0 still blocks raycasts and can hold selection. Clear `interactable` and `blocksRaycasts`, or deactivate the object.
- **Canvas rebuilds.** Changing one element re-batches its whole canvas. Put elements that change every frame (timers, meters, damage numbers) on a nested canvas apart from static art.
- **Two event systems.** A scene reload or an additive scene can leave a second `EventSystem`; input then goes to whichever wins. Keep exactly one.
- **Debug overlay.** IMGUI draws outside both UI systems and ignores the canvas scaler and the safe-area root. Keep it development-only and hidden in evidence.

## Recurring failures

Generic stat-card HUD · nested cards and oversized decorative panels · UI covering threats, pickups, player, or the next decision · full-screen raycast targets eating world pointer input · text explaining controls that should have been designed as affordances · ignored safe areas · touch controls that look right but emit nothing · a menu with nothing selected for the gamepad · layout shifting as values change · a pause menu frozen by its own time scale · debug UI shipped as player UI.
