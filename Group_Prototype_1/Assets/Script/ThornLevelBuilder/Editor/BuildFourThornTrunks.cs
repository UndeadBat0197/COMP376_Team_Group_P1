using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds an editable scene using the project's original geometry, not replacement primitives.
public static class BuildFourThornTrunks
{
    const string OutputName = "Level-Thorn-Reconstruction.unity";
    // Based on the ten axial rows in Level_Thorn_Maze, not the eight-row template.
    // Each active row has one contiguous opening. Consecutive openings overlap
    // so the long thorn patches do not form a sealed wall at the row boundary.
    static readonly float[] RowZ = { -25.4f,-19.4f,-13.4f,-7.4f,-1.9f,3.6f,9.1f,14.6f,20.1f,25.6f };
    static readonly int[][][] Layout = {
        new[] { new[]{30,20}, new[]{20,20}, new[]{10,20}, Array.Empty<int>(), new[]{20,20}, new[]{30,20}, new[]{0,20}, Array.Empty<int>(), new[]{10,20}, new[]{0,20} },
        new[] { new[]{30,16}, new[]{22,16}, new[]{14,16}, new[]{6,16}, new[]{14,16}, new[]{22,16}, Array.Empty<int>(), new[]{30,16}, new[]{38,16}, new[]{6,16} },
        new[] { new[]{30,14}, new[]{22,14}, new[]{14,14}, new[]{6,14}, new[]{14,14}, new[]{22,14}, new[]{30,14}, new[]{38,14}, new[]{30,14}, new[]{22,14} },
        new[] { new[]{30,12}, new[]{24,12}, new[]{18,12}, new[]{12,12}, new[]{6,12}, new[]{12,12}, new[]{18,12}, new[]{24,12}, new[]{30,12}, new[]{36,12} }
    };
    static void ValidateLayout() {
        for(int n=0;n<Layout.Length;n++) {
            int[] previous=null;
            for(int l=0;l<RowZ.Length;l++) {
                var gap=Layout[n][l]; if(gap.Length==0){previous=null;continue;}
                if(previous!=null) {
                    int shared=Enumerable.Range(0,40).Count(k=>InGap(k,new[]{previous[0],previous[1]-4}) && InGap(k,new[]{gap[0],gap[1]-4}));
                    if(shared<2)throw new Exception("Insufficient nominal corridor overlap: trunk "+(n+1)+", row "+(l+1));
                }
                previous=gap;
            }
        }
    }
    static void Carve(Transform maze,Transform[] layers,Dictionary<int,Transform> library,int n) {
        Clear(maze);
        for(int l=0;l<RowZ.Length;l++) {
            var gaps=Layout[n][l]; if(gaps.Length==0)continue;
            var ring=New($"LAYER {l+1:00} - zigzag",maze,new Vector3(0,0,RowZ[l])).transform;
            var original=layers[Mathf.Clamp(l-3,0,layers.Length-1)].Cast<Transform>().Where(x=>PatchIndex(x)>=0).ToDictionary(PatchIndex);
            for(int k=0;k<40;k++) {
                if(InGap(k,gaps))continue;
                Transform src=original.TryGetValue(k,out var local)?local:library[k];
                var patch=Copy(src.gameObject,ring); var pos=src.localPosition; pos.z=0;patch.transform.localPosition=pos;patch.SetActive(true);
            }
        }
    }
    [MenuItem("Tools/Thorn Level/Recarve Existing Four Trunks - Zigzag")]
    public static void Recarve() {
        if(EditorApplication.isPlaying)return;
        var dest=SceneManager.GetActiveScene();
        var mazes=Enumerable.Range(1,4).Select(n=>Need(dest,$"Trunk {n:00}").Find("THORNS - editable layers")).ToArray();
        if(mazes.Any(m=>m==null))throw new Exception("Open the generated reconstruction scene first.");
        ValidateLayout();
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        if(!EditorUtility.DisplayDialog("Recarve thorn mazes","Replace only the four thorn layouts in the open scene? Trunks, acorns, camera and reconstruction references are preserved. Save a backup first.","Recarve","Cancel"))return;
        var source=EditorSceneManager.OpenScene(FindScene("reusableLater"),OpenSceneMode.Additive);
        try {
            var layers=Need(source,"THORNS - REMOVE PATCHES TO CARVE YOUR PATH").Cast<Transform>().Where(x=>x.name.StartsWith("LAYER ")).OrderBy(x=>x.name).ToArray();
            var library=layers.SelectMany(x=>x.Cast<Transform>()).Where(x=>PatchIndex(x)>=0).GroupBy(PatchIndex).ToDictionary(x=>x.Key,x=>x.First());
            if(layers.Length!=8||library.Count!=40)throw new Exception("Unexpected source thorn geometry.");
            SceneManager.SetActiveScene(dest);
            for(int n=0;n<4;n++)Carve(mazes[n],layers,library,n);
            EditorSceneManager.MarkSceneDirty(dest);
            Debug.Log("Recarved four zigzag mazes. Inspect and save the scene after testing.");
        } finally {EditorSceneManager.CloseScene(source,true);}
    }
    static string FindScene(string name) {
        var matches = AssetDatabase.FindAssets("t:Scene " + name).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => System.IO.Path.GetFileNameWithoutExtension(p).Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(matches.Length!=1) throw new Exception("Expected exactly one scene named " + name + ". Found " + matches.Length);
        return matches[0];
    }
    static Transform Find(Scene s,string name) => s.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true)).FirstOrDefault(x=>x.name==name);
    static Transform Need(Scene s,string name) => Find(s,name) ?? throw new Exception("Missing source object: "+name);
    static void Remove(GameObject g) { if(g!=null) UnityEngine.Object.DestroyImmediate(g); }
    static void Clear(Transform t) { for(int i=t.childCount-1;i>=0;i--) Remove(t.GetChild(i).gameObject); }
    static GameObject New(string name,Transform parent,Vector3 pos) { var g=new GameObject(name); g.transform.SetParent(parent,false); g.transform.localPosition=pos; return g; }
    static GameObject Copy(GameObject source,Transform parent) { var g=UnityEngine.Object.Instantiate(source,parent,false); g.name=source.name; return g; }
    static int PatchIndex(Transform p) { var m=Regex.Match(p.name,@"^Thorn Patch (\d+)"); return m.Success?int.Parse(m.Groups[1].Value)-1:-1; }
    static bool InGap(int patch,int[] gaps) { for(int i=0;i<gaps.Length;i+=2) { int start=(gaps[i]-gaps[i+1]/2+40)%40; if((patch-start+40)%40<gaps[i+1])return true; } return false; }
    static void SetField(Component c,string property,UnityEngine.Object value) { if(c==null)return; var so=new SerializedObject(c); var p=so.FindProperty(property); if(p!=null){p.objectReferenceValue=value;so.ApplyModifiedPropertiesWithoutUndo();} }
    [MenuItem("Tools/Thorn Level/Build Four Trunks")]
    public static void Build() {
        ValidateLayout();
        if(EditorApplication.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        string preview=FindScene("Level_Thorn_Maze_preview"), full=FindScene("reusableLater");
        string output=System.IO.Path.GetDirectoryName(preview).Replace('\\','/')+"/"+OutputName;
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(output)!=null) { EditorUtility.DisplayDialog("Scene already exists","Rename or remove the previously generated scene before rebuilding. No files were overwritten.","OK");return; }
        if(!AssetDatabase.CopyAsset(preview,output))throw new Exception("Unable to copy source scene.");
        var dest=EditorSceneManager.OpenScene(output,OpenSceneMode.Single);
        var source=EditorSceneManager.OpenScene(full,OpenSceneMode.Additive);
        try {
            var sourceThorns=Need(source,"THORNS - REMOVE PATCHES TO CARVE YOUR PATH");
            var layers=sourceThorns.Cast<Transform>().Where(x=>x.name.StartsWith("LAYER ")).OrderBy(x=>x.name).ToArray();
            if(layers.Length!=8)throw new Exception("Expected 8 source layers.");
            var library=layers.SelectMany(x=>x.Cast<Transform>()).Where(x=>PatchIndex(x)>=0).GroupBy(PatchIndex).ToDictionary(x=>x.Key,x=>x.First());
            if(library.Count!=40)throw new Exception("Expected 40 angular patch slots in source.");
            var rot=Need(dest,"Tree (turns with the buttons)");
            var oldTree=Need(dest,"Tree Level (1)");
            var pipe=Need(dest,"02 - woodenPipe plain JOINED (1)");
            var goal=Need(dest,"GOAL ACORN - no interior landing");
            var player=Need(dest,"Third Person Player");
            // Keep the source player, camera, lighting, GameManager and existing TreeRotator.
            // Templates are temporary children outside the old tree so deletion is safe.
            SceneManager.SetActiveScene(dest);
            var templates=New("TEMP BUILD TEMPLATES",null,Vector3.zero);
            var pipeTemplate=Copy(pipe.gameObject,templates.transform);
            var acornTemplate=Copy(goal.gameObject,templates.transform); if(PrefabUtility.IsOutermostPrefabInstanceRoot(acornTemplate))PrefabUtility.UnpackPrefabInstance(acornTemplate,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            foreach(var c in acornTemplate.GetComponentsInChildren<MonoBehaviour>(true)) if(c!=null && (c.GetType().Name=="GoalAcorn" || c.GetType().Name=="Fruit")) RemoveComponent(c);
            Clear(rot);
            foreach(var t in oldTree.Cast<Transform>().ToArray()) if(t!=rot) Remove(t.gameObject);
            if(goal!=null)Remove(goal.gameObject);
            var cutter=Find(dest,"CylinderToCut"); if(cutter!=null)Remove(cutter.gameObject);
            // Determine actual pipe length from the original prefab instance.
            var renderers=pipeTemplate.GetComponentsInChildren<Renderer>(true);
            if(renderers.Length==0)throw new Exception("Pipe has no renderers; restore the original prefab assets.");
            Bounds bounds=renderers[0].bounds; foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            float length=bounds.size.z; if(length<15 || length>50)throw new Exception("Unexpected pipe length: "+length+". Check the source pipe.");
            float trunkLength=3*length, gap=12f;
            var roots=new Transform[4]; var fruits=new GameObject[4]; var checkpoints=new Transform[4]; var endCaps=new GameObject[8];
            for(int n=0;n<4;n++) {
                var root=New($"Trunk {n+1:00}",rot,new Vector3(0,0,n*(trunkLength+gap))).transform; roots[n]=root;
                var shell=New("Original wooden pipes",root,Vector3.zero).transform;
                for(int p=-1;p<=1;p++){var piece=Copy(pipeTemplate,shell);piece.name=$"Wooden pipe {p+2}";piece.transform.localPosition=new Vector3(0,0,p*length);piece.SetActive(true);}
                var maze=New("THORNS - editable layers",root,Vector3.zero).transform;
                Carve(maze,layers,library,n);
                // Nonrotating-looking caps are simple temporary wooden discs, removed on connection.
                for(int side=0;side<2;side++) {
                    var cap=GameObject.CreatePrimitive(PrimitiveType.Cylinder);cap.name=side==0?"TreeEnd_Start":"TreeEnd_Exit";cap.transform.SetParent(root,false);cap.transform.localPosition=new Vector3(0,0,(side==0?-1:1)*trunkLength/2);cap.transform.localRotation=Quaternion.Euler(90,0,0);cap.transform.localScale=new Vector3(20,0.35f,20);
                    foreach(var col in cap.GetComponents<Collider>()) RemoveComponent(col); var capCollider=cap.AddComponent<BoxCollider>();capCollider.size=new Vector3(1.1f,2f,1.1f); var material=renderers[0].sharedMaterial;if(material!=null)cap.GetComponent<Renderer>().sharedMaterial=material;endCaps[n*2+side]=cap;
                }
                var a=Copy(acornTemplate,root); a.name=$"Acorn {n+1:00}"; a.transform.localPosition=new Vector3(0,-8.7f,trunkLength/2-5);a.SetActive(true);
                // The runtime manager keeps pickups at the interior floor as the trunk rotates.
                var pickup=a.AddComponent<ThornTrunkPickup>();pickup.index=n;fruits[n]=a;
                foreach(var col in a.GetComponentsInChildren<Collider>(true)) RemoveComponent(col); var sc=a.AddComponent<SphereCollider>();sc.isTrigger=true;sc.radius=1.1f/Mathf.Max(0.01f,Mathf.Abs(a.transform.lossyScale.x)); var rb=a.GetComponent<Rigidbody>();if(rb==null)rb=a.AddComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
                var cp=New($"Checkpoint {n+1:00}",root,new Vector3(0,-9.5f,-trunkLength/2+4));checkpoints[n]=cp.transform;
            }
            Remove(templates);
            var controller=player.GetComponentInChildren<CharacterController>(true);if(controller==null)throw new Exception("Missing CharacterController on source player.");
            player.position=checkpoints[0].position;player.rotation=Quaternion.identity; var main=Need(dest,"Main Camera");main.position=player.position+new Vector3(0,3,-5);main.rotation=Quaternion.LookRotation(Vector3.forward);var follow=Find(dest,"Third Person Camera");if(follow!=null){follow.position=main.position;follow.rotation=main.rotation;}
            var respawn=player.GetComponentInChildren<NearestRespawn>(true);
            if(respawn!=null){respawn.treeRotator=rot.GetComponent<TreeRotator>();respawn.startsInside=true;respawn.insideRespawnPoints=checkpoints;respawn.insideFallback=checkpoints[0];respawn.outsideRespawnPoints=Array.Empty<Transform>();respawn.outsideFallback=null;respawn.restoreCheckpointTreeAngle=false;}
            var health=player.GetComponentInChildren<PlayerHealth>(true);if(health!=null)health.respawnPoint=checkpoints[0];
            var manager=New("Thorn Reconstruction Manager",null,Vector3.zero).AddComponent<ThornReconstruction>();
            manager.trunks=roots;manager.acorns=fruits;manager.caps=endCaps;manager.checkpoints=checkpoints;manager.player=controller;manager.rotator=rot.GetComponents<MonoBehaviour>().FirstOrDefault(x=>x!=null&&x.GetType().Name=="TreeRotator");manager.gap=gap;manager.trunkLength=trunkLength;
            for(int n=0;n<4;n++){fruits[n].transform.SetParent(manager.transform,true);checkpoints[n].SetParent(manager.transform,true);fruits[n].GetComponent<ThornTrunkPickup>().manager=manager;}
            EditorSceneManager.CloseScene(source,true);
            EditorSceneManager.MarkSceneDirty(dest);
            if(!EditorSceneManager.SaveScene(dest))throw new Exception("Unable to save generated scene.");
            Selection.activeGameObject=roots[0].gameObject;Debug.Log("Created "+output+" using original thorn patches. Inspect seams and test each maze in Play Mode.");
        } catch(Exception e){Debug.LogException(e); if(source.isLoaded)EditorSceneManager.CloseScene(source,true); Debug.LogError("Build failed. Original source scenes are unchanged. Delete the incomplete generated scene before retrying.");}
    }
    static void RemoveComponent(Component c) { if(c!=null)UnityEngine.Object.DestroyImmediate(c); }
}
