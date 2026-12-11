using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameSkills.Vfx
{
    /// <summary>Shape of a sweeping slash or helical ribbon. Start from <see cref="Default"/> and change fields.</summary>
    public struct ArcRibbonOptions
    {
        public float RadiusStart;
        public float RadiusEnd;
        public float Width;
        /// <summary>Sweep in radians.</summary>
        public float ArcAngle;
        public float YStart;
        public float YEnd;
        /// <summary>Extra height at the middle of the sweep.</summary>
        public float YArch;
        /// <summary>Tilt of the ribbon's width out of the ground plane, in radians.</summary>
        public float BankAngle;
        /// <summary>Change in bank from tail to head, in radians.</summary>
        public float BankTwist;
        /// <summary>0 keeps full width to the ends; 1 pinches both ends to a point.</summary>
        public float WidthTaper;
        public int SegmentsU;
        public int SegmentsV;

        public static ArcRibbonOptions Default => new ArcRibbonOptions
        {
            RadiusStart = 2f,
            RadiusEnd = 2f,
            Width = 0.55f,
            ArcAngle = Mathf.PI * 1.65f,
            BankAngle = 0.35f,
            WidthTaper = 0.55f,
            SegmentsU = 72,
            SegmentsV = 4,
        };
    }

    /// <summary>
    /// Parametric VFX meshes with UVs aligned to motion: U runs along the length or angle, V across the width or
    /// radius, so one scrolling shader reads correctly on every shape. Build each mesh once and share it; the
    /// caller owns it and destroys it on teardown. Meshes stay readable so they also work as particle meshes.
    /// </summary>
    public static class VfxGeometry
    {
        /// <summary>
        /// Flat or cupped disc or ring in the XZ plane. U = angle [0, 1] (seamless), V = radius [0, 1].
        /// A small cupHeight lifts the rim off uneven ground.
        /// </summary>
        public static Mesh PolarRing(float innerRadius, float outerRadius, int thetaSegments = 96,
            int radialSegments = 12, float cupHeight = 0f)
        {
            thetaSegments = Mathf.Max(3, thetaSegments);
            radialSegments = Mathf.Max(1, radialSegments);
            int stride = thetaSegments + 1;
            var positions = new Vector3[stride * (radialSegments + 1)];
            var uvs = new Vector2[positions.Length];

            int k = 0;
            for (int ir = 0; ir <= radialSegments; ir++)
            {
                float v = ir / (float)radialSegments;
                float r = innerRadius + (outerRadius - innerRadius) * v;
                float y = cupHeight * v * v;
                for (int it = 0; it <= thetaSegments; it++)
                {
                    float u = it / (float)thetaSegments;
                    float angle = u * Mathf.PI * 2f;
                    positions[k] = new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
                    uvs[k] = new Vector2(u, v);
                    k++;
                }
            }

            return Finish("VfxPolarRing", positions, null, uvs, GridIndices(radialSegments, thetaSegments));
        }

        /// <summary>
        /// Sweeping slash or helical energy ribbon around the Y axis, with calligraphic width taper and banking.
        /// U = arc length [0, 1], V = width [0, 1].
        /// </summary>
        public static Mesh ArcRibbon(in ArcRibbonOptions options)
        {
            return BuildArcRibbon("VfxArcRibbon", options, false);
        }

        /// <summary>
        /// Conically flared crescent ring facing +Z, for muzzle blasts, thruster shock diamonds and boost rings.
        /// Parent it to the muzzle or thruster socket.
        /// </summary>
        public static Mesh MuzzleRing(float radius = 1f, float width = 0.42f, float arcAngle = Mathf.PI * 1.85f,
            int segmentsU = 64)
        {
            ArcRibbonOptions options = ArcRibbonOptions.Default;
            options.RadiusStart = radius;
            options.RadiusEnd = radius * 1.04f;
            options.Width = width;
            options.ArcAngle = arcAngle;
            options.BankAngle = 0.95f;
            options.SegmentsU = segmentsU;
            options.SegmentsV = 3;
            options.WidthTaper = 0.72f;
            return BuildArcRibbon("VfxMuzzleRing", options, true);
        }

        /// <summary>
        /// Open-bottom cupola with a slight flare at the base, which gives the depth contact rim a strong seam to
        /// light. U = azimuth [0, 1], V = base to apex [0, 1]. The base sits at y = 0.
        /// </summary>
        public static Mesh EnergyDome(float radius = 3.5f, int segmentsAround = 64, int segmentsUp = 32)
        {
            segmentsAround = Mathf.Max(3, segmentsAround);
            segmentsUp = Mathf.Max(2, segmentsUp);
            int stride = segmentsAround + 1;
            var positions = new Vector3[stride * (segmentsUp + 1)];
            var normals = new Vector3[positions.Length];
            var uvs = new Vector2[positions.Length];

            int k = 0;
            for (int ih = 0; ih <= segmentsUp; ih++)
            {
                float v = ih / (float)segmentsUp;
                float phi = (1f - v) * (Mathf.PI * 0.495f);
                float sinP = Mathf.Sin(phi);
                float cosP = Mathf.Cos(phi);
                float flare = 1f - v;
                float r = radius * (sinP * (1f + 0.05f * flare * flare * flare));
                float y = radius * 0.98f * cosP;

                for (int iw = 0; iw <= segmentsAround; iw++)
                {
                    float u = iw / (float)segmentsAround;
                    float theta = u * Mathf.PI * 2f;
                    float cosT = Mathf.Cos(theta);
                    float sinT = Mathf.Sin(theta);
                    positions[k] = new Vector3(cosT * r, y, sinT * r);
                    normals[k] = new Vector3(cosT * sinP, cosP, sinT * sinP);
                    uvs[k] = new Vector2(u, v);
                    k++;
                }
            }

            return Finish("VfxEnergyDome", positions, normals, uvs, GridIndices(segmentsUp, segmentsAround));
        }

        /// <summary>
        /// Tapered open cylinder from z = 0 to z = +length for lasers, lances and railguns. U = along the beam
        /// [0, 1], V = around it [0, 1] (seamless). Normals point outwards for the beam shader's view-facing core.
        /// </summary>
        public static Mesh Beam(float length = 1f, float radiusStart = 0.09f, float radiusEnd = 0.16f,
            int radialSegments = 16, int lengthSegments = 20)
        {
            return BuildTube("VfxBeam", length, radiusStart, radiusEnd, radialSegments, lengthSegments);
        }

        /// <summary>
        /// Open cone shell with its apex at the origin, opening along +Z, for breath, blast and shock cones.
        /// U = along the axis [0, 1], V = around it [0, 1]. Keep the full angle between 45 and 75 degrees for a
        /// readable wedge.
        /// </summary>
        public static Mesh ConeShell(float length = 4f, float angleDegrees = 60f, int radialSegments = 24,
            int lengthSegments = 8)
        {
            float half = Mathf.Clamp(angleDegrees, 1f, 170f) * 0.5f * Mathf.Deg2Rad;
            float endRadius = Mathf.Tan(half) * length;
            return BuildTube("VfxConeShell", length, 0f, endRadius, radialSegments, lengthSegments);
        }

        /// <summary>
        /// Twisting ribbon wrapped around a beam along +Z. U = along the beam [0, 1], V = across the ribbon.
        /// Pair one or two with a <see cref="Beam"/> core so the beam reads as a volume from any angle.
        /// </summary>
        public static Mesh BeamHelix(float length = 1f, float radius = 0.24f, float turns = 3.2f,
            float width = 0.14f, int segmentsU = 64)
        {
            segmentsU = Mathf.Max(2, segmentsU);
            var positions = new Vector3[(segmentsU + 1) * 2];
            var uvs = new Vector2[positions.Length];

            for (int iu = 0; iu <= segmentsU; iu++)
            {
                float u = iu / (float)segmentsU;
                float z = u * length;
                float angle = u * Mathf.PI * 2f * turns;
                float envelope = Mathf.Sin(u * Mathf.PI);
                float r = radius * (0.45f + 0.75f * envelope);
                float nx = Mathf.Cos(angle);
                float ny = Mathf.Sin(angle);
                float halfWidth = width * 0.5f * envelope;

                positions[iu * 2] = new Vector3(nx * (r - halfWidth), ny * (r - halfWidth), z);
                positions[iu * 2 + 1] = new Vector3(nx * (r + halfWidth), ny * (r + halfWidth), z);
                uvs[iu * 2] = new Vector2(u, 0f);
                uvs[iu * 2 + 1] = new Vector2(u, 1f);
            }

            return Finish("VfxBeamHelix", positions, null, uvs, StripIndices(segmentsU));
        }

        /// <summary>Unit quad in the XY plane facing -Z, UV [0, 1]. For billboards, sigils, puffs and glints.</summary>
        public static Mesh Quad(float width = 1f, float height = 1f)
        {
            float w = width * 0.5f;
            float h = height * 0.5f;
            var positions = new[]
            {
                new Vector3(-w, -h, 0f), new Vector3(-w, h, 0f), new Vector3(w, h, 0f), new Vector3(w, -h, 0f),
            };
            var normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            var uvs = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            return Finish("VfxQuad", positions, normals, uvs, new[] { 0, 1, 2, 0, 2, 3 });
        }

        /// <summary>Flat-shaded razor shard (a stretched octahedron) for crystal shatters, glass bursts and sparks.</summary>
        public static Mesh Shard()
        {
            var corners = new[]
            {
                new Vector3(0.19f, 0f, 0f), new Vector3(-0.19f, 0f, 0f),
                new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f),
                new Vector3(0f, 0f, 0.11f), new Vector3(0f, 0f, -0.11f),
            };
            var triangles = new[]
            {
                0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2,
                1, 4, 2, 1, 3, 4, 1, 5, 3, 1, 2, 5,
            };
            return FinishFlat("VfxShard", corners, triangles);
        }

        /// <summary>Flat-shaded rugged rock chunk (a warped icosahedron) for impacts and orbiting debris.</summary>
        public static Mesh DebrisChunk()
        {
            const float t = 1.618034f;
            var corners = new[]
            {
                new Vector3(-1f, t, 0f), new Vector3(1f, t, 0f), new Vector3(-1f, -t, 0f), new Vector3(1f, -t, 0f),
                new Vector3(0f, -1f, t), new Vector3(0f, 1f, t), new Vector3(0f, -1f, -t), new Vector3(0f, 1f, -t),
                new Vector3(t, 0f, -1f), new Vector3(t, 0f, 1f), new Vector3(-t, 0f, -1f), new Vector3(-t, 0f, 1f),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 p = corners[i].normalized * 0.45f;
                // Fixed warp, not random: every chunk mesh is identical, variety comes from instance transforms.
                float n = 0.78f + 0.34f * Mathf.Abs(Mathf.Sin(p.x * 7.3f + p.y * 11.1f + p.z * 5.7f));
                corners[i] = new Vector3(p.x * n * 1.15f, p.y * n * 0.62f, p.z * n * 0.95f);
            }
            var triangles = new[]
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            return FinishFlat("VfxDebrisChunk", corners, triangles);
        }

        /// <summary>
        /// Makes a GameObject that draws a VFX mesh with shadows, probes and motion vectors off. Dynamic strips
        /// write world-space vertices, so leave their object at the identity transform.
        /// </summary>
        public static MeshRenderer CreateRenderer(string name, Mesh mesh, Material material, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return renderer;
        }

        static Mesh BuildArcRibbon(string name, in ArcRibbonOptions o, bool faceForward)
        {
            int segsU = Mathf.Max(2, o.SegmentsU);
            int segsV = Mathf.Max(1, o.SegmentsV);
            int stride = segsV + 1;
            var positions = new Vector3[(segsU + 1) * stride];
            var uvs = new Vector2[positions.Length];

            int k = 0;
            for (int iu = 0; iu <= segsU; iu++)
            {
                float u = iu / (float)segsU;
                float theta = u * o.ArcAngle;
                float r = o.RadiusStart + (o.RadiusEnd - o.RadiusStart) * u;
                float radX = Mathf.Cos(theta);
                float radZ = Mathf.Sin(theta);
                float cx = radX * r;
                float cy = o.YStart + (o.YEnd - o.YStart) * u + Mathf.Sin(u * Mathf.PI) * o.YArch;
                float cz = radZ * r;

                float taper = 1f - o.WidthTaper * Mathf.Pow(Mathf.Abs(u * 2f - 1f), 2.2f);
                float halfWidth = o.Width * 0.5f * taper;

                float bank = o.BankAngle + o.BankTwist * (u - 0.5f);
                float cosB = Mathf.Cos(bank);
                float sinB = Mathf.Sin(bank);

                for (int iv = 0; iv <= segsV; iv++)
                {
                    float v = iv / (float)segsV;
                    float offset = (v - 0.5f) * 2f * halfWidth;
                    var p = new Vector3(cx + radX * cosB * offset, cy + sinB * offset, cz + radZ * cosB * offset);
                    // Stand the ring up so its axis, and the flare of its width, point along +Z.
                    positions[k] = faceForward ? new Vector3(p.x, -p.z, p.y) : p;
                    uvs[k] = new Vector2(u, v);
                    k++;
                }
            }

            return Finish(name, positions, null, uvs, GridIndices(segsU, segsV));
        }

        static Mesh BuildTube(string name, float length, float radiusStart, float radiusEnd, int radialSegments,
            int lengthSegments)
        {
            radialSegments = Mathf.Max(3, radialSegments);
            lengthSegments = Mathf.Max(1, lengthSegments);
            int stride = radialSegments + 1;
            var positions = new Vector3[(lengthSegments + 1) * stride];
            var normals = new Vector3[positions.Length];
            var uvs = new Vector2[positions.Length];

            // Tilt the normals by the taper so a cone shades as a cone.
            float slope = (radiusEnd - radiusStart) / Mathf.Max(1e-4f, length);
            float normalScale = 1f / Mathf.Sqrt(1f + slope * slope);

            int k = 0;
            for (int il = 0; il <= lengthSegments; il++)
            {
                float u = il / (float)lengthSegments;
                float r = radiusStart + (radiusEnd - radiusStart) * u;
                float z = u * length;
                for (int ir = 0; ir <= radialSegments; ir++)
                {
                    float v = ir / (float)radialSegments;
                    float angle = v * Mathf.PI * 2f;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    positions[k] = new Vector3(cos * r, sin * r, z);
                    normals[k] = new Vector3(cos * normalScale, sin * normalScale, -slope * normalScale);
                    uvs[k] = new Vector2(u, v);
                    k++;
                }
            }

            return Finish(name, positions, normals, uvs, GridIndices(lengthSegments, radialSegments));
        }

        // Two triangles per cell of a (rows + 1) by (columns + 1) vertex grid laid out row by row.
        static int[] GridIndices(int rows, int columns)
        {
            int stride = columns + 1;
            var indices = new int[rows * columns * 6];
            int k = 0;
            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < columns; col++)
                {
                    int a = row * stride + col;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    indices[k++] = a;
                    indices[k++] = c;
                    indices[k++] = b;
                    indices[k++] = b;
                    indices[k++] = c;
                    indices[k++] = d;
                }
            }
            return indices;
        }

        // Two triangles per segment of a strip with two vertices per point.
        static int[] StripIndices(int segments)
        {
            var indices = new int[segments * 6];
            int k = 0;
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2;
                indices[k++] = a;
                indices[k++] = a + 2;
                indices[k++] = a + 1;
                indices[k++] = a + 1;
                indices[k++] = a + 2;
                indices[k++] = a + 3;
            }
            return indices;
        }

        static Mesh Finish(string name, Vector3[] positions, Vector3[] normals, Vector2[] uvs, int[] indices)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(positions);
            mesh.SetUVs(0, uvs);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0);
            if (normals != null) mesh.SetNormals(normals);
            else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Splits every triangle so each face gets its own normal, and turns each face outwards. The shape must be
        // star-shaped around the origin.
        static Mesh FinishFlat(string name, Vector3[] corners, int[] triangles)
        {
            int count = triangles.Length;
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = new Vector2[count];
            var indices = new int[count];

            for (int i = 0; i < count; i += 3)
            {
                Vector3 a = corners[triangles[i]];
                Vector3 b = corners[triangles[i + 1]];
                Vector3 c = corners[triangles[i + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(normal, a + b + c) < 0f)
                {
                    Vector3 swap = b;
                    b = c;
                    c = swap;
                    normal = -normal;
                }
                normal = normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector3.up;

                positions[i] = a;
                positions[i + 1] = b;
                positions[i + 2] = c;
                normals[i] = normals[i + 1] = normals[i + 2] = normal;
                uvs[i] = new Vector2(0f, 0f);
                uvs[i + 1] = new Vector2(1f, 0f);
                uvs[i + 2] = new Vector2(0.5f, 1f);
                indices[i] = i;
                indices[i + 1] = i + 1;
                indices[i + 2] = i + 2;
            }

            return Finish(name, positions, normals, uvs, indices);
        }
    }

    /// <summary>
    /// Base for camera-facing strips that are rewritten every frame: two vertices per spine point, one dynamic
    /// mesh, one native vertex array allocated up front. Updating writes that array and uploads it; nothing is
    /// allocated. Vertices are in world space, so draw the mesh with an identity transform. Dispose it on teardown.
    /// </summary>
    public abstract class VfxStripMesh : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct StripVertex
        {
            public Vector3 Position;
            public Vector2 Uv;
        }

        static readonly VertexAttributeDescriptor[] s_Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 0),
        };

        const MeshUpdateFlags k_UpdateFlags =
            MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

        NativeArray<StripVertex> m_Vertices;
        Vector3 m_Min;
        Vector3 m_Max;

        /// <summary>Number of spine points. The strip has one fewer segments.</summary>
        public int PointCount { get; }

        /// <summary>The dynamic mesh. Assign it to a MeshFilter or draw it with Graphics.RenderMesh.</summary>
        public Mesh Mesh { get; private set; }

        protected VfxStripMesh(string name, int pointCount)
        {
            PointCount = Mathf.Clamp(pointCount, 2, 16000);
            int vertexCount = PointCount * 2;
            int indexCount = (PointCount - 1) * 6;

            m_Vertices = new NativeArray<StripVertex>(vertexCount, Allocator.Persistent);
            for (int i = 0; i < PointCount; i++)
            {
                float u = i / (float)(PointCount - 1);
                m_Vertices[i * 2] = new StripVertex { Uv = new Vector2(u, 0f) };
                m_Vertices[i * 2 + 1] = new StripVertex { Uv = new Vector2(u, 1f) };
            }

            var indices = new NativeArray<ushort>(indexCount, Allocator.Temp);
            int k = 0;
            for (int i = 0; i < PointCount - 1; i++)
            {
                int a = i * 2;
                indices[k++] = (ushort)a;
                indices[k++] = (ushort)(a + 2);
                indices[k++] = (ushort)(a + 1);
                indices[k++] = (ushort)(a + 1);
                indices[k++] = (ushort)(a + 2);
                indices[k++] = (ushort)(a + 3);
            }

            Mesh = new Mesh { name = name };
            Mesh.MarkDynamic();
            Mesh.SetVertexBufferParams(vertexCount, s_Layout);
            Mesh.SetVertexBufferData(m_Vertices, 0, 0, vertexCount, 0, k_UpdateFlags);
            Mesh.SetIndexBufferParams(indexCount, IndexFormat.UInt16);
            Mesh.SetIndexBufferData(indices, 0, 0, indexCount);
            Mesh.subMeshCount = 1;
            Mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles));
            indices.Dispose();
        }

        public void Dispose()
        {
            if (m_Vertices.IsCreated) m_Vertices.Dispose();
            if (Mesh != null)
            {
                CoreUtils.Destroy(Mesh);
                Mesh = null;
            }
        }

        protected void BeginWrite()
        {
            m_Min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            m_Max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        }

        /// <summary>Writes the two vertices of spine point i, extruded along side by halfWidth.</summary>
        protected void WritePoint(int i, Vector3 point, Vector3 side, float halfWidth)
        {
            float u = i / (float)(PointCount - 1);
            Vector3 offset = side * halfWidth;
            Vector3 left = point - offset;
            Vector3 right = point + offset;
            m_Vertices[i * 2] = new StripVertex { Position = left, Uv = new Vector2(u, 0f) };
            m_Vertices[i * 2 + 1] = new StripVertex { Position = right, Uv = new Vector2(u, 1f) };
            m_Min = Vector3.Min(m_Min, Vector3.Min(left, right));
            m_Max = Vector3.Max(m_Max, Vector3.Max(left, right));
        }

        /// <summary>Uploads the vertices and sets exact bounds, so the strip culls correctly without stale bounds.</summary>
        protected void EndWrite()
        {
            Mesh.SetVertexBufferData(m_Vertices, 0, 0, m_Vertices.Length, 0, k_UpdateFlags);
            var bounds = new Bounds();
            bounds.SetMinMax(m_Min, m_Max);
            Mesh.bounds = bounds;
        }

        /// <summary>Collapses the whole strip onto one point, which draws nothing.</summary>
        protected void Collapse(Vector3 point)
        {
            BeginWrite();
            for (int i = 0; i < PointCount; i++) WritePoint(i, point, Vector3.zero, 0f);
            EndWrite();
        }

        protected static Vector3 SideFacing(Vector3 tangent, Vector3 point, Vector3 cameraPosition, Vector3 fallback)
        {
            Vector3 toCamera = cameraPosition - point;
            toCamera = toCamera.sqrMagnitude < 1e-8f ? Vector3.up : toCamera.normalized;
            Vector3 side = Vector3.Cross(tangent, toCamera);
            return side.sqrMagnitude < 1e-8f ? fallback : side.normalized;
        }
    }

    /// <summary>Per-update shape of a lightning strip. Start from <see cref="Default"/>.</summary>
    public struct LightningOptions
    {
        /// <summary>Changes the bolt's path. Hold it for several frames to step the animation.</summary>
        public int Seed;
        /// <summary>Sideways displacement of the interior points, in world units.</summary>
        public float Jitter;
        public float WidthStart;
        public float WidthEnd;
        /// <summary>Extra height at the middle of the bolt.</summary>
        public float ArchY;

        public static LightningOptions Default => new LightningOptions
        {
            Seed = 1,
            Jitter = 0.55f,
            WidthStart = 0.14f,
            WidthEnd = 0.04f,
        };

        /// <summary>
        /// A seed that changes framesPerSecond times a second of effect time: crisp stepped arcs that do not
        /// shimmer at high refresh rates and replay identically from the same base seed.
        /// </summary>
        public static int SteppedSeed(int baseSeed, float effectTime, float framesPerSecond = 24f)
        {
            return VfxRandom.Combine(baseSeed, Mathf.FloorToInt(effectTime * framesPerSecond));
        }
    }

    /// <summary>
    /// Camera-facing jagged lightning ribbon between two points. The ends stay locked to the sockets; the
    /// interior drifts by a seeded random walk under a sine envelope.
    /// </summary>
    public sealed class VfxLightningStrip : VfxStripMesh
    {
        readonly Vector3[] m_Points;

        public VfxLightningStrip(int segments = 20) : base("VfxLightningStrip", Mathf.Max(2, segments) + 1)
        {
            m_Points = new Vector3[PointCount];
        }

        /// <summary>
        /// Rebuilds the bolt. Returns false, with the strip collapsed, when the ends coincide; hide the renderer
        /// in that case if the effect should not pay for the draw call.
        /// </summary>
        public bool Update(Vector3 start, Vector3 end, Vector3 cameraPosition, in LightningOptions options)
        {
            Vector3 direction = end - start;
            float length = direction.magnitude;
            if (length < 1e-4f)
            {
                Collapse(start);
                return false;
            }
            direction /= length;

            Vector3 right = Mathf.Abs(direction.y) < 0.92f
                ? Vector3.Cross(Vector3.up, direction).normalized
                : Vector3.Cross(Vector3.right, direction).normalized;
            Vector3 up = Vector3.Cross(direction, right).normalized;

            var random = new VfxRandom(options.Seed);
            int last = PointCount - 1;
            float driftRight = 0f;
            float driftUp = 0f;

            for (int i = 0; i <= last; i++)
            {
                float u = i / (float)last;
                float envelope = Mathf.Sin(u * Mathf.PI);
                if (i > 0 && i < last)
                {
                    driftRight = driftRight * 0.45f + random.NextSigned() * options.Jitter;
                    driftUp = driftUp * 0.45f + random.NextSigned() * options.Jitter;
                }
                else
                {
                    driftRight = 0f;
                    driftUp = 0f;
                }

                Vector3 p = Vector3.LerpUnclamped(start, end, u)
                    + right * (driftRight * envelope)
                    + up * (driftUp * envelope);
                p.y += options.ArchY * envelope;
                m_Points[i] = p;
            }

            BeginWrite();
            for (int i = 0; i <= last; i++)
            {
                Vector3 p = m_Points[i];
                Vector3 tangent = i < last ? m_Points[i + 1] - p : p - m_Points[i - 1];
                tangent = tangent.sqrMagnitude < 1e-8f ? direction : tangent.normalized;

                float u = i / (float)last;
                float halfWidth = (options.WidthStart + (options.WidthEnd - options.WidthStart) * u) * 0.5f;
                WritePoint(i, p, SideFacing(tangent, p, cameraPosition, right), halfWidth);
            }
            EndWrite();
            return true;
        }
    }

    /// <summary>
    /// Camera-facing ribbon trail for weapon swings, hands, missiles and thrusters. It keeps a fixed ring of
    /// past positions sampled at a fixed interval of effect time, so its length is a duration, not a frame count,
    /// and it shortens by itself when the anchor stops. U = 0 at the head, 1 at the tail; the width tapers to
    /// zero at the tail.
    /// </summary>
    public sealed class VfxRibbonTrail : VfxStripMesh
    {
        readonly Vector3[] m_History;
        int m_Head;
        float m_Accumulated;

        /// <summary>Seconds of effect time between stored samples. Trail duration = interval x (points - 1).</summary>
        public float SampleInterval = 1f / 60f;

        public VfxRibbonTrail(int maxPoints = 20) : base("VfxRibbonTrail", Mathf.Max(4, maxPoints))
        {
            m_History = new Vector3[PointCount];
        }

        /// <summary>
        /// Snaps the whole trail to one point. Call it on spawn, teleport, respawn and timeline scrub jumps, or
        /// the trail stretches across the arena.
        /// </summary>
        public void Reset(Vector3 origin)
        {
            for (int i = 0; i < PointCount; i++) m_History[i] = origin;
            m_Head = 0;
            m_Accumulated = 0f;
            Collapse(origin);
        }

        /// <summary>
        /// Moves the head and rebuilds the strip. Pass the effect delta: zero while paused keeps the trail
        /// frozen and still turns it to the camera.
        /// </summary>
        public void Push(Vector3 headPosition, Vector3 cameraPosition, float deltaTime, float headWidth = 0.22f)
        {
            Vector3 previousHead = m_History[m_Head];
            int steps = 0;
            if (deltaTime > 0f)
            {
                m_Accumulated += deltaTime;
                float interval = Mathf.Max(1e-4f, SampleInterval);
                steps = Mathf.Min((int)(m_Accumulated / interval), PointCount);
                m_Accumulated -= steps * interval;
                if (m_Accumulated > interval) m_Accumulated = 0f;
            }

            for (int j = 1; j <= steps; j++)
            {
                m_Head = (m_Head - 1 + PointCount) % PointCount;
                m_History[m_Head] = Vector3.LerpUnclamped(previousHead, headPosition, j / (float)steps);
            }
            m_History[m_Head] = headPosition;

            int last = PointCount - 1;
            BeginWrite();
            for (int i = 0; i <= last; i++)
            {
                Vector3 p = At(i);
                Vector3 tangent;
                if (i == 0) tangent = At(0) - At(1);
                else if (i == last) tangent = At(last - 1) - At(last);
                else tangent = At(i - 1) - At(i + 1);
                tangent = tangent.sqrMagnitude < 1e-8f ? Vector3.up : tangent.normalized;

                float u = i / (float)last;
                WritePoint(i, p, SideFacing(tangent, p, cameraPosition, Vector3.right), headWidth * 0.5f * (1f - u));
            }
            EndWrite();
        }

        // i = 0 is the head, i = PointCount - 1 the oldest sample.
        Vector3 At(int i) => m_History[(m_Head + i) % PointCount];
    }
}
