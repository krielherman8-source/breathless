#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Breathless.EditorTools
{
    /// <summary>
    /// One-click helpers for Granite. On first open this also creates the URP pipeline asset (so URP is active
    /// with zero manual setup) and shader-holder materials in Resources (so builds keep the URP shaders).
    /// </summary>
    [InitializeOnLoad]
    public static class BreathlessEditorTools
    {
        const string ScenePath = "Assets/Scenes/MainScene.unity";
        const string SettingsDir = "Assets/Settings";

        static BreathlessEditorTools() { EditorApplication.delayCall += EnsureUrpSetup; }

        [MenuItem("Breathless/Open Main Scene", false, 1)]
        public static void OpenMainScene()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Breathless/Repair URP Setup", false, 2)]
        public static void EnsureUrpSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool changed = false;
            if (!AssetDatabase.IsValidFolder(SettingsDir)) { AssetDatabase.CreateFolder("Assets", "Settings"); changed = true; }
            var asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
            {
                asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(SettingsDir + "/Breathless_URP.asset");
                if (asset == null)
                {
                    var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, SettingsDir + "/Breathless_URP_Renderer.asset");
                    asset = UniversalRenderPipelineAsset.Create(renderer);
                    asset.supportsHDR = true;
                    asset.msaaSampleCount = 4;
                    asset.shadowDistance = 120f;
                    asset.shadowCascadeCount = 4;
                    asset.useSRPBatcher = true;                 // SRP Batcher: cheap per-material draw calls
                    asset.maxAdditionalLightsCount = GameConfig.MaxAdditionalLights[0];
                    AssetDatabase.CreateAsset(asset, SettingsDir + "/Breathless_URP.asset");
                }
                GraphicsSettings.defaultRenderPipeline = asset;
                changed = true;
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = asset;
                }
                QualitySettings.SetQualityLevel(0, false);
                Debug.Log("Breathless: URP pipeline asset created and assigned.");
            }
            if (!asset.useSRPBatcher) { asset.useSRPBatcher = true; EditorUtility.SetDirty(asset); changed = true; }
            changed |= EnsureShaderHolder("Lit", "Universal Render Pipeline/Lit");
            changed |= EnsureShaderHolder("Unlit", "Universal Render Pipeline/Unlit");
            changed |= EnsureShaderHolder("Particles", "Universal Render Pipeline/Particles/Unlit");
            EnsureSceneInBuild();
            if (changed) AssetDatabase.SaveAssets();   // nothing is written on a normal domain reload
        }

        static bool EnsureShaderHolder(string name, string shader)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder("Assets/Resources/BreathlessShaders")) AssetDatabase.CreateFolder("Assets/Resources", "BreathlessShaders");
            string path = "Assets/Resources/BreathlessShaders/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return false;
            var s = Shader.Find(shader);
            if (s == null) return false;
            AssetDatabase.CreateAsset(new Material(s), path);
            return true;
        }

        static void EnsureSceneInBuild()
        {
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length > 0 && scenes[0].path == ScenePath) return;
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        [MenuItem("Breathless/Build Windows x64 (.exe)", false, 20)]
        public static void BuildWindows()
        {
            EnsureUrpSetup();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows"));
            Directory.CreateDirectory(dir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(dir, "Breathless.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.Log("Breathless built: " + options.locationPathName);
                EditorUtility.RevealInFinder(options.locationPathName);
            }
            else Debug.LogError("Breathless build failed: " + report.summary.result);
        }
    }
}
#endif
