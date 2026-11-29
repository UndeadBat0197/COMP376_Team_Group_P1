using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

public static class OptimizeThornScene
{
    [MenuItem("Tools/Thorn Level/Optimize Existing Scene")]
    public static void Optimize()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        var managers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ThornReconstruction>(true)).ToArray();
        if (managers.Length != 1 || managers[0].trunks == null || managers[0].trunks.Length != 4 || managers[0].trunks.Any(t => t == null || t.gameObject.scene != scene))
        { Debug.LogError("Open the generated four-trunk reconstruction scene first."); return; }
        var manager = managers[0];
        var mazes = manager.trunks.Select(t => t.Find("THORNS - editable layers")).ToArray();
        if (mazes.Any(t => t == null)) { Debug.LogError("Missing thorn maze root. No changes made."); return; }
        if (!EditorUtility.DisplayDialog("Optimize thorn scene", "Disable future maze roots in the saved scene and turn off thorn shadow casting. The runtime manager activates each maze when its trunk connects. No geometry or layout is removed. Save a backup first.", "Optimize", "Cancel")) return;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Optimize thorn scene");
        int renderers = 0;
        for (int i = 0; i < mazes.Length; i++)
        {
            var root = mazes[i].gameObject;
            Undo.RecordObject(root, "Set initial maze visibility");
            root.SetActive(i == 0);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.shadowCastingMode == ShadowCastingMode.Off) continue;
                Undo.RecordObject(renderer, "Disable thorn shadows");
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                renderers++;
            }
        }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Thorn optimization applied: only maze 1 initially active; disabled shadow casting on " + renderers + " renderers. Save scene after inspection. Completed mazes remain active unless Unload Completed Mazes is enabled on the manager.");
    }
}
