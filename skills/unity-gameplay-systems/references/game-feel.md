# Game Feel

Use this reference when a game "works" but does not feel good: the primary verb lands without weight, hits read as bookkeeping, pickups vanish silently. Game feel (juice) is the layer of response, contact feedback, and audio-visual sync that turns correct mechanics into satisfying ones.

Game feel is state communication, not decoration. Apply effects in this order of operations; each layer depends on the one before it:

1. Input latency: the primary verb must produce a visible response within ~100ms. Fix this first; no amount of juice hides a laggy control. In Unity the usual cause is reading presses in `FixedUpdate`: read them in the per-frame update (the Input System's `WasPressedThisFrame()` is true for one rendered frame) and latch them for any fixed-step consumer.
2. Response curves: acceleration, easing, and overshoot on the player's own motion.
3. Contact feedback: what happens at the moment of impact, pickup, or score (flash, squash, hitstop, shake).
4. Camera: shake, kick, FOV punch that amplify contact without hiding the field of play.
5. Audio-visual sync: sound fires on the same frame as the visual, with pitch/volume variance so repeats stay alive.

Readability rule: feedback must clarify game state, never obscure the next decision. If shake, flash, or hitstop hides the thing the player must react to next, it is a bug, not polish. Scale every effect so the strongest events (death, explosion) are unmistakable and the weakest (pickup) stay subtle.

All code below is C# for Unity 6 and needs no package beyond the Input System (rumble only). The classes are plain objects that the game's orchestrator (`ArenaGame` in the starter, whatever it was renamed to in your game) constructs once and ticks in its explicit update order; they allocate nothing after construction and take randomness from `SeededRandom`. Namespaces are omitted for brevity; put the classes in `Game.Systems`. Triggers come from `GameEvents` subscriptions (hit, pickup, dash...), never from polling gameplay state.

## Two Clocks

Every effect below takes a `dt` argument and never reads `Time` itself. `ArenaGame` computes two deltas once per frame and hands each system the right one; that is what lets hitstop, pause, and the test hooks freeze exactly what they should.

| Clock | Value | Who gets it |
| --- | --- | --- |
| Gameplay delta | `Time.deltaTime` (scaled: crawls during hitstop, 0 while paused) | player, enemies, pickups, spawners, timers that are part of the rules |
| Feedback delta | `Mathf.Min(Time.unscaledDeltaTime, 0.1f)`, or `0` while the game is paused, including `SetPausedForScreenshot` | camera follow, shake, tweens, FOV punch, HUD animation |

`Time.unscaledDeltaTime` is not capped by `Time.maximumDeltaTime`, so clamp it: one long frame would otherwise finish every tween and drain all trauma at once. Passing `0` while paused holds each effect mid-pose, which keeps a paused screenshot identical between runs.

## Tween / Easing Helper

No tween package and no closures. `Tween` is a value-type timer: the effect that owns it keeps it in a field, ticks it, and applies the eased value itself. Three curves cover 90% of feel work.

```csharp
using UnityEngine;

public enum Ease { InQuad, OutCubic, OutBack }

public static class Easing
{
    const float C1 = 1.70158f;
    const float C3 = C1 + 1f;

    public static float Evaluate(Ease ease, float t)
    {
        float u = 1f - t;
        switch (ease)
        {
            case Ease.InQuad: return t * t;
            case Ease.OutBack: return 1f - C3 * u * u * u + C1 * u * u;
            default: return 1f - u * u * u; // OutCubic
        }
    }
}

public struct Tween
{
    float elapsed;
    float duration;

    public bool Active { get; private set; }

    public void Start(float durationSec)
    {
        duration = Mathf.Max(durationSec, 0.0001f);
        elapsed = 0f;
        Active = true;
    }

    public void Stop() => Active = false;

    // Advances by dt and returns eased progress. The final call returns the value at 1 and clears Active.
    public float Tick(float dt, Ease ease = Ease.OutCubic)
    {
        elapsed += dt;
        float k = Mathf.Clamp01(elapsed / duration);
        if (k >= 1f) Active = false;
        return Easing.Evaluate(ease, k);
    }
}
```

Tick tweens with the **feedback** delta (feedback must stay live during hitstop). `OutBack` returns values above 1 near the end; that overshoot is the bounce, so apply it with `Mathf.LerpUnclamped`. `Tween` is a mutable struct: keep it in a plain field, never a property or a `readonly` field, or you tick a copy.

When a curve should be tuned by eye, replace `Easing.Evaluate` with an `AnimationCurve` (`[SerializeField]` on a component or a `ScriptableObject`, or `AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)` built once in code) and call `curve.Evaluate(k)`. Keys may exceed 1 for overshoot.

## Trauma-Based Screenshake

Add trauma on events; shake is `trauma²` so small events barely move the camera and big ones snap hard. Trauma decays linearly per second and is hard-capped. Drive the noise from accumulated feedback time (deterministic), not wall clock.

Shake never touches the transform the follow logic writes. Put an empty pivot between the two and let shake own only that pivot's local pose:

```
CameraRig transform      <- follow, look-at (CameraRig writes this)
└── ShakePivot           <- additive local offset and roll (ShakeRig writes this)
    └── Camera
```

```csharp
using Game.Core;
using UnityEngine;

public sealed class ShakeRig
{
    const float TraumaMax = 1f;
    const float TraumaDecay = 1.4f;    // trauma units per second
    const float MaxOffset = 0.55f;     // world units at full shake
    const float MaxRollDegrees = 5.7f; // 0.1 rad at full shake
    const float Frequency = 32f;       // noise cells per second

    readonly Transform pivot;
    readonly float seedX;
    readonly float seedY;
    readonly float seedRoll;
    float trauma;
    float time;
    bool displaced;

    public bool ReducedMotion { get; set; }

    public ShakeRig(Transform shakePivot, SeededRandom rng)
    {
        pivot = shakePivot;
        seedX = rng.Range(0f, 1000f); // per-axis rows of the noise field keep axes independent
        seedY = rng.Range(0f, 1000f);
        seedRoll = rng.Range(0f, 1000f);
    }

    public void AddTrauma(float amount) => trauma = Mathf.Min(TraumaMax, trauma + amount);

    public void Tick(float dt)
    {
        time += dt;
        trauma = Mathf.Max(0f, trauma - TraumaDecay * dt);
        if (trauma <= 0f || ReducedMotion)
        {
            if (displaced) Rest();
            return;
        }

        float shake = trauma * trauma;
        float t = time * Frequency;
        var offset = new Vector3(MaxOffset * shake * Noise(t, seedX), MaxOffset * shake * Noise(t, seedY), 0f);
        float roll = MaxRollDegrees * shake * Noise(t, seedRoll);
        pivot.SetLocalPositionAndRotation(offset, Quaternion.Euler(0f, 0f, roll));
        displaced = true;
    }

    // Call on restart and from SetState so a baseline screenshot starts from a still camera.
    public void Reset()
    {
        trauma = 0f;
        time = 0f;
        Rest();
    }

    void Rest()
    {
        pivot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        displaced = false;
    }

    // PerlinNoise returns ~[0, 1]; recentre to [-1, 1].
    static float Noise(float t, float seed) => Mathf.PerlinNoise(t, seed) * 2f - 1f;
}
```

Recommended trauma per event: pickup `0.15`, hit `0.4`, explosion `0.7`. Cap at `1.0` so stacked events cannot fling the camera. The offset is local to the pivot, so it moves in the screen plane whatever the camera faces, and it cannot accumulate: the pivot is overwritten every tick and returned to identity when trauma runs out.

If the project already uses Cinemachine, send the same events through a `CinemachineImpulseSource` and let an impulse listener on the virtual camera apply them, because Cinemachine overwrites the camera transform each frame. The starter does not use Cinemachine; do not add the package for shake alone.

## Hitstop

A brief freeze on heavy contact sells weight. Slow game time with `Time.timeScale`; rendering never stops, so the frozen moment stays visible.

```csharp
using UnityEngine;

// The only writer of Time.timeScale: hitstop and pause both go through it.
public sealed class Hitstop
{
    float remaining;
    float scale = 1f;
    bool paused;

    public bool Active => remaining > 0f;

    public void Trigger(float durationMs, float timeScale = 0.05f)
    {
        remaining = Mathf.Max(remaining, durationMs / 1000f);
        scale = timeScale;
        Apply(); // the next frame's Time.deltaTime is already scaled
    }

    public void SetPaused(bool value)
    {
        paused = value;
        Apply();
    }

    // unscaledDt must be real time: scaled time is the thing being frozen.
    public void Tick(float unscaledDt)
    {
        if (paused || remaining <= 0f) return;
        remaining -= unscaledDt;
        if (remaining <= 0f) Apply();
    }

    // Call on restart, fail, and scene load: a leaked time scale slows the next run.
    public void Reset()
    {
        remaining = 0f;
        Apply();
    }

    void Apply() => Time.timeScale = paused ? 0f : (remaining > 0f ? scale : 1f);
}
```

`ArenaGame` calls `hitstop.Tick(Time.unscaledDeltaTime)` first in its update, then hands out the two clocks. Recommended: 60-90ms at `0.05` scale on heavy hits only. A change to `Time.timeScale` shows up in the next frame's `Time.deltaTime`, so durations round up to whole frames (70ms holds for four to five frames at 60 fps).

What the time scale reaches:

- Slows with it: everything reading `Time.deltaTime`, `FixedUpdate` and the physics step, `Animator`, `ParticleSystem`, `WaitForSeconds`. That is the point: the whole world crawls, not only code `ArenaGame` ticks.
- Must stay on real time: the hitstop timer itself, camera follow and shake, tweens, FOV punch, HUD and menu animation, rumble timers, audio ducking. They read the feedback delta or `Time.unscaledDeltaTime`.
- Opt a component out when it has to play through the freeze (an impact burst, a UI animator): `ParticleSystem.MainModule.useUnscaledTime`, `Animator.updateMode = AnimatorUpdateMode.UnscaledTime`, `WaitForSecondsRealtime`.
- Audio playback ignores the time scale, so the impact sound plays through the freeze at full speed.

Keep the scale above zero: a `Time.deltaTime` of exactly 0 breaks any code that divides by it. If the game already writes `Time.timeScale` for pause, fold this logic into that one place instead of adding a second writer.

## Squash-and-Stretch

Deform on impact or jump, then overshoot back with `OutBack`. Preserve volume: when one axis scales by `s`, scale the other two by `1 / sqrt(s)`.

Scale a visual child, never the root that carries the `Rigidbody`, `CharacterController`, or colliders: scaling that root rescales the collision shape and changes the simulation. Put the visual child's origin at the feet so a squash stays planted.

```csharp
using UnityEngine;

public sealed class SquashStretch
{
    readonly Transform visual;
    readonly Vector3 baseScale;
    Tween tween;
    float fromY = 1f;

    public SquashStretch(Transform visualChild)
    {
        visual = visualChild;
        baseScale = visualChild.localScale;
    }

    // Impact squash uses squashY < 1; jump stretch uses squashY > 1.
    public void Play(float squashY = 0.85f, float durationSec = 0.18f)
    {
        fromY = squashY;
        tween.Start(durationSec);
    }

    public void Tick(float dt)
    {
        if (!tween.Active) return;
        float t = tween.Tick(dt, Ease.OutBack);                         // overshoot past 1 gives the bouncy settle
        float y = Mathf.LerpUnclamped(fromY, 1f, t);                    // squashY -> 1
        float xz = Mathf.LerpUnclamped(1f / Mathf.Sqrt(fromY), 1f, t);  // volume-preserving counter-scale -> 1
        visual.localScale = new Vector3(baseScale.x * xz, baseScale.y * y, baseScale.z * xz);
    }
}
```

Use ~1.15 stretch on jump takeoff and ~0.9 squash on landing, both returning over ~180ms.

## Camera Kick / FOV Punch

An additive FOV bump reads as acceleration or shock. Decay it toward 0 with a ~200ms time constant.

```csharp
using UnityEngine;

public sealed class FovPunch
{
    const float MaxPunch = 10f;      // additive degrees
    const float TimeConstant = 0.2f; // seconds

    readonly Camera camera;
    readonly float baseFov;
    float punch;

    public bool ReducedMotion { get; set; }

    public FovPunch(Camera target)
    {
        camera = target;
        baseFov = target.fieldOfView;
    }

    public void Punch(float degrees) => punch = Mathf.Min(MaxPunch, punch + degrees); // additive, clamped

    public void Tick(float dt)
    {
        if (punch <= 0f) return;
        punch *= Mathf.Exp(-dt / TimeConstant);
        if (punch < 0.001f) punch = 0f;
        camera.fieldOfView = baseFov + (ReducedMotion ? 0f : punch);
    }
}
```

Recommended +4..8° on boost, dash, or hit. `Camera.fieldOfView` is the vertical angle in degrees and applies on the next render with no extra call. It does nothing on an orthographic camera (punch `orthographicSize` up by a few percent instead), and a camera driven by Cinemachine has its field of view overwritten every frame, so punch the virtual camera's lens there.

## Impact Flash

Pulse the emission color on the hit object's material and tween it back. Under URP Lit that is the HDR `_EmissionColor` property, and it only renders when the material's `_EMISSION` keyword is on.

```csharp
using UnityEngine;

public sealed class ImpactFlash
{
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    readonly Material material;
    readonly Color baseEmission;
    readonly Color flashColor;
    Tween tween;
    float peak;

    public ImpactFlash(Renderer renderer, Color color)
    {
        material = renderer.material; // per-renderer instance, created here once; Destroy it with the entity
        material.EnableKeyword("_EMISSION");
        baseEmission = material.GetColor(EmissionColorId);
        flashColor = color;
    }

    public void Play(float peakIntensity = 2.4f, float durationSec = 0.22f)
    {
        peak = peakIntensity;
        tween.Start(durationSec);
    }

    public void Tick(float dt)
    {
        if (!tween.Active) return;
        float t = tween.Tick(dt, Ease.OutCubic);
        material.SetColor(EmissionColorId, Color.LerpUnclamped(flashColor * peak, baseEmission, t)); // peak -> base
    }
}
```

`_EMISSION` is a shader feature: a player build strips the variant when no material in the build has emission enabled, and the flash then works in the editor and silently does nothing in the build. Ship at least one material asset with emission on (or author the hit materials that way) and check the flash in a build. With bloom on, a peak above 1 blooms; that is usually wanted, but keep it short.

For big events (explosion, death), a full-screen white overlay in `Hud` works well for lightweight arcade games: opacity `0.8 -> 0` over ~90-120ms on the feedback delta, drawn above the game and below menus, and excluded from input (`pickingMode = PickingMode.Ignore` in UI Toolkit, `raycastTarget` off in uGUI). Under `SetReducedMotion(true)` cap it at a faint tint or skip it.

## VFX Choreography Coupling

`game-feel.md` owns **kinesthetic timing and camera/input weight** (hitstop, trauma shake, FOV punch, squash-stretch, gamepad rumble, audio ducking). For rich multi-layered 3D effects — bone-anchored hand/muzzle anticipation, telegraph geometry, 1–3 frame bespoke anime/optical impact frames, expanding radial shockwave refraction, depth-softened particles, and cooling aftermath — raise typed events through `GameEvents` (cast start, impact, aftermath) and hand off the visual pipeline to `unity-aaa-vfx-builder`:

- Pair **hitstop (60–90ms)** with `unity-aaa-vfx-builder`'s **pre-impact hold + 1–3 frame optical impact frame** and **radial shockwave** so the freeze frames an unmistakable visual peak.
- Drive VFX systems with the **feedback** delta during impact frames/shockwaves (or a dedicated effect clock) while simulation crawls under the scaled gameplay delta. Particle systems and animators that belong to the impact need the unscaled-time opt-outs listed under Hitstop.
- Gate strobing impact frames and heavy camera shake behind `SetReducedMotion(true)`.

## Pickup Pop

Collected items should pop, rise, and fade rather than blink out. Collection itself is instant: game state and the pickup event change on the contact frame, and the pop plays on the visual afterwards.

```csharp
using UnityEngine;

public sealed class PickupPop
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    readonly Transform visual;
    readonly Material material;
    readonly Vector3 baseScale;
    readonly Color baseColor;
    Vector3 startPosition;
    Tween tween;

    public PickupPop(Transform visualChild, Material transparentInstance)
    {
        visual = visualChild;
        material = transparentInstance;
        baseScale = visualChild.localScale;
        baseColor = transparentInstance.GetColor(BaseColorId);
    }

    public void Play()
    {
        startPosition = visual.localPosition;
        tween.Start(0.28f);
    }

    public void Tick(float dt)
    {
        if (!tween.Active) return;
        float t = tween.Tick(dt, Ease.OutCubic);
        visual.localScale = baseScale * (1f + 0.6f * (1f - t));               // 1.6 -> 1.0
        visual.localPosition = startPosition + new Vector3(0f, 1.2f * t, 0f); // rise
        Color color = baseColor;
        color.a = baseColor.a * (1f - t);                                     // fade
        material.SetColor(BaseColorId, color);
        if (!tween.Active) visual.gameObject.SetActive(false);
    }
}
```

The fade needs a material whose surface type is Transparent; on an opaque URP Lit material the alpha of `_BaseColor` changes nothing. Author the pickup's material as transparent (or swap to a transparent twin on collect) rather than flipping surface type at runtime. When pickups are pooled, restore scale, position, and alpha on respawn.

Punch the HUD counter on the same event. `Hud` owns one of these per counter and applies the returned scale to the label (`RectTransform.localScale` under uGUI, `style.scale` under UI Toolkit):

```csharp
using UnityEngine;

public sealed class ScalePunch
{
    Tween tween;

    public void Play() => tween.Start(0.12f);

    // Scale to apply this frame: 1.2 -> 1, ease-out.
    public float Tick(float dt) => tween.Active ? Mathf.Lerp(1.2f, 1f, tween.Tick(dt, Ease.OutCubic)) : 1f;
}
```

## Gamepad Rumble

The Input System exposes dual-motor rumble on `Gamepad` (`SetMotorSpeeds(lowFrequency, highFrequency)`, both 0..1). It has no duration: the motors run until told to stop, so rumble needs its own real-time timer and an explicit stop.

```csharp
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class Rumble
{
    float remaining;

    public bool Enabled { get; set; } = true; // player setting

    public void Play(float durationMs, float strong = 0.6f, float weak = 0.3f)
    {
        Gamepad pad = Gamepad.current;
        if (!Enabled || pad == null) return; // keyboard, mouse, and touch players get nothing
        pad.SetMotorSpeeds(strong, weak);    // low-frequency (heavy) motor, high-frequency (light) motor
        remaining = Mathf.Max(remaining, durationMs / 1000f);
    }

    public void Tick(float unscaledDt)
    {
        if (remaining <= 0f) return;
        remaining -= unscaledDt;
        if (remaining <= 0f) Stop();
    }

    // Also call on pause, restart, focus loss, and quit: motors otherwise keep spinning.
    public void Stop()
    {
        remaining = 0f;
        InputSystem.ResetHaptics();
    }
}
```

Match rumble to the hit: light (180ms, 0.3) on pickups, heavy (250ms, 0.9) on death or explosion. Tick it with raw `Time.unscaledDeltaTime` so it ends on time during hitstop, and call `Stop()` when the game pauses instead of freezing the timer.

## Audio Feel Coupling

Identical repeated samples feel cheap: the ear detects the exact repeat as artificial (the "machine-gun" effect). Vary pitch per playback, and duck ambient/music while hitstop holds so the impact reads.

```csharp
using Game.Core;
using UnityEngine;

// Fold into AudioSystem: pitch-vary each shot; duck holds during hitstop.
public sealed class FeelAudio
{
    readonly AudioSource[] voices;  // pooled one-shot sources
    readonly AudioSource[] beds;    // looping music and ambience sources
    readonly float[] bedVolumes;
    readonly SeededRandom rng;
    int next;
    bool ducked;

    public FeelAudio(AudioSource[] oneShotVoices, AudioSource[] musicAndAmbience, SeededRandom random)
    {
        voices = oneShotVoices;
        beds = musicAndAmbience;
        rng = random;
        bedVolumes = new float[beds.Length];
        for (int i = 0; i < beds.Length; i++) bedVolumes[i] = beds[i].volume;
    }

    public void Play(AudioClip clip, float baseVolume = 0.8f)
    {
        AudioSource voice = voices[next];
        next = (next + 1) % voices.Length;
        voice.pitch = 1f + rng.Range(-0.06f, 0.06f); // +/-6% pitch
        voice.PlayOneShot(clip, baseVolume);
    }

    // Call every frame with hitstop.Active; it writes only when the state changes.
    public void SetDuck(bool active, float duckedGain = 0.6f)
    {
        if (active == ducked) return;
        ducked = active;
        for (int i = 0; i < beds.Length; i++)
        {
            beds[i].volume = bedVolumes[i] * (active ? duckedGain : 1f);
        }
    }
}
```

`AudioSource.pitch` belongs to the source, not the clip: it bends every one-shot still playing on that source, which is why the shots rotate through a small pool. Pitch variance comes from the seeded RNG so it stays deterministic under test. When the project routes audio through an `AudioMixer` (the layout in `unity-audio-generator`), duck by lowering the exposed music and ambience volume parameters about 4.5 dB with `AudioMixer.SetFloat` instead of touching source volumes.

## Tuning Table

Map each event to a full feedback stack. Stronger events get more layers and higher magnitudes.

| Event          | Feedback stack                                                                 |
| -------------- | ------------------------------------------------------------------------------ |
| Pickup         | pickup pop + HUD counter punch + pitch-varied chime + `0.15` trauma            |
| Player hit     | hitstop 70ms + `0.4` trauma + impact flash + rumble (180ms) + HUD pulse        |
| Enemy killed   | hitstop 40ms + `0.3` trauma + impact flash + pitch-varied boom                 |
| Boost / dash   | FOV punch +6° + stretch (1.15) + whoosh + light rumble                         |
| Jump / land    | stretch on takeoff, squash (0.9) on landing + step audio + `0.2` trauma on land |
| Explosion      | hitstop 90ms + `0.7` trauma + white overlay flash + FOV punch +8° + heavy rumble |

## Anti-Patterns

- Constant camera shake, or shake with no decay: nauseating and it hides the play field.
- Trauma added without the `trauma²` curve or the hard cap: small events feel violent, stacked events fling the camera.
- Shake written to the camera's own transform or to the transform the follow logic writes: the two fight, and the offset either vanishes or accumulates.
- Hitstop on every minor event: the game feels laggy instead of weighty. Reserve it for heavy contact.
- A second writer of `Time.timeScale`, or a time scale left below 1 after restart: pause and hitstop overwrite each other and the next run starts in slow motion.
- Feedback that blocks or delays input: never gate the primary verb behind an animation finishing.
- Feedback driven by `Time.deltaTime` or run from `FixedUpdate`: it freezes with the hitstop it is supposed to sell and steps at the physics rate. Effects driven by wall clock (`Time.realtimeSinceStartup`, `DateTime.Now`) ignore pause and the test hooks. Drive feedback from the feedback delta `ArenaGame` passes down.
- Squash-and-stretch on the physics root: colliders scale with it.
- Emission flash on a material whose `_EMISSION` keyword is off, or whose variant was stripped from the build: nothing shows.
- Per-event garbage in a hot path: a lambda or coroutine per hit, `renderer.material` or `GetComponent` inside `Tick`, string property names instead of cached `Shader.PropertyToID` ids.
- `UnityEngine.Random` or `System.Random` in any gameplay or effect path: it breaks the deterministic test hooks and screenshot baselines.

## Determinism

Route **all** randomness — pitch variance, spawn jitter, shake seeds — through `Game.Core.SeededRandom`, never `UnityEngine.Random`. Drive time-based effects (shake noise, ambient motion) from time accumulated out of the deltas `ArenaGame` passes down, not `Time.realtimeSinceStartup` or `DateTime.Now`. Reset every effect (`ShakeRig.Reset`, `Hitstop.Reset`, running tweens) on restart and from `SetState`. `SetPausedForScreenshot` must zero the feedback delta and stop rumble; `SetReducedMotion` must reach shake, FOV punch, and full-screen flashes. This keeps the `Seed`, `SetState`, `SetPausedForScreenshot`, and `SetReducedMotion` test hooks reproducible so visual baselines and bot playtests stay stable.
