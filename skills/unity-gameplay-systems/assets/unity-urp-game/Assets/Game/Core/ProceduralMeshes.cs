using System.Collections.Generic;
using UnityEngine;

namespace Game.Core
{
    /// <summary>
    /// Small code-built meshes for shapes Unity has no primitive for. Each call
    /// returns a new mesh; whoever creates one destroys it.
    /// </summary>
    public static class ProceduralMeshes
    {
        /// <summary>A flat-shaded pyramid pointing along +Z, base centred on the origin.</summary>
        public static Mesh Pyramid(float radius, float length, int sides)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var tip = new Vector3(0f, 0f, length);
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = RingPoint(radius, i, sides);
                Vector3 b = RingPoint(radius, i + 1, sides);
                AddTriangle(vertices, triangles, a, tip, b);
                AddTriangle(vertices, triangles, b, Vector3.zero, a);
            }
            return Build("Pyramid", vertices, triangles);
        }

        /// <summary>A flat-shaded gem: two pyramids sharing a base, standing on the Y axis.</summary>
        public static Mesh Gem(float radius, float halfHeight, int sides)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var top = new Vector3(0f, halfHeight, 0f);
            var bottom = new Vector3(0f, -halfHeight, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2f * i / sides;
                float a1 = Mathf.PI * 2f * (i + 1) / sides;
                var a = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                var b = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                AddTriangle(vertices, triangles, a, top, b);
                AddTriangle(vertices, triangles, b, bottom, a);
            }
            return Build("Gem", vertices, triangles);
        }

        /// <summary>A flat ring lying on the XZ plane, facing up.</summary>
        public static Mesh Ring(float innerRadius, float outerRadius, int segments)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.PI * 2f * i / segments;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices.Add(direction * innerRadius);
                vertices.Add(direction * outerRadius);
            }
            for (int i = 0; i < segments; i++)
            {
                int v = i * 2;
                triangles.Add(v);
                triangles.Add(v + 2);
                triangles.Add(v + 1);
                triangles.Add(v + 1);
                triangles.Add(v + 2);
                triangles.Add(v + 3);
            }
            return Build("Ring", vertices, triangles);
        }

        /// <summary>A smooth torus around the Y axis.</summary>
        public static Mesh Torus(float radius, float tubeRadius, int segments, int tubeSegments)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float u = Mathf.PI * 2f * i / segments;
                var centre = new Vector3(Mathf.Cos(u) * radius, 0f, Mathf.Sin(u) * radius);
                for (int j = 0; j <= tubeSegments; j++)
                {
                    float v = Mathf.PI * 2f * j / tubeSegments;
                    Vector3 outward = centre.normalized * Mathf.Cos(v) + Vector3.up * Mathf.Sin(v);
                    vertices.Add(centre + outward * tubeRadius);
                }
            }
            int ring = tubeSegments + 1;
            for (int i = 0; i < segments; i++)
            {
                for (int j = 0; j < tubeSegments; j++)
                {
                    int a = i * ring + j;
                    int b = a + ring;
                    triangles.Add(a);
                    triangles.Add(a + 1);
                    triangles.Add(b);
                    triangles.Add(b);
                    triangles.Add(a + 1);
                    triangles.Add(b + 1);
                }
            }
            return Build("Torus", vertices, triangles);
        }

        static Vector3 RingPoint(float radius, int index, int sides)
        {
            float angle = Mathf.PI * 2f * index / sides + Mathf.PI / sides;
            return new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
        }

        // Each triangle gets its own vertices, so RecalculateNormals shades it flat.
        static void AddTriangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        static Mesh Build(string name, List<Vector3> vertices, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
