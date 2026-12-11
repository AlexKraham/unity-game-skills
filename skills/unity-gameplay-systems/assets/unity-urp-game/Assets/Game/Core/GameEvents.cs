using System;
using UnityEngine;

namespace Game.Core
{
    /// <summary>
    /// What happened in the game, for systems that react without owning rules:
    /// VFX, audio, HUD feedback, analytics. Gameplay raises; presentation listens.
    /// </summary>
    public sealed class GameEvents
    {
        /// <summary>A pickup was collected: its index and where it was.</summary>
        public event Action<int, Vector3> PickupCollected;

        /// <summary>The player started holding dash.</summary>
        public event Action DashStarted;

        /// <summary>Every pickup is collected.</summary>
        public event Action RunCompleted;

        /// <summary>The run was reset to its start.</summary>
        public event Action RunReset;

        internal void RaisePickupCollected(int index, Vector3 position) => PickupCollected?.Invoke(index, position);
        internal void RaiseDashStarted() => DashStarted?.Invoke();
        internal void RaiseRunCompleted() => RunCompleted?.Invoke();
        internal void RaiseRunReset() => RunReset?.Invoke();
    }
}
