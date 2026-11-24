using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// Applies v0.2 visual updates without rebuilding the whole scene from scratch.
/// </summary>
public static class MeasurePhase1Setup
{
    const string PlaneShader = "ArMeasure/PlaneGrid";
    const string ReticleShader = "ArMeasure/ReticleRing";
    const string PlaneMatPath = "Assets/ArMeasure/Materials/ARPlaneGrid.mat";
    const string ReticleMatPath = "Assets/ArMeasure/Materials/ReticleRing.mat";
    const string PrefabPath = "Assets/ArMeasure/Prefabs/ARDefaultPlane.prefab";
    const string ScenePath = "Assets/ArMeasure/Scenes/MeasureScene.unity";

    [MenuItem("AR Measure/Apply Phase 1 Visuals")]
    public static string Apply()
    {
        var planeMat = CreateOrUpdateMaterial(PlaneMatPath, PlaneShader, new Color(0.45f, 0.78f, 1f, 0.18f));
        var reticleMat = CreateOrUpdateMaterial(ReticleMatPath, ReticleShader, new Color(0.2f, 0.9f, 1f, 0.95f));

        var prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var renderer = prefabRoot.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = planeMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            var outline = prefabRoot.GetComponent<LineRenderer>();
            if (outline != null)
                outline.enabled = false;

            if (prefabRoot.GetComponent<FeatheredPlane>() == null)
                prefabRoot.AddComponent<FeatheredPlane>();

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var planeManager = Object.FindFirstObjectByType<ARPlaneManager>();
        if (planeManager != null)
        {
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
            planeManager.planePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(planeManager);
        }

        var reticle = GameObject.Find("Reticle");
        if (reticle != null)
        {
            var rr = reticle.GetComponent<MeshRenderer>() ?? reticle.AddComponent<MeshRenderer>();
            rr.sharedMaterial = reticleMat;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            rr.receiveShadows = false;
            EditorUtility.SetDirty(reticle);
        }

        PlayerSettings.bundleVersion = "0.2.0";
        PlayerSettings.Android.bundleVersionCode = 2;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        var msg = $"phase1 applied version={PlayerSettings.bundleVersion} versionCode={PlayerSettings.Android.bundleVersionCode} planeMat={planeMat != null} reticleMat={reticleMat != null} detection={(planeManager != null ? planeManager.requestedDetectionMode.ToString() : "missing")}";
        Debug.Log("[MeasurePhase1Setup] " + msg);
        return msg;
    }

    static Material CreateOrUpdateMaterial(string path, string shaderName, Color color)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null)
            throw new System.InvalidOperationException("Shader not found: " + shaderName);

        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
        if (mat.HasProperty("_OverlayAlpha"))
            mat.SetFloat("_OverlayAlpha", 1f);
        if (mat.HasProperty("_Visibility"))
            mat.SetFloat("_Visibility", 1f);

        EditorUtility.SetDirty(mat);
        return mat;
    }
}
