using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Core
{
    /// <summary>Creates render-only objects: no colliders, explicit shadow flags.</summary>
    public static class Primitives
    {
        public static GameObject Create(PrimitiveType type, string name, Transform parent, Material material, bool castShadows = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            // CreatePrimitive adds a collider. This game collides by distance, so drop it.
            Object.Destroy(go.GetComponent<Collider>());
            Setup(go.GetComponent<MeshRenderer>(), material, castShadows);
            return go;
        }

        public static GameObject Create(Mesh mesh, string name, Transform parent, Material material, bool castShadows = true)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            Setup(go.GetComponent<MeshRenderer>(), material, castShadows);
            return go;
        }

        static void Setup(MeshRenderer renderer, Material material, bool castShadows)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }
    }
}
