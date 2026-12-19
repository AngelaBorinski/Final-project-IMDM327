using FocusBubble;
using Meta.XR.EnvironmentDepth;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Focus Bubble > Depth Occlusion > Set Up.
/// Adds the Meta Environment Depth manager to the open scene, creates the occlusion material for the focus
/// panel, and assigns it to DeskBoundary. With this on, the virtual wall hides itself wherever your hands or
/// other real objects are closer than the wall, so nothing inside the ring is covered.
/// </summary>
public static class DepthOcclusionSetup
{
    const string Folder = "Assets/FocusBubble/Materials";
    const string MaterialPath = Folder + "/FocusPanelOcclusion.mat";
    const string ShaderName = "FocusBubble/FocusPanelOcclusion";

    [MenuItem("Focus Bubble/Depth Occlusion/Set Up (keep hands visible in the ring)")]
    public static void SetUp()
    {
        // 1. Occlusion material for the panel
        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            Debug.LogError($"[DepthOcclusionSetup] Shader '{ShaderName}' not found. Check Assets/FocusBubble/Shaders.");
            return;
        }
        if (!AssetDatabase.IsValidFolder(Folder))
        {
            AssetDatabase.CreateFolder("Assets/FocusBubble", "Materials");
        }
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "FocusPanelOcclusion" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        else
        {
            mat.shader = shader;
        }

        // 2. Assign it to the Desk Boundary in the open scene
        var boundary = Object.FindFirstObjectByType<DeskBoundary>();
        if (boundary != null)
        {
            Undo.RecordObject(boundary, "Assign occlusion material");
            boundary.occlusionMaterial = mat;
            EditorUtility.SetDirty(boundary);
        }
        else
        {
            Debug.LogWarning("[DepthOcclusionSetup] No DeskBoundary in this scene; material created but not assigned.");
        }

        // 3. Environment Depth manager (one per scene)
        var depth = Object.FindFirstObjectByType<EnvironmentDepthManager>();
        if (depth == null)
        {
            var go = new GameObject("Environment Depth");
            Undo.RegisterCreatedObjectUndo(go, "Add Environment Depth");
            depth = go.AddComponent<EnvironmentDepthManager>();
        }
        Undo.RecordObject(depth, "Configure Environment Depth");
        depth.OcclusionShadersMode = OcclusionShadersMode.HardOcclusion;
        depth.RemoveHands = false;   // keep hands in the depth map so they are not covered
        EditorUtility.SetDirty(depth);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[DepthOcclusionSetup] Depth occlusion set up. Save the scene (Ctrl+S), then build to the headset. " +
                  "Check Meta > Project Setup Tool for any Depth API warnings.");
    }
}
