using System.IO;
using Game.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Game.Editor
{
    /// <summary>
    /// Creates the few assets the code-first game cannot make at run time: the
    /// URP pipeline and renderer, the base materials that keep their shaders in a
    /// build, and the scene that holds the bootstrap, ambient light and fog.
    /// The starter ships with these already made; run this again to repair them.
    /// </summary>
    public static class ProjectSetup
    {
        const string k_SettingsFolder = "Assets/Settings";
        const string k_RendererPath = k_SettingsFolder + "/GameRenderer.asset";
        const string k_PipelinePath = k_SettingsFolder + "/GamePipeline.asset";
        const string k_MaterialFolder = "Assets/Game/Resources/Materials";
        const string k_ScenePath = "Assets/Scenes/Main.unity";
        const string k_PostProcessData = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        [MenuItem("Game/Repair Project Setup")]
        public static void Run()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            SetupPipeline();
            SetupMaterials();
            SetupScene();
            AssetDatabase.SaveAssets();
            Debug.Log("Project setup complete: pipeline, materials and " + k_ScenePath);
        }

        static void SetupPipeline()
        {
            Directory.CreateDirectory(k_SettingsFolder);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(k_RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(k_PostProcessData);
                AssetDatabase.CreateAsset(renderer, k_RendererPath);
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
            }

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(k_PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, k_PipelinePath);
            }
            pipeline.supportsHDR = true;
            // Soft particles, depth fade and contact effects read the depth texture.
            pipeline.supportsCameraDepthTexture = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 40f;
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            // Every quality level uses the default pipeline unless it names its own.
            int current = QualitySettings.GetQualityLevel();
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                QualitySettings.renderPipeline = null;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        static void SetupMaterials()
        {
            Directory.CreateDirectory(k_MaterialFolder);
            Material lit = BaseMaterial("Lit", "Universal Render Pipeline/Lit");
            Material emissive = BaseMaterial("Emissive", "Universal Render Pipeline/Lit");
            emissive.EnableKeyword("_EMISSION");
            emissive.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            emissive.SetColor("_EmissionColor", Color.white);
            BaseMaterial("Unlit", "Universal Render Pipeline/Unlit");
            EditorUtility.SetDirty(lit);
            EditorUtility.SetDirty(emissive);
        }

        static Material BaseMaterial(string name, string shaderName)
        {
            string path = k_MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new System.InvalidOperationException("Shader not found: " + shaderName);
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void SetupScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(k_ScenePath));
            Scene scene = File.Exists(k_ScenePath)
                ? EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            if (Object.FindAnyObjectByType<GameBootstrap>() == null)
                new GameObject("Game", typeof(GameBootstrap));

            // Scene render settings: a three-colour ambient and linear fog to the background colour.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Colors.Hex("#f6f1df") * 0.62f;
            RenderSettings.ambientEquatorColor = Colors.Hex("#8f9486") * 0.5f;
            RenderSettings.ambientGroundColor = Colors.Hex("#2b322d") * 0.6f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Colors.Hex("#151713");
            RenderSettings.fogStartDistance = 20f;
            RenderSettings.fogEndDistance = 44f;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, k_ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(k_ScenePath, true) };
        }
    }
}
