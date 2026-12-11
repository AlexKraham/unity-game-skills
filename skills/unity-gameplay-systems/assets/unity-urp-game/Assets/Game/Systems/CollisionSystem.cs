using System.Collections.Generic;
using Game.Entities;
using UnityEngine;

namespace Game.Systems
{
    /// <summary>
    /// Arcade collision by distance on the ground plane. No physics engine: the
    /// rules stay exact and repeatable. See references/unity-physics.md for when
    /// a game should move to CharacterController or Rigidbody.
    /// </summary>
    public sealed class CollisionSystem
    {
        /// <summary>Collects every active pickup the player touches into <paramref name="collected"/>.</summary>
        public void CollectPickups(Vector3 playerPosition, IReadOnlyList<Pickup> pickups, float playerRadius, List<Pickup> collected)
        {
            collected.Clear();
            float reach = playerRadius + Pickup.Radius;
            for (int i = 0; i < pickups.Count; i++)
            {
                Pickup pickup = pickups[i];
                if (!pickup.Active) continue;
                Vector3 delta = playerPosition - pickup.Position;
                delta.y = 0f;
                if (delta.sqrMagnitude > reach * reach) continue;
                pickup.Collect();
                collected.Add(pickup);
            }
        }
    }
}
