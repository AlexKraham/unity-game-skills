using UnityEngine;

namespace Game.Systems
{
    /// <summary>Follows a target from a fixed offset with frame-rate-independent lag.</summary>
    public sealed class CameraRig
    {
        readonly Transform m_Rig;
        readonly Vector3 m_Offset;

        /// <param name="rig">The rig root. The camera sits below it, under a pivot that shake may move.</param>
        public CameraRig(Transform rig, Vector3 offset)
        {
            m_Rig = rig;
            m_Offset = offset;
        }

        public void SnapTo(Vector3 target)
        {
            m_Rig.position = target + m_Offset;
            m_Rig.LookAt(target + new Vector3(0f, 0.4f, 0f));
        }

        public void Update(float deltaTime, Vector3 target, float lag)
        {
            float factor = 1f - Mathf.Exp(-deltaTime / Mathf.Max(0.001f, lag));
            m_Rig.position = Vector3.Lerp(m_Rig.position, target + m_Offset, factor);
            m_Rig.LookAt(target + new Vector3(0f, 0.35f, 1.2f));
        }
    }
}
