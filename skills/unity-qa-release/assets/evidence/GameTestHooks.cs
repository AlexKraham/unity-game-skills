using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GameSkills.Evidence
{
    /// <summary>
    /// Deterministic hooks a game exposes so captures, visual baselines and bot
    /// playtests are reproducible. Keep every hook real: a hook that silently
    /// does nothing produces screenshots that differ from run to run.
    /// </summary>
    public interface IGameTestHooks
    {
        /// <summary>Re-seed the game's random generator. All gameplay randomness must flow through it.</summary>
        void Seed(int seed);

        /// <summary>
        /// Put the game in a named state. The routine ends once the state is set
        /// up and its assets are ready; it throws for a name the game does not know.
        /// </summary>
        IEnumerator SetState(string name);

        /// <summary>Stop simulation and state transitions at once. Rendering continues.</summary>
        void SetPausedForScreenshot(bool paused);

        /// <summary>Hold ambient and idle motion at a rest pose without needing a simulation tick.</summary>
        void SetReducedMotion(bool enabled);

        /// <summary>Hide debug overlays before a capture.</summary>
        void HideDebugUi(bool hidden);

        /// <summary>A snapshot of game state for reports and assertions.</summary>
        GameDiagnostics GetDiagnostics();
    }

    /// <summary>What a game reports about itself. Add game-specific numbers with <see cref="Set"/>.</summary>
    [Serializable]
    public sealed class GameDiagnostics
    {
        public int frame;
        public float elapsed;
        public string state;
        public int score;
        public int targetScore;
        public bool complete;
        public Vector3 playerPosition;
        public float playerSpeed;
        public List<DiagnosticValue> values = new List<DiagnosticValue>();

        public GameDiagnostics Set(string name, double value)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].name != name) continue;
                values[i] = new DiagnosticValue { name = name, value = value };
                return this;
            }
            values.Add(new DiagnosticValue { name = name, value = value });
            return this;
        }
    }

    [Serializable]
    public struct DiagnosticValue
    {
        public string name;
        public double value;
    }

    /// <summary>Where the running game registers its hooks and where tools find them.</summary>
    public static class GameTestHooks
    {
        public static IGameTestHooks Current { get; private set; }

        public static bool IsRegistered => Current != null;

        public static void Register(IGameTestHooks hooks)
        {
            Current = hooks ?? throw new ArgumentNullException(nameof(hooks));
        }

        public static void Unregister(IGameTestHooks hooks)
        {
            if (ReferenceEquals(Current, hooks)) Current = null;
        }

        // Statics survive entering Play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Current = null;
        }
    }
}
