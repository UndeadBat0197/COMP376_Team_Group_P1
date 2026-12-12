using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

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
    [Header("Final acorn trail (authored seed positions)")]
    public Transform[] finalAcornTrail;
    [Tooltip("Acorns before this local Z on the final trunk are normal practice pickups, even if listed in Final Acorn Trail.")]
    public float finalTrailStartLocalZ = 0f;
    [Min(1)] public int finalTrailPickupCount = 10;
    [Range(.75f,1f)] public float finalMushroomGapScale = .92f;
    readonly List<Transform> trail = new List<Transform>();
    readonly HashSet<Transform> trailSet = new HashSet<Transform>();
    // Angular gap positions in final-trunk local space, not world coordinates.
    readonly List<Vector3> trailSlots = new List<Vector3>();
    // Signed steps around the ring, relative to the fox at each reveal.
    // Negative = left-side target; positive = right-side target.
    // L R R L R L L R L R; no more than two consecutive targets per side.
    // Both direction and distance are authored, never randomized.
    static readonly int[] TrailSteps = { -1, 2, 1, -2, 1, -2, -2, 1, -2, 1 };
    bool trailTargetUnavailable;
    int trailIndex;
    bool trailStarted;
    bool InFinalSection => stage == sections.Length - 1;
    int TrailRemaining => trail.Count - trailIndex;
    const string TrailInstruction = "Final challenge: gather all the acorns as they appear, one by one.";
    const string PracticeInstruction = "Practice: rotate and jump between the mushrooms to collect the acorns.";

    int stage, page; // page 0 story, 1 instructions, 2 gameplay, 3 pause, 4 win
    bool inside, aligned, busy, ready;
    string note = "";
    float noteUntil;
    float footOffset, checkpointAngle;
    [Min(1)] public int previewSection=2;
    Vector3[] crownScales;
    List<Transform>[] gapAcorns;
    readonly Dictionary<Transform, Renderer[]> pickupRenderers = new Dictionary<Transform, Renderer[]>();
    GUIStyle titleStyle, bodyStyle, hudStyle, buttonStyle, storyStyle;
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
        NarrowFinalMushroomGaps();
        RegisterTrail();
        Debug.Log($"Forest Tutorial: {TotalRemaining()} acorns in the level (including future interiors).", this);
        ready = true;
    }
    void Start()
    {
        if(!ready) return;
        // NearestRespawn is disabled on this scene's player; this controller owns checkpoints.
        // Preserve the deliberately placed spawn in the edited scene.
        var first=sections[0];
        Vector3 start=player.transform.position;
        if(Mathf.Abs(start.z-first.root.position.z)>first.length*.5f || !Top(first))
            start=OutsidePos(first,-first.length*.5f+3f);
        SetCheckpoint(start,0);
        if(health.onDied==null) health.onDied=new UnityEngine.Events.UnityEvent();
        health.onDied.AddListener(AfterDeath);
        page = showBackstory ? 0 : 1;
        PlayerPrefs.DeleteKey("SkipStartMenu"); // Menu's global skip flag must not suppress this tutorial.
        SetPaused(true);
    }
    void OnDestroy()
    {
        if(health && health.onDied!=null) health.onDied.RemoveListener(AfterDeath);
        Time.timeScale=1; AudioListener.pause=false;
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
        rotator.SnapTo(checkpointAngle);
        // A death during the interior realignment zone returns to the entrance, not a healed shell.
        aligned=false; rotator.disablePlayerInput=false;
        Notice("Try again — your acorns are safe.");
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
        (s == sections[sections.Length-1] ? TrailRemaining : 0);
    // The authored second mushroom row contains pairs with opposite local Z
    // positions. Move the complete objects (including colliders) symmetrically.
    // Do not change their dimensions or the preparation row.
    void NarrowFinalMushroomGaps()
    {
        var last=sections[sections.Length-1];
        if(!last.obstacles) return;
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
        if(last.obstacles)
            foreach(Transform child in last.obstacles.transform)
                if(child.name.StartsWith("Mushroom set 02",StringComparison.OrdinalIgnoreCase)) return child;
        return null;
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
        var last=sections[sections.Length-1];
        if(finalAcornTrail==null || !last.outsideAcorns) return;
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
        var last=sections[sections.Length-1];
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
        if(trailStarted || trail.Count==0 || !InFinalSection) return;
        // Every normal exterior pickup in the final section must be collected
        // before revealing the first sequential target. Count excludes the trail.
        if(Count(sections[stage].outsideAcorns)>0) return;
        // Also require reaching the second formation, rather than starting as
        // soon as the last practice acorn disappears in the first formation.
        if(player.transform.position.z < sections[stage].root.position.z+finalTrailStartLocalZ) return;
        if(!Top(sections[stage])) return;
        trailStarted=true;
        RevealTrailTarget();
        Notice(TrailInstruction);
    }
    void RevealTrailTarget()
    {
        // All ten pickups count in the HUD; only the active target is visible.
        foreach(var a in trail) if(a) a.gameObject.SetActive(false);
        if(TrailRemaining<=0 || trailSlots.Count==0) return;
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
        var last=sections[sections.Length-1];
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
        var a=trail[trailIndex];
        if(!a) return;
        if(!a.gameObject.activeSelf) { RevealTrailTarget(); return; }
        if(!CollectOne(a,player.bounds)) return;
        trailIndex++;
        RevealTrailTarget();
        if(TrailRemaining==0) Notice("Acorn trail complete! Reach the end of the trunk.");
        else Notice("Next acorn revealed — look for the next opening.");
    }
    string TrailHint()
    {
        if(TrailRemaining<=0) return "All trail acorns collected. Reach the end to restore the tree!";
        Transform a=trail[trailIndex];
        if(trailTargetUnavailable) return "Move to another opening to reveal the next acorn.";
        Vector3 radial=a.position-sections[stage].root.position;
        Vector3 foxRadial=player.bounds.center-sections[stage].root.position;
        // Positive Z rotation (Q) moves a right-side target towards the fox.
        float turn=Mathf.DeltaAngle(GapAngle(foxRadial),GapAngle(radial));
        string direction=Mathf.Abs(turn)<16f ? "Jump into the opening!" : (turn>0 ? "Q — turn left" : "E — turn right");
        return $"Final challenge: gather all the acorns as they appear!  ({trailIndex}/{trail.Count})\n{direction}    Space — Jump";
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
        if(player.transform.position.y < -30 && !health.IsDead) { health.Respawn(); AfterDeath(); return; }
        Collect(inside?s.insideAcorns:s.outsideAcorns);
        if(!inside) CollectGap(stage);
        if(!inside && InFinalSection)
        {
            if(!trailStarted) StartTrail(); // Gated on practice completion.
            else CollectTrail();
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
                // A safe, empty chamber beyond the final thorn row aligns the whole tree.
                if(!aligned && player.transform.position.z>=s.root.position.z+s.alignZ)
                { StartCoroutine(AlignExit()); return; }
                if(aligned && NearZ(s,s.exitZ,1.8f) && NearAxisX(s,3f))
                {
                    if(!requireAcorns || Count(s.insideAcorns)==0) StartCoroutine(Exit(s));
                    else Notice("Collect the remaining acorns inside first.");
                }
                // Unlock if player walks back to collect a missed acorn.
                if(aligned && player.transform.position.z<s.root.position.z+s.alignZ-1.5f)
                {aligned=false; rotator.disablePlayerInput=false;}
            }
        }
        if(busy || inside) return;
        // Crossing an uncleared section or jumping past the next checkpoint never advances progress.
        if(stage+2<sections.Length && player.transform.position.z>sections[stage+2].root.position.z-sections[stage+2].length/2)
        {health.Respawn();AfterDeath();return;}
        if(stage+1<sections.Length)
        {
            var next=sections[stage+1];
            float start=next.root.position.z-next.length/2;
            if(player.transform.position.z>=start+1.6f && Top(next))
            {
                if(Cleared(s)) StartCoroutine(Join(stage+1));
                else {health.Respawn(); AfterDeath();Notice(s.Hollow&&!s.healed?"Explore inside and heal this trunk first.":"Collect the remaining acorns first.");}
            }
        }
        else if(Top(s) && player.transform.position.z>=s.root.position.z+s.length/2-3f)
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
        float x=Mathf.Abs(p.x)+b.extents.x;
        return Mathf.Abs(p.z)+b.extents.z < s.length*.5f &&
               Mathf.Abs(p.z-s.entryZ) < 5f &&
               b.max.y < s.root.position.y+innerRadius-.10f &&
               p.y > -innerRadius-.2f &&
               x*x+p.y*p.y < Mathf.Pow(innerRadius+.15f,2);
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
        if(s.entryMarker) s.entryMarker.SetActive(false);
        if(s.landingPlatform) s.landingPlatform.SetActive(true);
        if(s.thorns) s.thorns.SetActive(true);
        if(s.insideAcorns) s.insideAcorns.gameObject.SetActive(true);
        // Close the entrance only AFTER the controller clears the opening.
        SetHatches(s,true,true);
        SetCheckpoint(InsidePos(s,s.entryZ,s.landingPlatform!=null)+Vector3.right*s.entryX,rotator.CurrentAngle);
        Notice("Rotate the tree to find a clear path.");
    }
    IEnumerator AlignExit()
    {
        Freeze(); Notice("The tree is settling into place…");
        yield return Align(alignmentDuration);
        aligned=true; Release(true);
        Notice("Walk beneath the exit to return outside.");
    }
    IEnumerator Exit(Section s)
    {
        Freeze();
        SetHatches(s,true,false);
        // At this point Q/E is locked and the hole faces the sky.
        yield return MoveFox(InsidePos(s,s.exitZ)+Vector3.right*s.exitX,.25f);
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
        SetCheckpoint(OutsidePos(s,s.exitZ)+Vector3.right*s.exitX,0);
        if(joinSound) AudioSource.PlayClipAtPoint(joinSound,player.transform.position);
        Notice("Trunk healed! Cross to the next section."); Release();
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
        float width=outerRadius+8, extra=includeCrown?28:0; max+=extra;
        float extent=Mathf.Max((max-min)/2,width/Mathf.Max(.1f,view.aspect))*1.12f;
        float distance=outerRadius+extra+extent/Mathf.Max(.1f,Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f));
        view.farClipPlane=Mathf.Max(savedFar,distance+100);
        yield return CameraTo(new Vector3(sections[0].root.position.x,sections[0].root.position.y+distance,(min+max)/2),Quaternion.LookRotation(Vector3.down,Vector3.forward),duration,extent);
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
        yield return CameraTo(savedCamPos,savedCamRot,cameraTravel,savedOrtho);
        view.farClipPlane=savedFar;
        for(int i=0;i<cameraDrivers.Length;i++)if(cameraDrivers[i])cameraDrivers[i].enabled=driverStates[i];
        Release(); Notice(InFinalSection && trail.Count>0 ? PracticeInstruction : "Trunks connected! Explore the next section.");
    }
    IEnumerator Finale()
    {
        Freeze(); TakeCamera();
        yield return Overhead(cameraTravel,true);
        yield return Align(alignmentDuration);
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
        if(inside) return aligned?"Walk beneath the exit hole to be pulled outside.":"WASD — Move    Q / E — Rotate to find the opening between thorns";
        if(s.Hollow&&!s.healed)return "Q / E — Rotate the entrance upwards, then walk into the hole.";
        if(InFinalSection && trail.Count>0)
        {
            if(!trailStarted)
            {
                int practiceLeft=Count(s.outsideAcorns);
                return practiceLeft>0 ? $"{PracticeInstruction} ({practiceLeft} left)" :
                    "Practice complete! Move to the next mushroom set for the final challenge.";
            }
            return TrailHint();
        }
        if(stage==0 && player.transform.position.z<s.root.position.z+s.length/2-4f)
            return "WASD — Move    Q / E — Rotate the tree    Space — Jump";
        if(!InFinalSection) return GapRemaining()>0?"Rotate and jump across the platforms. Collect the acorn before crossing.":"Q / E — Align the platforms.    Space — Jump to the next trunk.";
        return "Collect the remaining acorns and reach the end of the trunk.";
    }
    void Styles()
    {
        if(titleStyle!=null)return;
        titleStyle=new GUIStyle(GUI.skin.label){fontSize=38,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold}; titleStyle.normal.textColor=Color.white;
        bodyStyle=new GUIStyle(GUI.skin.label){fontSize=23,alignment=TextAnchor.MiddleCenter,wordWrap=true};bodyStyle.normal.textColor=Color.white;
        hudStyle=new GUIStyle(bodyStyle){fontSize=25,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleRight,wordWrap=false};
        buttonStyle=new GUIStyle(GUI.skin.button){fontSize=22};
        storyStyle=new GUIStyle(bodyStyle);storyStyle.normal.textColor=new Color(.21f,.17f,.12f);
    }
    void Panel(Rect r,Color c){Color old=GUI.color;GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;}
    bool Btn(float x,float y,float w,string txt)=>GUI.Button(new Rect(x,y,w,44),txt,buttonStyle);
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
                var s=sections[stage];string line=$"{TotalRemaining()} acorns left";
                float w=hudStyle.CalcSize(new GUIContent(line)).x+30;
                Panel(new Rect(1265-w,15,w,44),new Color(0,0,0,.74f));GUI.Label(new Rect(1255-w,15,w,44),line,hudStyle);
                Panel(new Rect(100,632,1080,70),new Color(0,0,0,.72f));GUI.Label(new Rect(115,632,1050,70),Hint(s),bodyStyle);return;
            }
            Panel(new Rect(200,115,880,500),new Color(.14f,.12f,.09f,.82f));
            if(page==0)
            {
                Panel(new Rect(200,115,880,500),new Color(.99f,.96f,.89f,.98f));
                GUI.Label(new Rect(235,150,810,340),story,storyStyle);
                if(Btn(540,530,200,"Continue"))page=1;
            }
            else if(page==1 || page==3)
            {
                GUI.Label(new Rect(230,135,820,65),page==1?"LEARN TO TURN THE TREE":"PAUSED",titleStyle);
                GUI.Label(new Rect(245,210,790,145),"WASD — Move     Space — Jump\nQ / E — Rotate     ESC — Pause\nExplore the trunk, collect acorns, and reconnect the tree.",bodyStyle);
                if(Btn(355,365,135,"Slower"))rotator.halfTurnDuration=Mathf.Min(20,rotator.halfTurnDuration+1);
                GUI.Label(new Rect(490,365,300,44),$"Rotation: {rotator.halfTurnDuration:0.#} s / 180°",bodyStyle);
                if(Btn(790,365,135,"Faster"))rotator.halfTurnDuration=Mathf.Max(3,rotator.halfTurnDuration-1);
                if(Btn(540,425,200,page==1?"Start Game":"Resume")){page=2;SetPaused(false);}
                if(page==3 && Btn(540,480,200,"Restart"))Reload();
                if(Btn(540,535,200,"Main Menu")){Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene(mainMenu);}
            }
            else if(page==4)
            {
                GUI.Label(new Rect(230,200,820,65),"THE TREE IS RESTORED",titleStyle);
                GUI.Label(new Rect(230,280,820,80),"You brought it back to life.",bodyStyle);
                if(Btn(540,390,200,"Restart"))Reload();
                if(Btn(540,450,200,"Main Menu")){Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene(mainMenu);}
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
        rotator.SnapTo(0);rotator.disablePlayerInput=false;
        var s=sections[stage];
        SetCheckpoint(OutsidePos(s,-s.length/2+(s.Hollow?1.5f:3f)),0);
        health.Respawn();Physics.SyncTransforms();
    }
    void DebugComplete(Section s)
    {
        if(s.insideAcorns) foreach(Transform a in s.insideAcorns) a.gameObject.SetActive(false);
        if(s.outsideAcorns) foreach(Transform a in s.outsideAcorns) a.gameObject.SetActive(false);
        if(s==sections[sections.Length-1]) { trailIndex=trail.Count; trailStarted=true; RevealTrailTarget(); }
        if(s.safetyHatches)s.safetyHatches.SetActive(false);if(s.damagedShell)s.damagedShell.SetActive(false);if(s.healedShell)s.healedShell.SetActive(true);if(s.thorns)s.thorns.SetActive(false);if(s.obstacles)s.obstacles.SetActive(false);if(s.insideAcorns)s.insideAcorns.gameObject.SetActive(false);if(s.outsideAcorns)s.outsideAcorns.gameObject.SetActive(false);if(s.landingPlatform)s.landingPlatform.SetActive(false);if(s.entryMarker)s.entryMarker.SetActive(false);if(s.exitMarker)s.exitMarker.SetActive(false);if(s.alignmentMarker)s.alignmentMarker.SetActive(false);s.healed=true;
    }
    [ContextMenu("Preview selected trunk (Play Mode)")]
    void PreviewTrunk()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside){Debug.LogWarning("Start a fresh tutorial, press Start Game, then preview a trunk.");return;}
        DebugCompleteBefore(Mathf.Clamp(previewSection-1,0,sections.Length-1));
        Notice(InFinalSection && trail.Count>0 && !trailStarted ? PracticeInstruction : "Previewing trunk "+(stage+1));
    }
    [ContextMenu("Preview final acorn trail only (Play Mode)")]
    void PreviewTrailOnly()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside)
        { Debug.LogWarning("Start a fresh tutorial, press Start Game, then preview the final trail."); return; }
        if(trail.Count==0) { Debug.LogWarning("No final trail targets registered.",this); return; }
        DebugCompleteBefore(sections.Length-1);
        var s=sections[stage];
        foreach(Transform a in s.outsideAcorns) if(!trailSet.Contains(a)) a.gameObject.SetActive(false);
        // Spawn at the boundary between the two formations, not inside a hazard.
        SetCheckpoint(OutsidePos(s,finalTrailStartLocalZ),0);
        health.Respawn(); Physics.SyncTransforms();
        Notice("Practice complete! Move to the next mushroom set for the final challenge.");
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
