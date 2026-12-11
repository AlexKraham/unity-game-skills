using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Core
{
    /// <summary>
    /// Makes the game's materials from three base assets in Resources/Materials.
    /// The assets keep the URP shaders and their keywords in a player build;
    /// Shader.Find alone would not. Every material made here is destroyed on Dispose.
    /// </summary>
    public sealed class GameMaterials : IDisposable
    {
        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int k_Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int k_Metallic = Shader.PropertyToID("_Metallic");
        static readonly int k_EmissionColor = Shader.PropertyToID("_EmissionColor");

        readonly Material m_Lit;
        readonly Material m_Emissive;
        readonly Material m_Unlit;
        readonly List<Material> m_Created = new List<Material>();

        public GameMaterials()
        {
            m_Lit = Load("Materials/Lit");
            m_Emissive = Load("Materials/Emissive");
            m_Unlit = Load("Materials/Unlit");
        }

        public Material Lit(Color color, float roughness, float metallic, Texture map = null)
        {
            Material material = Track(new Material(m_Lit));
            Surface(material, color, roughness, metallic);
            if (map != null) material.SetTexture(k_BaseMap, map);
            return material;
        }

        /// <summary>Lit with emission. An HDR emission above 1 is what Bloom picks up.</summary>
        public Material Emissive(Color color, Color emission, float roughness, float metallic)
        {
            Material material = Track(new Material(m_Emissive));
            Surface(material, color, roughness, metallic);
            material.SetColor(k_EmissionColor, emission);
            return material;
        }

        public Material Unlit(Color color)
        {
            Material material = Track(new Material(m_Unlit));
            material.SetColor(k_BaseColor, color);
            return material;
        }

        static void Surface(Material material, Color color, float roughness, float metallic)
        {
            material.SetColor(k_BaseColor, color);
            material.SetFloat(k_Smoothness, 1f - roughness);
            material.SetFloat(k_Metallic, metallic);
        }

        static Material Load(string path)
        {
            var material = Resources.Load<Material>(path);
            if (material == null)
                throw new InvalidOperationException("Missing Resources/" + path + ".mat. Run Game > Repair Project Setup.");
            return material;
        }

        Material Track(Material material)
        {
            m_Created.Add(material);
            return material;
        }

        public void Dispose()
        {
            foreach (Material material in m_Created) UnityEngine.Object.Destroy(material);
            m_Created.Clear();
        }
    }

    public static class Colors
    {
        /// <summary>A colour from an sRGB hex string such as "#f5ba49".</summary>
        public static Color Hex(string hex, float alpha = 1f)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out Color color))
                throw new ArgumentException("Not a colour: " + hex);
            color.a = alpha;
            return color;
        }
    }
}
