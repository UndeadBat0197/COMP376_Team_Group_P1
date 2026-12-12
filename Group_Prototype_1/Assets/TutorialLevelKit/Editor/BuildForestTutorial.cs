#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static class BuildForestTutorial
{
    const string Source="Assets/Scenes/Level-platformerFinal-narges.unity";
    const string Thorns="Assets/Scenes/narges/reusableLater.unity";
    const string Max="Assets/Scenes/max/GetOver_level_2_by max.unity";
    const string Output="Assets/Scenes/Level-Tutorial-narges.unity";
    const string Generated="Assets/TutorialLevelGenerated";
    const float Outer=11.25f, Inner=10.875f, Unit=22.5f, Gap=16f;
    const int Sides=64;
    static Material bark,wood,rings;
    static GameObject capPrefab,acornPrefab;
    static Mesh[] patchMeshes;static Material[] patchMaterials;
    static BoxCollider patchCollider;static float patchDamage;
    static MeshRenderer platformRenderer;
    static MeshFilter platformFilter;

    [MenuItem("Tools/Forest Tutorial/Build new tutorial scene")]
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(Output)!=null || AssetDatabase.IsValidFolder(Generated))
        {EditorUtility.DisplayDialog("Tutorial already exists","Nothing overwritten. Rename/move the existing scene AND its generated asset folder (or delete the generated scene and folder if intentionally rebuilding).","OK");return;}
        foreach(string f in new[]{Source,Thorns,Max})if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(f)){Debug.LogError("Tutorial builder: missing "+f);return;}
        Scene d=default,t=default,m=default;
        try
        {
            AssetDatabase.CreateFolder("Assets","TutorialLevelGenerated");
            if(!AssetDatabase.CopyAsset(Source,Output))throw new Exception("Could not copy platformer scene.");
            d=EditorSceneManager.OpenScene(Output,OpenSceneMode.Single);
            t=EditorSceneManager.OpenScene(Thorns,OpenSceneMode.Additive);
            m=EditorSceneManager.OpenScene(Max,OpenSceneMode.Additive);
            SceneManager.SetActiveScene(d);
            bark=NeedAsset<Material>("Assets/TreeLevel/Resources/TreeLevel/Tree_Bark.mat");
            wood=NeedAsset<Material>("Assets/TreeLevel/Materials/Tree_Wood.mat");
            capPrefab=NeedAsset<GameObject>("Assets/Prefabs/environment/treeEnd.prefab");
            rings=capPrefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            acornPrefab=NeedAsset<GameObject>("Assets/Prefabs/Object/Goal Acorn.prefab");
            // Exact platform mesh and material from the first actual rotating platform in the platformer scene.
            var platform=Need(d,"obstacles").Cast<Transform>().First(x=>x.GetComponentInChildren<MeshFilter>(true)!=null);
            platformFilter=platform.GetComponentInChildren<MeshFilter>(true); platformRenderer=platformFilter.GetComponent<MeshRenderer>();
            if(!platformFilter.sharedMesh || !platformRenderer)throw new Exception("Platform source mesh/material unavailable.");
            // Keep a persistent mesh reference, since the old scene geometry is about to be removed.
            Mesh platformMesh=Persist(Object.Instantiate(platformFilter.sharedMesh),"PlatformerDisc");
            Material platformMat=platformRenderer.sharedMaterial;
            var maxPlank=Need(m,"L_box_Plank1");var maxBoard=Need(m,"Mush_board (1)");
            var plankFilter=maxPlank.GetComponent<MeshFilter>();var boardFilter=maxBoard.GetComponent<MeshFilter>();
            Mesh plankMesh=Persist(Object.Instantiate(plankFilter.sharedMesh),"MaxPlank");Material plankMat=maxPlank.GetComponent<MeshRenderer>().sharedMaterial;
            Mesh boardMesh=Persist(Object.Instantiate(boardFilter.sharedMesh),"MaxMushBoard");Material boardMat=maxBoard.GetComponent<MeshRenderer>().sharedMaterial;
            var sourceLayer=Need(t,"THORNS - REMOVE PATCHES TO CARVE YOUR PATH").Cast<Transform>().OrderBy(x=>x.name).First(x=>x.name.StartsWith("LAYER "));
            var patch=sourceLayer.Cast<Transform>().First(x=>x.name.StartsWith("Thorn Patch 01 @"));
            patchCollider=patch.GetComponent<BoxCollider>();patchDamage=patch.GetComponent<ToonHazard>().damage;
            if(!patchCollider)throw new Exception("Thorn source patch missing BoxCollider.");
            BakePatch(patch);
            var tree=Need(d,"Tree (turns with the buttons)");var level=Need(d,"Tree Level (1)");
            var player=Need(d,"Third Person Player");var cam=Need(d,"Main Camera").GetComponent<Camera>();
            var movement=player.GetComponent<ThirdPersonMovement>();var controller=player.GetComponent<CharacterController>();var health=player.GetComponent<PlayerHealth>();
            if(!movement||!controller||!health||!cam)throw new Exception("Player/camera components missing in platformer scene.");
            // Extract existing crown before clearing source level. Its meshes are standard scene assets.
            var originalBranches=FindAll(d).Where(x=>x.name.StartsWith("Branch 8") && !x.name.Contains("Leaves")).OrderBy(x=>x.name).ToArray();
            var temporary=New("TEMP crown",null,Vector3.zero);
            var crownCopies=new List<Transform>();
            foreach(var b in originalBranches){var clone=Object.Instantiate(b.gameObject,temporary,false);clone.name=b.name;clone.transform.localPosition=new Vector3(b.position.x,b.position.y,b.position.z);clone.transform.localRotation=b.rotation;clone.transform.localScale=b.lossyScale;crownCopies.Add(clone.transform);}
            float sourceCrownZ=crownCopies.Count>0?crownCopies.Average(x=>x.position.z):0;
            // Existing builder can regenerate decorations in Awake; remove only in copied scene.
            var oldBuilder=level.GetComponent<TreeLevelBuilder>();if(oldBuilder)Object.DestroyImmediate(oldBuilder);
            foreach(var ch in tree.Cast<Transform>().ToArray())Object.DestroyImmediate(ch.gameObject);
            foreach(var ch in level.Cast<Transform>().ToArray())if(ch!=tree)Object.DestroyImmediate(ch.gameObject);
            foreach(var name in new[]{"GameManager","Platformer Bloom Manager","CylinderToCut"}){var old=Find(d,name);if(old)Object.DestroyImmediate(old.gameObject);}
            tree.localPosition=Vector3.zero;tree.localRotation=Quaternion.identity;tree.localScale=Vector3.one;
            var rotator=tree.GetComponent<TreeRotator>();if(!rotator)rotator=tree.gameObject.AddComponent<TreeRotator>();
            rotator.rotationAxis=TreeRotator.RotationAxis.Z;rotator.rotationMode=TreeRotator.RotationMode.Interruptible180;rotator.halfTurnDuration=10;rotator.useRotationLimit=false;rotator.disablePlayerInput=false;rotator.enablePlayerPush=false;rotator.checkpointAngle=0;rotator.turnLeftKey=KeyCode.Q;rotator.turnRightKey=KeyCode.E;
            // Clear legacy checkpoint references and disable component only in new scene.
            foreach(var r in player.GetComponentsInChildren<NearestRespawn>(true))r.enabled=false;
            foreach(var u in player.GetComponentsInChildren<HealthUI>(true))u.enabled=false;
            health.maxHealth=5;health.onDeath=PlayerHealth.DeathAction.Respawn;
            // Non-rotating objects live outside tree, moving group remains under shared pivot.
            var fixedRoot=New("World (does not turn)",level,Vector3.zero);
            var manager=New("Forest Tutorial Manager",null,Vector3.zero).gameObject.AddComponent<ForestTutorial>();
            manager.rotator=rotator;manager.movement=movement;manager.player=controller;manager.health=health;manager.view=cam;manager.respawnPoint=New("Active Respawn",manager.transform,Vector3.zero);
            manager.sections=new ForestTutorial.Section[5];manager.gapPlatforms=new GameObject[4];
            manager.pickupSound=FindClip("ButtonClick.wav.mp3");
            float zStart=0;
            for(int i=0;i<5;i++)
            {
                bool hollow=i==1||i==3;float length=hollow?Unit*2:Unit;
                var s=new ForestTutorial.Section{length=length};manager.sections[i]=s;
                s.root=New($"Trunk {i+1:00} - {(hollow?"double hollow":"plain")}",tree,new Vector3(0,0,zStart+length/2));
                var shell=New("Original wooden pipes",s.root,Vector3.zero);
                if(hollow)
                {
                    s.damagedShell=New("Damaged pair - entrance and exit holes",shell,Vector3.zero).gameObject;
                    s.healedShell=New("Healed pair - no holes",shell,Vector3.zero).gameObject;
                    var a=New("Wooden pipe with entrance",s.damagedShell.transform,new Vector3(0,0,-Unit/2));
                    var b=New("Wooden pipe with exit",s.damagedShell.transform,new Vector3(0,0,Unit/2));
                    MakePipe(a,-3.75f);MakePipe(b,3.75f);
                    MakePipe(New("Healed pipe 1",s.healedShell.transform,new Vector3(0,0,-Unit/2)),null);
                    MakePipe(New("Healed pipe 2",s.healedShell.transform,new Vector3(0,0,Unit/2)),null);
                    s.healedShell.SetActive(false);
                    // Hidden collision-only covers stop a rotating hole dropping the fox through the floor.
                    s.safetyHatches=New("Interior safety hatches - collision only",s.root,Vector3.zero).gameObject;
                    foreach(float hz in new[]{-15f,15f})
                    {
                        Mesh cover=Persist(TreeMeshes.TubeSurface("Safety hatch",Inner,hz-4,hz+4,Sides,true,8,180,28.125f,hz-4,hz+4,true),"SafetyHatch_"+(hz<0?"Entry":"Exit"));
                        var h=New(hz<0?"Entrance safety collider":"Exit safety collider",s.safetyHatches.transform,Vector3.zero);h.gameObject.AddComponent<MeshCollider>().sharedMesh=cover;
                    }
                    s.safetyHatches.SetActive(false);
                    s.entryMarker=Marker("Suction IN - move this marker only with the opening",s.root,-15,Outer+.08f,platformMesh,platformMat,false);
                    s.exitMarker=Marker("Suction OUT",s.root,15,Outer+.08f,platformMesh,platformMat,false);
                    // Guide marks are small nonblocking discs beside hole, not a solid covering.
                    s.alignmentMarker=New("Automatic realignment zone (starts at Z +11.8)",s.root,new Vector3(0,-9,11.8f)).gameObject;
                    var th=New("THORNS - editable layers",s.root,Vector3.zero);s.thorns=th.gameObject;
                    if(i==1){Layer(th,1,-4,90,20);Layer(th,2,6,270,20);}
                    else {Layer(th,1,-5,90,22);Layer(th,2,1.5f,160,22);Layer(th,3,7.5f,270,22);}
                    // Optional full rings are included disabled for additional hand-carving.
                    var spare=New("OPTIONAL full layer - carve before enabling",th,Vector3.zero);Layer(spare,1,0,0,0);spare.gameObject.SetActive(false);
                    // Keep thorn geometry visible in editor. Runtime controller only activates current interior.
                    var landing=New($"Interior landing {i+1:00} - fixed",fixedRoot,new Vector3(0,-Inner+.5f,s.root.position.z-15));
                    Disc(landing,platformMesh,platformMat,new Vector3(7,.6f,7));s.landingPlatform=landing.gameObject;s.landingPlatform.SetActive(false);
                    s.insideAcorns=New("Acorns - inside",s.root,Vector3.zero);Acorn(s.insideAcorns,new Vector3(0,-Inner+1.55f,-12.4f));Acorn(s.insideAcorns,new Vector3(0,-Inner+1.25f,12.7f));
                }
                else MakePipe(New("Wooden pipe - no holes",shell,Vector3.zero),null);
                s.startCap=Cap(s.root,"TreeEnd_Start",-length/2);s.endCap=Cap(s.root,"TreeEnd_End",length/2);
                s.outsideAcorns=New("Acorns - exterior",s.root,Vector3.zero);
                if(!hollow)Acorn(s.outsideAcorns,new Vector3(0,Outer+1.0f,i==4?5:0));
                s.obstacles=New("Exterior obstacles - from Max",s.root,Vector3.zero).gameObject;
                if(i==2)
                {
                    // Short planks on alternating sides; wide central bypass, no moving trap scripts.
                    Obstacle(s.obstacles.transform,"L_box_Plank1 - low hop",plankMesh,plankMat,new Vector3(-2.4f,Outer+.45f,-4),new Vector3(5,1,1.7f),0);
                    Obstacle(s.obstacles.transform,"L_box_Plank1 - side step",plankMesh,plankMat,new Vector3(2.4f,Outer+.5f,3.8f),new Vector3(5,1,1.7f),0);
                }
                if(i==4)Obstacle(s.obstacles.transform,"Mush_board - low raised step",boardMesh,boardMat,new Vector3(0,Outer+.45f,-4.5f),new Vector3(6,1.1f,3.3f),0);
                if(i<4)
                {
                    // A fixed stepping disc gives time to observe. Next disc rotates with tree.
                    // Use one shared parent in world for toggling, with rotating disc referenced separately below.
                    var gapRoot=New($"Gap {i+1:00} - platforms",fixedRoot,Vector3.zero);
                    var fixedDisc=New("Fixed platform - safe",gapRoot,new Vector3(0,Outer-.35f,zStart+length+4));Disc(fixedDisc,platformMesh,platformMat,new Vector3(7,.7f,7));
                    var rotating=New("Rotating platform - Q/E",tree,new Vector3(0,-(Outer-.35f),zStart+length+12));rotating.localRotation=Quaternion.Euler(0,0,180);Disc(rotating,platformMesh,platformMat,new Vector3(7,.7f,7));
                    var bridge=gapRoot.gameObject.AddComponent<TutorialGapLink>();bridge.rotating=rotating.gameObject;manager.gapPlatforms[i]=gapRoot.gameObject;
                }
                zStart+=length+Gap;
            }
            // Crown from the existing platformer; resize relative to new single-length head section.
            var last=manager.sections[4];manager.crown=crownCopies.ToArray();
            foreach(var b in crownCopies)
            {
                Vector3 p=b.position;Quaternion r=b.rotation;Vector3 scale=b.localScale;
                b.SetParent(last.root,false);b.localPosition=new Vector3(p.x*.55f,p.y*.55f,last.length/2-1+(p.z-sourceCrownZ)*.5f);b.localRotation=r;b.localScale=scale*.45f;
                foreach(var c in b.GetComponentsInChildren<Collider>(true))c.enabled=false;
            }
            Object.DestroyImmediate(temporary.gameObject);
            float feet=(controller.height*.5f-controller.center.y)*Mathf.Abs(controller.transform.lossyScale.y);
            player.SetPositionAndRotation(manager.sections[0].root.position+new Vector3(0,Outer+feet+.15f,-Unit/2+4),Quaternion.identity);
            manager.respawnPoint.SetPositionAndRotation(player.position,player.rotation);health.respawnPoint=manager.respawnPoint;
            cam.transform.SetPositionAndRotation(player.position+new Vector3(0,3,-7),Quaternion.LookRotation(new Vector3(0,-.2f,1)));
            var follow=Find(d,"Third Person Camera");
            if(follow)
            {
                follow.SetPositionAndRotation(cam.transform.position,cam.transform.rotation);
                foreach(var component in follow.GetComponents<MonoBehaviour>())
                {
                    if(!component)continue;
                    var so=new SerializedObject(component);
                    var lens=so.FindProperty("Lens.FieldOfView");if(lens!=null)lens.floatValue=85;
                    var damping=so.FindProperty("TrackerSettings.PositionDamping");if(damping!=null&&damping.propertyType==SerializedPropertyType.Vector3)damping.vector3Value=new Vector3(.15f,.15f,.15f);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    if(PrefabUtility.IsPartOfPrefabInstance(component))PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                }
            }
            EditorSceneManager.CloseScene(t,true);EditorSceneManager.CloseScene(m,true);
            SceneManager.SetActiveScene(d);EditorSceneManager.MarkSceneDirty(d);
            if(!EditorSceneManager.SaveScene(d))throw new Exception("Could not save generated scene.");
            var scenes=EditorBuildSettings.scenes.ToList();if(!scenes.Any(x=>x.path==Output)){scenes.Add(new EditorBuildSettingsScene(Output,true));EditorBuildSettings.scenes=scenes.ToArray();}
            AssetDatabase.SaveAssets();Selection.activeGameObject=manager.gameObject;
            Debug.Log("Forest tutorial created: "+Output+". Five sections, seven pipe pieces, four gaps, editable thorn patches. Test suction and join transitions before publishing.",manager);
        }
        catch(Exception e){Debug.LogException(e);Debug.LogError("Tutorial build failed. Original scenes were not saved/overwritten. Remove incomplete tutorial scene and generated folder before retrying.");}
        finally{if(t.IsValid()&&t.isLoaded)EditorSceneManager.CloseScene(t,true);if(m.IsValid()&&m.isLoaded)EditorSceneManager.CloseScene(m,true);}
    }
    static T NeedAsset<T>(string path)where T:Object {var a=AssetDatabase.LoadAssetAtPath<T>(path);if(!a)throw new Exception("Missing asset: "+path);return a;}
    static Transform[] FindAll(Scene s)=>s.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
    static Transform Find(Scene s,string name)=>FindAll(s).FirstOrDefault(x=>x.name==name);
    static Transform Need(Scene s,string name)=>Find(s,name)??throw new Exception("Missing object: "+name);
    static Transform New(string name,Transform parent,Vector3 pos){var g=new GameObject(name);g.transform.SetParent(parent,false);g.transform.localPosition=pos;return g.transform;}
    static AudioClip FindClip(string file)=>AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/"+file);
    static Mesh Persist(Mesh mesh,string name)
    {
        string path=Generated+"/"+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old){Object.DestroyImmediate(mesh);return old;}
        mesh.name=name;AssetDatabase.CreateAsset(mesh,path);return mesh;
    }
    static void Render(Transform t,Mesh mesh,Material mat,bool collider)
    {
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        if(collider)t.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    static void MakePipe(Transform t,float? hole)
    {
        float min=-Unit/2,max=Unit/2;float h=hole??0;float half=hole.HasValue?28.125f:0;
        string suffix=hole.HasValue?(h<0?"Entrance":"Exit"):"Plain";
        // The project's existing procedural wood tube geometry and materials, not the old tiny/irregular ProBuilder opening.
        var outside=Persist(TreeMeshes.TubeSurface("Bark",Outer,min,max,Sides,false,8,180,half,h-4,h+4),"Bark_"+suffix);
        var inside=Persist(TreeMeshes.TubeSurface("Inner wood",Inner,min,max,Sides,true,8,180,half,h-4,h+4),"Inside_"+suffix);
        Render(New("Outer bark",t,Vector3.zero),outside,bark,true);Render(New("Inner wood",t,Vector3.zero),inside,wood,true);
        if(hole.HasValue)Render(New("Hole cut rim",t,Vector3.zero),Persist(TreeMeshes.HoleRim("Hole rim",Inner,Outer,Sides,180,half,h-4,h+4),"Rim_"+suffix),rings,true);
        // Thin cut end rings close the wall thickness, not the walkable hollow space.
        Render(New("End rim A",t,Vector3.zero),Persist(TreeMeshes.EndRing("End A",Inner,Outer,min,-1,Sides),"Rim_Start"),rings,false);
        Render(New("End rim B",t,Vector3.zero),Persist(TreeMeshes.EndRing("End B",Inner,Outer,max,1,Sides),"Rim_End"),rings,false);
    }
    static GameObject Cap(Transform p,string name,float z)
    {
        var g=(GameObject)PrefabUtility.InstantiatePrefab(capPrefab,p);g.name=name;g.transform.localPosition=new Vector3(0,0,z);g.transform.localRotation=Quaternion.Euler(90,0,0);g.transform.localScale=new Vector3(Outer*2,.05f,Outer*2);
        foreach(var c in g.GetComponentsInChildren<Collider>(true))c.isTrigger=false;
        foreach(var r in g.GetComponentsInChildren<Renderer>(true))r.shadowCastingMode=ShadowCastingMode.Off;return g;
    }
    static void Disc(Transform parent,Mesh mesh,Material mat,Vector3 size)
    {
        // Normalize the original tree-end cylinder mesh to a forgiving tutorial platform.
        var child=New("Original platform mesh",parent,Vector3.zero);Render(child,mesh,mat,false);FitMesh(child,mesh,size);
        var box=parent.gameObject.AddComponent<BoxCollider>();box.size=new Vector3(size.x*.82f,size.y,size.z*.82f);
    }
    static void FitMesh(Transform t,Mesh mesh,Vector3 size)
    {
        var b=mesh.bounds;t.localScale=new Vector3(size.x/Mathf.Max(.001f,b.size.x),size.y/Mathf.Max(.001f,b.size.y),size.z/Mathf.Max(.001f,b.size.z));t.localPosition=-Vector3.Scale(b.center,t.localScale);
    }
    static void Obstacle(Transform p,string n,Mesh mesh,Material mat,Vector3 pos,Vector3 size,float yaw)
    {
        var root=New(n,p,pos);root.localRotation=Quaternion.Euler(0,yaw,0);var vis=New("Source mesh",root,Vector3.zero);Render(vis,mesh,mat,false);FitMesh(vis,mesh,size);root.gameObject.AddComponent<BoxCollider>().size=size;
    }
    static GameObject Marker(string name,Transform p,float z,float y,Mesh mesh,Material mat,bool unused)
    {
        var marker=New(name,p,new Vector3(0,y,z));
        // Two tiny rim markers indicate a hole, never cover its center.
        foreach(float x in new[]{-5.5f,5.5f}){var dot=New("Wooden rim cue",marker,Vector3.zero);Render(dot,mesh,mat,false);FitMesh(dot,mesh,new Vector3(.7f,.2f,.7f));dot.localPosition+=new Vector3(x,-1.4f,0);}
        return marker.gameObject;
    }
    static void Acorn(Transform parent,Vector3 pos)
    {
        var a=(GameObject)PrefabUtility.InstantiatePrefab(acornPrefab,parent);a.name="Acorn";
        if(PrefabUtility.IsOutermostPrefabInstanceRoot(a))PrefabUtility.UnpackPrefabInstance(a,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        foreach(var c in a.GetComponentsInChildren<GoalAcorn>(true))Object.DestroyImmediate(c);
        foreach(var c in a.GetComponentsInChildren<Fruit>(true))Object.DestroyImmediate(c);
        foreach(var c in a.GetComponentsInChildren<Collider>(true))c.enabled=false;
        a.transform.localPosition=pos;a.transform.localRotation=Quaternion.identity;a.transform.localScale=Vector3.one;a.SetActive(true);
    }
    static void BakePatch(Transform source)
    {
        var groups=new Dictionary<Material,List<CombineInstance>>();
        foreach(var f in source.GetComponentsInChildren<MeshFilter>(true))
        {
            var r=f.GetComponent<MeshRenderer>();if(!r||!f.sharedMesh)continue;
            for(int sub=0;sub<f.sharedMesh.subMeshCount;sub++)
            {
                var mats=r.sharedMaterials;if(mats.Length==0)continue;var mat=mats[Mathf.Min(sub,mats.Length-1)];if(!mat)continue;
                if(!groups.TryGetValue(mat,out var list))groups.Add(mat,list=new List<CombineInstance>());
                list.Add(new CombineInstance{mesh=f.sharedMesh,subMeshIndex=sub,transform=source.worldToLocalMatrix*f.transform.localToWorldMatrix});
            }
        }
        if(groups.Count==0)throw new Exception("No source thorn meshes could be read.");
        patchMaterials=groups.Keys.ToArray();patchMeshes=new Mesh[patchMaterials.Length];
        for(int i=0;i<patchMaterials.Length;i++){var mesh=new Mesh();mesh.CombineMeshes(groups[patchMaterials[i]].ToArray(),true,true);mesh.RecalculateBounds();patchMeshes[i]=Persist(mesh,"ThornPatch_"+i);}
    }
    static void Layer(Transform maze,int index,float z,float openingCenter,int gapSlots)
    {
        var layer=New($"LAYER {index:00} - Z {z:0.0} - remove patches",maze,new Vector3(0,0,z));
        for(int k=0;k<40;k++)
        {
            float angle=k*9;
            if(gapSlots>0 && Mathf.Abs(Mathf.DeltaAngle(angle,openingCenter))<gapSlots*9*.5f)continue;
            float rad=angle*Mathf.Deg2Rad;
            var p=New($"Thorn Patch {k+1:00} @ {angle:000} deg",layer,new Vector3(Mathf.Cos(rad)*10,Mathf.Sin(rad)*10,0));p.localRotation=Quaternion.Euler(0,0,angle+90);p.localScale=new Vector3(1,1,.85f);
            var box=p.gameObject.AddComponent<BoxCollider>();box.center=patchCollider.center;box.size=patchCollider.size;box.isTrigger=true;
            p.gameObject.AddComponent<ToonHazard>().damage=patchDamage;
            for(int i=0;i<patchMeshes.Length;i++)Render(New("Baked thorn visuals "+i,p,Vector3.zero),patchMeshes[i],patchMaterials[i],false);
        }
    }
}
#endif
