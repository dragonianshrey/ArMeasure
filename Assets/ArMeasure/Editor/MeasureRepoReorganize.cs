using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Moves ArMeasure content under Assets/ArMeasure while keeping .meta GUIDs intact.
/// </summary>
public static class MeasureRepoReorganize
{
    [MenuItem("AR Measure/Reorganize Asset Folders")]
    public static string Reorganize()
    {
        var errors = new List<string>();

        EnsureFolder("Assets/ArMeasure");
        EnsureFolder("Assets/ArMeasure/Scripts");
        EnsureFolder("Assets/ArMeasure/Scripts/Core");
        EnsureFolder("Assets/ArMeasure/Scripts/Measure");
        EnsureFolder("Assets/ArMeasure/Scripts/UI");
        EnsureFolder("Assets/ArMeasure/Scripts/AR");
        EnsureFolder("Assets/ArMeasure/Editor");
        EnsureFolder("Assets/ArMeasure/Materials");
        EnsureFolder("Assets/ArMeasure/Shaders");
        EnsureFolder("Assets/ArMeasure/Prefabs");
        EnsureFolder("Assets/ArMeasure/Textures");
        EnsureFolder("Assets/ArMeasure/Textures/Icons");
        EnsureFolder("Assets/ArMeasure/Textures/UI");
        EnsureFolder("Assets/ArMeasure/Scenes");
        AssetDatabase.Refresh();

        Move("Assets/Scripts/AndroidHaptics.cs", "Assets/ArMeasure/Scripts/Core/AndroidHaptics.cs", errors);
        Move("Assets/Scripts/AndroidShare.cs", "Assets/ArMeasure/Scripts/Core/AndroidShare.cs", errors);
        Move("Assets/Scripts/MeasureApp.cs", "Assets/ArMeasure/Scripts/Measure/MeasureApp.cs", errors);
        Move("Assets/Scripts/MeasureApp.Setup.cs", "Assets/ArMeasure/Scripts/Measure/MeasureApp.Setup.cs", errors);
        Move("Assets/Scripts/MeasureApp.Area.cs", "Assets/ArMeasure/Scripts/Measure/MeasureApp.Area.cs", errors);
        Move("Assets/Scripts/MeasureApp.Height.cs", "Assets/ArMeasure/Scripts/Measure/MeasureApp.Height.cs", errors);
        Move("Assets/Scripts/MeasureApp.Capture.cs", "Assets/ArMeasure/Scripts/Measure/MeasureApp.Capture.cs", errors);
        Move("Assets/Scripts/SafeAreaFitter.cs", "Assets/ArMeasure/Scripts/UI/SafeAreaFitter.cs", errors);
        Move("Assets/Scripts/FeatheredPlane.cs", "Assets/ArMeasure/Scripts/AR/FeatheredPlane.cs", errors);

        Move("Assets/Editor/MeasureProjectSetup.cs", "Assets/ArMeasure/Editor/MeasureProjectSetup.cs", errors);
        Move("Assets/Editor/MeasurePhase1Setup.cs", "Assets/ArMeasure/Editor/MeasurePhase1Setup.cs", errors);
        Move("Assets/Editor/MeasurePhase23Setup.cs", "Assets/ArMeasure/Editor/MeasurePhase23Setup.cs", errors);
        Move("Assets/Editor/MeasurePhase45Setup.cs", "Assets/ArMeasure/Editor/MeasurePhase45Setup.cs", errors);
        Move("Assets/Editor/MeasureRepoReorganize.cs", "Assets/ArMeasure/Editor/MeasureRepoReorganize.cs", errors);

        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
        {
            var from = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(from))
                continue;
            Move(from, "Assets/ArMeasure/Materials/" + Path.GetFileName(from), errors);
        }

        foreach (var guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/Shaders" }))
        {
            var from = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(from))
                continue;
            Move(from, "Assets/ArMeasure/Shaders/" + Path.GetFileName(from), errors);
        }

        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
        {
            var from = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(from))
                continue;
            Move(from, "Assets/ArMeasure/Prefabs/" + Path.GetFileName(from), errors);
        }

        Move("Assets/Art/PointDotQuad.asset", "Assets/ArMeasure/Textures/PointDotQuad.asset", errors);
        MoveFolderFiles("Assets/Art/Icons", "Assets/ArMeasure/Textures/Icons", errors);
        MoveFolderFiles("Assets/Art/UI", "Assets/ArMeasure/Textures/UI", errors);
        Move("Assets/Scenes/MeasureScene.unity", "Assets/ArMeasure/Scenes/MeasureScene.unity", errors);

        DeleteIfExists("Assets/Scenes/SampleScene.unity", errors);
        DeleteIfExists("Assets/Readme.asset", errors);
        DeleteFolderIfExists("Assets/TutorialInfo", errors);
        DeleteIfExists("Assets/Settings/SampleSceneProfile.asset", errors);

        DeleteIfExists("Assets/ArMeasure/Materials/PointA.mat", errors);
        DeleteIfExists("Assets/ArMeasure/Materials/PointB.mat", errors);
        DeleteIfExists("Assets/ArMeasure/Materials/Reticle.mat", errors);
        DeleteIfExists("Assets/ArMeasure/Materials/MeasureLine.mat", errors);

        DeleteEmptyFolder("Assets/Scripts");
        DeleteEmptyFolder("Assets/Editor");
        DeleteEmptyFolder("Assets/Materials");
        DeleteEmptyFolder("Assets/Shaders");
        DeleteEmptyFolder("Assets/Prefabs");
        DeleteEmptyFolder("Assets/Art/Icons");
        DeleteEmptyFolder("Assets/Art/UI");
        DeleteEmptyFolder("Assets/Art");
        DeleteEmptyFolder("Assets/Scenes");
        DeleteNumberedDuplicates("Assets");
        DeleteNumberedDuplicates("Assets/ArMeasure");

        var buildSettings = EditorBuildSettings.scenes;
        for (int i = 0; i < buildSettings.Length; i++)
        {
            if (buildSettings[i].path.Contains("MeasureScene.unity"))
                buildSettings[i].path = "Assets/ArMeasure/Scenes/MeasureScene.unity";
        }
        EditorBuildSettings.scenes = buildSettings;

        FixTemplateDefaultScene();
        UpdateSetupScenePaths();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        var sceneOk = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/ArMeasure/Scenes/MeasureScene.unity") != null;
        var msg = $"reorganized scene={sceneOk} errors={errors.Count}"
                  + (errors.Count == 0 ? "" : " | " + string.Join(" ; ", errors));
        Debug.Log("[MeasureRepoReorganize] " + msg);
        return msg;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        var parent = Path.GetDirectoryName(path).Replace("\\", "/");
        var name = Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }

    static void Move(string from, string to, List<string> errors)
    {
        if (!File.Exists(from) && AssetDatabase.LoadAssetAtPath<Object>(from) == null)
            return;
        if (from == to)
            return;
        EnsureFolder(Path.GetDirectoryName(to).Replace("\\", "/"));
        var err = AssetDatabase.MoveAsset(from, to);
        if (!string.IsNullOrEmpty(err))
            errors.Add(from + " -> " + to + ": " + err);
    }

    static void MoveFolderFiles(string fromDir, string toDir, List<string> errors)
    {
        if (!AssetDatabase.IsValidFolder(fromDir))
            return;
        EnsureFolder(toDir);
        foreach (var guid in AssetDatabase.FindAssets("", new[] { fromDir }))
        {
            var from = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(from) || from == fromDir)
                continue;
            if (AssetDatabase.IsValidFolder(from))
                continue;
            Move(from, toDir + "/" + Path.GetFileName(from), errors);
        }
    }

    static void DeleteIfExists(string path, List<string> errors)
    {
        if (!File.Exists(path) && AssetDatabase.LoadAssetAtPath<Object>(path) == null)
            return;
        if (!AssetDatabase.DeleteAsset(path))
            errors.Add("delete failed: " + path);
    }

    static void DeleteFolderIfExists(string path, List<string> errors)
    {
        if (!AssetDatabase.IsValidFolder(path))
            return;
        if (!AssetDatabase.DeleteAsset(path))
            errors.Add("delete folder failed: " + path);
    }

    static void DeleteEmptyFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
            return;
        var leftover = AssetDatabase.FindAssets("", new[] { path });
        bool hasAssets = false;
        foreach (var guid in leftover)
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(p) && p != path && !p.EndsWith(".meta"))
            {
                hasAssets = true;
                break;
            }
        }

        if (!hasAssets)
            AssetDatabase.DeleteAsset(path);
    }

    static void DeleteNumberedDuplicates(string parent)
    {
        if (!AssetDatabase.IsValidFolder(parent))
            return;
        foreach (var folder in AssetDatabase.GetSubFolders(parent))
        {
            var name = Path.GetFileName(folder);
            // Unity's CreateFolder uniquifier: "Name 1", "Name 2", ...
            int space = name.LastIndexOf(' ');
            if (space <= 0)
                continue;
            var suffix = name.Substring(space + 1);
            int n;
            if (!int.TryParse(suffix, out n))
                continue;
            var leftover = AssetDatabase.FindAssets("", new[] { folder });
            bool hasAssets = false;
            foreach (var guid in leftover)
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(p) && p != folder && !p.EndsWith(".meta"))
                {
                    hasAssets = true;
                    break;
                }
            }

            if (!hasAssets)
                AssetDatabase.DeleteAsset(folder);
        }
    }

    static void FixTemplateDefaultScene()
    {
        var path = "ProjectSettings/ProjectSettings.asset";
        if (!File.Exists(path))
            return;
        var text = File.ReadAllText(path);
        var updated = text.Replace("Assets/Scenes/SampleScene.unity", "Assets/ArMeasure/Scenes/MeasureScene.unity")
                          .Replace("Assets/Scenes/MeasureScene.unity", "Assets/ArMeasure/Scenes/MeasureScene.unity");
        if (updated != text)
            File.WriteAllText(path, updated);
    }

    static void UpdateSetupScenePaths()
    {
        string[] setups =
        {
            "Assets/ArMeasure/Editor/MeasureProjectSetup.cs",
            "Assets/ArMeasure/Editor/MeasurePhase1Setup.cs",
            "Assets/ArMeasure/Editor/MeasurePhase23Setup.cs",
            "Assets/ArMeasure/Editor/MeasurePhase45Setup.cs"
        };

        foreach (var path in setups)
        {
            if (!File.Exists(path))
                continue;
            var text = File.ReadAllText(path);
            var updated = text
                .Replace("Assets/Scenes/MeasureScene.unity", "Assets/ArMeasure/Scenes/MeasureScene.unity")
                .Replace("Assets/Materials/", "Assets/ArMeasure/Materials/")
                .Replace("\"Assets/Materials\"", "\"Assets/ArMeasure/Materials\"")
                .Replace("Assets/Art/UI/", "Assets/ArMeasure/Textures/UI/")
                .Replace("Assets/Art/Icons/", "Assets/ArMeasure/Textures/Icons/")
                .Replace("\"Assets/Art/UI\"", "\"Assets/ArMeasure/Textures/UI\"")
                .Replace("\"Assets/Art/Icons\"", "\"Assets/ArMeasure/Textures/Icons\"")
                .Replace("Assets/Art/PointDotQuad.asset", "Assets/ArMeasure/Textures/PointDotQuad.asset")
                .Replace("Assets/Prefabs/", "Assets/ArMeasure/Prefabs/")
                .Replace("\"Assets/Prefabs\"", "\"Assets/ArMeasure/Prefabs\"")
                .Replace("Assets/Shaders/", "Assets/ArMeasure/Shaders/");
            if (updated != text)
                File.WriteAllText(path, updated);
        }
    }
}
