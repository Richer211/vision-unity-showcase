using Showcase.Degraf;
using Showcase.PuzzleBot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Showcase.EditorTools
{
    /// <summary>
    /// Generates the two scenes. Scene contents are created at runtime by the replay components,
    /// so each scene only holds a light and one controller object.
    /// Batch mode: -executeMethod Showcase.EditorTools.ShowcaseSceneBuilder.BuildAll
    /// </summary>
    public static class ShowcaseSceneBuilder
    {
        public const string PuzzleBotScene = "Assets/PuzzleBot/Scenes/PuzzleBotTrajectory.unity";
        public const string DegrafScene = "Assets/Degraf/Scenes/DegrafAlarmCloud.unity";
        private const string PointMaterialPath = "Assets/Degraf/Materials/DegrafPoints.mat";
        private const string SolidMaterialPath = "Assets/PuzzleBot/Materials/PuzzleBotSolid.mat";
        private const string LineMaterialPath = "Assets/PuzzleBot/Materials/PuzzleBotLine.mat";

        [MenuItem("Showcase/Rebuild Scenes")]
        public static void BuildAll()
        {
            BuildPuzzleBotScene();
            BuildDegrafScene();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(PuzzleBotScene, true),
                new EditorBuildSettingsScene(DegrafScene, true),
            };
            AssetDatabase.SaveAssets();
            Debug.Log("[Showcase] Scenes rebuilt: " + PuzzleBotScene + ", " + DegrafScene);
        }

        private static void BuildPuzzleBotScene()
        {
            var solid = LoadOrCreateMaterial(SolidMaterialPath, "Standard");
            var line = LoadOrCreateMaterial(LineMaterialPath, "Sprites/Default");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            CreateLight(new Vector3(55f, -30f, 0f), LightShadows.Soft);
            var replay = new GameObject("PuzzleBot Replay").AddComponent<TrajectoryReplay>();
            var so = new SerializedObject(replay);
            so.FindProperty("solidMaterial").objectReferenceValue = solid;
            so.FindProperty("lineMaterial").objectReferenceValue = line;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene, PuzzleBotScene);
        }

        private static void BuildDegrafScene()
        {
            var material = LoadOrCreateMaterial(PointMaterialPath, "Showcase/VertexColorPoints");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateLight(new Vector3(50f, 20f, 0f), LightShadows.None);
            var replay = new GameObject("Degraf Replay").AddComponent<AlarmCloudReplay>();
            var so = new SerializedObject(replay);
            so.FindProperty("pointMaterial").objectReferenceValue = material;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene, DegrafScene);
        }

        private static Material LoadOrCreateMaterial(string path, string shaderName)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shaderName));
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        private static void CreateLight(Vector3 euler, LightShadows shadows)
        {
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = shadows;
            light.transform.rotation = Quaternion.Euler(euler);
        }
    }
}
