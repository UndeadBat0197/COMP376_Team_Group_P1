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
    const string FinalApproach = "Rotation practice: use Q / E to collect the acorns as they appear, one by one.";
    int trailIndex;
    bool trailStarted;
    int mushroomStage = -1;
    bool InMushroomSection => stage == mushroomStage;
    Section MushroomSection => mushroomStage >= 0 ? sections[mushroomStage] : null;
    float challengeAreaMinZ, challengeAreaMaxZ;
    int TrailRemaining => trail.Count - trailIndex;
    const string PracticeInstruction = "Practice: rotate and jump between the mushrooms to collect the acorns.";

    int stage, page; // page 0 story, 1 instructions, 2 gameplay, 3 pause, 4 win
    bool inside, aligned, busy, ready;
    string note = "";
    float noteUntil;
    float footOffset, checkpointAngle;
    [Min(1)] public int previewSection=1;
    Vector3[] crownScales;
    List<Transform>[] gapAcorns;
    readonly Dictionary<Transform, Renderer[]> pickupRenderers = new Dictionary<Transform, Renderer[]>();
    GUIStyle titleStyle, bodyStyle, hudStyle, buttonStyle, localHudStyle, labelStyle;
    Texture2D acornIcon;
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
        // This scene owns respawning, rather than the prefab's nearest-checkpoint system.
        var nearest = player.GetComponent<NearestRespawn>();
        if(nearest) nearest.enabled=false;
        health.onDeath=PlayerHealth.DeathAction.Respawn;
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
        health.Respawn(); Physics.SyncTransforms();
        if(health.onDied==null) health.onDied=new UnityEngine.Events.UnityEvent();
        health.onDied.AddListener(AfterDeath);
        ApplyTraversalSettings();
        page = showBackstory ? 0 : 1;
        PlayerPrefs.DeleteKey("SkipStartMenu"); // Menu's global skip flag must not suppress this tutorial.
        SetPaused(true);
    }
    void OnDestroy()
    {
        if(health && health.onDied!=null) health.onDied.RemoveListener(AfterDeath);
        Time.timeScale=1; AudioListener.pause=false;
        if(acornIcon) Destroy(acornIcon);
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
        aligned=false; rotator.disablePlayerInput=false;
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
    void CollectTrail()
    {
        if(!trailStarted || TrailRemaining<=0) return;
        // Never run pickup testing from outside the longitudinal lane. On every
        // fresh entry reselect from the fox's CURRENT nearest opening while
        // keeping the original fixed sequence index and maximum two-gap step.
        if(!InTrailLane(sections[stage])) { HideTrailTarget(); return; }
        if(!trailLaneOccupied)
        {
            trailLaneOccupied=true;
            noteUntil=0f;
            RevealTrailTarget();
            return; // Never collect a newly revealed target on the entry frame.
        }
        var a=trail[trailIndex];
        if(!a) return;
        if(!a.gameObject.activeSelf) { RevealTrailTarget(); return; }
        if(!CollectOne(a,player.bounds)) return;
        trailIndex++;
        if(TrailRemaining>0) RevealTrailTarget();
        noteUntil=0f;
    }
    string TrailHint()
    {
        if(TrailRemaining<=0) return "Rotate the tree to align the platforms and jump across.";
        if(!InTrailLane(sections[stage])) return "Use Q / E. Enter the second mushroom area to reveal the next acorn.";
        if(trailTargetUnavailable || !trail[trailIndex].gameObject.activeSelf)
            return "Move to an opening to reveal the next acorn.";
        Transform a=trail[trailIndex];
        Vector3 radial=a.position-sections[stage].root.position;
        Vector3 foxRadial=player.bounds.center-sections[stage].root.position;
        float turn=Mathf.DeltaAngle(GapAngle(foxRadial),GapAngle(radial));
        // Q adds positive Z rotation, bringing a right-side target upward.
        // E subtracts it. Display only the currently relevant key.
        if(Mathf.Abs(turn)<12f) return "Jump to collect the acorn.";
        return turn>0?"Press Q":"Press E";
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
        if(Input.GetKeyDown(KeyCode.Escape) && (page==2 || page==3)) {page=page==2?3:2;SetPaused(page==3);return;}
        if(page!=2 || Time.timeScale==0) return;
        var s=sections[stage];
        // Outside: fall only a short distance below the tree axis instead of
        // waiting for world Y=-30. Inside: allow the full hollow floor depth.
        // Use a conservative exterior limit to preserve lower custom platforms.
        float fallY=s.root.position.y+(inside?-innerRadius-3.5f:-2f);
        if(player.transform.position.y < fallY && !health.IsDead) { RespawnNow(); return; }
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
                // Normal CharacterController movement and gravity handle entry.
                // Register the transition only once the capsule has cleared the shell.
                if(CompletelyInside(s))
                {
                    RegisterNaturalEntry(s);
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
        yield return Overhead(cameraTravel);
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
        Release();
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
        yield return new WaitForSeconds(finalHold); page=4; busy=false; SetPaused(true);
    }
    string Hint(Section s)
    {
        if(Time.unscaledTime<noteUntil)return note;
        if(inside) return "Rotate the trunk to find a safe path between the thorns.";
        if(s.Hollow&&!s.healed)return "Rotate the entrance upwards with Q / E, then jump inside.";
        if(InMushroomSection && trail.Count>0 && TrailRemaining>0)
        {
            if(trailStarted) return TrailHint();
            float z=s.root.InverseTransformPoint(player.bounds.center).z;
            if(stage==0 && mushroomCheckpoint==0 && z<MushroomStartZ(false)-2.5f)
                return "Use WASD to move and Space to jump. Q / E rotates the tree.";
            if(Count(s.outsideAcorns)>0)
                return z<MushroomStartZ(false)-.75f?MushroomWarning:PracticeInstruction;
            return FinalApproach;
        }
        if(stage==0 && !InMushroomSection && player.transform.position.z<s.root.position.z+s.length/2-4f)
            return "Use WASD to move and Space to jump. Q / E rotates the tree.";
        if(stage+1==mushroomStage && player.transform.position.z>=sections[stage+1].root.position.z-sections[stage+1].length*.5f-8f)
            return MushroomWarning;
        if(stage+1<sections.Length) return GapRemaining()>0?"Rotate and jump across the platforms. Collect the acorns along the way.":"Rotate the tree to align the platforms and jump across.";
        return "Restoring the tree.";
    }
    void Styles()
    {
        if(titleStyle!=null)return;
        titleStyle=new GUIStyle(GUI.skin.label){fontSize=38,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold}; titleStyle.normal.textColor=GameUIStyle.Cream;
        bodyStyle=new GUIStyle(GUI.skin.label){fontSize=21,alignment=TextAnchor.MiddleCenter,wordWrap=true};bodyStyle.normal.textColor=GameUIStyle.Cream;
        hudStyle=new GUIStyle(bodyStyle){fontSize=27,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft,wordWrap=false};
        localHudStyle=new GUIStyle(bodyStyle){fontSize=16,alignment=TextAnchor.MiddleLeft,wordWrap=false};localHudStyle.normal.textColor=GameUIStyle.Muted;
        labelStyle=new GUIStyle(bodyStyle){fontSize=17,fontStyle=FontStyle.Bold};labelStyle.normal.textColor=GameUIStyle.Orange;
        buttonStyle=new GUIStyle(GUI.skin.label){fontSize=19,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
        buttonStyle.normal.textColor=GameUIStyle.Ink;buttonStyle.hover.textColor=GameUIStyle.Ink;buttonStyle.active.textColor=GameUIStyle.Ink;
        acornIcon=new Texture2D(2,2,TextureFormat.RGBA32,false);
        acornIcon.LoadImage(Convert.FromBase64String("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"),true);
        acornIcon.filterMode=FilterMode.Bilinear;
    }
    void Panel(Rect r,Color c,float radius=12f)
    {
        // Same palette as GameUIStyle (ThornFinal). Rounded IMGUI rectangles.
        GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0f,c,0f,radius);
    }
    void Card(Rect r)
    {
        Panel(r,GameUIStyle.CardEdge);
        Panel(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),GameUIStyle.CardBg,10f);
    }
    bool Btn(float x,float y,float w,string txt,bool primary=true)
    {
        var r=new Rect(x,y,w,44);
        Color c=primary?(r.Contains(Event.current.mousePosition)?GameUIStyle.OrangeHot:GameUIStyle.Orange):GameUIStyle.Chip;
        Panel(r,c,9f);
        var text=primary?GameUIStyle.Ink:GameUIStyle.Cream;
        buttonStyle.normal.textColor=text;buttonStyle.hover.textColor=text;buttonStyle.active.textColor=text;
        return GUI.Button(r,txt,buttonStyle);
    }
    string LocalCounter(Section s)
    {
        if(inside && mazeTotals[stage]>0) return $"Maze  {mazeTotals[stage]-Count(s.insideAcorns)}/{mazeTotals[stage]}";
        if(!InMushroomSection || trail.Count==0 || TrailRemaining==0) return "";
        float z=s.root.InverseTransformPoint(player.bounds.center).z;
        if(trailStarted || (Count(s.outsideAcorns)==0 && z>=finalTrailStartLocalZ)) return $"Set 2  {trailIndex}/{trail.Count}";
        return $"Set 1  {practiceTotal-Count(s.outsideAcorns)}/{practiceTotal}";
    }
    void Reload(){Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene(gameObject.scene.name);}
    void OnGUI()
    {
        if(!ready || busy)return;
        var old=GUI.matrix;var color=GUI.color;var content=GUI.contentColor;int depth=GUI.depth;
        try
        {
            GUI.color=GUI.contentColor=Color.white; GUI.depth=-100;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)*.5f,(Screen.height-720*scale)*.5f,0),Quaternion.identity,new Vector3(scale,scale,1)); Styles();
            if(page==2)
            {
                var s=sections[stage];
                string local=LocalCounter(s);
                float h=string.IsNullOrEmpty(local)?49:68;
                var r=new Rect(1092,14,174,h);
                Card(r);
                GUI.DrawTexture(new Rect(r.x+9,r.y+(h-37)*.5f,37,37),acornIcon,ScaleMode.ScaleToFit,true);
                GUI.Label(new Rect(r.x+54,r.y+3,112,40),$"{Mathf.Clamp(levelTotal-TotalRemaining(),0,levelTotal)}/{levelTotal}",hudStyle);
                if(!string.IsNullOrEmpty(local)) GUI.Label(new Rect(r.x+55,r.y+38,112,24),local,localHudStyle);
                string hint=Hint(s);
                if(!string.IsNullOrEmpty(hint))
                {
                    float w=Mathf.Clamp(bodyStyle.CalcSize(new GUIContent(hint)).x+44,170,1000);
                    float hh=Mathf.Max(48,bodyStyle.CalcHeight(new GUIContent(hint),w-30)+18);
                    var hr=new Rect((1280-w)*.5f,704-hh,w,hh);
                    Card(hr);
                    GUI.Label(new Rect(hr.x+15,hr.y,hr.width-30,hr.height),hint,bodyStyle);
                }
                return;
            }
            if(page==0)
            {
                Card(new Rect(240,112,800,496));
                GUI.Label(new Rect(270,138,740,55),"THE FOREST",titleStyle);
                GUI.Label(new Rect(282,202,716,300),story,bodyStyle);
                if(Btn(540,532,200,"Continue"))page=1;
            }
            else if(page==1 || page==3)
            {
                Card(new Rect(410,112,460,496));
                Panel(new Rect(608,108,64,6),GameUIStyle.Orange,3f);
                GUI.Label(new Rect(430,145,420,65),page==1?"TUTORIAL":"PAUSED",titleStyle);
                GUI.Label(new Rect(440,215,400,28),"LEARN TO TURN THE TREE",labelStyle);
                GUI.Label(new Rect(444,253,392,100),"WASD: Move     Space: Jump\nQ / E: Rotate     ESC: Pause\nCollect acorns and reconnect the tree.",bodyStyle);
                if(Btn(470,382,340,page==1?"Start Game":"Resume")){page=2;SetPaused(false);}
                if(page==3 && Btn(470,434,340,"Restart",false))Reload();
                if(Btn(470,486,340,"Main Menu",false)){Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene(mainMenu);}
            }
            else if(page==4)
            {
                Card(new Rect(340,175,600,370));
                GUI.Label(new Rect(350,200,580,65),"THE TREE IS RESTORED",titleStyle);
                GUI.Label(new Rect(360,280,560,70),"You brought it back to life.",bodyStyle);
                if(Btn(470,382,340,"Restart"))Reload();
                if(Btn(470,434,340,"Main Menu",false)){Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene(mainMenu);}
            }
        }finally{GUI.matrix=old;GUI.color=color;GUI.contentColor=content;GUI.depth=depth;}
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
        ApplyTraversalSettings();
        rotator.SnapTo(0);rotator.disablePlayerInput=false;
        var s=sections[stage];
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
