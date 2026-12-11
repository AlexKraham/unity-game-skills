using System;
using Game.Core;
using UnityEngine;

namespace Game.Entities
{
    public sealed class Player : IDisposable
    {
        const float k_WallMargin = 0.8f;
        const float k_RestHeight = 0.06f;

        public readonly Transform Root;
        readonly Transform m_Visual;
        readonly Mesh m_NoseMesh;
        Vector3 m_Velocity;

        public Vector3 Position => Root.position;
        public Vector3 Velocity => m_Velocity;

        public Player(Transform parent, GameMaterials materials)
        {
            Root = new GameObject("Player").transform;
            Root.SetParent(parent, false);

            // Bob and squash go on the visual child, so the root stays where the rules think it is.
            m_Visual = new GameObject("Visual").transform;
            m_Visual.SetParent(Root, false);

            Material bodyMaterial = materials.Lit(Colors.Hex("#f5ba49"), 0.48f, 0.12f);
            Material accentMaterial = materials.Emissive(Colors.Hex("#48baa7"), Colors.Hex("#123f39") * 0.35f, 0.32f, 0.18f);

            // Unity's capsule is 2 tall and 1 wide; this one is 1.34 tall and 0.76 wide.
            GameObject body = Primitives.Create(PrimitiveType.Capsule, "Body", m_Visual, bodyMaterial);
            body.transform.localPosition = new Vector3(0f, 0.68f, 0f);
            body.transform.localScale = new Vector3(0.76f, 0.67f, 0.76f);

            m_NoseMesh = ProceduralMeshes.Pyramid(0.22f, 0.5f, 4);
            GameObject nose = Primitives.Create(m_NoseMesh, "Nose", m_Visual, accentMaterial);
            nose.transform.localPosition = new Vector3(0f, 0.68f, 0.33f);

            StabilizeVisuals();
        }

        /// <param name="animationTime">Time that drives idle motion; frozen under reduced motion.</param>
        public void Update(float deltaTime, float animationTime, IGameInput input, GameTuning tuning, ArenaBounds bounds)
        {
            Vector2 move = input.Move;
            float dash = input.DashHeld ? tuning.dashMultiplier : 1f;
            var targetVelocity = new Vector3(move.x, 0f, move.y) * (tuning.speed * dash);

            // Exponential smoothing: the same feel at any frame rate.
            float smoothing = 1f - Mathf.Exp(-tuning.acceleration * deltaTime);
            m_Velocity = Vector3.Lerp(m_Velocity, targetVelocity, smoothing);

            Vector3 position = Root.position + m_Velocity * deltaTime;
            position.x = Mathf.Clamp(position.x, -bounds.HalfWidth + k_WallMargin, bounds.HalfWidth - k_WallMargin);
            position.z = Mathf.Clamp(position.z, -bounds.HalfDepth + k_WallMargin, bounds.HalfDepth - k_WallMargin);
            position.y = 0f;
            Root.position = position;

            if (m_Velocity.sqrMagnitude > 0.001f)
                Root.rotation = Quaternion.Euler(0f, Mathf.Atan2(m_Velocity.x, m_Velocity.z) * Mathf.Rad2Deg, 0f);

            float bob = Mathf.Sin(animationTime * 9f) * Mathf.Min(m_Velocity.magnitude / 40f, 0.08f);
            m_Visual.localPosition = new Vector3(0f, k_RestHeight + bob, 0f);
        }

        public void Reset()
        {
            Root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            m_Velocity = Vector3.zero;
            StabilizeVisuals();
        }

        public void StabilizeVisuals()
        {
            m_Visual.localPosition = new Vector3(0f, k_RestHeight, 0f);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(m_NoseMesh);
        }
    }
}
