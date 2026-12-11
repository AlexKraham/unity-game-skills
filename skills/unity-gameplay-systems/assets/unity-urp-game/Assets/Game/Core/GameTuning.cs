using System;

namespace Game.Core
{
    /// <summary>The numbers worth tuning while playing. DebugTools edits them live.</summary>
    [Serializable]
    public sealed class GameTuning
    {
        public float speed = 5.8f;
        public float dashMultiplier = 1.75f;
        public float acceleration = 13f;
        public float cameraLag = 0.16f;
        /// <summary>Post exposure in stops.</summary>
        public float exposure = 0f;
    }

    public readonly struct ArenaBounds
    {
        public readonly float HalfWidth;
        public readonly float HalfDepth;

        public ArenaBounds(float halfWidth, float halfDepth)
        {
            HalfWidth = halfWidth;
            HalfDepth = halfDepth;
        }
    }
}
