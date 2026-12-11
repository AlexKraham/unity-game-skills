using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace GameSkills.Vfx
{
    /// <summary>Graphic motif of a 1-3 frame impact frame.</summary>
    public enum ImpactFrameMode
    {
        /// <summary>Shattered clockwork dial inversion.</summary>
        ClockworkDial = 0,
        /// <summary>Diagonal dimension-cut slash inversion.</summary>
        SlashCut = 1,
        /// <summary>Pitch-black solar eclipse corona.</summary>
        EclipseCorona = 2,
        /// <summary>Shattered Voronoi crystal fracture.</summary>
        CrystalFracture = 3,
        /// <summary>High-voltage inverted RGB scan glitch.</summary>
        ScanGlitch = 4,
    }

    public enum ImpactPostQuality
    {
        /// <summary>Every optical mode.</summary>
        Full,
        /// <summary>Shockwave, chromatic punch, colour wash and flash only. For mid-tier mobile.</summary>
        Lite,
    }

    /// <summary>
    /// The game-facing side of the optical impact pass. Trigger one-shots (shockwave, chromatic punch, flash,
    /// colour wash, impact frame) and set sustained fields (heat haze, bubble, black hole); the renderer feature
    /// reads the result each frame.
    ///
    /// Every one-shot is a pure function of the accumulated effect time passed to <see cref="Tick"/>, never of
    /// the engine clock. Freeze the time and the frame holds; scrub it with <see cref="SetTime"/> and the same
    /// frame comes back. While nothing is active the feature does not enqueue its pass at all.
    /// </summary>
    public static class ImpactPost
    {
        struct OneShot
        {
            public float Start;
            public float Duration;
            public float Amount;

            public void Fire(float now, float amount, float duration)
            {
                Start = now;
                Amount = amount;
                Duration = Mathf.Max(0f, duration);
            }

            /// <summary>0 to 1 while running, -1 otherwise.</summary>
            public float Progress(float now)
            {
                float age = now - Start;
                if (Duration <= 0f || Amount <= 0f || age < 0f || age >= Duration) return -1f;
                return age / Duration;
            }
        }

        internal struct Channels
        {
            public float ShockProgress;
            public float ShockStrength;
            public float Chroma;
            public float Flash;
            public float ColorWash;
            public float HeatHaze;
            public float BubbleDistort;
            public float BubbleRadius;
            public float BlackHoleMass;
            public float BlackHoleRadius;
            public float ImpactFrame;

            public float Sum => ShockStrength + Chroma + Flash + ColorWash + HeatHaze + BubbleDistort
                + BlackHoleMass + ImpactFrame;
        }

        static readonly int s_TimeId = Shader.PropertyToID("_VfxPostTime");
        static readonly int s_AspectId = Shader.PropertyToID("_VfxPostAspect");
        static readonly int s_TargetUVId = Shader.PropertyToID("_VfxPostTargetUV");
        static readonly int s_ShockProgressId = Shader.PropertyToID("_VfxPostShockProgress");
        static readonly int s_ShockStrengthId = Shader.PropertyToID("_VfxPostShockStrength");
        static readonly int s_ChromaId = Shader.PropertyToID("_VfxPostChroma");
        static readonly int s_FlashId = Shader.PropertyToID("_VfxPostFlash");
        static readonly int s_ColorWashId = Shader.PropertyToID("_VfxPostColorWash");
        static readonly int s_WashColorAId = Shader.PropertyToID("_VfxPostWashColorA");
        static readonly int s_WashColorBId = Shader.PropertyToID("_VfxPostWashColorB");
        static readonly int s_HeatHazeId = Shader.PropertyToID("_VfxPostHeatHaze");
        static readonly int s_BubbleDistortId = Shader.PropertyToID("_VfxPostBubbleDistort");
        static readonly int s_BubbleRadiusId = Shader.PropertyToID("_VfxPostBubbleRadius");
        static readonly int s_BlackHoleMassId = Shader.PropertyToID("_VfxPostBlackHoleMass");
        static readonly int s_BlackHoleRadiusId = Shader.PropertyToID("_VfxPostBlackHoleRadius");
        static readonly int s_ImpactFrameId = Shader.PropertyToID("_VfxPostImpactFrame");
        static readonly int s_ImpactModeId = Shader.PropertyToID("_VfxPostImpactMode");
        static readonly int s_ImpactAngleId = Shader.PropertyToID("_VfxPostImpactAngle");

        static readonly Color k_DefaultWashA = new Color(0.125f, 0.878f, 0.753f, 1f);
        static readonly Color k_DefaultWashB = new Color(0.965f, 0.973f, 0.690f, 1f);

        static float s_Time;
        static OneShot s_Shock;
        static OneShot s_Chroma;
        static OneShot s_Flash;
        static OneShot s_Wash;
        static OneShot s_Frame;
        static ImpactFrameMode s_FrameMode;
        static float s_FrameAngle;
        static float s_HeatHaze;
        static float s_BubbleDistort;
        static float s_BubbleRadius = 0.28f;
        static float s_BlackHoleMass;
        static float s_BlackHoleRadius = 0.14f;
        static Vector3 s_TargetWorld;
        static bool s_HasTarget;
        static Color s_WashA = k_DefaultWashA;
        static Color s_WashB = k_DefaultWashB;

        /// <summary>
        /// Set from the game's reduced-motion hook. Removes impact frames and chromatic aberration, and softens
        /// the flash and the shockwave; colour washes and the sustained fields stay.
        /// </summary>
        public static bool ReducedMotion;

        /// <summary>Accumulated effect time in seconds.</summary>
        public static float Time => s_Time;

        /// <summary>True while any channel would change the image. The pass is skipped while this is false.</summary>
        public static bool IsActive
        {
            get
            {
                Evaluate(out Channels channels);
                return channels.Sum > 0.001f;
            }
        }

        /// <summary>
        /// Advances effect time. Call once per frame with the game's feedback delta: real time, so an impact
        /// frame lasts its one to three frames through hitstop, and zero while the game is paused.
        /// </summary>
        public static void Tick(float effectDeltaTime)
        {
            s_Time += Mathf.Max(0f, effectDeltaTime);
        }

        /// <summary>Jumps effect time, for scrubbing and for deterministic named states.</summary>
        public static void SetTime(float effectTime)
        {
            s_Time = effectTime;
        }

        /// <summary>World position the radial effects are centred on. The triggers that take a position set it too.</summary>
        public static void SetTarget(Vector3 worldPosition)
        {
            s_TargetWorld = worldPosition;
            s_HasTarget = true;
        }

        /// <summary>Expanding ring of refraction with a chromatic fringe. Explosions, slams, detonations.</summary>
        public static void Shockwave(Vector3 worldPosition, float strength = 1f, float duration = 0.6f)
        {
            SetTarget(worldPosition);
            s_Shock.Fire(s_Time, strength, duration);
        }

        /// <summary>Brief radial chromatic aberration that decays fast. Amount is a UV offset; 0.004 to 0.02 reads well.</summary>
        public static void ChromaticPunch(float amount = 0.012f, float duration = 0.18f)
        {
            s_Chroma.Fire(s_Time, amount, duration);
        }

        /// <summary>Soft radial flash around a world position.</summary>
        public static void Flash(Vector3 worldPosition, float amount = 1f, float duration = 0.12f)
        {
            SetTarget(worldPosition);
            s_Flash.Fire(s_Time, amount, duration);
        }

        /// <summary>Two-colour screen tint that fades out. Reads the hit without strobing.</summary>
        public static void ColorWash(Color colorA, Color colorB, float amount = 0.5f, float duration = 0.4f)
        {
            s_WashA = colorA;
            s_WashB = colorB;
            s_Wash.Fire(s_Time, amount, duration);
        }

        /// <summary>The two colours used by the wash, the flash, the photon ring and the impact frames.</summary>
        public static void SetPalette(Color colorA, Color colorB)
        {
            s_WashA = colorA;
            s_WashB = colorB;
        }

        /// <summary>
        /// High-contrast graphic frame held for one to three frames (0.033 to 0.05 s). Reserve it for critical
        /// hits, ultimates, parries and phase changes. The angle, in radians, tilts the SlashCut motif.
        /// </summary>
        public static void ImpactFrame(ImpactFrameMode mode, float duration = 0.05f, float angle = -0.45f)
        {
            s_FrameMode = mode;
            s_FrameAngle = angle;
            s_Frame.Fire(s_Time, 1f, duration);
        }

        /// <summary>Sustained heat shimmer around a world position. Set the amount back to 0 when the source ends.</summary>
        public static void SetHeatHaze(Vector3 worldPosition, float amount)
        {
            SetTarget(worldPosition);
            s_HeatHaze = Mathf.Max(0f, amount);
        }

        /// <summary>Sustained spherical lens refraction. The radius is a fraction of screen height.</summary>
        public static void SetBubble(Vector3 worldPosition, float distort, float screenRadius = 0.28f)
        {
            SetTarget(worldPosition);
            s_BubbleDistort = Mathf.Max(0f, distort);
            s_BubbleRadius = screenRadius;
        }

        /// <summary>Sustained gravitational lensing with a dark core and photon ring. The radius is a fraction of screen height.</summary>
        public static void SetBlackHole(Vector3 worldPosition, float mass, float screenRadius = 0.14f)
        {
            SetTarget(worldPosition);
            s_BlackHoleMass = Mathf.Max(0f, mass);
            s_BlackHoleRadius = screenRadius;
        }

        /// <summary>
        /// Parks every channel at rest. Call it when an effect is cancelled, the run restarts or a scene
        /// unloads, so no distortion is left on screen. Effect time is kept.
        /// </summary>
        public static void Reset()
        {
            s_Shock = default;
            s_Chroma = default;
            s_Flash = default;
            s_Wash = default;
            s_Frame = default;
            s_HeatHaze = 0f;
            s_BubbleDistort = 0f;
            s_BlackHoleMass = 0f;
            s_HasTarget = false;
        }

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Reset();
            s_Time = 0f;
            s_WashA = k_DefaultWashA;
            s_WashB = k_DefaultWashB;
            s_BubbleRadius = 0.28f;
            s_BlackHoleRadius = 0.14f;
            ReducedMotion = false;
        }

        static void Evaluate(out Channels c)
        {
            c = default;

            float p = s_Shock.Progress(s_Time);
            if (p >= 0f)
            {
                c.ShockProgress = p;
                c.ShockStrength = s_Shock.Amount;
            }

            p = s_Chroma.Progress(s_Time);
            if (p >= 0f) c.Chroma = s_Chroma.Amount * (1f - VfxEase.OutCubic(p));

            p = s_Flash.Progress(s_Time);
            if (p >= 0f) c.Flash = s_Flash.Amount * (1f - p) * (1f - p);

            p = s_Wash.Progress(s_Time);
            if (p >= 0f) c.ColorWash = s_Wash.Amount * (1f - VfxEase.Smoothstep(0f, 1f, p));

            if (s_Frame.Progress(s_Time) >= 0f) c.ImpactFrame = 1f;

            c.HeatHaze = s_HeatHaze;
            c.BubbleDistort = s_BubbleDistort;
            c.BubbleRadius = s_BubbleRadius;
            c.BlackHoleMass = s_BlackHoleMass;
            c.BlackHoleRadius = s_BlackHoleRadius;

            if (ReducedMotion)
            {
                c.ImpactFrame = 0f;
                c.Chroma = 0f;
                c.Flash *= 0.35f;
                c.ShockStrength *= 0.5f;
            }
        }

        /// <summary>Writes the current channels for one camera. Returns false when that camera has nothing to draw.</summary>
        internal static bool WriteProperties(MaterialPropertyBlock block, Camera camera, float aspect)
        {
            Evaluate(out Channels c);

            Vector2 targetUV = new Vector2(0.5f, 0.5f);
            if (s_HasTarget && camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(s_TargetWorld);
                if (viewport.z > 0f)
                {
                    targetUV = new Vector2(viewport.x, viewport.y);
                }
                else
                {
                    // Behind the camera the projection mirrors, so the effects centred on the target are dropped.
                    c.ShockStrength = 0f;
                    c.Flash = 0f;
                    c.HeatHaze = 0f;
                    c.BubbleDistort = 0f;
                    c.BlackHoleMass = 0f;
                }
            }

            if (c.Sum <= 0.001f) return false;

            block.SetFloat(s_TimeId, s_Time);
            block.SetFloat(s_AspectId, aspect);
            block.SetVector(s_TargetUVId, new Vector4(targetUV.x, targetUV.y, 0f, 0f));
            block.SetFloat(s_ShockProgressId, c.ShockProgress);
            block.SetFloat(s_ShockStrengthId, c.ShockStrength);
            block.SetFloat(s_ChromaId, c.Chroma);
            block.SetFloat(s_FlashId, c.Flash);
            block.SetFloat(s_ColorWashId, c.ColorWash);
            block.SetColor(s_WashColorAId, s_WashA);
            block.SetColor(s_WashColorBId, s_WashB);
            block.SetFloat(s_HeatHazeId, c.HeatHaze);
            block.SetFloat(s_BubbleDistortId, c.BubbleDistort);
            block.SetFloat(s_BubbleRadiusId, c.BubbleRadius);
            block.SetFloat(s_BlackHoleMassId, c.BlackHoleMass);
            block.SetFloat(s_BlackHoleRadiusId, c.BlackHoleRadius);
            block.SetFloat(s_ImpactFrameId, c.ImpactFrame);
            block.SetFloat(s_ImpactModeId, (float)s_FrameMode);
            block.SetFloat(s_ImpactAngleId, s_FrameAngle);
            return true;
        }
    }

    /// <summary>
    /// URP renderer feature for the optical impact pass. Add it once to the Universal Renderer Data asset
    /// (Add Renderer Feature, or the Tools/GameSkills/Vfx menu item). It runs after post-processing on the
    /// tonemapped image: one copy of the camera colour into a temporary texture, one full-screen draw back.
    /// While <see cref="ImpactPost.IsActive"/> is false it enqueues nothing, so an idle game pays nothing.
    /// </summary>
    [DisallowMultipleRendererFeature("Impact Post")]
    public sealed class ImpactPostFeature : ScriptableRendererFeature
    {
        const string k_LiteKeyword = "_VFX_POST_LITE";

        [SerializeField]
        [Tooltip("Hidden/GameSkills/Vfx/ImpactPost. Filled in by the editor so player builds include the shader.")]
        Shader m_Shader;

        [Tooltip("Lite keeps the shockwave, chromatic punch, colour wash and flash only.")]
        public ImpactPostQuality quality = ImpactPostQuality.Full;

        [Tooltip("Also draw in the Scene view.")]
        public bool applyInSceneView;

        Material m_Material;
        ImpactPostPass m_Pass;
        bool m_WarnedMissingShader;

        public override void Create()
        {
#if UNITY_EDITOR
            if (m_Shader == null)
            {
                m_Shader = Shader.Find(VfxShaderNames.ImpactPost);
                if (m_Shader != null) UnityEditor.EditorUtility.SetDirty(this);
            }
#endif
            CoreUtils.Destroy(m_Material);
            m_Material = null;
            m_Pass = new ImpactPostPass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // Dormant fast path: no pass, no intermediate colour copy, no draw.
            if (!ImpactPost.IsActive) return;

            CameraType cameraType = renderingData.cameraData.cameraType;
            if (cameraType == CameraType.Preview || cameraType == CameraType.Reflection) return;
            if (cameraType == CameraType.SceneView && !applyInSceneView) return;

            // In a camera stack, only the last camera applies the pass, once, to the finished image.
            if (!renderingData.cameraData.resolveFinalTarget) return;

            if (!EnsureMaterial()) return;

            CoreUtils.SetKeyword(m_Material, k_LiteKeyword, quality == ImpactPostQuality.Lite);
            m_Pass.Setup(m_Material);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
        }

        bool EnsureMaterial()
        {
            if (m_Material != null) return true;

            Shader shader = m_Shader != null ? m_Shader : Shader.Find(VfxShaderNames.ImpactPost);
            if (shader == null)
            {
                if (!m_WarnedMissingShader)
                {
                    m_WarnedMissingShader = true;
                    Debug.LogWarning("ImpactPostFeature: shader '" + VfxShaderNames.ImpactPost +
                        "' was not found, so the impact pass is skipped. Copy the kit's Shaders folder into the project.");
                }
                return false;
            }

            m_Material = CoreUtils.CreateEngineMaterial(shader);
            return true;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Adds the feature to every renderer of the active URP asset that does not have it yet, and saves.
        /// Also callable from the command line with -executeMethod.
        /// </summary>
        [UnityEditor.MenuItem("Tools/GameSkills/Vfx/Install Impact Post Feature")]
        public static void InstallOnActiveRenderers()
        {
            UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
            if (asset == null)
            {
                Debug.LogError("ImpactPostFeature: the active render pipeline is not URP.");
                return;
            }

            ReadOnlySpan<ScriptableRendererData> renderers = asset.rendererDataList;
            for (int i = 0; i < renderers.Length; i++)
            {
                ScriptableRendererData data = renderers[i];
                if (data == null || data.TryGetRendererFeature(out ImpactPostFeature _)) continue;

                var feature = CreateInstance<ImpactPostFeature>();
                feature.name = "ImpactPost";
                feature.hideFlags = HideFlags.HideInHierarchy;
                UnityEditor.AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);
                data.SetDirty();
                UnityEditor.EditorUtility.SetDirty(data);
            }

            UnityEditor.AssetDatabase.SaveAssets();
        }
#endif

        sealed class ImpactPostPass : ScriptableRenderPass
        {
            readonly MaterialPropertyBlock m_Properties = new MaterialPropertyBlock();
            Material m_Material;

            public ImpactPostPass()
            {
                profilingSampler = new ProfilingSampler("ImpactPost");
                // After tonemapping: the overlays are authored in display-referred colour.
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                // The pass samples the camera colour, which cannot be the back buffer.
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material)
            {
                m_Material = material;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (m_Material == null) return;

                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                if (resourceData.isActiveTargetBackBuffer) return;

                TextureHandle color = resourceData.activeColorTexture;
                if (!color.IsValid()) return;

                float aspect = cameraData.scaledWidth / (float)Mathf.Max(1, cameraData.scaledHeight);
                if (!ImpactPost.WriteProperties(m_Properties, cameraData.camera, aspect)) return;

                TextureDesc copyDesc = renderGraph.GetTextureDesc(color);
                copyDesc.name = "_ImpactPostSource";
                copyDesc.clearBuffer = false;
                TextureHandle copy = renderGraph.CreateTexture(copyDesc);

                renderGraph.AddBlitPass(color, copy, Vector2.one, Vector2.zero, passName: "ImpactPost Copy");

                var blit = new RenderGraphUtils.BlitMaterialParameters(copy, color, m_Material, 0);
                blit.propertyBlock = m_Properties;
                renderGraph.AddBlitPass(blit, passName: "ImpactPost");
            }
        }
    }
}
