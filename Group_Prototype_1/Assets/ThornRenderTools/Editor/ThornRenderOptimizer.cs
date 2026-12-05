using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Scene-local editor utility. No runtime scripts, collider changes or prefab asset edits.
public static class ThornRenderOptimizer
{
    const string MazeName = "THORNS - editable layers";
    const string Prefix = "__CombinedThornVisuals";
    const string Menu = "Tools/Thorn Level/Performance/";

    [MenuItem(Menu + "Test - Disable selected maze renderers (Play Mode)")]
    static void TestRenderers() { Test(false); }
    [MenuItem(Menu + "Test - Disable selected maze colliders (Play Mode)")]
    static void TestColliders() { Test(true); }
    static void Test(bool physics)
    {
        var root = Selection.activeGameObject;
        if (!EditorApplication.isPlaying || root == null || root.name != MazeName || !root.activeInHierarchy)
        { Debug.LogWarning("Enter Play Mode and select the ACTIVE '" + MazeName + "' object first."); return; }
        if (physics)
        {
            var all = root.GetComponentsInChildren<Collider>(false).Where(x => x.enabled).ToArray();
            foreach (var c in all) c.enabled = false;
            Debug.Log("Diagnostic: disabled " + all.Length + " colliders. Stop Play Mode to restore. Do not use this configuration for gameplay.");
        }
        else
        {
            var all = root.GetComponentsInChildren<Renderer>(false).Where(x => x.enabled).ToArray();
            foreach (var r in all) r.enabled = false;
            Debug.Log("Diagnostic: disabled " + all.Length + " renderers. Stop Play Mode to restore.");
        }
    }

    static bool ActiveBelow(Transform item, Transform maze)
    {
        for (var t = item; t != maze; t = t.parent)
            if (t == null || !t.gameObject.activeSelf) return false;
        return true; // Ignore the root's active state; future mazes are intentionally inactive.
    }
    static bool Eligible(MeshRenderer r, Transform maze)
    {
        if (!r.enabled || !ActiveBelow(r.transform, maze) || r.forceRenderingOff || r.HasPropertyBlock() || r.additionalVertexStreams != null) return false;
        if (r.GetComponentInParent<LODGroup>(true) != null) return false;
        if (r.lightmapIndex >= 0 && r.lightmapIndex < 65534) return false;
        if (r.realtimeLightmapIndex >= 0 && r.realtimeLightmapIndex < 65534) return false;
        var f = r.GetComponent<MeshFilter>();
        var m = f != null ? f.sharedMesh : null;
        var mats = r.sharedMaterials;
        return m != null && m.isReadable && m.vertexCount > 0 && m.subMeshCount == 1 &&
            m.GetTopology(0) == MeshTopology.Triangles && mats.Length == 1 && mats[0] != null &&
            mats[0].renderQueue <= 2500;
    }

    [MenuItem(Menu + "Combine thorn visuals in active scene")]
    static void Combine()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play Mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path)) { Debug.LogWarning("Save your scene first."); return; }
        var mazes = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .Where(t => t.name == MazeName).ToArray();
        if (mazes.Length != 4) { Debug.LogError("Expected four thorn maze roots in the active scene; found " + mazes.Length + ". No changes made."); return; }
        if (mazes.Any(m => m.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith(Prefix, StringComparison.Ordinal))))
        { Debug.LogWarning("Combined visuals already exist. Do not run twice. Undo or restore the original scene before recombining."); return; }
        if (!EditorUtility.DisplayDialog("Combine thorn visuals", "Make a backup of the scene first. This combines opaque, single-material mesh renderers per layer. Original GameObjects, meshes, colliders and scripts stay in place; only successfully combined source renderers are disabled. Generated mesh assets are stored in Assets/ThornCombinedMeshes. No prefab assets are changed.", "Combine", "Cancel")) return;
        const string baseFolder = "Assets/ThornCombinedMeshes";
        if (!AssetDatabase.IsValidFolder(baseFolder)) AssetDatabase.CreateFolder("Assets", "ThornCombinedMeshes");
        string folder = baseFolder + "/" + scene.name + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string folderGuid = AssetDatabase.CreateFolder(baseFolder, folder.Substring(baseFolder.Length + 1));
        if (string.IsNullOrEmpty(folderGuid)) { Debug.LogError("Could not create mesh asset folder."); return; }
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Combine thorn visuals");
        int before = 0, replaced = 0, created = 0, skipped = 0;
        try
        {
            for (int mi = 0; mi < mazes.Length; mi++)
            {
                var maze = mazes[mi];
                var layers = Enumerable.Range(0, maze.childCount).Select(i => maze.GetChild(i)).ToArray();
                int mazeReplaced = 0, mazeCreated = 0;
                for (int li = 0; li < layers.Length; li++)
                {
                    var layer = layers[li];
                    var candidates = layer.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled && ActiveBelow(r.transform, maze)).ToArray();
                    before += candidates.Length;
                    var eligible = candidates.Where(r => Eligible(r, maze) && (layer.worldToLocalMatrix * r.localToWorldMatrix).determinant > 0).ToArray();
                    skipped += candidates.Length - eligible.Length;
                    // Preserve key render state; each material/state combination gets its own mesh.
                    var groups = eligible.GroupBy(r => new { mat = r.sharedMaterial, r.shadowCastingMode, r.receiveShadows, r.lightProbeUsage, r.reflectionProbeUsage, r.renderingLayerMask, r.motionVectorGenerationMode, layer = r.gameObject.layer, r.sortingLayerID, r.sortingOrder, r.probeAnchor, r.lightProbeProxyVolumeOverride });
                    foreach (var group in groups)
                    {
                        var sources = group.ToArray();
                        if (sources.Length < 2) { skipped += sources.Length; continue; }
                        // Split exceptionally large groups for WebGL compatibility and manageable mesh size.
                        var batch = new List<MeshRenderer>(); int vertices = 0;
                        foreach (var r in sources)
                        {
                            int count = r.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                            if (count > 65000) { skipped++; continue; }
                            if (vertices + count > 65000 && batch.Count > 0)
                            { BakeBatch(batch); batch.Clear(); vertices = 0; }
                            batch.Add(r); vertices += count;
                        }
                        if (batch.Count > 0) BakeBatch(batch);
                        void BakeBatch(List<MeshRenderer> batchSources)
                        {
                            if (batchSources.Count < 2) { skipped += batchSources.Count; return; }
                            var first = batchSources[0];
                            var mesh = new Mesh { name = "ThornCombined", indexFormat = IndexFormat.UInt16 };
                            GameObject obj = null;
                            string asset = null;
                            try
                            {
                                var pieces = batchSources.Select(r => new CombineInstance {
                                    mesh = r.GetComponent<MeshFilter>().sharedMesh, subMeshIndex = 0,
                                    transform = layer.worldToLocalMatrix * r.localToWorldMatrix
                                }).ToArray();
                                mesh.CombineMeshes(pieces, true, true, false);
                                mesh.RecalculateBounds();
                                if (mesh.vertexCount == 0) throw new InvalidOperationException("Empty combined mesh");
                                asset = AssetDatabase.GenerateUniqueAssetPath(folder + "/Maze" + (mi + 1) + "_Layer" + (li + 1) + ".asset");
                                AssetDatabase.CreateAsset(mesh, asset);
                                obj = new GameObject(Prefix + "_" + (mazeCreated + 1), typeof(MeshFilter), typeof(MeshRenderer));
                                obj.transform.SetParent(layer, false);
                                obj.layer = first.gameObject.layer;
                                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                                var rr = obj.GetComponent<MeshRenderer>();
                                rr.sharedMaterial = first.sharedMaterial;
                                rr.shadowCastingMode = first.shadowCastingMode;
                                rr.receiveShadows = first.receiveShadows;
                                rr.lightProbeUsage = first.lightProbeUsage;
                                rr.reflectionProbeUsage = first.reflectionProbeUsage;
                                rr.renderingLayerMask = first.renderingLayerMask;
                                rr.motionVectorGenerationMode = first.motionVectorGenerationMode;
                                rr.sortingLayerID = first.sortingLayerID;
                                rr.sortingOrder = first.sortingOrder;
                                rr.probeAnchor = first.probeAnchor;
                                rr.lightProbeProxyVolumeOverride = first.lightProbeProxyVolumeOverride;
                                Undo.RegisterCreatedObjectUndo(obj, "Create combined thorn mesh");
                            }
                            catch (Exception e)
                            {
                                if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
                                if (asset != null && AssetDatabase.Contains(mesh)) AssetDatabase.DeleteAsset(asset);
                                else if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
                                skipped += batchSources.Count;
                                Debug.LogWarning("Could not combine a group; originals retained: " + e.Message);
                                return;
                            }
                            foreach (var r in batchSources)
                            {
                                Undo.RecordObject(r, "Disable source thorn renderer");
                                r.enabled = false;
                                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                            }
                            replaced += batchSources.Count; mazeReplaced += batchSources.Count;
                            created++; mazeCreated++;
                        }
                    }
                }
                Debug.Log(maze.parent.name + ": " + mazeReplaced + " source renderers replaced with " + mazeCreated + " combined renderers.", maze);
            }
        }
        finally
        {
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
        }
        Debug.Log("Thorn optimization: " + before + " original candidate renderers; " + replaced + " replaced with " + created + "; " + skipped + " retained. Inspect the scene and save. Generated assets: " + folder);
    }
}
