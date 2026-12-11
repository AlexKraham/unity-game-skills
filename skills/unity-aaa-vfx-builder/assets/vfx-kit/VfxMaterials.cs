using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GameSkills.Vfx
{
    /// <summary>Names of the kit's shaders, as written in their .shader files.</summary>
    public static class VfxShaderNames
    {
        public const string SoftParticle = "GameSkills/Vfx/SoftParticle";
        public const string Glint = "GameSkills/Vfx/Glint";
        public const string EnergyShell = "GameSkills/Vfx/EnergyShell";
        public const string EnergyRibbon = "GameSkills/Vfx/EnergyRibbon";
        public const string Beam = "GameSkills/Vfx/Beam";
        public const string GroundVortex = "GameSkills/Vfx/GroundVortex";
        public const string SdfSigil = "GameSkills/Vfx/SdfSigil";
        public const string ImpactPost = "Hidden/GameSkills/Vfx/ImpactPost";
    }

    /// <summary>Property ids shared by the kit's shaders. Set them with Material.SetFloat, SetColor and so on.</summary>
    public static class VfxProps
    {
        public static readonly int MainTex = Shader.PropertyToID("_MainTex");
        public static readonly int NoiseTex = Shader.PropertyToID("_NoiseTex");
        public static readonly int FlowTex = Shader.PropertyToID("_FlowTex");

        /// <summary>Accumulated effect time in seconds. Drive it from a VfxClock, never from the engine clock.</summary>
        public static readonly int EffectTime = Shader.PropertyToID("_EffectTime");
        /// <summary>Master fade, 0 to 1. At 0 the shader discards every fragment.</summary>
        public static readonly int Opacity = Shader.PropertyToID("_Opacity");
        /// <summary>Erosion threshold, 0 to 1. Raise it through the aftermath beat.</summary>
        public static readonly int Dissolve = Shader.PropertyToID("_Dissolve");
        /// <summary>Multiplier on the hot colour. Above 1 it clears the Bloom threshold; keep it at or under 6.</summary>
        public static readonly int HdrBoost = Shader.PropertyToID("_HdrBoost");
        public static readonly int Intensity = Shader.PropertyToID("_Intensity");

        public static readonly int Tint = Shader.PropertyToID("_Color");
        public static readonly int ColorOuter = Shader.PropertyToID("_ColorOuter");
        public static readonly int ColorMid = Shader.PropertyToID("_ColorMid");
        public static readonly int ColorInner = Shader.PropertyToID("_ColorInner");
        public static readonly int ColorHot = Shader.PropertyToID("_ColorHot");
        public static readonly int ColorBase = Shader.PropertyToID("_ColorBase");
        public static readonly int ColorRim = Shader.PropertyToID("_ColorRim");
        public static readonly int ColorShadow = Shader.PropertyToID("_ColorShadow");
        public static readonly int ColorLit = Shader.PropertyToID("_ColorLit");
        public static readonly int CoreColor = Shader.PropertyToID("_CoreColor");
        public static readonly int PrimaryColor = Shader.PropertyToID("_PrimaryColor");
        public static readonly int SecondaryColor = Shader.PropertyToID("_SecondaryColor");

        public static readonly int SoftRange = Shader.PropertyToID("_SoftRange");
        public static readonly int ContactWidth = Shader.PropertyToID("_ContactWidth");
        public static readonly int FresnelPower = Shader.PropertyToID("_FresnelPower");
        public static readonly int CorePower = Shader.PropertyToID("_CorePower");
        public static readonly int ScrollSpeed = Shader.PropertyToID("_ScrollSpeed");
        public static readonly int HeadFade = Shader.PropertyToID("_HeadFade");
        public static readonly int TailFade = Shader.PropertyToID("_TailFade");
        public static readonly int NoiseScale = Shader.PropertyToID("_NoiseScale");
        public static readonly int Fades = Shader.PropertyToID("_Fades");
        public static readonly int SwirlTwist = Shader.PropertyToID("_SwirlTwist");
        public static readonly int SpinSpeed = Shader.PropertyToID("_SpinSpeed");
        public static readonly int RadialSpeed = Shader.PropertyToID("_RadialSpeed");
        public static readonly int FlowStrength = Shader.PropertyToID("_FlowStrength");
        public static readonly int Serration = Shader.PropertyToID("_Serration");
        public static readonly int Style = Shader.PropertyToID("_Style");
        public static readonly int SpinDir = Shader.PropertyToID("_SpinDir");

        public static readonly int SrcBlend = Shader.PropertyToID("_SrcBlend");
        public static readonly int DstBlend = Shader.PropertyToID("_DstBlend");

        /// <summary>Global, not per material: 1 when the camera has URP's opaque depth texture.</summary>
        public static readonly int HasDepth = Shader.PropertyToID("_VfxHasDepth");
    }

    public enum VfxBlend
    {
        /// <summary>Standard alpha blending. Smoke, dark backing layers, shells, ground discs.</summary>
        Alpha,
        /// <summary>Additive. Energy, sparks, glints, sigils.</summary>
        Additive,
    }

    public enum VfxSigilStyle
    {
        HexRing = 0,
        Astrolabe = 1,
        ArcaneStar = 2,
        Waveform = 3,
        VoidCorona = 4,
        CyberReticle = 5,
    }

    /// <summary>
    /// Makes materials for the kit's shaders. Defaults live in each shader's Properties block; change a look by
    /// setting properties through <see cref="VfxProps"/>. Make each material once at init and share it between
    /// instances of an effect; the caller owns it and destroys it on teardown.
    ///
    /// Each factory takes an optional Shader. Pass one from a serialized field in a shipped game: Shader.Find
    /// only works in a player build for shaders the build includes, and nothing else references a shader that
    /// is only used by materials made in code. Alternatively add the kit's shaders to Always Included Shaders.
    /// </summary>
    public static class VfxMaterials
    {
        const string k_FlowKeyword = "_VFX_FLOWMAP";

        /// <summary>Depth-softened smoke puff. Takes the SmokePuff texture.</summary>
        public static Material SoftParticle(Texture smokePuff, Shader shader = null)
        {
            Material material = Create(VfxShaderNames.SoftParticle, shader);
            material.SetTexture(VfxProps.MainTex, smokePuff);
            material.enableInstancing = true;
            return material;
        }

        /// <summary>Additive star glint for sparks and motes. Takes the StarGlint texture. Instancing is on.</summary>
        public static Material Glint(Texture starGlint, Shader shader = null)
        {
            Material material = Create(VfxShaderNames.Glint, shader);
            material.SetTexture(VfxProps.MainTex, starGlint);
            material.enableInstancing = true;
            return material;
        }

        /// <summary>Forcefield shell with Fresnel rim, caustics and a depth contact rim. Takes the Noise atlas.</summary>
        public static Material EnergyShell(Texture noise, Shader shader = null)
        {
            Material material = Create(VfxShaderNames.EnergyShell, shader);
            material.SetTexture(VfxProps.NoiseTex, noise);
            return material;
        }

        /// <summary>Slash, trail, lightning and helix ribbon. Takes the Noise atlas.</summary>
        public static Material EnergyRibbon(Texture noise, VfxBlend blend = VfxBlend.Additive, Shader shader = null)
        {
            Material material = Create(VfxShaderNames.EnergyRibbon, shader);
            material.SetTexture(VfxProps.NoiseTex, noise);
            SetBlend(material, blend);
            return material;
        }

        /// <summary>Beam core with a view-facing hot line and a depth contact rim. Takes the Noise atlas.</summary>
        public static Material Beam(Texture noise, Shader shader = null)
        {
            Material material = Create(VfxShaderNames.Beam, shader);
            material.SetTexture(VfxProps.NoiseTex, noise);
            return material;
        }

        /// <summary>
        /// Ground vortex, telegraph or shockwave disc. Takes the Noise atlas and, for swirling 2-phase
        /// advection, the Flowmap. Without a flowmap the noise scrolls on the polar twist alone.
        /// </summary>
        public static Material GroundVortex(Texture noise, Texture flowmap = null, VfxBlend blend = VfxBlend.Alpha,
            Shader shader = null)
        {
            Material material = Create(VfxShaderNames.GroundVortex, shader);
            material.SetTexture(VfxProps.NoiseTex, noise);
            if (flowmap != null)
            {
                material.SetTexture(VfxProps.FlowTex, flowmap);
                material.EnableKeyword(k_FlowKeyword);
            }
            SetBlend(material, blend);
            return material;
        }

        /// <summary>Texture-free emitter sigil or targeting reticle for a quad.</summary>
        public static Material SdfSigil(VfxSigilStyle style, Shader shader = null)
        {
            Material material = Create(VfxShaderNames.SdfSigil, shader);
            material.SetFloat(VfxProps.Style, (float)style);
            return material;
        }

        public static void SetBlend(Material material, VfxBlend blend)
        {
            material.SetFloat(VfxProps.SrcBlend, (float)BlendMode.SrcAlpha);
            material.SetFloat(VfxProps.DstBlend,
                (float)(blend == VfxBlend.Additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        }

        /// <summary>
        /// Tells every kit shader whether URP's opaque depth texture exists. With it off, soft particles and
        /// contact rims fall back to no fade and no rim instead of reading an unbound texture.
        /// </summary>
        public static void SetSceneDepthAvailable(bool available)
        {
            Shader.SetGlobalFloat(VfxProps.HasDepth, available ? 1f : 0f);
        }

        /// <summary>
        /// Reads the depth texture setting for a camera (its own override, else the active URP asset), applies
        /// it with <see cref="SetSceneDepthAvailable"/> and returns it. Call it at startup and whenever the
        /// quality level or the camera changes.
        /// </summary>
        public static bool SyncSceneDepth(Camera camera)
        {
            bool available = false;
            UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
            if (asset != null)
            {
                available = camera != null && camera.TryGetComponent(out UniversalAdditionalCameraData data)
                    ? data.requiresDepthTexture
                    : asset.supportsCameraDepthTexture;
            }
            SetSceneDepthAvailable(available);
            return available;
        }

        static Material Create(string shaderName, Shader shader)
        {
            if (shader == null) shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new InvalidOperationException(
                    "VFX shader '" + shaderName + "' was not found. Copy the kit's Shaders folder into the " +
                    "project; in a player build, pass a serialized Shader reference or add the shader to " +
                    "Always Included Shaders.");
            }
            return new Material(shader) { name = shaderName };
        }
    }
}
