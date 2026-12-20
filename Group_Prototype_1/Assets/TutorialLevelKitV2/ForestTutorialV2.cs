using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Cinemachine;

// Scene-local tutorial controller. Does not change GameManager, TreeRotator or other levels.
[DefaultExecutionOrder(50)]
public sealed class ForestTutorialV2 : MonoBehaviour
{
    [Serializable] public class Section
    {
        public Transform root;
        public float length;
        public GameObject startCap, endCap;
        public GameObject obstacles;
        public Transform outsideAcorns, insideAcorns;
        public GameObject damagedShell, healedShell, thorns, landingPlatform;
        public GameObject entryMarker, exitMarker, alignmentMarker, safetyHatches;
        public float entryZ = -17.75f, exitZ = 17.75f, alignZ = 15f;
        public float entryX, exitX;
        public bool Hollow => damagedShell != null;
        [NonSerialized] public bool healed;
    }
    public Section[] sections;
    public GameObject[] gapPlatforms;
    public TreeRotator rotator;
    public ThirdPersonMovement movement;
    public CharacterController player;
    public PlayerHealth health;
    public Camera view;
    public Transform respawnPoint;
    public Transform[] crown;
    public float outerRadius = 9f, innerRadius = 8.7f;
    [Header("Timing")]
    public float suctionDuration = 1.1f, alignmentDuration = 1.5f, cameraTravel = .9f, joinDuration = 1.3f, joinHold = .35f, finalHold = 2.5f;
    public float pickupRadius = 2.0f;
    public AudioClip joinSound, pickupSound;

    [Header("Cinematic Audio")]
    public AudioClip rollingSound;
    public AudioClip stageClearSound;
    public AudioClip finalVictorySound;
    public AudioSource cinematicAudio;
    public string mainMenu = "Main_Menu";
    public bool showBackstory = true;
    public bool requireAcorns = true;
    [Header("Mushroom rotation challenge (authored seed positions)")]
    public Transform[] finalAcornTrail;
    [Tooltip("Acorns before this local Z on the mushroom trunk are ordinary practice pickups.")]
    public float finalTrailStartLocalZ = 0f;
    [Min(1)] public int finalTrailPickupCount = 5;
    [Range(.75f,1f)] public float finalMushroomGapScale = .92f;
    readonly List<Transform> trail = new List<Transform>();
    readonly HashSet<Transform> trailSet = new HashSet<Transform>();
    // Angular gap positions in final-trunk local space, not world coordinates.
    readonly List<Vector3> trailSlots = new List<Vector3>();
    // Signed steps around the ring, relative to the fox at each reveal.
    // Negative = left-side target; positive = right-side target.
    // L R R L R; no more than two consecutive targets per side.
    // Both direction and distance are authored, never randomized.
    static readonly int[] TrailSteps = { -1, 2, 1, -2, 1 };
    bool trailTargetUnavailable;
    bool trailLaneOccupied;
    float finalLaneZ, finalLaneHalfWidth, practiceLaneZ, practiceLaneHalfWidth;
    int mushroomCheckpoint; // 0 before preparation, 1 practice, 2 final set
    int levelTotal, practiceTotal;
    int[] mazeTotals;
    CinemachineCamera[] thirdPersonCameras;
    const float OutsideTurnSeconds = 9f, InsideTurnSeconds = 4f;
    const float OutsideFov = 60f, InsideFov = 90f;
    const float AcornScale = 1.25f;
    const string MushroomWarning = "Avoid touching the mushrooms. They will throw you off the trunk!";
    int trailIndex;
    bool trailStarted;
    int mushroomStage = -1;
    bool InMushroomSection => stage == mushroomStage;
    Section MushroomSection => mushroomStage >= 0 ? sections[mushroomStage] : null;
    float challengeAreaMinZ, challengeAreaMaxZ;
    int TrailRemaining => trail.Count - trailIndex;
    const string PracticeInstruction = "Practice: rotate and jump between the mushrooms to collect the acorns.";

    PauseMenuView startView, pauseView, deathView, victoryView;
    int stage, page; // page 0 story, 1 instructions, 2 gameplay, 3 pause, 4 win
    bool inside, aligned, busy, ready;
    bool cameraLessonShown, cameraLessonDone, moveLessonDone, rotationLessonDone, jumpLessonDone;
    [Header("Intro lesson pacing")]
    [Min(.5f)] public float introWalkPracticeSeconds = 2.5f;
    float introWalkSeconds, introExploreElapsed, introJumpBaseline;
    bool introWalkSampleValid, introReachedPracticeBoundary;
    Vector3 introPreviousPosition;
    bool introRotationPressed, previousMouseInput;
    float lookInput, lookAngle, introTurnStart, mazeHintUntil;
    Quaternion previousLook;
    HealthUI mazeHealthUI;
    Canvas mazeHealthCanvas;
    const float MazeHintSeconds = 6f;
    bool IntroPending => stage==0 && InMushroomSection && !inside &&
        (!moveLessonDone || !rotationLessonDone || !cameraLessonDone || !jumpLessonDone);
    string note = "";
    float noteUntil;
    float footOffset, checkpointAngle;
    [Min(1)] public int previewSection=1;
    Vector3[] crownScales;
    List<Transform>[] gapAcorns;
    readonly Dictionary<Transform, Renderer[]> pickupRenderers = new Dictionary<Transform, Renderer[]>();
    readonly string story = "The humans came for timber, unaware of what lived within the forest. As they cut the trees apart, the severed trunks began to turn, and thorns grew from within. The humans fled, leaving the forest in pieces.\n\nThe trees buried the last of their magic in their acorns.\n\nRecover them, reconnect the broken trunks, and bring the forest back to life.";

    void Awake()
    {
        Time.timeScale = 1f; AudioListener.pause = false;
        if (sections == null || sections.Length == 0 || rotator == null || movement == null || player == null || health == null || view == null || respawnPoint == null)
        { Debug.LogError("Forest Tutorial: missing scene references.",this); enabled = false; return; }
        foreach (var section in sections)
            if (section == null || !section.root || section.length <= 0)
            { Debug.LogError("Forest Tutorial: invalid section root or length.",this); enabled=false; return; }
        if (gapPlatforms == null || gapPlatforms.Length != sections.Length - 1)
        { Debug.LogError("Forest Tutorial: need one gap reference per connection.",this); enabled=false; return; }
        rotator.enableMouseRotation = true;
        rotator.mouseTurnLeftKey = KeyCode.Mouse0;
        rotator.mouseTurnRightKey = KeyCode.Mouse1;
        // This scene owns respawning, rather than the prefab's nearest-checkpoint system.
        var nearest = player.GetComponent<NearestRespawn>();
        if(nearest) nearest.enabled=false;
        health.onDeath=PlayerHealth.DeathAction.Respawn;
        health.maxHealth=3f;
        health.invincibilityTime=Mathf.Max(1.25f,health.invincibilityTime);
        // Reuse the exact HealthUI implementation and prefab styling used by ThornFinal.
        // It builds a separate canvas in Start. Only this tutorial controls that canvas's visibility.
        mazeHealthUI=health.GetComponent<HealthUI>();
        foreach(var ui in FindObjectsByType<HealthUI>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(ui.gameObject.scene==gameObject.scene) ui.enabled=ui==mazeHealthUI;
        if(!mazeHealthUI)
        {
            mazeHealthUI=health.gameObject.AddComponent<HealthUI>();
            mazeHealthUI.screenMargin=new Vector2(50f,50f); // shared player prefab
        }
        mazeHealthUI.playerHealth=health;
        mazeHealthUI.enabled=true;
        if(health.onDied==null) health.onDied=new UnityEngine.Events.UnityEvent();
        footOffset = player.enabled && player.bounds.size.y > .01f ? player.transform.position.y - player.bounds.min.y : (player.height * .5f - player.center.y)*Mathf.Abs(player.transform.lossyScale.y);
        crownScales = new Vector3[crown == null ? 0 : crown.Length];
        for (int i=0;i<crownScales.Length;i++) if(crown[i]) { crownScales[i]=crown[i].localScale; crown[i].gameObject.SetActive(false); }
        foreach (var s in sections)
        {
            s.healed = false;
            if(s.healedShell) s.healedShell.SetActive(false);
            if(s.damagedShell) s.damagedShell.SetActive(true);
            if(s.thorns) s.thorns.SetActive(false);
            // Leave the entrance open for a natural drop; cover the exit from outside.
            SetHatches(s, false, true);
            if(s.landingPlatform) s.landingPlatform.SetActive(s.Hollow);
            if(s.insideAcorns) s.insideAcorns.gameObject.SetActive(false);
        }
        RegisterGapAcorns();
        EnlargeAcorns();
        mushroomStage = Array.FindIndex(sections, s => FinalMushroomRow(s) != null);
        var last = MushroomSection;
        if(last != null)
        {
            NarrowFinalMushroomGaps();
            Physics.SyncTransforms();
            RegisterTrail();
            MeasureMushroomLane(last, 1, out practiceLaneZ, out practiceLaneHalfWidth);
            MeasureMushroomLane(last, 2, out finalLaneZ, out finalLaneHalfWidth);
            MeasureChallengeArea(last);
        }
        mazeTotals = new int[sections.Length];
        for(int i=0;i<sections.Length;i++) mazeTotals[i]=Count(sections[i].insideAcorns);
        practiceTotal=last!=null?Count(last.outsideAcorns):0;
        levelTotal=TotalRemaining();
        var cameras=new List<CinemachineCamera>();
        var sceneCameras=new List<CinemachineCamera>();
        foreach(var camera in FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if(camera.gameObject.scene!=gameObject.scene) continue;
            sceneCameras.Add(camera);
            if(camera.name.IndexOf("Third Person",StringComparison.OrdinalIgnoreCase)>=0) cameras.Add(camera);
        }
        if(cameras.Count==0 && sceneCameras.Count==1) cameras.Add(sceneCameras[0]);
        thirdPersonCameras=cameras.ToArray();
        if(thirdPersonCameras.Length==0) Debug.LogWarning("Forest Tutorial: no Third Person Cinemachine Camera found; using Main Camera FOV.",this);
        ApplyTraversalSettings();
        Debug.Log($"Forest Tutorial: {levelTotal} acorns, {practiceTotal} practice pickups, final lane Z={finalLaneZ:0.00} +/- {finalLaneHalfWidth:0.00}.", this);
        ready = true;
    }
    void Start()
    {
        if(!ready) return;
        // NearestRespawn is disabled on this scene's player; this controller owns checkpoints.
        // Preserve the deliberately placed spawn in the edited scene.
        var first=sections[0];
        Vector3 start=player.transform.position;
        if(Mathf.Abs(start.z-first.root.position.z)>first.length*.5f-1f || !Top(first))
            start=OutsidePos(first,-first.length*.5f+3f);
        // Set a safe grounded height, even if the fox prefab was moved during editing.
        start.y=OutsidePos(first,0).y;
        SetCheckpoint(start,0);
        rotator.SnapTo(0f);
        // Rotation cannot be skipped or triggered before the first movement lesson.
        rotator.disablePlayerInput=IntroPending;
        health.Respawn(); Physics.SyncTransforms();
        if(health.onDied==null) health.onDied=new UnityEngine.Events.UnityEvent();
        health.onDied.AddListener(OnHealthDeath);
        ApplyTraversalSettings();
        page = 1;
        BuildUnifiedMenus();
        SyncMenus();
        PlayerPrefs.DeleteKey("SkipStartMenu"); // Menu's global skip flag must not suppress this tutorial.
        SetPaused(true);
    }
    void BuildUnifiedMenus()
    {
        var root = new GameObject("Tutorial Unified Menus",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.CanvasScaler),typeof(UnityEngine.UI.GraphicRaycaster));
        var canvas=root.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=50;
        var scaler=root.GetComponent<UnityEngine.UI.CanvasScaler>(); scaler.uiScaleMode=UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution=new Vector2(1920,1080);
        if(UnityEngine.EventSystems.EventSystem.current==null) new GameObject("EventSystem",typeof(UnityEngine.EventSystems.EventSystem),typeof(UnityEngine.EventSystems.StandaloneInputModule));
        startView=PauseMenuView.CreateTutorial(root.transform,this,true);
        pauseView=PauseMenuView.CreateTutorial(root.transform,this);
        // Tutorial mistakes respawn immediately instead of opening a modal death screen.
        victoryView=PauseMenuView.CreateResult(root.transform,"YOU WIN",Reload);
    }
    void SyncMenus()
    {
        if(startView)startView.gameObject.SetActive(page==1);
        if(pauseView)pauseView.gameObject.SetActive(page==3);
        if(victoryView)victoryView.gameObject.SetActive(page==4);
        if(deathView)deathView.gameObject.SetActive(page==5);
    }
    public void ResumeFromMenu() { page=2; SyncMenus(); SetPaused(false); }
    public void RestartFromMenu() { Reload(); }
    void ShowDeathMenu() { if(page!=2 || busy)return; page=5; SyncMenus(); SetPaused(true); }
    void OnDestroy()
    {
        if(health && health.onDied!=null) health.onDied.RemoveListener(OnHealthDeath);
        Time.timeScale=1; AudioListener.pause=false;
    }
    void ApplyTraversalSettings()
    {
        float duration=inside?InsideTurnSeconds:OutsideTurnSeconds;
        if(!Mathf.Approximately(rotator.halfTurnDuration,duration))
        {
            // The rotator stores elapsed seconds, so switching duration mid-turn
            // would otherwise jump the angle. Stop at the current orientation.
            rotator.SnapTo(rotator.CurrentAngle);
            rotator.halfTurnDuration=duration;
        }
        float fov=inside?InsideFov:OutsideFov;
        foreach(var camera in thirdPersonCameras)
        {
            if(!camera) continue;
            var lens=camera.Lens;
            lens.FieldOfView=fov;
            camera.Lens=lens;
        }
        view.fieldOfView=fov;
    }
    void EnlargeAcorns()
    {
        var all=new HashSet<Transform>();
        foreach(var s in sections)
        {
            if(s.outsideAcorns) foreach(Transform a in s.outsideAcorns) all.Add(a);
            if(s.insideAcorns) foreach(Transform a in s.insideAcorns) all.Add(a);
        }
        foreach(var list in gapAcorns) foreach(var a in list) if(a) all.Add(a);
        foreach(var a in all) if(a) a.localScale*=AcornScale;
        pickupRadius*=1.10f;
    }
    Vector3 Axis(Section s, float z) => s.root.position + Vector3.forward*z;
    Vector3 OutsidePos(Section s,float z) => Axis(s,z)+Vector3.up*(outerRadius+footOffset+.15f);
    Vector3 InsidePos(Section s,float z,bool onLanding=false) => Axis(s,z)+Vector3.up*(-innerRadius+footOffset+(onLanding ? .95f : .15f));
    void SetCheckpoint(Vector3 pos,float angle)
    {
        respawnPoint.SetPositionAndRotation(pos,Quaternion.identity);
        health.respawnPoint=respawnPoint;
        checkpointAngle=angle; rotator.checkpointAngle=angle;
    }
    void OnHealthDeath() { AfterDeath(); }
    void AfterDeath()
    {
        // Cancel outstanding pushes before teleporting; otherwise the coroutine
        // continues pushing the CharacterController at its new checkpoint.
        foreach(var s in sections)
            if(s.obstacles)
                foreach(var hazard in s.obstacles.GetComponentsInChildren<MushroomKnockback>(true))
                    hazard.StopAllCoroutines();
        rotator.SnapTo(checkpointAngle);
        Physics.SyncTransforms();
        aligned=false;
        if(IntroPending)
        {
            // Never count a checkpoint teleport as walking or an interrupted jump as success.
            introWalkSampleValid=false;
            if(!rotationLessonDone) introRotationPressed=false;
            if(!cameraLessonDone) cameraLessonShown=false;
            if(!jumpLessonDone) introJumpBaseline=movement.LastJumpTime;
        }
        rotator.disablePlayerInput=IntroPending?(!moveLessonDone || rotationLessonDone):
            (!inside && sections[stage].Hollow && !sections[stage].healed);
        if(inside && !sections[stage].healed) SetHatches(sections[stage],true,true);
        health.respawnPoint=respawnPoint;
        HideTrailTarget();
        noteUntil=0f;
        ApplyTraversalSettings();
    }
    void RespawnNow()
    {
        AfterDeath();
        health.Respawn(); Physics.SyncTransforms();
    }
    void SetPaused(bool pause)
    {
        Time.timeScale=pause?0:1; AudioListener.pause=pause;
        Cursor.lockState=pause?CursorLockMode.None:CursorLockMode.Locked;
        Cursor.visible=pause;
    }
    void Notice(string message) { note=message; noteUntil=Time.unscaledTime+2.8f; }
    int Count(Transform group)
    {
        if(group==null) return 0; int n=0;
        foreach(Transform a in group) if(a && a.gameObject.activeSelf && !trailSet.Contains(a)) n++;
        return n;
    }
    int Remaining(Section s) => Count(s.outsideAcorns)+Count(s.insideAcorns)+
        (s == MushroomSection ? TrailRemaining : 0);
    // The authored second mushroom row contains pairs with opposite local Z
    // positions. Move the complete objects (including colliders) symmetrically.
    // Do not change their dimensions or the preparation row.
    void NarrowFinalMushroomGaps()
    {
        var last=MushroomSection;
        if(last==null || !last.obstacles) return;
        Transform row=null;
        foreach(Transform child in last.obstacles.transform)
            if(child.name.StartsWith("Mushroom set 02",StringComparison.OrdinalIgnoreCase)) { row=child; break; }
        if(!row) { Debug.LogWarning("Forest Tutorial: second mushroom set not found; gap unchanged.",this); return; }
        int pairs=0;
        foreach(Transform pair in row.GetComponentsInChildren<Transform>(true))
        {
            if(pair.childCount!=2) continue;
            Transform a=pair.GetChild(0), b=pair.GetChild(1);
            if(!a.name.StartsWith("Mushroom",StringComparison.OrdinalIgnoreCase) ||
               !b.name.StartsWith("Mushroom",StringComparison.OrdinalIgnoreCase)) continue;
            Vector3 pa=a.localPosition, pb=b.localPosition;
            if(pa.z*pb.z>=0 || Mathf.Abs(pa.z-pb.z)<1f) continue;
            float mid=(pa.z+pb.z)*.5f, scale=Mathf.Clamp(finalMushroomGapScale,.75f,1f);
            pa.z=mid+(pa.z-mid)*scale; pb.z=mid+(pb.z-mid)*scale;
            a.localPosition=pa; b.localPosition=pb; pairs++;
        }
        Debug.Log($"Forest Tutorial: adjusted {pairs} final mushroom pairs.",this);
    }
    static float GapAngle(Vector3 p) => Mathf.Atan2(p.x,p.y)*Mathf.Rad2Deg;
    static int WrapSlot(int i,int count) => ((i % count)+count)%count;
    Transform FinalMushroomRow(Section last)
    {
        if(last!=null && last.obstacles)
            foreach(Transform child in last.obstacles.transform)
                if(child.name.StartsWith("Mushroom set 02",StringComparison.OrdinalIgnoreCase)) return child;
        return null;
    }
    // Read the actual local Z positions of the paired mushroom stems, after
    // narrowing, rather than using the checkpoint boundary as the active zone.
    void MeasureMushroomLane(Section last,int set,out float center,out float halfWidth)
    {
        center=set==2?finalTrailStartLocalZ+8.45f:finalTrailStartLocalZ-8.82f;
        halfWidth=1.5f;
        if(last==null || !last.obstacles) return;
        Transform row=null;
        foreach(Transform child in last.obstacles.transform)
            if(child.name.StartsWith("Mushroom set "+set.ToString("00"),StringComparison.OrdinalIgnoreCase)) {row=child;break;}
        if(!row) return;
        float front=float.NegativeInfinity, back=float.PositiveInfinity;
        foreach(Transform pair in row.GetComponentsInChildren<Transform>(true))
        {
            if(pair.childCount!=2) continue;
            Transform a=pair.GetChild(0), b=pair.GetChild(1);
            if(!a.name.StartsWith("Mushroom",StringComparison.OrdinalIgnoreCase) ||
               !b.name.StartsWith("Mushroom",StringComparison.OrdinalIgnoreCase)) continue;
            float az=last.root.InverseTransformPoint(a.position).z;
            float bz=last.root.InverseTransformPoint(b.position).z;
            if(Mathf.Abs(az-bz)<1f) continue;
            front=Mathf.Max(front,Mathf.Min(az,bz));
            back=Mathf.Min(back,Mathf.Max(az,bz));
        }
        if(back>front && !float.IsInfinity(front) && !float.IsInfinity(back))
        {
            center=(front+back)*.5f;
            halfWidth=Mathf.Max(.25f,(back-front)*.5f-.40f);
        }
    }
    float MushroomStartZ(bool final)
    {
        // Land on the clear approach to the corresponding row, not on its caps.
        return final?challengeAreaMinZ-2.4f:practiceLaneZ-practiceLaneHalfWidth-2.4f;
    }
    void UpdateMushroomCheckpoint(Section s)
    {
        if(!InMushroomSection || trail.Count==0 || !Top(s)) return;
        float z=s.root.InverseTransformPoint(player.bounds.center).z;
        if(mushroomCheckpoint==0 && z>=MushroomStartZ(false)-1f)
        {
            mushroomCheckpoint=1;
            SetCheckpoint(OutsidePos(s,MushroomStartZ(false)),rotator.CurrentAngle);
        }
        if(mushroomCheckpoint<2 && Count(s.outsideAcorns)==0 && z>=finalTrailStartLocalZ)
        {
            mushroomCheckpoint=2;
            SetCheckpoint(OutsidePos(s,MushroomStartZ(true)),rotator.CurrentAngle);
        }
    }
    void MeasureChallengeArea(Section s)
    {
        // Include the full second formation, not only the gap between stems.
        // Collider bounds are world-Z aligned since the tree rotates about Z.
        challengeAreaMinZ=finalLaneZ-finalLaneHalfWidth;
        challengeAreaMaxZ=finalLaneZ+finalLaneHalfWidth;
        var row=FinalMushroomRow(s);
        if(row)
            foreach(var col in row.GetComponentsInChildren<Collider>(true))
            {
                if(!col.enabled || !col.gameObject.activeInHierarchy) continue;
                var b=col.bounds;
                if(b.size.sqrMagnitude<.0001f) continue;
                challengeAreaMinZ=Mathf.Min(challengeAreaMinZ,b.min.z-s.root.position.z);
                challengeAreaMaxZ=Mathf.Max(challengeAreaMaxZ,b.max.z-s.root.position.z);
            }
        // Include the second-row approach, but never the first row or next platform gap.
        challengeAreaMinZ=Mathf.Max(finalTrailStartLocalZ,challengeAreaMinZ);
        challengeAreaMaxZ=Mathf.Min(s.length*.5f,challengeAreaMaxZ);
    }
    bool InTrailLane(Section s)
    {
        Vector3 p=player.bounds.center;
        float z=s.root.InverseTransformPoint(p).z;
        // Jumping is allowed; leaving longitudinally or falling off the side
        // hides and disables the active acorn immediately.
        return z>=challengeAreaMinZ && z<=challengeAreaMaxZ &&
            p.y>s.root.position.y+outerRadius-3f &&
            Mathf.Abs(p.x-s.root.position.x)<outerRadius+1f;
    }
    void HideTrailTarget()
    {
        if(TrailRemaining>0 && trail[trailIndex]) trail[trailIndex].gameObject.SetActive(false);
        trailLaneOccupied=false;
        trailTargetUnavailable=false;
    }
    void BuildTrailSlots(Section last,List<Transform> seeds)
    {
        // The actual paired mushroom centres define the angular obstacles.
        // Take the midpoint between each consecutive pair, including the wrap.
        var angles=new List<float>();
        Transform row=FinalMushroomRow(last);
        if(row)
            foreach(Transform pair in row.GetComponentsInChildren<Transform>(true))
            {
                if(pair.childCount!=2) continue;
                Transform a=pair.GetChild(0), b=pair.GetChild(1);
                if(!a.name.StartsWith("Mushroom",StringComparison.OrdinalIgnoreCase) ||
                   !b.name.StartsWith("Mushroom",StringComparison.OrdinalIgnoreCase)) continue;
                if(a.localPosition.z*b.localPosition.z>=0 || Mathf.Abs(a.localPosition.z-b.localPosition.z)<1f) continue;
                Vector3 p=last.root.InverseTransformPoint((a.position+b.position)*.5f);
                if(new Vector2(p.x,p.y).sqrMagnitude<1f) continue;
                float angle=Mathf.Repeat(GapAngle(p),360f);
                bool duplicate=false;
                foreach(float existing in angles) if(Mathf.Abs(Mathf.DeltaAngle(existing,angle))<2f) {duplicate=true;break;}
                if(!duplicate) angles.Add(angle);
            }
        angles.Sort();
        var authored=new List<Vector3>();
        float radius=0f,z=0f;
        foreach(var seed in seeds)
        {
            Vector3 p=last.root.InverseTransformPoint(seed.position);
            authored.Add(p); radius+=new Vector2(p.x,p.y).magnitude; z+=p.z;
        }
        radius/=seeds.Count; z/=seeds.Count;
        if(angles.Count>=4)
        {
            for(int i=0;i<angles.Count;i++)
            {
                float next=i+1<angles.Count?angles[i+1]:angles[0]+360f;
                float mid=(angles[i]+next)*.5f;
                float radians=mid*Mathf.Deg2Rad;
                // Keep the authored radial height and longitudinal landing lane.
                // New angles are centred in real openings, not on mushroom stems.
                trailSlots.Add(new Vector3(Mathf.Sin(radians)*radius,Mathf.Cos(radians)*radius,z));
            }
        }
        else
        {
            Debug.LogWarning("Forest Tutorial: could not detect the final mushroom ring; using authored landing positions only.",this);
            trailSlots.AddRange(authored);
        }
        trailSlots.Sort((a,b)=>Mathf.Repeat(GapAngle(a),360f).CompareTo(Mathf.Repeat(GapAngle(b),360f)));
    }
    void RegisterTrail()
    {
        var last=MushroomSection;
        if(last==null || finalAcornTrail==null || !last.outsideAcorns) return;
        var seeds=new List<Transform>();
        foreach(var a in finalAcornTrail)
        {
            if(!a || a.parent!=last.outsideAcorns) continue;
            if(last.root.InverseTransformPoint(a.position).z < finalTrailStartLocalZ) continue;
            if(!trailSet.Add(a)) continue;
            seeds.Add(a); a.gameObject.SetActive(false);
        }
        if(seeds.Count==0) return;
        BuildTrailSlots(last,seeds);
        int target=Mathf.Max(1,finalTrailPickupCount);
        for(int i=0;i<target;i++)
        {
            if(i<seeds.Count) {trail.Add(seeds[i]);continue;}
            Transform seed=seeds[i%seeds.Count];
            GameObject clone=Instantiate(seed.gameObject,seed.parent,false);
            clone.name="Trail acorn "+(i+1).ToString("00");
            clone.SetActive(false);
            trail.Add(clone.transform); trailSet.Add(clone.transform);
        }
        Debug.Log($"Forest Tutorial: {Count(last.outsideAcorns)} practice acorns, {trail.Count} final pickups, {trailSlots.Count} angular gap targets.",this);
    }
    int ChooseTrailSlot(out int direction,out int distance)
    {
        var last=MushroomSection;
        Vector3 p=last.root.InverseTransformPoint(player.bounds.center);
        float playerAngle=GapAngle(p);
        int count=trailSlots.Count, nearest=0;
        float nearestAngle=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            float d=Mathf.Abs(Mathf.DeltaAngle(playerAngle,GapAngle(trailSlots[i])));
            if(d<nearestAngle) {nearestAngle=d; nearest=i;}
        }
        // Follow the same authored sequence on every playthrough, but measure
        // from the nearest opening to the fox, not from the previous target.
        int signedSteps=TrailSteps[trailIndex % TrailSteps.Length];
        direction=signedSteps>0?1:-1;
        distance=0;
        int preferred=Mathf.Abs(signedSteps);
        // A smaller or unusually uneven edited ring may not support the
        // preferred distance. Only try the other allowed distance on the
        // SAME side; never reverse the pattern or exceed two gaps.
        for(int attempt=0;attempt<2;attempt++)
        {
            int step=attempt==0?preferred:3-preferred;
            if(step>=count) continue;
            int candidate=WrapSlot(nearest+direction*step,count);
            float turn=Mathf.DeltaAngle(playerAngle,GapAngle(trailSlots[candidate]));
            if(turn*direction<=0f || Mathf.Abs(turn)>=179.9f) continue;
            distance=step;
            return candidate;
        }
        return -1;
    }
    void StartTrail()
    {
        if(trailStarted || trail.Count==0 || !InMushroomSection) return;
        // Every normal exterior pickup in the mushroom section must be collected
        // before revealing the first sequential target. Count excludes the trail.
        if(Count(sections[stage].outsideAcorns)>0) return;
        // Also require reaching the second formation, rather than starting as
        // soon as the last practice acorn disappears in the first formation.
        if(!InTrailLane(sections[stage])) return;
        trailStarted=true;
        HideTrailTarget();
        noteUntil=0f; // The active hint immediately reflects lane entry / target direction.
    }
    void RevealTrailTarget()
    {
        // All five pickups count in the HUD; only the active target is visible.
        foreach(var a in trail) if(a) a.gameObject.SetActive(false);
        if(TrailRemaining<=0 || trailSlots.Count==0 || !InTrailLane(sections[stage])) return;
        int direction,distance;
        int slot=ChooseTrailSlot(out direction,out distance);
        if(slot<0)
        {
            if(!trailTargetUnavailable)
                Debug.LogWarning("Forest Tutorial: no valid target on the prescribed side within two gaps. Move to another opening.",this);
            trailTargetUnavailable=true;
            return;
        }
        trailTargetUnavailable=false;
        var last=MushroomSection;
        Transform target=trail[trailIndex];
        Vector3 local=trailSlots[slot];
        target.position=last.root.TransformPoint(local);
        // Make the nut upright relative to the cylinder surface at any angle.
        target.rotation=last.root.rotation*Quaternion.AngleAxis(-GapAngle(local),Vector3.forward);
        target.gameObject.SetActive(true);
        Debug.Log($"Forest Tutorial: acorn {trailIndex+1}/{trail.Count}, gap {slot+1}/{trailSlots.Count}, {distance} gap(s) {(direction>0?"right":"left")} of fox.",this);
    }
    // Use the rotator's real input bindings. Q / Mouse 1 increases the Z angle,
    // E / Mouse 2 decreases it. Simultaneous opposite inputs are not a valid lesson action.
    int RotationPress()
    {
        bool mouseAllowed=rotator.enableMouseRotation &&
            (UnityEngine.EventSystems.EventSystem.current==null ||
             !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject());
        bool left=Input.GetKeyDown(rotator.turnLeftKey) ||
            (mouseAllowed && Input.GetKeyDown(rotator.mouseTurnLeftKey));
        bool right=Input.GetKeyDown(rotator.turnRightKey) ||
            (mouseAllowed && Input.GetKeyDown(rotator.mouseTurnRightKey));
        return left==right?0:(left?1:-1);
    }
    int ExpectedTrailTurn => TrailSteps[trailIndex % TrailSteps.Length]>0?1:-1;
    string ExpectedTrailPrompt => ExpectedTrailTurn>0?"Press Q or Mouse 1":"Press E or Mouse 2";
    void CollectTrail()
    {
        if(!trailStarted || TrailRemaining<=0) return;
        // The complete second mushroom formation is the activation zone.
        if(!InTrailLane(sections[stage])) { HideTrailTarget(); return; }
        if(!trailLaneOccupied)
        {
            trailLaneOccupied=true;
            noteUntil=0f;
            return; // Show the requested key before accepting the next press.
        }
        var a=trail[trailIndex];
        if(!a) return;
        int pressed=RotationPress();
        if(pressed!=0 && pressed!=ExpectedTrailTurn)
        {
            // Wrong direction: keep the same sequence step but hide the target.
            // Next correct press generates a target from the fox's new position.
            a.gameObject.SetActive(false);
            trailTargetUnavailable=false;
            return;
        }
        if(!a.gameObject.activeSelf)
        {
            if(pressed==ExpectedTrailTurn) RevealTrailTarget();
            return;
        }
        if(!CollectOne(a,player.bounds)) return;
        trailIndex++;
        // The next acorn must be earned by a NEW correct input, not auto-revealed.
        noteUntil=0f;
    }
    string TrailHint()
    {
        if(TrailRemaining<=0) return "Rotation practice complete. Move forward to the next set of platforms.";
        if(!InTrailLane(sections[stage])) return "Return to the second mushroom set to continue.";
        if(trailTargetUnavailable) return "Move to another opening. " + ExpectedTrailPrompt;
        if(!trail[trailIndex].gameObject.activeSelf) return ExpectedTrailPrompt;
        Transform a=trail[trailIndex];
        Vector3 radial=a.position-sections[stage].root.position;
        Vector3 foxRadial=player.bounds.center-sections[stage].root.position;
        float turn=Mathf.DeltaAngle(GapAngle(foxRadial),GapAngle(radial));
        if(Mathf.Abs(turn)<12f) return "Jump to collect the acorn.";
        return ExpectedTrailPrompt;
    }
    // Register once, including children of inactive groups. A disabled group is
    // not a collected acorn: only the individual pickup's activeSelf matters.
    void RegisterGapAcorns()
    {
        gapAcorns = new List<Transform>[sections.Length-1];
        for(int i=0;i<gapAcorns.Length;i++)
        {
            var list = gapAcorns[i] = new List<Transform>();
            if(gapPlatforms == null || i >= gapPlatforms.Length || !gapPlatforms[i]) continue;
            FindGapPickups(gapPlatforms[i].transform,list);
            var link = gapPlatforms[i].GetComponent<TutorialGapLinkV2>();
            if(link && link.rotating) FindGapPickups(link.rotating.transform,list);
            Debug.Log($"Forest Tutorial: Gap {i+1} has {CountPickups(list)} acorns.",gapPlatforms[i]);
        }
    }
    void FindGapPickups(Transform root,List<Transform> list)
    {
        foreach(Transform child in root)
        {
            string name = child.name.Trim();
            // Accept the original named collection group and similarly named groups.
            if(name.Equals("Acorns",StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Acorns -",StringComparison.OrdinalIgnoreCase))
            {
                foreach(Transform pickup in child)
                    if(!list.Contains(pickup)) list.Add(pickup);
            }
            else if(name.Equals("Acorn",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Acorn (",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Goal Acorn",StringComparison.OrdinalIgnoreCase))
            {
                if(!list.Contains(child)) list.Add(child);
            }
            else FindGapPickups(child,list);
        }
    }
    int CountPickups(List<Transform> list)
    {
        int n=0;
        if(list!=null) foreach(var a in list) if(a && a.gameObject.activeSelf) n++;
        return n;
    }
    int GapRemaining(int index) => gapAcorns!=null && index>=0 && index<gapAcorns.Length ? CountPickups(gapAcorns[index]) : 0;
    int GapRemaining() => GapRemaining(stage);
    int TotalRemaining()
    {
        int total=0;
        foreach(var s in sections) total+=Remaining(s);
        if(gapAcorns!=null) foreach(var list in gapAcorns) total+=CountPickups(list);
        return total;
    }
    bool Cleared(Section s) => (!s.Hollow || s.healed) && (!requireAcorns || (Remaining(s)==0 && GapRemaining()==0));
    bool CollectOne(Transform a,Bounds body)
    {
        if(!a || !a.gameObject.activeInHierarchy) return false;
        // Retain the old proximity pickup, but also accept contact with the
        // visible geometry even if the prefab pivot is offset from its mesh.
        bool touched = (body.center-a.position).sqrMagnitude <= pickupRadius*pickupRadius;
        if(!touched)
        {
            if(!pickupRenderers.TryGetValue(a,out var renderers))
                pickupRenderers[a]=renderers=a.GetComponentsInChildren<Renderer>(true);
            Bounds reach=body; reach.Expand(.3f);
            foreach(var r in renderers)
            {
                if(r && r.enabled && r.gameObject.activeInHierarchy && reach.Intersects(r.bounds))
                { touched=true; break; }
            }
        }
        if(!touched) return false;
        Vector3 pos=a.position;
        a.gameObject.SetActive(false);
        if(pickupSound) AudioSource.PlayClipAtPoint(pickupSound,pos);
        return true;
    }
    void Collect(Transform group)
    {
        if(!group || !group.gameObject.activeInHierarchy) return;
        Bounds body=player.bounds;
        foreach(Transform a in group) if(!trailSet.Contains(a)) CollectOne(a,body);
    }
    void CollectGap(int index)
    {
        if(gapAcorns==null || index<0 || index>=gapAcorns.Length) return;
        Bounds body=player.bounds;
        foreach(var a in gapAcorns[index]) CollectOne(a,body);
    }
    bool NearZ(Section s,float localZ,float radius) => Mathf.Abs(player.transform.position.z-(s.root.position.z+localZ))<=radius;
    bool Top(Section s) => player.transform.position.y > s.root.position.y+outerRadius-2f;
    bool NearAxisX(Section s,float tolerance) => Mathf.Abs(player.transform.position.x-s.root.position.x)<tolerance;
    void Update()
    {
        if(!ready || busy || page==4) return;
        if(Input.GetKeyDown(KeyCode.Escape)) {
            if(page==1) { if(startView)startView.HandleBack(); return; }
            if(page==3 && pauseView && pauseView.HandleBack()) return;
            if(page==2 || page==3) {page=page==2?3:2;SyncMenus();SetPaused(page==3);return;}
        }
        if(page!=2 || Time.timeScale==0) return;
        var s=sections[stage];
        // A natural drop must be recognized before the exterior fall threshold.
        if(!inside && s.Hollow && !s.healed && CompletelyInside(s))
        {
            RegisterNaturalEntry(s);
            return;
        }
        // Outside: fall only a short distance below the tree axis instead of
        // waiting for world Y=-30. Inside: allow the full hollow floor depth.
        // Use a conservative exterior limit to preserve lower custom platforms.
        float fallY=s.root.position.y+(inside?-innerRadius-3.5f:-2f);
        if(player.transform.position.y < fallY && !health.IsDead) { RespawnNow(); return; }
        // While a mandatory introductory action is outstanding, do not advance
        // checkpoints, collect acorns or transition to another section.
        if(UpdateIntroLessons()) return;
        Collect(inside?s.insideAcorns:s.outsideAcorns);
        if(!inside) CollectGap(stage);
        if(!inside && InMushroomSection)
        {
            UpdateMushroomCheckpoint(s);
            if(!trailStarted) StartTrail();
            if(trailStarted) CollectTrail();
        }
        if(s.Hollow && !s.healed)
        {
            if(!inside)
            {
                // Prefer an ordinary fall, but assist if the capsule catches on
                // the rim of the aperture. Never trigger from outside the opening.
                if(CanAssistEntrance(s))
                {
                    StartCoroutine(AssistEntrance(s));
                    return;
                }
            }
            else
            {
                // The player must clear the last thorn collider and collect all maze acorns.
                // Then align and pull them out in one uninterrupted cinematic.
                if(player.bounds.min.z>=s.root.position.z+s.alignZ && Count(s.insideAcorns)==0)
                { StartCoroutine(AlignAndExit(s)); return; }
                if(player.transform.position.z>=s.root.position.z+s.alignZ && Count(s.insideAcorns)>0)
                    Notice("Collect the remaining acorns inside first.");
            }
        }
        if(busy || inside) return;
        // Crossing an uncleared section or jumping past the next checkpoint never advances progress.
        if(stage+2<sections.Length && player.transform.position.z>sections[stage+2].root.position.z-sections[stage+2].length/2)
        {RespawnNow();return;}
        if(stage+1<sections.Length)
        {
            var next=sections[stage+1];
            float start=next.root.position.z-next.length/2;
            if(player.transform.position.z>=start+1.6f && Top(next))
            {
                if(Cleared(s)) StartCoroutine(Join(stage+1));
                else {RespawnNow();Notice(s.Hollow&&!s.healed?"Explore inside and heal this trunk first.":"Collect the remaining acorns first.");}
            }
        }
        else if(Top(s))
        { if(Cleared(s) && (!requireAcorns || TotalRemaining()==0)) StartCoroutine(Finale()); else Notice("Collect the remaining acorns first."); }
    }
    void Freeze()
    {
        busy=true; rotator.SnapTo(rotator.CurrentAngle); rotator.disablePlayerInput=true;
        // Avoid a mushroom coroutine trying to Move a disabled controller.
        if(sections[stage].obstacles)
            foreach(var hazard in sections[stage].obstacles.GetComponentsInChildren<MushroomKnockback>(true))
                hazard.StopAllCoroutines();
        movement.enabled=false; player.enabled=false;
    }
    void Release(bool keepRotationLocked=false)
    {
        Physics.SyncTransforms(); player.enabled=true; movement.enabled=true;
        rotator.disablePlayerInput=keepRotationLocked; busy=false;
    }
    IEnumerator MoveFox(Vector3 to,float duration)
    {
        Vector3 from=player.transform.position;
        for(float t=0;t<duration;t+=Time.deltaTime) {player.transform.position=Vector3.Lerp(from,to,Mathf.SmoothStep(0,1,t/Mathf.Max(.01f,duration)));yield return null;}
        player.transform.position=to;
    }
    IEnumerator Align(float duration)
    {
        float from=rotator.CurrentAngle, to=from+Mathf.DeltaAngle(from,0);
        for(float t=0;t<duration;t+=Time.deltaTime) {rotator.SnapTo(Mathf.Lerp(from,to,Mathf.SmoothStep(0,1,t/Mathf.Max(.01f,duration))));yield return null;}
        rotator.SnapTo(0);
    }
    // The section roots lie on the shared world-Z rotation axis. Test the
    // controller bounds conservatively against the inner circular cross-section.
    bool CompletelyInside(Section s)
    {
        Bounds b=player.bounds;
        Vector3 p=b.center-s.root.position;
        // Natural entry: wait until the capsule is below the ceiling and
        // within the tube, rather than requiring its entire AABB to fit in
        // a circle (that can fail at the floor of a narrow tube).
        return Mathf.Abs(p.z)+b.extents.z < s.length*.5f &&
               Mathf.Abs(p.z-s.entryZ) < 6f &&
               b.max.y < s.root.position.y+innerRadius-.10f &&
               p.y > -innerRadius-.2f &&
               p.x*p.x+p.y*p.y < Mathf.Pow(innerRadius+.15f,2);
    }
    // The entrance hatch is intentionally inactive until the fox is inside.
    // Its authored BoxCollider defines the actual aperture footprint; read its
    // local size rather than Collider.bounds (empty when inactive).
    bool CanAssistEntrance(Section s)
    {
        if(!player.enabled || health.IsDead || !s.entryMarker ||
           Mathf.Abs(Mathf.DeltaAngle(rotator.CurrentAngle,0f))>5f ||
           movement.VerticalSpeed>.5f) return false;
        Bounds body=player.bounds;
        Vector3 opening=s.entryMarker.transform.position;
        float halfX=2.75f, halfZ=2.8f;
        if(s.safetyHatches)
        {
            foreach(var hatch in s.safetyHatches.GetComponentsInChildren<BoxCollider>(true))
            {
                Vector3 c=hatch.transform.TransformPoint(hatch.center);
                if(Mathf.Abs(c.z-opening.z)>3f) continue;
                Vector3 extent=Vector3.Scale(hatch.size*.5f,hatch.transform.lossyScale);
                halfX=Mathf.Abs(extent.x); halfZ=Mathf.Abs(extent.z);
                break;
            }
        }
        // A little overlap tolerance, not a large invisible suction zone.
        float tolerance=Mathf.Min(.25f,body.extents.x*.25f);
        if(Mathf.Abs(body.center.x-opening.x)>halfX+tolerance ||
           Mathf.Abs(body.center.z-opening.z)>halfZ+tolerance) return false;
        // Only at the upper rim, or when descending onto it. Jumping high
        // above the trunk and walking along its solid surface do not qualify.
        float feet=body.min.y-opening.y;
        return feet>=-1.0f && feet<=.65f;
    }
    IEnumerator AssistEntrance(Section s)
    {
        Freeze();
        SetHatches(s,false,true);
        Vector3 opening=s.entryMarker.transform.position;
        // Briefly centre the capsule over the aperture, without lifting it.
        Vector3 centred=player.transform.position;
        centred.x=opening.x; centred.z=opening.z;
        yield return MoveFox(centred,.16f);
        // A short downward fall through the aperture, not an upward pull.
        yield return MoveFox(InsidePos(s,s.entryZ,s.landingPlatform!=null)+Vector3.right*s.entryX,.68f);
        // The capsule is below the ceiling before the safety hatch closes.
        RegisterNaturalEntry(s);
        Release();
    }
    void SetHatches(Section s,bool entryClosed,bool exitClosed)
    {
        if(!s.safetyHatches) return;
        // V2 creates separate hatch children at the two aperture Z positions.
        // Classify by local position so renaming the objects is safe.
        foreach(Transform hatch in s.safetyHatches.transform)
        {
            bool entry=Mathf.Abs(hatch.localPosition.z-s.entryZ) <=
                       Mathf.Abs(hatch.localPosition.z-s.exitZ);
            hatch.gameObject.SetActive(entry?entryClosed:exitClosed);
        }
        s.safetyHatches.SetActive(entryClosed || exitClosed);
    }
    void RegisterNaturalEntry(Section s)
    {
        // No scripted movement, rotation snap, teleport or input freeze.
        inside=true; aligned=false;
        rotator.disablePlayerInput=false;
        mazeHintUntil=Time.time+MazeHintSeconds;
        health.Heal(health.maxHealth);
        ApplyTraversalSettings();
        if(s.entryMarker) s.entryMarker.SetActive(false);
        if(s.landingPlatform) s.landingPlatform.SetActive(true);
        if(s.thorns) s.thorns.SetActive(true);
        if(s.insideAcorns) s.insideAcorns.gameObject.SetActive(true);
        // Close the entrance only AFTER the controller clears the opening.
        SetHatches(s,true,true);
        SetCheckpoint(InsidePos(s,s.entryZ,s.landingPlatform!=null)+Vector3.right*s.entryX,rotator.CurrentAngle);
        noteUntil=0f;
    }
    IEnumerator AlignAndExit(Section s)
    {
        Freeze();
        yield return Align(alignmentDuration);
        // Keep input locked throughout the automatic exit.
        yield return Exit(s);
    }
    IEnumerator Exit(Section s)
    {
        SetHatches(s,true,false);
        // At this point Q/E is locked and the hole faces the sky.
        Vector3 beneath=InsidePos(s,s.exitZ)+Vector3.right*s.exitX;
        float approachTime=Mathf.Clamp(Vector3.Distance(player.transform.position,beneath)/12f,.25f,1.6f);
        yield return MoveFox(beneath,approachTime);
        yield return MoveFox(OutsidePos(s,s.exitZ)+Vector3.right*s.exitX+Vector3.up*.4f,suctionDuration);
        // Player is entirely above the outer shell before the replacement collider appears.
        if(s.safetyHatches) s.safetyHatches.SetActive(false);
        if(s.damagedShell) s.damagedShell.SetActive(false);
        if(s.healedShell) s.healedShell.SetActive(true);
        if(s.thorns) s.thorns.SetActive(false);
        if(s.landingPlatform) s.landingPlatform.SetActive(false);
        if(s.exitMarker) s.exitMarker.SetActive(false);
        if(s.alignmentMarker) s.alignmentMarker.SetActive(false);
        s.healed=true; inside=false; aligned=false;
        ApplyTraversalSettings();
        SetCheckpoint(OutsidePos(s,s.exitZ)+Vector3.right*s.exitX,0);
        if(joinSound) AudioSource.PlayClipAtPoint(joinSound,player.transform.position);
        noteUntil=0f; Release();
    }
    Behaviour[] cameraDrivers;
    bool[] driverStates;
    Vector3 savedCamPos; Quaternion savedCamRot; float savedFar, savedOrtho;
    void TakeCamera()
    {
        savedCamPos=view.transform.position; savedCamRot=view.transform.rotation; savedFar=view.farClipPlane; savedOrtho=view.orthographicSize;
        var list=new System.Collections.Generic.List<Behaviour>();
        foreach(var b in view.GetComponents<Behaviour>()) if(b.GetType().Name=="CinemachineBrain" || b.GetType().Name=="CameraOcclusionGuard") list.Add(b);
        cameraDrivers=list.ToArray(); driverStates=new bool[cameraDrivers.Length];
        for(int i=0;i<cameraDrivers.Length;i++){driverStates[i]=cameraDrivers[i].enabled;cameraDrivers[i].enabled=false;}
    }
    IEnumerator CameraTo(Vector3 pos,Quaternion rot,float duration,float ortho)
    {
        Vector3 from=view.transform.position; Quaternion start=view.transform.rotation; float o=view.orthographicSize;
        for(float t=0;t<duration;t+=Time.deltaTime) {float u=Mathf.SmoothStep(0,1,t/Mathf.Max(.01f,duration));view.transform.SetPositionAndRotation(Vector3.Lerp(from,pos,u),Quaternion.Slerp(start,rot,u)); if(view.orthographic)view.orthographicSize=Mathf.Lerp(o,ortho,u);yield return null;}
        view.transform.SetPositionAndRotation(pos,rot);if(view.orthographic)view.orthographicSize=ortho;
    }
    IEnumerator Overhead(float duration,bool includeCrown=false)
    {
        float min=sections[0].root.position.z-sections[0].length/2, max=sections[sections.Length-1].root.position.z+sections[sections.Length-1].length/2;
        if(!includeCrown)
        {
            float width=outerRadius+8;
            float normalExtent=Mathf.Max((max-min)/2,width/Mathf.Max(.1f,view.aspect))*1.12f;
            float distance=outerRadius+normalExtent/Mathf.Max(.1f,Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f));
            view.farClipPlane=Mathf.Max(savedFar,distance+100);
            yield return CameraTo(new Vector3(sections[0].root.position.x,sections[0].root.position.y+distance,(min+max)/2),Quaternion.LookRotation(Vector3.down,Vector3.forward),duration,normalExtent);
            yield break;
        }
        float axisX=sections[0].root.position.x, axisY=sections[0].root.position.y;
        float minX=axisX-outerRadius-8f, maxX=axisX+outerRadius+8f;
        float maxY=axisY+outerRadius, minY=axisY-outerRadius;
        if(includeCrown && crown!=null)
        {
            // Crown is still hidden, at its full authored scale. Mesh bounds work even for inactive objects.
            foreach(var branch in crown)
            {
                if(!branch) continue;
                foreach(var mesh in branch.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(!mesh.sharedMesh) continue;
                    Bounds local=mesh.sharedMesh.bounds;
                    for(int x=0;x<2;x++) for(int y=0;y<2;y++) for(int z=0;z<2;z++)
                    {
                        Vector3 p=mesh.transform.TransformPoint(new Vector3(x==0?local.min.x:local.max.x,y==0?local.min.y:local.max.y,z==0?local.min.z:local.max.z));
                        minX=Mathf.Min(minX,p.x);maxX=Mathf.Max(maxX,p.x);
                        minY=Mathf.Min(minY,p.y);maxY=Mathf.Max(maxY,p.y);
                        min=Mathf.Min(min,p.z);max=Mathf.Max(max,p.z);
                    }
                }
            }
        }
        float extent=Mathf.Max((max-min)/2,(maxX-minX)/2/Mathf.Max(.1f,view.aspect))*1.12f;
        float cameraY=maxY+extent/Mathf.Max(.1f,Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f));
        view.farClipPlane=Mathf.Max(savedFar,cameraY-minY+100f);
        yield return CameraTo(new Vector3((minX+maxX)/2,cameraY,(min+max)/2),Quaternion.LookRotation(Vector3.down,Vector3.forward),duration,extent);
    }
    IEnumerator Join(int nextIndex)
    {
        Freeze(); TakeCamera();

        // Use a dedicated 2D source for the tutorial cinematic.
        if (!cinematicAudio && (rollingSound || stageClearSound))
        {
            cinematicAudio = gameObject.AddComponent<AudioSource>();
            cinematicAudio.playOnAwake = false;
            cinematicAudio.loop = false;
            cinematicAudio.spatialBlend = 0f;
        }

        // Start the rolling sound while the camera moves overhead.
        if (cinematicAudio && rollingSound)
        {
            cinematicAudio.Stop();
            cinematicAudio.PlayOneShot(rollingSound);
        }

        yield return Overhead(cameraTravel);

        // Stop the rolling sound and immediately play the stage victory cue.
        if (cinematicAudio)
        {
            cinematicAudio.Stop();
            if (stageClearSound)
                cinematicAudio.PlayOneShot(stageClearSound);
        }

        // Start the original trunk-merging animation half a second later.
        yield return new WaitForSeconds(0.5f);
        var previous=sections[nextIndex-1]; var next=sections[nextIndex];
        if(gapPlatforms!=null && nextIndex-1<gapPlatforms.Length && gapPlatforms[nextIndex-1])gapPlatforms[nextIndex-1].SetActive(false);
        if(previous.endCap) previous.endCap.SetActive(false);
        if(next.startCap) next.startCap.SetActive(false);
        if(previous.obstacles) previous.obstacles.SetActive(false);
        // Shift all connected pieces together; the fox and newly reached section stay in place.
        Vector3[] from=new Vector3[nextIndex]; for(int i=0;i<nextIndex;i++)from[i]=sections[i].root.position;
        float delta=(next.root.position.z-next.length/2)-(previous.root.position.z+previous.length/2);
        for(float t=0;t<joinDuration;t+=Time.deltaTime){float u=Mathf.SmoothStep(0,1,t/Mathf.Max(.01f,joinDuration)); for(int i=0;i<nextIndex;i++)sections[i].root.position=from[i]+Vector3.forward*delta*u;yield return null;}
        for(int i=0;i<nextIndex;i++)sections[i].root.position=from[i]+Vector3.forward*delta;
        if(joinSound)AudioSource.PlayClipAtPoint(joinSound,next.root.position);
        yield return new WaitForSeconds(joinHold);
        stage=nextIndex; inside=false; aligned=false;
        // In the authored scene the entrance marker is at the top at angle zero.
        // Realign while the camera is already overhead and movement is frozen.
        if(next.Hollow && !next.healed) yield return Align(alignmentDuration);
        SetCheckpoint(OutsidePos(next,-next.length/2+(next.Hollow?1.5f:3f)),rotator.CurrentAngle);
        // The final plain trunk is the finish. Keep the camera and player frozen
        // and continue directly from the connection into restoration.
        if(stage==sections.Length-1 && Cleared(next) && (!requireAcorns || TotalRemaining()==0))
        {
            yield return Finale(true);
            yield break;
        }
        yield return CameraTo(savedCamPos,savedCamRot,cameraTravel,savedOrtho);
        view.farClipPlane=savedFar;
        for(int i=0;i<cameraDrivers.Length;i++)if(cameraDrivers[i])cameraDrivers[i].enabled=driverStates[i];
        // Keep the entry hole facing up until the fox has actually entered it.
        Release(next.Hollow && !next.healed);
        ApplyTraversalSettings();
        if(InMushroomSection && trail.Count>0) Notice(MushroomWarning);
        else noteUntil=0f;
    }
    IEnumerator Finale(bool cameraAlreadyTaken=false)
    {
        if(!cameraAlreadyTaken) { Freeze(); TakeCamera(); }
        if(!cameraAlreadyTaken) yield return Overhead(cameraTravel);
        yield return Align(alignmentDuration);
        yield return Overhead(cameraTravel,true);
        var last=sections[sections.Length-1]; if(last.obstacles)last.obstacles.SetActive(false);
        foreach(var s in sections) {if(s.thorns)s.thorns.SetActive(false);if(s.landingPlatform)s.landingPlatform.SetActive(false);}
        for(int i=0;i<crownScales.Length;i++)
        {
            if(!crown[i])continue; crown[i].localScale=Vector3.zero;crown[i].gameObject.SetActive(true);
            for(float t=0;t<.65f;t+=Time.deltaTime){crown[i].localScale=Vector3.Lerp(Vector3.zero,crownScales[i],Mathf.SmoothStep(0,1,t/.65f));yield return null;}
            crown[i].localScale=crownScales[i];yield return new WaitForSeconds(.2f);
        }
        // Play the final victory cue after the tree crown has been restored.
        if (finalVictorySound)
        {
            if (!cinematicAudio)
            {
                cinematicAudio = gameObject.AddComponent<AudioSource>();
                cinematicAudio.playOnAwake = false;
                cinematicAudio.loop = false;
                cinematicAudio.spatialBlend = 0f;
            }

            cinematicAudio.Stop();
            cinematicAudio.ignoreListenerPause = true;
            cinematicAudio.PlayOneShot(finalVictorySound);
        }

        yield return new WaitForSeconds(finalHold); page=4; busy=false; SyncMenus(); SetPaused(true);
    }
    // Keep the mandatory lessons on the empty starting pipe. A runner who
    // reaches the edge of the practice space can still finish the movement
    // lesson without being required to walk back and forth.
    bool LimitIntroForwardTravel()
    {
        var s=sections[stage];
        if(!s.obstacles || practiceLaneHalfWidth<=0f || !player.enabled) return false;
        float limit=s.root.position.z+MushroomStartZ(false)-1.5f;
        float excess=player.bounds.max.z-limit;
        if(excess<=0f) return false;
        player.Move(Vector3.back*excess);
        return true;
    }
    bool UpdateIntroLessons()
    {
        if(!IntroPending) return false;
        if(!moveLessonDone)
        {
            movement.enabled=true;
            rotator.disablePlayerInput=true;
            introExploreElapsed+=Time.deltaTime;
            bool wasd=Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.A)||
                Input.GetKey(KeyCode.S)||Input.GetKey(KeyCode.D);
            introReachedPracticeBoundary |= LimitIntroForwardTravel();
            Vector3 current=player.transform.position;
            Vector3 moved=current-introPreviousPosition; moved.y=0f;
            if(introWalkSampleValid && wasd && movement.IsGroundedForAnimation &&
                moved.sqrMagnitude>.000001f)
                introWalkSeconds+=Time.deltaTime;
            introPreviousPosition=current;
            introWalkSampleValid=true;
            float target=Mathf.Max(.5f,introWalkPracticeSeconds);
            // Give the player the full practice window even if they run to
            // the end of the empty pipe early. Wait for stable footing before
            // disabling locomotion for the rotation demonstration.
            bool practiced=introWalkSeconds>=target ||
                (introReachedPracticeBoundary && introWalkSeconds>=Mathf.Min(.75f,target) && introExploreElapsed>=target);
            if(practiced && movement.IsGroundedForAnimation)
            {
                moveLessonDone=true;
                introRotationPressed=false;
                movement.enabled=false;
                rotator.disablePlayerInput=false;
                rotator.SnapTo(rotator.CurrentAngle);
            }
            return true;
        }
        // Keep locomotion locked while demonstrating rotation and camera look.
        if(!rotationLessonDone)
        {
            movement.enabled=false;
            rotator.disablePlayerInput=false;
            if(!introRotationPressed && RotationPress()!=0)
            {
                introRotationPressed=true;
                introTurnStart=rotator.CurrentAngle;
            }
            if(introRotationPressed && Mathf.Abs(Mathf.DeltaAngle(introTurnStart,rotator.CurrentAngle))>=12f)
            {
                rotationLessonDone=true;
                rotator.SnapTo(rotator.CurrentAngle);
                rotator.disablePlayerInput=true;
                cameraLessonShown=false;
            }
            return true;
        }
        rotator.disablePlayerInput=true;
        if(!cameraLessonDone)
        {
            movement.enabled=false;
            if(!cameraLessonShown)
            {
                cameraLessonShown=true;
                previousLook=view.transform.rotation;
                lookInput=lookAngle=0f; previousMouseInput=false;
            }
            float input=Mathf.Abs(Input.GetAxisRaw("Mouse X"))+Mathf.Abs(Input.GetAxisRaw("Mouse Y"));
            bool mouseMoved=input>.01f;
            if(mouseMoved) lookInput+=input;
            if(mouseMoved || previousMouseInput) lookAngle+=Quaternion.Angle(previousLook,view.transform.rotation);
            previousMouseInput=mouseMoved;
            previousLook=view.transform.rotation;
            if(lookInput>=1f && lookAngle>=8f)
            {
                cameraLessonDone=true;
                // Ignore jumps performed before the dedicated jump prompt.
                introJumpBaseline=movement.LastJumpTime;
                movement.enabled=true;
            }
            return true;
        }
        // The movement controller exposes LastJumpTime only when a jump
        // actually succeeds. Wait for the landing as well, not just Space.
        movement.enabled=true;
        LimitIntroForwardTravel();
        if(movement.LastJumpTime>introJumpBaseline && movement.IsGroundedForAnimation &&
            Time.time-movement.LastJumpTime>.15f)
        {
            jumpLessonDone=true;
            rotator.disablePlayerInput=false;
        }
        return true;
    }
    string Hint(Section s)
    {
        if(IntroPending)
        {
            if(!moveLessonDone) return "Use WASD to move.";
            if(!rotationLessonDone) return "Use Q / E or Mouse 1 / 2 to rotate the tree.";
            if(!cameraLessonDone) return "Move the mouse to look around.";
            return "Press Space to jump.";
        }
        if(Time.unscaledTime<noteUntil)return note;
        if(inside) return Time.time<mazeHintUntil?"Rotate the trunk to find a safe path between the thorns.":"";
        if(s.Hollow&&!s.healed)return "Move onto the entrance hole to drop inside.";
        if(InMushroomSection && trail.Count>0)
        {
            float z=s.root.InverseTransformPoint(player.bounds.center).z;
            if(TrailRemaining>0)
            {
                if(trailStarted) return TrailHint();
                if(Count(s.outsideAcorns)>0)
                    return z<MushroomStartZ(false)-.75f?
                        (z<MushroomStartZ(false)-8f?"Move forward towards the mushrooms.":MushroomWarning):PracticeInstruction;
                return "Practice complete. Move forward to the next mushroom set.";
            }
            if(z<s.length*.5f-1f) return "Rotation practice complete. Move forward to the next set of platforms.";
        }
        if(stage==0 && !InMushroomSection && player.transform.position.z<s.root.position.z+s.length/2-4f)
            return "Use WASD to move and Space to jump. Q / E or Mouse 1 / 2 rotates the tree.";
        if(stage+1==mushroomStage && player.transform.position.z>=sections[stage+1].root.position.z-sections[stage+1].length*.5f-8f)
            return MushroomWarning;
        if(stage+1<sections.Length) return GapRemaining()>0?"Rotate and jump across the platforms. Collect the acorns along the way.":"Adjust your camera to see the next platform. Rotate and jump across.";
        return "Restoring the tree.";
    }
    string LocalCounter(Section s)
    {
        if(inside && mazeTotals[stage]>0) return $"Maze  {mazeTotals[stage]-Count(s.insideAcorns)}/{mazeTotals[stage]}";
        if(!InMushroomSection || trail.Count==0 || TrailRemaining==0) return "";
        float z=s.root.InverseTransformPoint(player.bounds.center).z;
        if(trailStarted || (Count(s.outsideAcorns)==0 && z>=finalTrailStartLocalZ)) return $"Set 2  {trailIndex}/{trail.Count}";
        return $"Set 1  {practiceTotal-Count(s.outsideAcorns)}/{practiceTotal}";
    }
    void Reload(){Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene(gameObject.scene.buildIndex);}
    void LateUpdate()
    {
        if(!ready) return;
        // HealthUI creates the same named canvas as in Level 2 during Start.
        // Cache that canvas once; never change health UI in any other scene.
        if(!mazeHealthCanvas)
            foreach(var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(c.gameObject.scene==gameObject.scene && c.name=="Health UI Canvas")
                { mazeHealthCanvas=c; break; }
        if(mazeHealthCanvas) mazeHealthCanvas.enabled=inside && page==2 && !busy;
    }
    void OnGUI()
    {
        if(!ready || busy || page!=2) return;
        var s=sections[stage];
        ForestAcornHUD.Draw(levelTotal-TotalRemaining(),levelTotal,LocalCounter(s),Hint(s),true,inside);
    }
#if UNITY_EDITOR
    void DebugCompleteBefore(int target)
    {
        for(int n=1;n<=target;n++)
        {
            float delta=sections[n].root.position.z-sections[n].length/2-(sections[n-1].root.position.z+sections[n-1].length/2);
            for(int i=0;i<n;i++)sections[i].root.position+=Vector3.forward*delta;
            if(gapAcorns!=null && n-1<gapAcorns.Length)
                foreach(var a in gapAcorns[n-1]) if(a) a.gameObject.SetActive(false);
            if(gapPlatforms!=null && n-1<gapPlatforms.Length && gapPlatforms[n-1])gapPlatforms[n-1].SetActive(false);
            if(sections[n-1].endCap)sections[n-1].endCap.SetActive(false);if(sections[n].startCap)sections[n].startCap.SetActive(false);
            DebugComplete(sections[n-1]);
        }
        stage=target;inside=false;aligned=false;
        // Debug previews intentionally bypass the mandatory onboarding.
        moveLessonDone=rotationLessonDone=cameraLessonDone=jumpLessonDone=true;
        movement.enabled=true;
        ApplyTraversalSettings();
        rotator.SnapTo(0);
        var s=sections[stage];
        rotator.disablePlayerInput=s.Hollow && !s.healed;
        SetCheckpoint(OutsidePos(s,-s.length/2+(s.Hollow?1.5f:3f)),0);
        health.Respawn();Physics.SyncTransforms();
    }
    void DebugComplete(Section s)
    {
        if(s.insideAcorns) foreach(Transform a in s.insideAcorns) a.gameObject.SetActive(false);
        if(s.outsideAcorns) foreach(Transform a in s.outsideAcorns) a.gameObject.SetActive(false);
        if(s==MushroomSection) { foreach(var a in trail) if(a) a.gameObject.SetActive(false); trailIndex=trail.Count; trailStarted=true; }
        if(s.safetyHatches)s.safetyHatches.SetActive(false);if(s.damagedShell)s.damagedShell.SetActive(false);if(s.healedShell)s.healedShell.SetActive(true);if(s.thorns)s.thorns.SetActive(false);if(s.obstacles)s.obstacles.SetActive(false);if(s.insideAcorns)s.insideAcorns.gameObject.SetActive(false);if(s.outsideAcorns)s.outsideAcorns.gameObject.SetActive(false);if(s.landingPlatform)s.landingPlatform.SetActive(false);if(s.entryMarker)s.entryMarker.SetActive(false);if(s.exitMarker)s.exitMarker.SetActive(false);if(s.alignmentMarker)s.alignmentMarker.SetActive(false);s.healed=true;
    }
    [ContextMenu("Preview selected trunk (Play Mode)")]
    void PreviewTrunk()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside){Debug.LogWarning("Start a fresh tutorial, press Start Game, then preview a trunk.");return;}
        DebugCompleteBefore(Mathf.Clamp(previewSection-1,0,sections.Length-1));
        if(InMushroomSection && trail.Count>0) Notice(MushroomWarning); else noteUntil=0f;
    }
    [ContextMenu("Preview suction exit only (Play Mode)")]
    void PreviewSuctionExit()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside)
        { Debug.LogWarning("Start a fresh tutorial, press Start Game, then preview suction."); return; }
        int target=Array.FindIndex(sections,section=>section.Hollow);
        if(target<0) { Debug.LogWarning("No hollow section registered.",this); return; }
        DebugCompleteBefore(target);
        var s=sections[stage];
        RegisterNaturalEntry(s);
        if(s.insideAcorns) foreach(Transform a in s.insideAcorns) a.gameObject.SetActive(false);
        SetCheckpoint(InsidePos(s,s.exitZ-.5f)+Vector3.right*s.exitX,0);
        RespawnNow();
        Notice("Preview: the exit should align, pull the fox out, and heal the trunk.");
    }
    [ContextMenu("Preview rotation challenge only (Play Mode)")]
    void PreviewTrailOnly()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside)
        { Debug.LogWarning("Start a fresh tutorial, press Start Game, then preview the final trail."); return; }
        if(trail.Count==0) { Debug.LogWarning("No final trail targets registered.",this); return; }
        DebugCompleteBefore(mushroomStage);
        var s=sections[stage];
        foreach(Transform a in s.outsideAcorns) if(!trailSet.Contains(a)) a.gameObject.SetActive(false);
        // Spawn at the boundary between the two formations, not inside a hazard.
        mushroomCheckpoint=2;
        SetCheckpoint(OutsidePos(s,MushroomStartZ(true)),0);
        health.Respawn(); Physics.SyncTransforms();
        noteUntil=0f;
    }
    [ContextMenu("Preview final bloom (Play Mode)")]
    void PreviewBloom()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside){Debug.LogWarning("Start a fresh tutorial and press Start Game before previewing the ending.");return;}
        DebugCompleteBefore(sections.Length-1);DebugComplete(sections[stage]);
        SetCheckpoint(OutsidePos(sections[stage],sections[stage].length/2-4),0);health.Respawn();
        StartCoroutine(Finale());
    }
#endif
}