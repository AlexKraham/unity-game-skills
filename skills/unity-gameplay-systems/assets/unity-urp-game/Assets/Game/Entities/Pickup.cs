using Game.Core;
using UnityEngine;

namespace Game.Entities
{
    public sealed class Pickup
    {
        public const float Radius = 0.62f;
        const float k_HoverHeight = 0.78f;
        const float k_HoverRange = 0.16f;

        public readonly int Index;
        public readonly Transform Root;
        readonly Transform m_Core;
        readonly Vector3 m_Home;
        float m_Yaw;
        float m_CoreTilt;
        float m_RestYaw;

        public bool Active { get; private set; } = true;
        public Vector3 Position => Root.position;

        public Pickup(int index, Vector3 position, Transform parent, Mesh coreMesh, Mesh ringMesh, Material coreMaterial, Material ringMaterial)
        {
            Index = index;
            m_Home = position;
            Root = new GameObject("Pickup " + index).transform;
            Root.SetParent(parent, false);
            Root.position = position;

            m_Core = Primitives.Create(coreMesh, "Core", Root, coreMaterial).transform;
            Primitives.Create(ringMesh, "Ring", Root, ringMaterial, castShadows: false);
            StabilizeVisuals();
        }

        public void Update(float deltaTime, float animationTime)
        {
            if (!Active) return;
            m_Yaw += deltaTime * 103f;
            m_CoreTilt -= deltaTime * 69f;
            Apply(k_HoverHeight + Mathf.Sin(animationTime * 2.6f + Index) * k_HoverRange);
        }

        public void Collect()
        {
            Active = false;
            Root.gameObject.SetActive(false);
        }

        public void Reset(float restYawDegrees)
        {
            Active = true;
            Root.gameObject.SetActive(true);
            m_RestYaw = restYawDegrees;
            StabilizeVisuals();
        }

        /// <summary>The rest pose: what a screenshot shows under reduced motion.</summary>
        public void StabilizeVisuals()
        {
            m_Yaw = m_RestYaw;
            m_CoreTilt = 0f;
            Apply(k_HoverHeight + Mathf.Sin(Index) * k_HoverRange);
        }

        void Apply(float height)
        {
            Root.SetPositionAndRotation(new Vector3(m_Home.x, height, m_Home.z), Quaternion.Euler(0f, m_Yaw, 0f));
            m_Core.localRotation = Quaternion.Euler(m_CoreTilt, 0f, 0f);
        }
    }
}
