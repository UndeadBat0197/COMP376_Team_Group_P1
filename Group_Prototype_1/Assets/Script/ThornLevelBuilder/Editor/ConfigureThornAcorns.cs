using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
public static class ConfigureThornAcorns
{
    [MenuItem("Tools/Thorn Level/Configure Scattered Acorns")]
    static void Configure()
    {
        var scene=SceneManager.GetActiveScene();
        var managers=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<ThornReconstruction>(true)).ToArray();
        if(managers.Length!=1){Debug.LogError("Open your thorn reconstruction scene.");return;}
        var m=managers[0];
        if(m.trunks==null || m.acornGroups==null || m.mazeExits==null || m.acornGroups.Length!=m.trunks.Length || m.mazeExits.Length!=m.trunks.Length){Debug.LogError("Assign one acorn group and maze exit per trunk.");return;}
        for(int i=0;i<m.trunks.Length;i++){
            var g=m.acornGroups[i]; var e=m.mazeExits[i];
            if(g==null || e==null || g.childCount==0 || m.trunks[i]==null || !g.IsChildOf(m.trunks[i]) || !e.transform.IsChildOf(m.trunks[i]) || g.gameObject.scene!=scene || e.gameObject.scene!=scene){Debug.LogError("Assign a nonempty acorn group and exit under the corresponding trunk: "+(i+1));return;}
        }
        if(!EditorUtility.DisplayDialog("Configure scattered acorns","Convert direct children of the assigned groups to maze pickups, disable old end acorns outside those groups, and configure exit triggers. Save a backup first.","Configure","Cancel"))return;
        Undo.IncrementCurrentGroup(); int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Configure scattered acorns");
        for(int i=0;i<m.trunks.Length;i++){
            var g=m.acornGroups[i];
            foreach(Transform child in g){
                var go=child.gameObject;
                foreach(var b in go.GetComponentsInChildren<MonoBehaviour>(true)) if(b!=null && (b.GetType().Name=="GoalAcorn" || b.GetType().Name=="Fruit" || (b is ThornTrunkPickup && b.gameObject!=go))) Undo.DestroyObjectImmediate(b);
                var pickup=go.GetComponent<ThornTrunkPickup>(); if(pickup==null)pickup=Undo.AddComponent<ThornTrunkPickup>(go);
                Undo.RecordObject(pickup,"Configure pickup");pickup.manager=m;pickup.index=i;PrefabUtility.RecordPrefabInstancePropertyModifications(pickup);
                var c=go.GetComponent<Collider>(); if(c==null)c=Undo.AddComponent<SphereCollider>(go);
                Undo.RecordObject(c,"Pickup trigger");c.isTrigger=true;PrefabUtility.RecordPrefabInstancePropertyModifications(c);
                Undo.RecordObject(go,"Enable pickup");go.SetActive(true);PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            }
            var e=m.mazeExits[i]; Undo.RecordObject(e,"Configure exit");e.manager=m;e.index=i;
            var box=e.GetComponent<BoxCollider>();Undo.RecordObject(box,"Exit trigger");box.isTrigger=true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(e);PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            Undo.RecordObject(g.gameObject,"Initial acorn visibility");g.gameObject.SetActive(i==0);
        }
        if(m.acorns!=null)foreach(var old in m.acorns)if(old!=null && !m.acornGroups.Any(g=>old.transform.IsChildOf(g))){Undo.RecordObject(old,"Disable legacy end acorn");old.SetActive(false);}
        Undo.CollapseUndoOperations(group);EditorSceneManager.MarkSceneDirty(scene);Debug.Log("Scattered acorns configured. Save the scene.");
    }
}
