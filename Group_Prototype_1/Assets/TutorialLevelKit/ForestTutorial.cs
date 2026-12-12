using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Scene-local tutorial controller. Does not change GameManager, TreeRotator or other levels.
[DefaultExecutionOrder(50)]
public sealed class ForestTutorial : MonoBehaviour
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
        public float entryZ = -15, exitZ = 15, alignZ = 11.8f;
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
    public float outerRadius = 11.25f, innerRadius = 10.875f;
    [Header("Timing")]
    public float suctionDuration = 1.1f, alignmentDuration = 1.5f, cameraTravel = .9f, joinDuration = 1.3f, joinHold = .35f, finalHold = 2.5f;
    public float entryTolerance = 20f, pickupRadius = 2.0f;
    public AudioClip joinSound, pickupSound;
    public string mainMenu = "Main_Menu";
    public bool showBackstory = true;
    public bool requireAcorns = true;

    int stage, page; // page 0 story, 1 instructions, 2 gameplay, 3 pause, 4 win
    bool inside, aligned, busy, ready;
    string note = "";
    float noteUntil;
    float footOffset, checkpointAngle;
    [Range(1,5)] public int previewSection=2;
    Vector3[] crownScales;
    GUIStyle titleStyle, bodyStyle, hudStyle, buttonStyle, storyStyle;
    readonly string story = "The humans came for timber, unaware of what lived within the forest. As they cut the trees apart, the severed trunks began to turn, and thorns grew from within. The humans fled, leaving the forest in pieces.\n\nThe trees buried the last of their magic in their acorns.\n\nRecover them, reconnect the broken trunks, and bring the forest back to life.";

    void Awake()
    {
        Time.timeScale = 1f; AudioListener.pause = false;
        if (sections == null || sections.Length != 5 || rotator == null || movement == null || player == null || health == null || view == null || respawnPoint == null)
        { Debug.LogError("Forest Tutorial: missing scene references.",this); enabled = false; return; }
        footOffset = player.enabled && player.bounds.size.y > .01f ? player.transform.position.y - player.bounds.min.y : (player.height * .5f - player.center.y)*Mathf.Abs(player.transform.lossyScale.y);
        crownScales = new Vector3[crown == null ? 0 : crown.Length];
        for (int i=0;i<crownScales.Length;i++) if(crown[i]) { crownScales[i]=crown[i].localScale; crown[i].gameObject.SetActive(false); }
        foreach (var s in sections)
        {
            s.healed = false;
            if(s.healedShell) s.healedShell.SetActive(false);
            if(s.damagedShell) s.damagedShell.SetActive(true);
            if(s.thorns) s.thorns.SetActive(false);
            if(s.safetyHatches) s.safetyHatches.SetActive(false);
            if(s.landingPlatform) s.landingPlatform.SetActive(false);
            if(s.insideAcorns) s.insideAcorns.gameObject.SetActive(false);
        }
        ready = true;
    }
    void Start()
    {
        if(!ready) return;
        // NearestRespawn is disabled on this scene's player; this controller owns checkpoints.
        SetCheckpoint(OutsidePos(sections[0], -sections[0].length/2+4),0);
        health.onDied.AddListener(AfterDeath);
        page = showBackstory ? 0 : 1;
        PlayerPrefs.DeleteKey("SkipStartMenu"); // Menu's global skip flag must not suppress this tutorial.
        SetPaused(true);
    }
    void OnDestroy()
    {
        if(health) health.onDied.RemoveListener(AfterDeath);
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
        foreach(Transform a in group) if(a.gameObject.activeSelf) n++;
        return n;
    }
    int Remaining(Section s) => Count(s.outsideAcorns)+Count(s.insideAcorns);
    bool Cleared(Section s) => (!s.Hollow || s.healed) && (!requireAcorns || Remaining(s)==0);
    void Collect(Transform group)
    {
        if(!group || !group.gameObject.activeInHierarchy) return;
        Vector3 center=player.bounds.center;
        foreach(Transform a in group)
        {
            if(!a.gameObject.activeSelf) continue;
            if(Vector3.Distance(center,a.position)>pickupRadius) continue;
            a.gameObject.SetActive(false);
            if(pickupSound) AudioSource.PlayClipAtPoint(pickupSound,a.position);
        }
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
        if(s.Hollow && !s.healed)
        {
            if(!inside)
            {
                // Entrance can only pull from outside and when the opening faces upwards.
                if(NearZ(s,s.entryZ,4.5f) && NearAxisX(s,4.3f) && Top(s))
                {
                    if(Mathf.Abs(Mathf.DeltaAngle(rotator.CurrentAngle,0))<=entryTolerance)
                        StartCoroutine(Enter(s));
                    else Notice("Turn the entrance towards the sky (Q / E).");
                }
            }
            else
            {
                // A safe, empty chamber beyond the final thorn row aligns the whole tree.
                if(!aligned && player.transform.position.z>=s.root.position.z+s.alignZ)
                { StartCoroutine(AlignExit()); return; }
                if(aligned && NearZ(s,s.exitZ,2.8f) && NearAxisX(s,4f))
                {
                    if(!requireAcorns || Remaining(s)==0) StartCoroutine(Exit(s));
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
        { if(Cleared(s)) StartCoroutine(Finale()); else Notice("Collect the last acorn first."); }
    }
    void Freeze()
    {
        busy=true; rotator.SnapTo(rotator.CurrentAngle); rotator.disablePlayerInput=true;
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
    IEnumerator Enter(Section s)
    {
        Freeze();
        // Move above the aperture before lowering, so no clipping through the rim.
        yield return Align(.35f);
        if(s.entryMarker) s.entryMarker.SetActive(false);
        if(s.landingPlatform) s.landingPlatform.SetActive(true);
        if(s.thorns) s.thorns.SetActive(true);
        if(s.insideAcorns) s.insideAcorns.gameObject.SetActive(true);
        yield return MoveFox(OutsidePos(s,s.entryZ)+Vector3.up*.6f,.25f);
        yield return MoveFox(InsidePos(s,s.entryZ,true),suctionDuration);
        inside=true; aligned=false;
        if(s.safetyHatches) s.safetyHatches.SetActive(true);
        SetCheckpoint(InsidePos(s,s.entryZ,true),0);
        Notice("Rotate the tree to find a clear path."); Release();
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
        if(s.safetyHatches) s.safetyHatches.SetActive(false);
        // At this point Q/E is locked and the hole faces the sky.
        yield return MoveFox(InsidePos(s,s.exitZ),.25f);
        yield return MoveFox(OutsidePos(s,s.exitZ)+Vector3.up*.4f,suctionDuration);
        // Player is entirely above the outer shell before the replacement collider appears.
        if(s.damagedShell) s.damagedShell.SetActive(false);
        if(s.healedShell) s.healedShell.SetActive(true);
        if(s.thorns) s.thorns.SetActive(false);
        if(s.landingPlatform) s.landingPlatform.SetActive(false);
        if(s.exitMarker) s.exitMarker.SetActive(false);
        if(s.alignmentMarker) s.alignmentMarker.SetActive(false);
        s.healed=true; inside=false; aligned=false;
        SetCheckpoint(OutsidePos(s,s.exitZ),0);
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
        SetCheckpoint(OutsidePos(next,-next.length/2+4),rotator.CurrentAngle);
        yield return CameraTo(savedCamPos,savedCamRot,cameraTravel,savedOrtho);
        view.farClipPlane=savedFar;
        for(int i=0;i<cameraDrivers.Length;i++)if(cameraDrivers[i])cameraDrivers[i].enabled=driverStates[i];
        Release(); Notice("Trunks connected! Explore the next section.");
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
        if(inside) return aligned?"Walk beneath the exit hole.":"WASD — Move    Q / E — Rotate to avoid thorns";
        if(s.Hollow&&!s.healed)return "Bring the first hole to the top. Approach to enter.";
        if(stage==0)return Remaining(s)>0?"WASD — Explore and collect the acorn":"Space — Jump    Q / E — Rotate platforms into reach";
        if(stage==4)return "Collect the acorn and reach the end.";
        return "Collect acorns and cross to the next trunk.";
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
                var s=sections[stage];string line=$"Trunk {stage+1}/5 — {Remaining(s)} acorns left";
                float w=hudStyle.CalcSize(new GUIContent(line)).x+30;
                Panel(new Rect(1265-w,15,w,44),new Color(0,0,0,.74f));GUI.Label(new Rect(1255-w,15,w,44),line,hudStyle);
                Panel(new Rect(160,650,960,50),new Color(0,0,0,.66f));GUI.Label(new Rect(170,650,940,50),Hint(s),bodyStyle);return;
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
                GUI.Label(new Rect(245,210,790,145),"WASD — Move     Space — Jump\nQ / E — Rotate     ESC — Pause\nExplore inside and outside. Collect acorns and reconnect the trunks.",bodyStyle);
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
            if(gapPlatforms[n-1])gapPlatforms[n-1].SetActive(false);
            if(sections[n-1].endCap)sections[n-1].endCap.SetActive(false);if(sections[n].startCap)sections[n].startCap.SetActive(false);
            DebugComplete(sections[n-1]);
        }
        stage=target;inside=false;aligned=false;
        rotator.SnapTo(0);rotator.disablePlayerInput=false;
        var s=sections[stage];SetCheckpoint(OutsidePos(s,-s.length/2+4),0);
        health.Respawn();Physics.SyncTransforms();
    }
    void DebugComplete(Section s)
    {
        if(s.safetyHatches)s.safetyHatches.SetActive(false);if(s.damagedShell)s.damagedShell.SetActive(false);if(s.healedShell)s.healedShell.SetActive(true);if(s.thorns)s.thorns.SetActive(false);if(s.obstacles)s.obstacles.SetActive(false);if(s.insideAcorns)s.insideAcorns.gameObject.SetActive(false);if(s.outsideAcorns)s.outsideAcorns.gameObject.SetActive(false);if(s.landingPlatform)s.landingPlatform.SetActive(false);if(s.entryMarker)s.entryMarker.SetActive(false);if(s.exitMarker)s.exitMarker.SetActive(false);if(s.alignmentMarker)s.alignmentMarker.SetActive(false);s.healed=true;
    }
    [ContextMenu("Preview selected trunk (Play Mode)")]
    void PreviewTrunk()
    {
        if(!Application.isPlaying||!ready||page!=2||busy||stage!=0||inside){Debug.LogWarning("Start a fresh tutorial, press Start Game, then preview a trunk.");return;}
        DebugCompleteBefore(Mathf.Clamp(previewSection-1,0,4));
        Notice("Previewing trunk "+(stage+1));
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
