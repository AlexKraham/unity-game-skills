using System;
using System.Collections;
using Game.Core;
using Game.Entities;
using GameSkills.Evidence;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Tests
{
    /// <summary>
    /// Loads the real scene and drives the game through its test hooks. The bot
    /// test is the template for a playtest: scripted intent in, an outcome asserted.
    /// </summary>
    public sealed class GameSmokeTests
    {
        ArenaGame m_Game;
        IGameTestHooks m_Hooks;

        [UnitySetUp]
        public IEnumerator LoadGame()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            Assert.IsNotNull(bootstrap, "Main scene has no GameBootstrap");
            m_Game = bootstrap.ArenaGame;
            m_Hooks = GameTestHooks.Current;
            Assert.AreSame(m_Game, m_Hooks, "the game did not register its test hooks");
        }

        [TearDown]
        public void RestoreTime()
        {
            Time.captureFramerate = 0;
        }

        [UnityTest]
        public IEnumerator StatesApplyAndUnknownStateThrows()
        {
            yield return m_Hooks.SetState(ArenaGame.StateComplete);
            GameDiagnostics complete = m_Hooks.GetDiagnostics();
            Assert.IsTrue(complete.complete);
            Assert.AreEqual(complete.targetScore, complete.score);
            Assert.AreEqual(ArenaGame.StateComplete, complete.state);

            yield return m_Hooks.SetState(ArenaGame.StateActivePlay);
            GameDiagnostics active = m_Hooks.GetDiagnostics();
            Assert.IsFalse(active.complete);
            Assert.AreEqual(0, active.score);
            Assert.AreEqual(8, active.targetScore);

            Assert.Throws<ArgumentException>(() => m_Hooks.SetState("no-such-state"));
        }

        [UnityTest]
        public IEnumerator SeedMakesAResetReproducible()
        {
            m_Hooks.SetReducedMotion(true);
            m_Hooks.Seed(7);
            yield return m_Hooks.SetState(ArenaGame.StateActivePlay);
            float first = m_Game.Pickups[0].Root.eulerAngles.y;

            m_Hooks.Seed(7);
            yield return m_Hooks.SetState(ArenaGame.StateActivePlay);
            Assert.AreEqual(first, m_Game.Pickups[0].Root.eulerAngles.y, 0.001f);

            m_Hooks.Seed(8);
            yield return m_Hooks.SetState(ArenaGame.StateActivePlay);
            Assert.AreNotEqual(first, m_Game.Pickups[0].Root.eulerAngles.y);
            m_Hooks.SetReducedMotion(false);
        }

        [UnityTest]
        public IEnumerator PausingForAScreenshotStopsTheSimulation()
        {
            yield return m_Hooks.SetState(ArenaGame.StateActivePlay);
            m_Game.Input = new ScriptedInput { Move = Vector2.right };
            m_Hooks.SetPausedForScreenshot(true);
            Vector3 position = m_Game.Player.Position;
            float elapsed = m_Game.Elapsed;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(position, m_Game.Player.Position);
            Assert.AreEqual(elapsed, m_Game.Elapsed);

            m_Hooks.SetPausedForScreenshot(false);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.Greater(m_Game.Player.Position.x, position.x);
        }

        [UnityTest]
        public IEnumerator BotCollectsEveryPickup()
        {
            // A fixed step per frame: the run is the same on a fast or slow machine.
            Time.captureFramerate = 60;
            m_Hooks.Seed(1);
            yield return m_Hooks.SetState(ArenaGame.StateActivePlay);
            m_Game.Input = new NearestPickupBot(m_Game);

            int completions = 0;
            m_Game.Events.RunCompleted += () => completions++;
            const int frameBudget = 60 * 45;
            int frames = 0;
            while (!m_Game.Complete && frames < frameBudget)
            {
                frames++;
                yield return null;
            }

            Assert.IsTrue(m_Game.Complete, $"bot collected {m_Game.Score}/{m_Game.Pickups.Count} in {frames} frames");
            Assert.AreEqual(1, completions);
            Assert.AreEqual(m_Game.Pickups.Count, m_Game.Score);
        }

        sealed class ScriptedInput : IGameInput
        {
            public Vector2 Move { get; set; }
            public bool DashHeld { get; set; }
        }

        /// <summary>Walks at the nearest pickup that is still active.</summary>
        sealed class NearestPickupBot : IGameInput
        {
            readonly ArenaGame m_Game;

            public NearestPickupBot(ArenaGame game)
            {
                m_Game = game;
            }

            public bool DashHeld => false;

            public Vector2 Move
            {
                get
                {
                    Vector3 from = m_Game.Player.Position;
                    Pickup nearest = null;
                    float best = float.MaxValue;
                    foreach (Pickup pickup in m_Game.Pickups)
                    {
                        if (!pickup.Active) continue;
                        float distance = (pickup.Position - from).sqrMagnitude;
                        if (distance >= best) continue;
                        best = distance;
                        nearest = pickup;
                    }
                    if (nearest == null) return Vector2.zero;
                    Vector3 to = nearest.Position - from;
                    return new Vector2(to.x, to.z).normalized;
                }
            }
        }
    }
}
