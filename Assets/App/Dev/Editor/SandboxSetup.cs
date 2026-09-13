using System.IO;
using System.Linq;
using Holostudio.Avatar.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Holostudio.App.Dev.Editor
{
    /// <summary>
    /// Creates the URP pipeline assets, presentation config, weather presets and the desktop presentation sandbox scene.
    /// Idempotent: existing assets are kept. Batchmode: -executeMethod Holostudio.App.Dev.Editor.SandboxSetup.Run
    /// </summary>
    public static class SandboxSetup
    {
        private const string RenderingFolder = "Assets/App/Rendering";
        private const string DevFolder = "Assets/App/Dev";
        private const string PresentationFolder = DevFolder + "/Presentation";
        private const string CharacterFolder = DevFolder + "/TestCharacter";
        private const string ScenePath = DevFolder + "/PresentationSandbox.unity";

        [MenuItem("Holostudio/Dev/Create Presentation Sandbox")]
        public static void Run()
        {
            Directory.CreateDirectory(RenderingFolder);
            Directory.CreateDirectory(PresentationFolder);
            AssetDatabase.Refresh();

            var pipeline = EnsurePipeline();
            GraphicsSettings.defaultRenderPipeline = pipeline;
            for (var level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                QualitySettings.renderPipeline = pipeline;
            }

            var config = LoadOrCreate(PresentationFolder + "/PresentationConfig.asset", () => ScriptableObject.CreateInstance<PresentationConfig>());
            var presets = new[]
            {
                LoadOrCreate(PresentationFolder + "/Weather_Rain.asset", WeatherPreset.CreateRain),
                LoadOrCreate(PresentationFolder + "/Weather_Snow.asset", WeatherPreset.CreateSnow),
                LoadOrCreate(PresentationFolder + "/Weather_Steam.asset", WeatherPreset.CreateSteam),
                LoadOrCreate(PresentationFolder + "/Weather_Dust.asset", WeatherPreset.CreateDust),
            };

            CreateScene(config, presets, FindCharacterPrefab());
            AssetDatabase.SaveAssets();
            Debug.Log("SandboxSetup: done");
        }

        private static UniversalRenderPipelineAsset EnsurePipeline()
        {
            const string pipelinePath = RenderingFolder + "/UniversalPipeline.asset";
            const string rendererPath = RenderingFolder + "/UniversalRenderer.asset";

            var existing = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (existing != null) return existing;

            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, rendererPath);
            var pipeline = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(pipeline, pipelinePath);
            return pipeline;
        }

        private static T LoadOrCreate<T>(string path, System.Func<T> create) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static GameObject FindCharacterPrefab()
        {
            if (!AssetDatabase.IsValidFolder(CharacterFolder)) return null;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { CharacterFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is ModelImporter importer && importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.SaveAndReimport();
                }

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var animator = model != null ? model.GetComponentInChildren<Animator>() : null;
                if (animator != null && animator.avatar != null && animator.avatar.isHuman) return model;
            }

            Debug.LogWarning($"SandboxSetup: no Humanoid model in {CharacterFolder}; assign one on the sandbox object.");
            return null;
        }

        private static void CreateScene(PresentationConfig config, WeatherPreset[] presets, GameObject character)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(new Vector3(0f, 1.3f, -3.2f), Quaternion.LookRotation(new Vector3(0f, -0.1f, 1f)));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.09f, 0.11f);
            cameraObject.AddComponent<UniversalAdditionalCameraData>();

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(45f, -30f, 0f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            var floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.25f, 0.26f, 0.28f) };
            AssetDatabase.CreateAsset(floorMaterial, PresentationFolder + "/Floor.mat");
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;

            var sandbox = new GameObject("PresentationSandbox").AddComponent<PresentationSandbox>();
            var serialized = new SerializedObject(sandbox);
            serialized.FindProperty("characterPrefab").objectReferenceValue = character;
            serialized.FindProperty("config").objectReferenceValue = config;
            serialized.FindProperty("viewCamera").objectReferenceValue = camera;
            var presetsProperty = serialized.FindProperty("weatherPresets");
            presetsProperty.arraySize = presets.Length;
            for (var i = 0; i < presets.Length; i++) presetsProperty.GetArrayElementAtIndex(i).objectReferenceValue = presets[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            var buildScenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            buildScenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();
        }
    }
}
