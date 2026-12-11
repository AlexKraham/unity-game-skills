using System;
using Unity.Profiling;

namespace GameSkills.Evidence
{
    /// <summary>Render statistics of the last rendered frame. A value of -1 means the counter is unavailable.</summary>
    [Serializable]
    public struct RenderCounts
    {
        public long drawCalls;
        public long batches;
        public long setPassCalls;
        public long triangles;
        public long vertices;
    }

    /// <summary>
    /// Reads Unity's render counters through <see cref="ProfilerRecorder"/>. They are
    /// available in the Editor and in development builds; a release build reports -1.
    /// A recorder reports the previous completed frame, so read one frame after rendering.
    /// </summary>
    public sealed class RenderCounters : IDisposable
    {
        // Older Editors publish one total; newer ones publish a counter per draw path.
        static readonly string[] k_DrawCallParts =
        {
            "Standard Draw Calls Count", "Standard Instanced Draw Calls Count", "Standard Indirect Draw Calls Count",
            "SRP Batcher Draw Calls Count", "BRG Draw Calls Count", "BRG Indirect Draw Calls Count",
            "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count",
        };
        static readonly string[] k_BatchParts = { "Static Batches Count", "Dynamic Batches Count", "Instanced Batches Count" };

        readonly Counter m_DrawCalls = new Counter("Draw Calls Count", k_DrawCallParts);
        readonly Counter m_Batches = new Counter("Batches Count", k_BatchParts);
        readonly Counter m_SetPassCalls = new Counter("SetPass Calls Count");
        readonly Counter m_Triangles = new Counter("Triangles Count");
        readonly Counter m_Vertices = new Counter("Vertices Count");

        public RenderCounts Read()
        {
            return new RenderCounts
            {
                drawCalls = m_DrawCalls.Read(),
                batches = m_Batches.Read(),
                setPassCalls = m_SetPassCalls.Read(),
                triangles = m_Triangles.Read(),
                vertices = m_Vertices.Read(),
            };
        }

        public void Dispose()
        {
            m_DrawCalls.Dispose();
            m_Batches.Dispose();
            m_SetPassCalls.Dispose();
            m_Triangles.Dispose();
            m_Vertices.Dispose();
        }

        sealed class Counter : IDisposable
        {
            ProfilerRecorder m_Total;
            readonly ProfilerRecorder[] m_Parts;

            public Counter(string total, params string[] parts)
            {
                m_Total = ProfilerRecorder.StartNew(ProfilerCategory.Render, total);
                m_Parts = new ProfilerRecorder[m_Total.Valid ? 0 : parts.Length];
                for (int i = 0; i < m_Parts.Length; i++)
                    m_Parts[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, parts[i]);
            }

            public long Read()
            {
                if (m_Total.Valid) return m_Total.LastValue;
                long sum = 0;
                bool any = false;
                for (int i = 0; i < m_Parts.Length; i++)
                {
                    if (!m_Parts[i].Valid) continue;
                    any = true;
                    sum += m_Parts[i].LastValue;
                }
                return any ? sum : -1;
            }

            public void Dispose()
            {
                m_Total.Dispose();
                for (int i = 0; i < m_Parts.Length; i++) m_Parts[i].Dispose();
            }
        }
    }
}
