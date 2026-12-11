namespace Game.Core
{
    /// <summary>
    /// Deterministic seeded generator (mulberry32). Route ALL gameplay randomness
    /// through one of these, never UnityEngine.Random, so the Seed test hook keeps
    /// screenshots and bot playtests reproducible.
    /// </summary>
    public sealed class SeededRandom
    {
        uint m_State;

        public SeededRandom(int seed)
        {
            Reseed(seed);
        }

        public void Reseed(int seed)
        {
            m_State = unchecked((uint)seed);
        }

        /// <summary>The next 32 random bits.</summary>
        public uint NextUInt()
        {
            unchecked
            {
                m_State += 0x6D2B79F5u;
                uint t = m_State;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return t ^ (t >> 14);
            }
        }

        /// <summary>A value in [0, 1).</summary>
        public float NextFloat()
        {
            // 24 bits fit a float exactly, so the result never rounds up to 1.
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        /// <summary>A value in [min, max).</summary>
        public float Range(float min, float max)
        {
            return min + (max - min) * NextFloat();
        }

        /// <summary>An integer in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
        }
    }
}
