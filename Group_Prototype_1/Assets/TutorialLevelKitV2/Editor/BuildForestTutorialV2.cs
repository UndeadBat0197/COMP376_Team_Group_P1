#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static class BuildForestTutorialV2
{
    const string Source="Assets/Scenes/Level-platformerFinal-narges.unity";
    const string Thorns="Assets/Scenes/narges/reusableLater.unity";
    const string Max="Assets/Scenes/max/Mushroom_Walk_max.unity";
    const string ThornFinal="Assets/Scenes/Level-ThornFinal-narges.unity";
    const string Output="Assets/Scenes/Level-Tutorial-v2-narges.unity";
    const string Generated="Assets/TutorialLevelGeneratedV2";
    // Preserve the original pipe meshes/UVs; narrow only the cross section.
    const float RadialScale=.8f, Outer=11.25f*RadialScale, Inner=10.875f*RadialScale, Unit=22.5f;
    static readonly float[] Gaps={40,64,82,96};
    // The original hole rim is centered at x=.43, z=6.5 in reusableLater.
    const float HoleX=.43f*RadialScale, HoleZ=6.5f;
    static Mesh plainPipeMesh,holePipeMesh;
    static Material[] plainPipeMaterials,holePipeMaterials;
    static Quaternion plainPipeRotation;
    static Transform mushroomSource;
    static readonly Dictionary<Mesh,Mesh> mushroomMeshCache=new Dictionary<Mesh,Mesh>();
    static GameObject capPrefab,acornPrefab;
    static Mesh[] patchMeshes;static Material[] patchMaterials;
    static BoxCollider patchCollider;static float patchDamage;
    static MeshRenderer platformRenderer;
    static MeshFilter platformFilter;

    [MenuItem("Tools/Forest Tutorial/Build revised tutorial scene")]
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(Output)!=null || AssetDatabase.IsValidFolder(Generated))
        {EditorUtility.DisplayDialog("Tutorial already exists","Nothing overwritten. Rename/move the existing scene AND its generated asset folder (or delete the generated scene and folder if intentionally rebuilding).","OK");return;}
        foreach(string sourcePath in new[]{Source,Thorns,Max,ThornFinal})if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(sourcePath)){Debug.LogError("Tutorial builder: missing "+sourcePath);return;}
        mushroomMeshCache.Clear();
        Scene d=default,t=default,m=default,f=default;
        try
        {
            AssetDatabase.CreateFolder("Assets","TutorialLevelGeneratedV2");
            if(!AssetDatabase.CopyAsset(Source,Output))throw new Exception("Could not copy platformer scene.");
            d=EditorSceneManager.OpenScene(Output,OpenSceneMode.Single);
            t=EditorSceneManager.OpenScene(Thorns,OpenSceneMode.Additive);
            m=EditorSceneManager.OpenScene(Max,OpenSceneMode.Additive);
            f=EditorSceneManager.OpenScene(ThornFinal,OpenSceneMode.Additive);
            SceneManager.SetActiveScene(d);
            capPrefab=NeedAsset<GameObject>("Assets/Prefabs/environment/treeEnd.prefab");
            acornPrefab=NeedAsset<GameObject>("Assets/Prefabs/Object/Goal Acorn.prefab");
            // Exact platform mesh and material from the first actual rotating platform in the platformer scene.
            var platform=Need(d,"obstacles").Cast<Transform>().First(x=>x.GetComponentInChildren<MeshFilter>(true)!=null);
            platformFilter=platform.GetComponentInChildren<MeshFilter>(true); platformRenderer=platformFilter.GetComponent<MeshRenderer>();
            if(!platformFilter.sharedMesh || !platformRenderer)throw new Exception("Platform source mesh/material unavailable.");
            // Keep a persistent mesh reference, since the old scene geometry is about to be removed.
            Mesh platformMesh=Persist(Object.Instantiate(platformFilter.sharedMesh),"PlatformerDisc");
            Material platformMat=platformRenderer.sharedMaterial;
            // Source meshes, not procedural substitutes. Copy into persistent assets so
            // the tutorial does not share a ProBuilder scene mesh with another scene.
            var plain=Need(f,"Trunk 02").Find("Original wooden pipes/Wooden pipe 2");
            var hole=Need(t,"01 - woodenPipeWithHole");
            if(!plain||!hole)throw new Exception("Original plain/holed pipe not found.");
            var pf=plain.GetComponent<MeshFilter>();var hf=hole.GetComponent<MeshFilter>();
            if(!pf||!hf||!pf.sharedMesh||!hf.sharedMesh)throw new Exception("Original pipe mesh is missing.");
            plainPipeMesh=Persist(Object.Instantiate(pf.sharedMesh),"OriginalPlainPipe");
            holePipeMesh=Persist(Object.Instantiate(hf.sharedMesh),"OriginalHoledPipe");
            plainPipeMaterials=plain.GetComponent<MeshRenderer>().sharedMaterials;
            holePipeMaterials=hole.GetComponent<MeshRenderer>().sharedMaterials;
            plainPipeRotation=plain.localRotation;
            mushroomSource=Need(m,"obstacle set 1").Cast<Transform>().First(x=>x.name.StartsWith("dualmush")&&x.GetComponentsInChildren<MushroomKnockback>(true).Length>0);
            var sourceLayer=Need(t,"THORNS - REMOVE PATCHES TO CARVE YOUR PATH").Cast<Transform>().OrderBy(x=>x.name).First(x=>x.name.StartsWith("LAYER "));
            var patch=sourceLayer.Cast<Transform>().First(x=>x.name.StartsWith("Thorn Patch 01 @"));
            patchCollider=patch.GetComponent<BoxCollider>();var hazard=patch.GetComponent<ToonHazard>();
            if(!patchCollider||!hazard)throw new Exception("Thorn source patch missing BoxCollider or ToonHazard.");
            patchDamage=hazard.damage;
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
            rotator.rotationAxis=TreeRotator.RotationAxis.Z;rotator.rotationMode=TreeRotator.RotationMode.Interruptible180;rotator.halfTurnDuration=10;rotator.useRotationLimit=false;rotator.disablePlayerInput=false;rotator.enablePlayerPush=false;rotator.checkpointAngle=0;rotator.turnLeftKey=KeyCode.Q;rotator.turnRightKey=KeyCode.E;rotator.enableMouseRotation=false;
            // Clear legacy checkpoint references and disable component only in new scene.
            foreach(var r in player.GetComponentsInChildren<NearestRespawn>(true))r.enabled=false;
            foreach(var u in player.GetComponentsInChildren<HealthUI>(true))u.enabled=false;
            health.maxHealth=5;health.onDeath=PlayerHealth.DeathAction.Respawn;
            // Non-rotating objects live outside tree, moving group remains under shared pivot.
            var fixedRoot=New("World (does not turn)",level,Vector3.zero);
            var manager=New("Forest Tutorial Manager V2",null,Vector3.zero).gameObject.AddComponent<ForestTutorialV2>();
            manager.rotator=rotator;manager.movement=movement;manager.player=controller;manager.health=health;manager.view=cam;manager.respawnPoint=New("Active Respawn",manager.transform,Vector3.zero);
            manager.sections=new ForestTutorialV2.Section[5];manager.gapPlatforms=new GameObject[4];
            manager.outerRadius=Outer;manager.innerRadius=Inner;
            manager.pickupSound=FindClip("ButtonClick.wav.mp3");
            float zStart=0;
            for(int i=0;i<5;i++)
            {
                bool hollow=i==1||i==3;float length=hollow?Unit*2:Unit;
                var s=new ForestTutorialV2.Section{length=length};manager.sections[i]=s;
                s.root=New($"Trunk {i+1:00} - {(hollow?"double hollow":"plain")}",tree,new Vector3(0,0,zStart+length/2));
                var shell=New("Original wooden pipes",s.root,Vector3.zero);
                if(hollow)
                {
                    s.damagedShell=New("Damaged pair - entrance and exit holes",shell,Vector3.zero).gameObject;
                    s.healedShell=New("Healed pair - no holes",shell,Vector3.zero).gameObject;
                    var a=New("Wooden pipe with entrance",s.damagedShell.transform,new Vector3(0,0,-Unit/2));
                    var b=New("Wooden pipe with exit",s.damagedShell.transform,new Vector3(0,0,Unit/2));
                    MakeOriginalPipe(a,true,true);MakeOriginalPipe(b,true,false);
                    MakeOriginalPipe(New("Healed pipe 1",s.healedShell.transform,new Vector3(0,0,-Unit/2)),false,false);
                    MakeOriginalPipe(New("Healed pipe 2",s.healedShell.transform,new Vector3(0,0,Unit/2)),false,false);
                    s.healedShell.SetActive(false);
                    s.entryZ=-Unit/2-HoleZ;s.exitZ=Unit/2+HoleZ;
                    s.entryX=-HoleX;s.exitX=HoleX;s.alignZ=15.0f;
                    // Use collision-only covers while inside. The original aperture is
                    // approximately 3.55 x 3.62 units before radial narrowing.
                    s.safetyHatches=New("Interior safety hatches - collision only",s.root,Vector3.zero).gameObject;
                    foreach(bool entry in new[]{true,false})
                    {
                        var h=New(entry?"Entrance safety collider":"Exit safety collider",s.safetyHatches.transform,new Vector3(entry?s.entryX:s.exitX,Outer-.20f,entry?s.entryZ:s.exitZ));
                        h.gameObject.AddComponent<BoxCollider>().size=new Vector3(3.8f*RadialScale,.35f,4.0f);
                    }
                    s.safetyHatches.SetActive(false);
                    // The markers are transforms only; do not add geometry at the small original hole.
                    s.entryMarker=New("Suction IN",s.root,new Vector3(s.entryX,Outer,s.entryZ)).gameObject;
                    s.exitMarker=New("Suction OUT",s.root,new Vector3(s.exitX,Outer,s.exitZ)).gameObject;
                    s.alignmentMarker=New("Automatic realignment zone",s.root,new Vector3(0,-Inner,s.alignZ)).gameObject;
                    var th=New("THORNS - editable layers",s.root,Vector3.zero);s.thorns=th.gameObject;
                    // Full rings, not pre-carved zigzags. Keep clear entry/exit chambers.
                    // Scale the entire cross section, including hazard positions and colliders.
                    th.localScale=new Vector3(RadialScale,RadialScale,1);
                    for(int j=0;j<5;j++)Layer(th,j+1,-11f+j*5.5f,0,0);
                    // The user will carve the path manually. Until then these rings are intentionally closed.
                    var landing=New($"Interior landing {i+1:00} - fixed",fixedRoot,new Vector3(s.entryX,-Inner+.5f,s.root.position.z+s.entryZ));
                    Disc(landing,platformMesh,platformMat,new Vector3(5,.6f,5));s.landingPlatform=landing.gameObject;s.landingPlatform.SetActive(false);
                    s.insideAcorns=New("Acorns - inside",s.root,Vector3.zero);
                    Acorn(s.insideAcorns,new Vector3(0,-Inner+1.3f,-15.5f));
                    Acorn(s.insideAcorns,new Vector3(0,-Inner+1.25f,15.2f));
                }
                else MakeOriginalPipe(New("Wooden pipe - no holes",shell,Vector3.zero),false,false);
                s.startCap=Cap(s.root,"TreeEnd_Start",-length/2);s.endCap=Cap(s.root,"TreeEnd_End",length/2);
                s.outsideAcorns=New("Acorns - exterior",s.root,Vector3.zero);
                s.obstacles=New("Exterior mushrooms - from Mushroom_Walk_max",s.root,Vector3.zero).gameObject;
                if(!hollow)
                {
                    // Actual elongated dual-mushroom assemblies, arranged in paired rails
                    // with an acorn between them; stagger the next set around the circumference.
                    if(i==0)
                    {
                        Acorn(s.outsideAcorns,new Vector3(0,Outer+1,-6));
                        MushroomLane(s,0,3.5f,7f,2.5f,false,1);
                    }
                    else if(i==2)
                    {
                        MushroomLane(s,0,-4f,7f,2.4f,true,1);
                        MushroomLane(s,65,4.5f,7f,2.4f,false,2);
                    }
                    else
                    {
                        MushroomLane(s,-65,-4f,7f,2.15f,true,1);
                        MushroomLane(s,0,4.5f,7f,2.15f,true,2);
                    }
                }
                if(i<4)
                {
                    var gapRoot=New($"Gap {i+1:00} - fixed platforms",fixedRoot,Vector3.zero);
                    var rotatingRoot=New($"Gap {i+1:00} - rotating platforms",tree,Vector3.zero);
                    BuildGap(i,zStart+length,Gaps[i],gapRoot,rotatingRoot,platformMesh,platformMat);
                    var bridge=gapRoot.gameObject.AddComponent<TutorialGapLinkV2>();bridge.rotating=rotatingRoot.gameObject;manager.gapPlatforms[i]=gapRoot.gameObject;
                }
                zStart+=length+(i<4?Gaps[i]:0);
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
            EditorSceneManager.CloseScene(t,true);EditorSceneManager.CloseScene(m,true);EditorSceneManager.CloseScene(f,true);
            SceneManager.SetActiveScene(d);EditorSceneManager.MarkSceneDirty(d);
            if(!EditorSceneManager.SaveScene(d))throw new Exception("Could not save generated scene.");
            var scenes=EditorBuildSettings.scenes.ToList();if(!scenes.Any(x=>x.path==Output)){scenes.Add(new EditorBuildSettingsScene(Output,true));EditorBuildSettings.scenes=scenes.ToArray();}
            AssetDatabase.SaveAssets();Selection.activeGameObject=manager.gameObject;
            Debug.Log("Forest tutorial created: "+Output+". Five sections, seven original pipe pieces, four extended gaps, full thorn rings and Max mushroom knockback. CARVE both hollow sections before testing the full level.",manager);
        }
        catch(Exception e){Debug.LogException(e);Debug.LogError("Tutorial build failed. Original scenes were not saved/overwritten. Remove incomplete tutorial scene and generated folder before retrying.");}
        finally{if(t.IsValid()&&t.isLoaded)EditorSceneManager.CloseScene(t,true);if(m.IsValid()&&m.isLoaded)EditorSceneManager.CloseScene(m,true);if(f.IsValid()&&f.isLoaded)EditorSceneManager.CloseScene(f,true);}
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
    static void MakeOriginalPipe(Transform root,bool holed,bool entry)
    {
        // Cross-section scaling precedes the source mesh's rotation. The axial length stays 22.5.
        root.localScale=new Vector3(RadialScale,RadialScale,1);
        var meshRoot=New("Original source mesh",root,Vector3.zero);
        meshRoot.localRotation=holed?(entry?Quaternion.Euler(0,180,0):Quaternion.identity):plainPipeRotation;
        var mesh=holed?holePipeMesh:plainPipeMesh;
        meshRoot.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var r=meshRoot.gameObject.AddComponent<MeshRenderer>();r.sharedMaterials=holed?holePipeMaterials:plainPipeMaterials;
        r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        meshRoot.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    static void BuildGap(int index,float start,float length,Transform fixedRoot,Transform rotatingRoot,Mesh mesh,Material mat)
    {
        // The final platformer contains 22.5, 84.1, 89.6 and 139.47-unit gaps.
        // These tutorial variants retain the disc geometry and use longer, varied routes,
        // with regular fixed recovery discs and generous first jumps.
        float[][] offsets={new[]{0f,180f,180f,0f},new[]{0f,145f,180f,0f,-90f,-90f},new[]{0f,90f,90f,0f,-90f,180f,0f},new[]{0f,135f,180f,0f,-90f,-90f,0f,90f}};
        bool[][] fixedFlags={new[]{true,false,false,true},new[]{true,false,false,true,false,false},new[]{true,false,false,true,false,false,true},new[]{true,false,false,true,false,false,true,false}};
        float[][] widths={new[]{11f,11f,12f,12f},new[]{12f,11f,12f,14f,11f,12f},new[]{12f,11f,12f,15f,11f,12f,14f},new[]{13f,12f,12f,15f,12f,12f,15f,13f}};
        int n=offsets[index].Length;
        for(int j=0;j<n;j++)
        {
            bool stationary=fixedFlags[index][j];float angle=offsets[index][j];
            // Half-spacing at each end minimizes the jump to/from the trunk itself.
            float z=start+length*(j+.5f)/n;
            Quaternion q=Quaternion.AngleAxis(angle,Vector3.forward);
            var disc=New($"Platform {j+1:00} - {(stationary?"fixed recovery":"rotates")}",stationary?fixedRoot:rotatingRoot,q*new Vector3(0,Outer-.35f,z));
            disc.localRotation=q;
            Disc(disc,mesh,mat,new Vector3(widths[index][j],.65f,widths[index][j]));
        }
    }
    static void MushroomLane(ForestTutorialV2.Section s,float angle,float z,float length,float halfLane,bool crossBar,int number)
    {
        // The actual Max dualmush hierarchy carries the MushroomKnockback components
        // on its two elongated mushroom children. Clone the hierarchy, not a proxy cube.
        var lane=New($"Mushroom set {number:00} - {angle:0} degrees",s.obstacles.transform,Vector3.zero);
        lane.localRotation=Quaternion.Euler(0,0,angle);
        CopyMushroom(lane,"Left dualmush",new Vector3(-halfLane,Outer+.25f,z),length,0);
        CopyMushroom(lane,"Right dualmush",new Vector3(halfLane,Outer+.25f,z),length,0);
        if(crossBar)CopyMushroom(lane,"Staggered jump mushroom",new Vector3(0,Outer+.40f,z-length*.52f),halfLane*1.8f,90);
        Vector3 acorn=lane.localRotation*new Vector3(0,Outer+1.15f,z+.5f);
        Acorn(s.outsideAcorns,acorn);
    }
    static void CopyMushroom(Transform parent,string name,Vector3 pos,float length,float yaw)
    {
        var wrapper=New(name,parent,pos);wrapper.localRotation=Quaternion.Euler(0,yaw,0);
        var copy=Object.Instantiate(mushroomSource.gameObject,wrapper,false);copy.name="Max dualmush (original knockback)";
        copy.transform.localPosition=Vector3.zero;copy.transform.localRotation=Quaternion.identity;copy.transform.localScale=mushroomSource.localScale;
        if(PrefabUtility.IsOutermostPrefabInstanceRoot(copy))PrefabUtility.UnpackPrefabInstance(copy,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        var renderers=copy.GetComponentsInChildren<MeshRenderer>(true);
        // Preserve meshes/materials on each child; persist any scene-local meshes.
        foreach(var mf in copy.GetComponentsInChildren<MeshFilter>(true))
        {
            var original=mf.sharedMesh;if(!original||!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(original)))continue;
            if(!mushroomMeshCache.TryGetValue(original,out var baked))
            {
                // Assign a unique asset name without depending on deprecated object IDs.
                baked=Persist(Object.Instantiate(original),"MaxMesh_"+mushroomMeshCache.Count);
                mushroomMeshCache.Add(original,baked);
            }
            mf.sharedMesh=baked;
            var mc=mf.GetComponent<MeshCollider>();if(mc&&mc.sharedMesh==original)mc.sharedMesh=baked;
        }
        Bounds local=new Bounds();bool first=true;
        foreach(var r in renderers)
        {
            var mf=r.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh)continue;
            var b=mf.sharedMesh.bounds;var matrix=wrapper.worldToLocalMatrix*mf.transform.localToWorldMatrix;
            for(int k=0;k<8;k++)
            {
                var v=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1)));
                if(first){local=new Bounds(v,Vector3.zero);first=false;}else local.Encapsulate(v);
            }
            r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        }
        if(first)throw new Exception("Max mushroom has no visual meshes.");
        // Fit length to the tutorial trunk but retain source mushroom shapes and their triggers.
        wrapper.localScale=new Vector3(Mathf.Min(1,1.6f/Mathf.Max(.01f,local.size.x)),Mathf.Min(1,1.8f/Mathf.Max(.01f,local.size.y)),length/Mathf.Max(.01f,local.size.z));
        copy.transform.localPosition-=local.center;
        if(copy.GetComponentsInChildren<MushroomKnockback>(true).Length==0)throw new Exception("Max mushroom knockback missing.");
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
