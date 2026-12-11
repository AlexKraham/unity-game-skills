using System;
using System.Collections;
using System.Collections.Generic;
using Game.Entities;
using Game.Systems;
using GameSkills.Evidence;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Core
{
    /// <summary>
    /// The game: it owns state and rules, builds the scene from code and updates
    /// every system in one explicit order. It also implements the deterministic
    /// test hooks that captures and bot playtests rely on.
    /// </summary>
    public sealed class ArenaGame : IGameTestHooks, IDisposable
    {
        public const string StateActivePlay = "active-play";
        public const string StateComplete = "complete";
        /// <summary>Active play with the touch controls shown, whatever the device.</summary>
        public const string StateTouchControls = "touch-controls";

        public static readonly ArenaBounds Bounds = new ArenaBounds(11f, 7f);
        const float k_PlayerRadius = 0.55f;
        static readonly Vector3 k_CameraOffset = new Vector3(0f, 9.5f, -9.5f);
        static readonly Vector2[] k_PickupPositions =
        {
            new Vector2(-8f, 4f), new Vector2(-3f, 5f), new Vector2(3f, 4.8f), new Vector2(8f, 3f),
            new Vector2(-7.5f, -3.5f), new Vector2(-1.5f, -4.7f), new Vector2(4.5f, -3.8f), new Vector2(8.2f, -1.4f),
        };

        public readonly GameTuning Tuning = new GameTuning();
        public readonly GameEvents Events = new GameEvents();

        readonly GameMaterials m_Materials;
        readonly Arena m_Arena;
        readonly Player m_Player;
        readonly List<Pickup> m_Pickups = new List<Pickup>();
        readonly List<Pickup> m_Collected = new List<Pickup>();
        readonly CollisionSystem m_Collision = new CollisionSystem();
        readonly CameraRig m_CameraRig;
        readonly Hud m_Hud;
        readonly AudioSystem m_Audio;
        readonly DebugTools m_DebugTools;
        readonly GameInput m_DeviceInput;
        readonly Mesh m_PickupCoreMesh;
        readonly Mesh m_PickupRingMesh;
        // Route ALL gameplay randomness through m_Random so Seed() keeps runs reproducible.
        readonly SeededRandom m_Random = new SeededRandom(1);

        IGameInput m_Input;
        string m_State = StateActivePlay;
        int m_Frame;
        float m_AnimationTime;
        bool m_Paused;
        bool m_ReducedMotion;
        bool m_WasDashing;
        bool m_StateWantsTouchControls;

        public int Score { get; private set; }
        public float Elapsed { get; private set; }
        public bool Complete { get; private set; }
        public Player Player => m_Player;
        public IReadOnlyList<Pickup> Pickups => m_Pickups;

        /// <summary>Where player intent comes from. Tests and bots replace it; null restores the devices.</summary>
        public IGameInput Input
        {
            get => m_Input;
            set => m_Input = value ?? m_DeviceInput;
        }

        public ArenaGame(Transform root)
        {
            m_Materials = new GameMaterials();
            m_Arena = new Arena(root, m_Materials, Bounds);
            m_Player = new Player(root, m_Materials);

            m_PickupCoreMesh = ProceduralMeshes.Gem(0.36f, 0.46f, 6);
            m_PickupRingMesh = ProceduralMeshes.Torus(0.58f, 0.028f, 32, 8);
            // An emission brighter than 1 is what the bloom threshold lets through.
            Material coreMaterial = m_Materials.Emissive(Colors.Hex("#48baa7"), Colors.Hex("#1fd9c0") * 1.6f, 0.28f, 0.1f);
            Material ringMaterial = m_Materials.Unlit(Colors.Hex("#f6f1df"));
            var pickupRoot = new GameObject("Pickups").transform;
            pickupRoot.SetParent(root, false);
            for (int i = 0; i < k_PickupPositions.Length; i++)
            {
                var position = new Vector3(k_PickupPositions[i].x, 0.8f, k_PickupPositions[i].y);
                m_Pickups.Add(new Pickup(i, position, pickupRoot, m_PickupCoreMesh, m_PickupRingMesh, coreMaterial, ringMaterial));
            }

            m_CameraRig = new CameraRig(m_Arena.CameraRigRoot, k_CameraOffset);
            m_Hud = new Hud(root);
            m_Audio = new AudioSystem(root);
            m_DeviceInput = new GameInput();
            m_Input = m_DeviceInput;

            var debugObject = new GameObject("Debug Tools");
            debugObject.transform.SetParent(root, false);
            m_DebugTools = debugObject.AddComponent<DebugTools>();
            m_DebugTools.Init(Tuning, this);

            ResetRun();
        }

        /// <summary>One frame of the game. The order here is the update order; nothing else updates itself.</summary>
        public void Tick(float deltaTime, float unscaledDeltaTime)
        {
            m_Frame++;
            if (m_DeviceInput.ToggleDebugPressed) m_DebugTools.Toggle();
            if (m_Paused) return;

            if (!Complete) Elapsed += deltaTime;
            // Reduced motion freezes ambient animation so screenshots are stable.
            float animationDelta = m_ReducedMotion ? 0f : deltaTime;
            m_AnimationTime += animationDelta;
            float animationTime = m_ReducedMotion ? 0f : m_AnimationTime;

            bool dashing = m_Input.DashHeld;
            if (dashing && !m_WasDashing) Events.RaiseDashStarted();
            m_WasDashing = dashing;

            m_Player.Update(deltaTime, animationTime, m_Input, Tuning, Bounds);
            for (int i = 0; i < m_Pickups.Count; i++) m_Pickups[i].Update(animationDelta, animationTime);

            m_Collision.CollectPickups(m_Player.Position, m_Pickups, k_PlayerRadius, m_Collected);
            for (int i = 0; i < m_Collected.Count; i++)
            {
                Pickup pickup = m_Collected[i];
                Score++;
                Events.RaisePickupCollected(pickup.Index, pickup.Position);
                m_Audio.Pickup(pickup.Index);
                m_Hud.FlashPickup();
            }

            if (!Complete && Score >= m_Pickups.Count)
            {
                Complete = true;
                m_State = StateComplete;
                Events.RaiseRunCompleted();
            }

            m_CameraRig.Update(deltaTime, m_Player.Position, Tuning.cameraLag);
            m_Arena.ColorAdjustments.postExposure.value = Tuning.exposure;
            m_Hud.SetTouchControlsVisible(m_StateWantsTouchControls || m_DebugTools.ForceTouchControls || Touchscreen.current != null);
            m_Hud.Update(Score, m_Pickups.Count, Elapsed, Complete, unscaledDeltaTime);
        }

        // --- Test hooks -----------------------------------------------------------

        public void Seed(int seed)
        {
            m_Random.Reseed(seed);
        }

        public IEnumerator SetState(string name)
        {
            // Checked here, not inside the routine, so an unknown name fails at the call.
            if (name != StateActivePlay && name != StateComplete && name != StateTouchControls)
                throw new ArgumentException("Unknown test state: " + name);
            return ApplyState(name);
        }

        IEnumerator ApplyState(string name)
        {
            ResetRun();
            m_StateWantsTouchControls = name == StateTouchControls;
            if (name == StateComplete) CompleteRun();
            m_State = name;
            RefreshPresentation();
            // One frame for transforms, layout and the touch controls to settle.
            yield return null;
        }

        public void SetPausedForScreenshot(bool paused)
        {
            m_Paused = paused;
        }

        public void SetReducedMotion(bool enabled)
        {
            m_ReducedMotion = enabled;
            m_Hud.SetReducedMotion(enabled);
            if (!enabled) return;
            m_Player.StabilizeVisuals();
            for (int i = 0; i < m_Pickups.Count; i++) m_Pickups[i].StabilizeVisuals();
        }

        public void HideDebugUi(bool hidden)
        {
            m_DebugTools.SetHidden(hidden);
        }

        public GameDiagnostics GetDiagnostics()
        {
            return new GameDiagnostics
            {
                frame = m_Frame,
                elapsed = Elapsed,
                state = m_State,
                score = Score,
                targetScore = m_Pickups.Count,
                complete = Complete,
                playerPosition = m_Player.Position,
                playerSpeed = m_Player.Velocity.magnitude,
            };
        }

        // --------------------------------------------------------------------------

        void ResetRun()
        {
            Score = 0;
            Elapsed = 0f;
            Complete = false;
            m_State = StateActivePlay;
            m_AnimationTime = 0f;
            m_WasDashing = false;
            m_Player.Reset();
            for (int i = 0; i < m_Pickups.Count; i++) m_Pickups[i].Reset(m_Random.Range(0f, 360f));
            Events.RaiseRunReset();
            RefreshPresentation();
        }

        void CompleteRun()
        {
            for (int i = 0; i < m_Pickups.Count; i++)
            {
                if (m_Pickups[i].Active) m_Pickups[i].Collect();
            }
            Score = m_Pickups.Count;
            Complete = true;
        }

        // Brings camera and HUD in line with state without advancing the simulation.
        void RefreshPresentation()
        {
            m_CameraRig.SnapTo(m_Player.Position);
            m_Hud.SetTouchControlsVisible(m_StateWantsTouchControls || m_DebugTools.ForceTouchControls || Touchscreen.current != null);
            m_Hud.Update(Score, m_Pickups.Count, Elapsed, Complete, 0f);
        }

        public void Dispose()
        {
            m_DeviceInput.Dispose();
            m_Hud.Dispose();
            m_Audio.Dispose();
            m_Player.Dispose();
            m_Arena.Dispose();
            m_Materials.Dispose();
            UnityEngine.Object.Destroy(m_PickupCoreMesh);
            UnityEngine.Object.Destroy(m_PickupRingMesh);
        }
    }
}
