# Unity Physics

Unity ships its physics: PhysX for 3D (`Rigidbody`, `Collider`, `Physics`) and Box2D for 2D (`Rigidbody2D`, `Collider2D`, `Physics2D`). There is no engine to choose; the decision is how much of the built-in one a game hands its outcomes to. The simulation runs at a fixed timestep right after `FixedUpdate` and writes the transforms of the bodies it simulates.

API names below were checked against Unity 6000.5. Unity 6 renamed `Rigidbody.velocity` to `linearVelocity`, `drag` to `linearDamping`, `angularDrag` to `angularDamping`, and `PhysicMaterial` to `PhysicsMaterial`; older snippets need those edits.

## The ladder

Climb only as far as the game needs. Each rung up hands more of the outcome to the solver and adds tuning surface.

1. **No physics engine** — transforms moved by code, hits decided by distance and box tests in `CollisionSystem`. The starter ships this way. Arcade triggers, pickups, lanes, bullets, simple overlap tests, deterministic rails, endless runners, lane dodgers, transform-driven racers, sphere/box dogfights. Anywhere authored feel matters more than simulation. No colliders, no `Rigidbody`, nothing in `FixedUpdate`.
2. **Colliders and queries, no simulation** — level geometry and targets carry colliders, and code-driven movement asks questions with `Physics.Raycast`, `Physics.SphereCast`, and the overlap tests. Ground checks, line of sight, hitscan and swept projectiles, area damage, pointer picking. Outcomes are still authored.
3. **`CharacterController`** — a capsule your code moves with `Move`; it slides along colliders, climbs steps, and respects a slope limit. Platformers, first- and third-person characters, top-down characters among walls. Use it for characters unless ragdoll or being shoved by forces is actually wanted.
4. **`Rigidbody` simulation** — when objects must collide, roll, bounce, and stack on their own: mini golf, pool/snooker, pinball, marble racers, physics puzzles, rigid-body stacks, destructible props, thrown objects, high-speed bodies needing continuous collision detection, wheeled vehicles with `WheelCollider`.
5. **2D physics** — a 2D game climbs the same rungs with `Rigidbody2D` and `Collider2D` shapes. It is a separate engine: a 2D collider and a 3D collider never touch, a 3D raycast never hits a `BoxCollider2D`, and each side has its own layer collision matrix. Pick one per game and never mix them expecting interaction.

Rungs combine inside one game (a `CharacterController` hero, `Rigidbody` crates, query-based bullets), but every object has exactly one owner of its motion.

Never collide against detailed visual meshes. Use primitive colliders (`BoxCollider`, `SphereCollider`, `CapsuleCollider`), compound colliders (several primitives on children of one `Rigidbody`), a convex `MeshCollider` (`convex = true`) built from a simplified hull, a non-convex `MeshCollider` on a simplified mesh for static level geometry only, and explicit trigger volumes. Imported and generated models get their own collision proxies on the prefab root and keep `ModelImporter.addCollider` off (see `unity-3d-generator`). `GameObject.CreatePrimitive` attaches a collider to every primitive it makes: destroy it on pure visuals, or the scene fills with colliders nobody chose.

## Setup

Timestep and layer rules, once, from `GameBootstrap`:

```csharp
using UnityEngine;

public static class PhysicsSetup
{
    public static void Configure()
    {
        Time.fixedDeltaTime = 1f / 60f; // default 0.02 (50 Hz)
        Time.maximumDeltaTime = 0.1f;   // default 0.333; caps the fixed-step catch-up one slow frame can demand

        int pickup = Layer("Pickup");
        int enemy = Layer("Enemy");
        Physics.IgnoreLayerCollision(pickup, pickup);
        Physics.IgnoreLayerCollision(pickup, enemy);
    }

    public static int Layer(string name)
    {
        int layer = LayerMask.NameToLayer(name);
        if (layer < 0) throw new System.InvalidOperationException("Layer '" + name + "' is missing from Tags and Layers.");
        return layer;
    }
}
```

`FixedUpdate` runs zero or more times per rendered frame to keep up with game time; the simulation steps after each one. The `maximumDeltaTime` clamp is what keeps a frame spike or a backgrounded app from spiralling into a burst of catch-up steps. `Time.fixedDeltaTime` is game time, so `Time.timeScale` slows physics with everything else (hitstop in `game-feel.md`), and at scale 0 no fixed step runs.

Bodies and colliders, built from code like the rest of the starter's scene:

```csharp
using UnityEngine;

public static class BallFactory
{
    public static Rigidbody Create(Vector3 position, int layer, PhysicsMaterial surface)
    {
        var go = new GameObject("Ball") { layer = layer };
        go.transform.position = position;

        var collider = go.AddComponent<SphereCollider>();
        collider.radius = 0.5f;
        collider.sharedMaterial = surface;

        var body = go.AddComponent<Rigidbody>();
        body.mass = 1f;
        body.linearDamping = 0.25f;
        body.angularDamping = 0.5f;
        body.interpolation = RigidbodyInterpolation.Interpolate;                  // the camera follows it
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // only if it is fast enough to tunnel
        return body;
    }

    public static PhysicsMaterial CreateSurface() =>
        new PhysicsMaterial("Ball") { bounciness = 0.6f, dynamicFriction = 0.4f, staticFriction = 0.4f };
}
```

Read input every frame, apply it in the fixed step. A press lasts one rendered frame, so a fixed step that polls input directly misses it or sees it twice:

```csharp
using UnityEngine;

public sealed class BallMotor
{
    const float Acceleration = 30f;
    const float JumpSpeed = 6f;
    const float MaxSpeed = 12f;

    readonly Rigidbody body;
    Vector2 move;
    bool jumpQueued;

    public BallMotor(Rigidbody target)
    {
        body = target;
        body.maxLinearVelocity = MaxSpeed;
    }

    // Per-frame update: latch intents from GameInput.
    public void SetIntent(Vector2 moveAxis, bool jumpPressedThisFrame)
    {
        move = moveAxis;
        jumpQueued |= jumpPressedThisFrame;
    }

    // Fixed step: consume them.
    public void FixedTick()
    {
        body.AddForce(new Vector3(move.x, 0f, move.y) * Acceleration, ForceMode.Acceleration);
        if (jumpQueued)
        {
            body.AddForce(Vector3.up * JumpSpeed, ForceMode.VelocityChange);
            jumpQueued = false;
        }
    }
}
```

**One writer per transform.** A dynamic `Rigidbody`'s transform belongs to the simulation: steer it with forces or `linearVelocity`, never by assigning `transform.position` each frame. A kinematic body (`isKinematic = true`) belongs to your code: move it with `MovePosition` and `MoveRotation` inside the fixed step. Teleport either kind (restart, respawn) through `Rigidbody.position` and `rotation`, and zero `linearVelocity` and `angularVelocity` on a dynamic one. There is no manual mesh sync to write; if a mesh drifts from its body, something else is writing the transform.

**Interpolation.** Rendered frames and fixed steps do not line up, so a body the camera follows visibly stutters unless `interpolation` is `RigidbodyInterpolation.Interpolate`. Turn it on for the player and whatever the camera tracks, not for every prop. The camera reads `transform.position` (the interpolated pose) in the per-frame update; a camera that follows inside `FixedUpdate` stutters for the same reason.

**Fast bodies.** The default `CollisionDetectionMode.Discrete` lets a small fast body pass through thin geometry between steps. Continuous detection costs extra, so use it only where tunneling is real: `ContinuousDynamic` on the fast body sweeps against static and dynamic colliders, `Continuous` against static geometry only, and `ContinuousSpeculative` is cheaper and also valid on kinematic bodies at the price of occasional ghost contacts. Thicker walls and a `maxLinearVelocity` cap are free. A code-driven projectile (rung 2) cannot tunnel at all if each step is a cast from where it was to where it will be.

## Triggers, callbacks, and sensors

A trigger is a collider with `isTrigger = true`: it reports overlaps and blocks nothing. Whether a message arrives depends on the pair. This is the single most common trigger bug:

| Pair | Trigger messages (one collider is a trigger) | Collision messages (neither is) |
| --- | --- | --- |
| static collider + static collider | no | no |
| static collider + kinematic `Rigidbody` | yes | no |
| static collider + dynamic `Rigidbody` | yes | yes |
| kinematic + kinematic | yes | no |
| kinematic + dynamic | yes | yes |
| dynamic + dynamic | yes | yes |
| `CharacterController` + trigger collider | yes | no (it gets `OnControllerColliderHit` from its own `Move`) |

So: a trigger needs a `Rigidbody` on at least one side (kinematic is enough, and a `CharacterController` counts), and a collision message needs a dynamic one. Give a moving sensor its own kinematic `Rigidbody`. The pair's layers must also be enabled in the collision matrix, and the receiving script must sit on the GameObject that holds the `Rigidbody`, or on the collider's GameObject when there is none; a script on a visual child hears nothing.

```csharp
using System;
using UnityEngine;

public sealed class Sensor : MonoBehaviour
{
    public event Action<Collider> Entered;

    public static Sensor Create(string name, Vector3 position, float radius, int layer)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.position = position;
        var collider = go.AddComponent<SphereCollider>();
        collider.radius = radius;
        collider.isTrigger = true;
        return go.AddComponent<Sensor>();
    }

    void OnTriggerEnter(Collider other) => Entered?.Invoke(other);
}
```

The subscriber (the goal, the checkpoint, the damage zone's owner) decides what the overlap means and raises the typed `GameEvents` event. Messages arrive after the simulation step, on the fixed cadence, not once per rendered frame. Do not rely on an exit message when the object inside is deactivated or destroyed; clear the sensor's occupants yourself on despawn. In `OnCollisionEnter`, read `collision.GetContact(0)`, `relativeVelocity`, or `impulse` (good inputs for scaling hit feedback) and do not keep the `Collision` object: Unity reuses one instance across callbacks by default, and its `contacts` array property allocates.

## Layers and the collision matrix

Layers decide who can touch whom and what a query can see. They are project data (Project Settings > Tags and Layers, stored in `ProjectSettings/TagManager.asset`); code can assign `gameObject.layer` but cannot create a layer at runtime, so add the names to the project and commit the asset. A typical set: `Player`, `Enemy`, `Projectile`, `Pickup`, `Ground`, `Sensor`.

- The matrix defaults to everything-collides-with-everything. Turn pairs off in Project Settings > Physics or with `Physics.IgnoreLayerCollision(a, b)` at startup; a disabled pair produces neither contacts nor trigger messages. 2D has its own matrix and `Physics2D.IgnoreLayerCollision`.
- Per-collider exceptions use `Collider.excludeLayers` and `includeLayers` instead of inventing a layer per special case.
- Every query takes a layer mask. Build masks once with `LayerMask.GetMask("Ground", "Enemy")` (it takes a `params` array, so not per frame) and never query with the default all-layers mask.
- Queries hit triggers by default (`Physics.queriesHitTriggers`). Pass `QueryTriggerInteraction.Ignore` to ground checks and line-of-sight tests or they will stand on sensor volumes.

## Queries

`Physics.Raycast` and `Physics.SphereCast` with an `out RaycastHit` return the nearest hit and allocate nothing. The multi-hit forms that return arrays (`RaycastAll`, `OverlapSphere`) allocate on every call; in gameplay code use the buffer forms: `Physics.OverlapSphereNonAlloc`, `OverlapBoxNonAlloc`, `OverlapCapsuleNonAlloc`, `RaycastNonAlloc`, `SphereCastNonAlloc`. Each fills an array you own and returns the count.

```csharp
using UnityEngine;

public sealed class PhysicsQueries
{
    readonly Collider[] overlaps = new Collider[32];
    readonly int enemyMask;
    readonly int solidMask;

    public PhysicsQueries()
    {
        enemyMask = LayerMask.GetMask("Enemy");
        solidMask = LayerMask.GetMask("Ground", "Enemy");
    }

    // Area damage: returns how many entries of Overlap(i) are valid this call.
    public int EnemiesInRadius(Vector3 center, float radius)
    {
        // A count equal to the buffer length means hits were dropped: size the buffer for the worst case.
        return Physics.OverlapSphereNonAlloc(center, radius, overlaps, enemyMask, QueryTriggerInteraction.Ignore);
    }

    public Collider Overlap(int index) => overlaps[index];

    // Swept projectile: advances position by velocity * dt and stops at the first solid hit.
    public bool StepProjectile(ref Vector3 position, Vector3 velocity, float radius, float dt, out RaycastHit hit)
    {
        Vector3 step = velocity * dt;
        float distance = step.magnitude;
        if (distance > 0f)
        {
            Vector3 direction = step / distance;
            if (Physics.SphereCast(position, radius, direction, out hit, distance, solidMask, QueryTriggerInteraction.Ignore))
            {
                position += direction * hit.distance;
                return true;
            }
        }

        hit = default;
        position += step;
        return false;
    }
}
```

- `RaycastNonAlloc` and `SphereCastNonAlloc` fill the buffer in no particular order; sort by `distance` when order matters.
- A sphere cast does not report a collider the sphere already overlaps at its start; pair it with an overlap test when spawning inside geometry is possible.
- Queries see the poses from the last simulation step. After code moves a collider through its transform (a teleport, a restart), call `Physics.SyncTransforms()` before querying in the same frame; automatic syncing is off by default.
- A moving object that only needs to be found by queries still gets a kinematic `Rigidbody`, so PhysX tracks it as a moving body instead of static geometry that keeps relocating.
- Hundreds of casts per frame belong in the job-based batch forms (`RaycastCommand`, `SpherecastCommand`, `OverlapSphereCommand`, configured with `QueryParameters`), and that decision follows a profile, not a guess.

## CharacterController

`CharacterController` is its own capsule collider: no `Rigidbody`, no forces, no gravity. Your code owns velocity and calls `Move` once per frame from the per-frame update with the gameplay delta; a second call in the same frame can make `isGrounded` unreliable, because that flag describes only the last `Move`.

```csharp
using UnityEngine;

public sealed class CharacterMotor
{
    const float Gravity = -25f;
    const float JumpSpeed = 8f;
    const float GroundStick = -2f; // small downward speed keeps isGrounded true on slopes and steps

    readonly CharacterController controller;
    float verticalSpeed;

    public CharacterMotor(CharacterController target) => controller = target;

    public bool Grounded => controller.isGrounded;

    // planarVelocity: authored run speed and direction. platformVelocity: velocity of the platform underfoot, or zero.
    public void Tick(Vector3 planarVelocity, bool jumpPressed, Vector3 platformVelocity, float dt)
    {
        if (controller.isGrounded) verticalSpeed = jumpPressed ? JumpSpeed : GroundStick;
        verticalSpeed += Gravity * dt;
        Vector3 velocity = planarVelocity + platformVelocity;
        velocity.y += verticalSpeed;

        CollisionFlags flags = controller.Move(velocity * dt);
        if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f; // bumped a ceiling
    }
}
```

- Tune `slopeLimit`, `stepOffset`, `skinWidth`, `radius`, and `height` to the character's scale instead of scaling the transform.
- It does not push dynamic bodies. Apply a push yourself in `OnControllerColliderHit` when crates should move.
- Teleporting by assigning the transform is overwritten by the controller's own position. Disable the controller, set the transform, enable it again.
- Coyote time and jump buffering sit on top of `Grounded` and the latched jump press; they are timers in the motor, not physics settings.

## Moving platforms

A platform is a kinematic `Rigidbody` (`isKinematic = true`, interpolation on when the player rides it) whose owner calls `MovePosition(target)` once per fixed step, with `target` computed from accumulated fixed time. Moved that way it has a velocity, pushes dynamic bodies, and carries them by friction. Moved through its transform it only teleports: the mesh moves, and bodies on top are left behind or tunnel through.

A `CharacterController` does not inherit platform motion. Have the platform's owner publish its velocity (`(target - body.position) / fixedDt`, taken before the move), find the platform under the character with a short downward cast, and pass that velocity to the motor, as `CharacterMotor.Tick` above expects. Scripted obstacles, doors, crushers, and elevators follow the same pattern.

## Vehicles

`WheelCollider` simulates suspension and tire friction for one wheel. Put one per wheel on children of the vehicle's `Rigidbody`, drive `motorTorque`, `brakeTorque`, and `steerAngle` (degrees) in the fixed step, place the visual wheels from `GetWorldPose`, and lower `Rigidbody.centerOfMass` so the car does not roll over in corners. It is a simulation rung: handling comes out of mass, spring, damper, and friction curves, and it takes real tuning time.

Arcade vehicles rarely want that. Combine kinematic control logic with collision response rather than relying on raw rigid-body simulation: a body driven by authored acceleration, grip, and drift curves, with casts for ground height and walls.

## 2D

The 2D engine mirrors the 3D one under different names, and the rules above carry over:

| 3D | 2D |
| --- | --- |
| `Rigidbody`, `isKinematic` | `Rigidbody2D`, `bodyType` (`RigidbodyType2D.Dynamic`, `Kinematic`, `Static`) |
| `BoxCollider`, `SphereCollider`, `CapsuleCollider` | `BoxCollider2D`, `CircleCollider2D`, `CapsuleCollider2D`; `CompositeCollider2D` merges tile colliders |
| `linearVelocity`, `linearDamping`, `Physics.gravity` | same names on `Rigidbody2D`, plus per-body `gravityScale`; `Physics2D.gravity` |
| `RigidbodyInterpolation.Interpolate` | `RigidbodyInterpolation2D.Interpolate` |
| `CollisionDetectionMode.ContinuousDynamic` | `CollisionDetectionMode2D.Continuous` |
| `OnTriggerEnter(Collider)`, `OnCollisionEnter(Collision)` | `OnTriggerEnter2D(Collider2D)`, `OnCollisionEnter2D(Collision2D)` |
| `Physics.OverlapSphereNonAlloc`, `Physics.Raycast` | `Physics2D.OverlapCircle` and `Physics2D.Raycast` overloads that take a `ContactFilter2D` and a results array or list |
| `PhysicsMaterial` | `PhysicsMaterial2D` |

There is no 2D `CharacterController`. A platformer character is a kinematic `Rigidbody2D` moved in the fixed step (`MovePosition`, or `Rigidbody2D.Slide` for move-and-slide) with casts for ground and walls, or a dynamic body with rotation frozen when it should be shoved around. One-way platforms use `PlatformEffector2D`. A side-scroller rendered in 3D may instead use 3D physics with the depth axis frozen through `Rigidbody.constraints`; that is still one engine per game.

## Architecture

- Physics ownership lives in one system (`Systems/CollisionSystem`, or a `PhysicsWorld` beside it), never in rendering or UI code. When a game moves up a rung, keep `CollisionSystem`'s interface and change what is behind it.
- The orchestrator (`ArenaGame` in the starter) keeps its single explicit update order. `GameBootstrap` gains one `FixedUpdate` that calls a fixed-step tick on it, which steps the fixed-step systems in a fixed order. Do not scatter `FixedUpdate` and `Update` across entity scripts.
- Order within a frame: fixed tick (consume latched intents, apply forces, move kinematic bodies) → simulation → trigger and collision messages → per-frame update (read input, game state, `GameEvents`) → VFX/camera/UI → render.
- Callbacks record what happened; game state changes at a known point in the orchestrator's update. Scoring that mutates inside `OnTriggerEnter` depends on PhysX's callback order.
- Entities own their body's GameObject and remove or reset it on restart. `Destroy` takes effect at the end of the frame, so deactivate the object first (`SetActive(false)`) to take its collider out of this frame's contacts and queries.
- Kinematic bodies for moving platforms and scripted obstacles; triggers for pickups, goals, holes, portals, checkpoints, damage zones.
- Keep a debug view for colliders, body counts, contact pairs, and velocity: the editor's Physics Debugger window, gizmos for query volumes, and counters in `DebugTools` (see `unity-debug-profiler`).
- Let resting bodies sleep, and deactivate or destroy what left play, so stale simulation state does not pile up.

## Tuning

Tune in real units, with named constants: one unit is one meter, mass is kilograms, and `Physics.gravity` defaults to -9.81 on Y. Bodies a few centimeters or hundreds of meters across simulate badly; scale the scene, not the gravity. Set friction and bounciness (`PhysicsMaterial`, with its `frictionCombine` and `bounceCombine` modes), damping, mass, gravity use, and layers explicitly.

- Balls, mini-golf, pool, pinball: PhysX has no rolling friction, so `angularDamping` and `linearDamping` do that job. Then tune bounciness, cushion bounce, hole capture (a trigger plus a speed threshold, not a physical cup), and `maxLinearVelocity`. `Physics.bounceThreshold` (2 m/s by default) kills bounce on slow impacts, and `Physics.sleepThreshold` decides when a creeping ball stops; `maxAngularVelocity` caps spin.
- Arcade vehicles: see Vehicles above.
- Character controllers: `CharacterController`, or a capsule `Rigidbody` with `RigidbodyConstraints.FreezeRotation` and velocity set by code — unless ragdoll is actually wanted.

## Determinism and tests

PhysX repeats a result on the same build and machine when the bodies are created in the same order and stepped through the same sequence of timesteps. It is not deterministic across platforms, CPU architectures, or Unity versions, and a variable frame rate changes how many fixed steps fall in each frame.

- Keep gameplay-critical outcomes out of emergent physics when replays, bot playtests, or tests must be exact. Decide score, win, and fail with authored checks (a trigger crossing, a threshold with margin), not by where a stack happens to settle.
- Random impulses, spawn offsets, and scatter go through `SeededRandom`.
- Assert physics results with tolerances, and compare outcomes ("ball in hole within 3 seconds") rather than positions.
- While `SetPausedForScreenshot` holds `Time.timeScale` at 0 (through the single time-scale owner in `game-feel.md`), no fixed step runs, so bodies hold their pose while rendering continues.

A test can step the simulation itself instead of waiting for frames. In script mode Unity no longer steps physics on its own, and `Physics.Simulate` does not call anyone's `FixedUpdate`, so the loop runs the game's fixed tick too:

```csharp
using UnityEngine;

public static class PhysicsStepper
{
    public static void Run(BallMotor motor, int steps)
    {
        SimulationMode previous = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        float dt = Time.fixedDeltaTime;
        for (int i = 0; i < steps; i++)
        {
            motor.FixedTick();
            Physics.Simulate(dt);
        }

        Physics.simulationMode = previous;
    }
}
```

2D has the same switch: `Physics2D.simulationMode`, `SimulationMode2D.Script`, `Physics2D.Simulate`. Leave the running game on `SimulationMode.FixedUpdate`.

## Failure modes

Forces applied in the per-frame update make speed depend on frame rate · presses polled in `FixedUpdate` get dropped · a body moved through its transform fights the simulation, and a camera following a non-interpolated body stutters · bodies survive a restart · a `MeshCollider` on a detailed or generated mesh makes collision slow or wrong · fast projectiles tunnel on `Discrete` · triggers fire nothing because neither side has a `Rigidbody`, the layer pair is off, or the script is on the wrong GameObject · kinematic platforms move visually but not physically · `CreatePrimitive` visuals leave stray colliders · ground checks land on trigger volumes · allocating queries run every frame · 2D and 3D colliders are expected to meet.

Report the rung used (none, queries, `CharacterController`, `Rigidbody`, 2D), body and collider counts, fixed timestep and maximum delta, collider strategy (which proxies stand in for which meshes), interpolated bodies, continuous-detection bodies and their mode, triggers, and the layers and collision-matrix pairs when physics is in scope.
