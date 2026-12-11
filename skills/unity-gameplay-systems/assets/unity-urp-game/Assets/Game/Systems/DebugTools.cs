using Game.Core;
using GameSkills.Evidence;
using UnityEngine;

namespace Game.Systems
{
    /// <summary>
    /// A tuning overlay for the Editor and development builds, toggled with F1.
    /// The component is disabled while hidden, so OnGUI costs nothing then.
    /// </summary>
    public sealed class DebugTools : MonoBehaviour
    {
        GameTuning m_Tuning;
        IGameTestHooks m_Hooks;
        RenderCounters m_Counters;
        Rect m_Window = new Rect(16f, 110f, 280f, 300f);
        bool m_Visible;
        bool m_HiddenForCapture;
        float m_SmoothedFrameTime = 1f / 60f;
        const int k_WindowId = 0x47414D45;

        public bool Allowed => Application.isEditor || Debug.isDebugBuild;

        /// <summary>Set by the overlay; the HUD reads it to show touch controls on a desktop.</summary>
        public bool ForceTouchControls { get; private set; }

        public void Init(GameTuning tuning, IGameTestHooks hooks)
        {
            m_Tuning = tuning;
            m_Hooks = hooks;
            enabled = false;
        }

        public void Toggle()
        {
            if (!Allowed) return;
            m_Visible = !m_Visible;
            Refresh();
        }

        public void SetHidden(bool hidden)
        {
            m_HiddenForCapture = hidden;
            Refresh();
        }

        void Refresh()
        {
            enabled = m_Visible && !m_HiddenForCapture;
        }

        void OnEnable()
        {
            m_Counters ??= new RenderCounters();
        }

        void OnDisable()
        {
            m_Counters?.Dispose();
            m_Counters = null;
        }

        void Update()
        {
            m_SmoothedFrameTime = Mathf.Lerp(m_SmoothedFrameTime, Time.unscaledDeltaTime, 0.05f);
        }

        void OnGUI()
        {
            m_Window = GUILayout.Window(k_WindowId, m_Window, DrawWindow, "Game tuning (F1)");
        }

        void DrawWindow(int id)
        {
            m_Tuning.speed = Slider("Speed", m_Tuning.speed, 2f, 14f);
            m_Tuning.dashMultiplier = Slider("Dash multiplier", m_Tuning.dashMultiplier, 1f, 3f);
            m_Tuning.acceleration = Slider("Acceleration", m_Tuning.acceleration, 4f, 22f);
            m_Tuning.cameraLag = Slider("Camera lag", m_Tuning.cameraLag, 0.02f, 0.8f);
            m_Tuning.exposure = Slider("Exposure (stops)", m_Tuning.exposure, -2f, 2f);
            ForceTouchControls = GUILayout.Toggle(ForceTouchControls, "Show touch controls");

            GUILayout.Space(6f);
            RenderCounts counts = m_Counters != null ? m_Counters.Read() : default;
            GameDiagnostics diagnostics = m_Hooks.GetDiagnostics();
            GUILayout.Label($"{1f / Mathf.Max(m_SmoothedFrameTime, 0.0001f):0} fps   {m_SmoothedFrameTime * 1000f:0.0} ms");
            GUILayout.Label($"draw calls {counts.drawCalls}   batches {counts.batches}");
            GUILayout.Label($"set pass {counts.setPassCalls}   triangles {counts.triangles}");
            GUILayout.Label($"state {diagnostics.state}   score {diagnostics.score}/{diagnostics.targetScore}");
            GUI.DragWindow();
        }

        static float Slider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value:0.00}", GUILayout.Width(150f));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.EndHorizontal();
            return value;
        }
    }
}
