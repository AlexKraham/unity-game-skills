using GameSkills.Evidence;
using UnityEngine;

namespace Game.Core
{
    /// <summary>
    /// The one component in the scene. It creates the game, hands it Unity's
    /// frame callback and registers the test hooks. Everything the game makes is
    /// parented here, so unloading the scene removes it.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        public ArenaGame ArenaGame { get; private set; }

        void Awake()
        {
            Application.targetFrameRate = 60;
            ArenaGame = new ArenaGame(transform);
            GameTestHooks.Register(ArenaGame);
        }

        void Update()
        {
            ArenaGame.Tick(Time.deltaTime, Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            if (ArenaGame == null) return;
            GameTestHooks.Unregister(ArenaGame);
            ArenaGame.Dispose();
            ArenaGame = null;
        }
    }
}
