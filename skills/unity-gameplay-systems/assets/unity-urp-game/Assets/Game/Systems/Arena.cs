using System;
using Game.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Systems
{
    /// <summary>
    /// The level, camera, light and post-processing, all made in code. Ambient
    /// light and fog are the exception: they live in the scene asset, because a
    /// player build keeps only the fog variants its scenes use.
    /// </summary>
    public sealed class Arena : IDisposable
    {
        public readonly Camera Camera;
        /// <summary>The transform the camera rig moves and aims.</summary>
        public readonly Transform CameraRigRoot;
        /// <summary>Between rig and camera: shake and other additive offsets go here, so they never fight the follow.</summary>
        public readonly Transform ShakePivot;
        public readonly ColorAdjustments ColorAdjustments;

        readonly Texture2D m_FloorTexture;
        readonly Mesh m_MarkerMesh;
        readonly VolumeProfile m_Profile;

        public Arena(Transform parent, GameMaterials materials, ArenaBounds bounds)
        {
            Camera = BuildCamera(parent, out CameraRigRoot, out ShakePivot);
            BuildSun(parent);
            m_Profile = BuildPostProcessing(parent, out ColorAdjustments);

            var arena = new GameObject("Arena").transform;
            arena.SetParent(parent, false);

            m_FloorTexture = BuildFloorTexture();
            Material floorMaterial = materials.Lit(Colors.Hex("#2a2c25"), 0.72f, 0.02f, m_FloorTexture);
            floorMaterial.mainTextureScale = new Vector2(bounds.HalfWidth / 2f, bounds.HalfDepth / 2f);
            // Unity's plane is 10 units across.
            GameObject floor = Primitives.Create(PrimitiveType.Plane, "Floor", arena, floorMaterial, castShadows: false);
            floor.transform.localScale = new Vector3(bounds.HalfWidth * 2f / 10f, 1f, bounds.HalfDepth * 2f / 10f);

            Material railMaterial = materials.Lit(Colors.Hex("#d94f35"), 0.52f, 0.08f);
            var longRail = new Vector3(bounds.HalfWidth * 2f + 1f, 0.55f, 0.42f);
            var shortRail = new Vector3(0.42f, 0.55f, bounds.HalfDepth * 2f + 1f);
            Rail("Rail Far", arena, railMaterial, new Vector3(0f, 0.28f, bounds.HalfDepth + 0.24f), longRail);
            Rail("Rail Near", arena, railMaterial, new Vector3(0f, 0.28f, -bounds.HalfDepth - 0.24f), longRail);
            Rail("Rail Left", arena, railMaterial, new Vector3(-bounds.HalfWidth - 0.24f, 0.28f, 0f), shortRail);
            Rail("Rail Right", arena, railMaterial, new Vector3(bounds.HalfWidth + 0.24f, 0.28f, 0f), shortRail);

            m_MarkerMesh = ProceduralMeshes.Ring(0.68f, 0.72f, 48);
            GameObject marker = Primitives.Create(m_MarkerMesh, "Centre Marker", arena, materials.Unlit(Colors.Hex("#f5ba49")), castShadows: false);
            marker.transform.localPosition = new Vector3(0f, 0.018f, 0f);
        }

        static Camera BuildCamera(Transform parent, out Transform rig, out Transform shakePivot)
        {
            rig = new GameObject("Camera Rig").transform;
            rig.SetParent(parent, false);
            shakePivot = new GameObject("Shake Pivot").transform;
            shakePivot.SetParent(rig, false);

            var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            go.transform.SetParent(shakePivot, false);
            var camera = go.GetComponent<Camera>();
            camera.fieldOfView = 48f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 80f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Colors.Hex("#151713");
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            return camera;
        }

        static void BuildSun(Transform parent)
        {
            var go = new GameObject("Sun", typeof(Light));
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.LookRotation(new Vector3(5f, -9f, 6f));
            var sun = go.GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Colors.Hex("#fff1bf");
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
        }

        // Tone mapping first, then a bloom that only HDR-bright pixels reach.
        static VolumeProfile BuildPostProcessing(Transform parent, out ColorAdjustments colorAdjustments)
        {
            var go = new GameObject("Post Processing", typeof(Volume));
            go.transform.SetParent(parent, false);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Game Post Processing";

            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.4f);
            bloom.scatter.Override(0.6f);
            colorAdjustments = profile.Add<ColorAdjustments>();
            colorAdjustments.postExposure.Override(0f);

            var volume = go.GetComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            return profile;
        }

        static void Rail(string name, Transform parent, Material material, Vector3 position, Vector3 size)
        {
            GameObject rail = Primitives.Create(PrimitiveType.Cube, name, parent, material);
            rail.transform.localPosition = position;
            rail.transform.localScale = size;
        }

        // A dark tile with faint grid lines and a warm border, drawn pixel by pixel.
        static Texture2D BuildFloorTexture()
        {
            const int size = 256;
            Color32 baseColor = Colors.Hex("#282a24");
            Color32 line = Color.Lerp(Colors.Hex("#282a24"), Colors.Hex("#f6f1df"), 0.08f);
            Color32 border = Color.Lerp(Colors.Hex("#282a24"), Colors.Hex("#f5ba49"), 0.24f);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool onBorder = (x >= 7 && x <= 8) || (x >= size - 9 && x <= size - 8) ||
                                    (y >= 7 && y <= 8) || (y >= size - 9 && y <= size - 8);
                    bool inside = x >= 7 && x <= size - 8 && y >= 7 && y <= size - 8;
                    bool onLine = x % 32 == 0 || y % 32 == 0;
                    pixels[y * size + x] = onBorder && inside ? border : onLine ? line : baseColor;
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = "Floor Grid",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(m_FloorTexture);
            UnityEngine.Object.Destroy(m_MarkerMesh);
            UnityEngine.Object.Destroy(m_Profile);
        }
    }
}
