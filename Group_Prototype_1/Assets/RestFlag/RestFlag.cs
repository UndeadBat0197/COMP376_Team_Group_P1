using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// A "Rest Here" checkpoint: a flag on a pole, a wooden sign and a
/// squirrel sitting on it with an acorn.
///
///  - Walk past it and it is saved: the flag goes up, the squirrel wakes
///    up and hops, a chime plays and "Checkpoint saved" shows. You are
///    healed to full health.
///  - When you die you come back to the last flag you reached, never an
///    earlier one, so progress up to that flag is never lost.
///
/// The flag, sign and squirrel are built from simple shapes the first
/// time the object is in a scene (edit mode or play mode) and saved as
/// normal child objects under "Visual", so they can be moved or tweaked.
/// RestFlagSystem (created automatically) does the saving and respawning.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class RestFlag : MonoBehaviour
{
    public enum ReachArea
    {
        /// <summary>A box around the flag.</summary>
        Box,
        /// <summary>Anywhere across the trunk at the flag's distance
        /// along it (for flags inside the rotating thorn trunks).</summary>
        TrunkSlice,
    }

    [Header("Checkpoint")]
    [Tooltip("Order along the level, from start to finish. Reaching a " +
             "flag never sends you back to a lower one.")]
    public int order;

    [Tooltip("Where the player comes back. Empty = the child " +
             "'Respawn Point', or the flag itself.")]
    public Transform respawnPoint;

    [Tooltip("Already saved when the level starts.")]
    public bool activeAtStart;

    [Tooltip("Heal the player to full health when this flag is reached.")]
    public bool healOnReach = true;

    [Header("Reach area")]
    public ReachArea reachArea = ReachArea.Box;

    [Tooltip("Box: size of the area that saves the checkpoint (local).")]
    public Vector3 areaSize = new Vector3(9f, 6f, 4f);
    public Vector3 areaCenter = new Vector3(0f, 2.5f, 0f);

    [Tooltip("TrunkSlice: saved anywhere in the trunk within this " +
             "distance of the flag, measured along the trunk.")]
    public float sliceHalfDepth = 1.5f;
    public float sliceRadius = 12f;

    public bool IsReached { get; private set; }
    public bool IsCurrent { get; private set; }

    public Transform RespawnPoint
    {
        get
        {
            if (respawnPoint != null)
                return respawnPoint;

            Transform child = transform.Find("Respawn Point");
            return child != null ? child : transform;
        }
    }

    // ---- parts of the visual (found by name, so a saved scene works) ----
    private Transform visual, flagPivot, squirrel, tail, head, armL, armR, glow;
    private Transform eyeL, eyeR;
    private Renderer[] cloth;
    private Vector3 squirrelBase, eyeScale;
    private Material flagOn, flagOff;
    private float flagHeight, flagVelocity, hopTime = -10f, phase;
    private readonly List<Sparkle> sparkles = new List<Sparkle>();

    private const float FlagLowered = 2.55f;   // half-mast
    private const float FlagRaised = 3.55f;

    struct Sparkle
    {
        public Transform t;
        public Vector3 velocity;
        public float born;
    }

    // =====================================================
    // Life cycle
    // =====================================================

    void Awake()
    {
        if (!Application.isPlaying)
            return;

        if (transform.Find("Visual") == null)
            RestFlagVisual.Build(this);

        CacheParts();
        phase = Random.value * 10f;
        RestFlagSystem.Register(this);
    }

    void OnDestroy()
    {
        if (Application.isPlaying)
            RestFlagSystem.Unregister(this);
    }

#if UNITY_EDITOR
    void OnEnable()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (transform.Find("Visual") == null)
            EditorApplication.delayCall += EditorBuild;
    }

    void EditorBuild()
    {
        if (this == null || Application.isPlaying || transform.Find("Visual") != null)
            return;

        RestFlagVisual.Build(this);

        if (gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(gameObject.scene);

        Debug.Log("[Rest Flag] Built the flag, sign and squirrel for '" + name +
                  "'. Save the scene to keep them.", this);
    }

    [MenuItem("Tools/Rest Flags/Rebuild All Flags In Open Scenes")]
    static void RebuildAll()
    {
        RestFlag[] flags = FindObjectsByType<RestFlag>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (RestFlag f in flags)
            f.RebuildVisual();
        Debug.Log("[Rest Flag] Rebuilt " + flags.Length + " flag(s). Save the scene to keep them.");
    }

    [ContextMenu("Rebuild Visual")]
    void RebuildVisual()
    {
        Transform old = transform.Find("Visual");
        if (old != null)
            DestroyImmediate(old.gameObject);

        RestFlagVisual.Build(this);

        if (gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    void CacheParts()
    {
        visual = transform.Find("Visual");
        if (visual == null)
            return;

        flagPivot = visual.Find("Flag Pivot");
        glow = visual.Find("Glow");
        squirrel = visual.Find("Squirrel");

        if (flagPivot != null)
        {
            Transform c = flagPivot.Find("Cloth");
            cloth = c != null ? c.GetComponentsInChildren<Renderer>(true) : null;
            flagHeight = flagPivot.localPosition.y;
        }

        if (squirrel != null)
        {
            squirrelBase = squirrel.localPosition;
            tail = squirrel.Find("Tail");
            head = squirrel.Find("Head");
            armL = squirrel.Find("Arm L");
            armR = squirrel.Find("Arm R");

            if (head != null)
            {
                eyeL = head.Find("Eye L");
                eyeR = head.Find("Eye R");
                if (eyeL != null)
                    eyeScale = eyeL.localScale;
            }
        }

        flagOn = RestFlagVisual.Mat("RestFlag_FlagOn", new Color(1f, 0.55f, 0.17f));
        flagOff = RestFlagVisual.Mat("RestFlag_FlagOff", new Color(0.55f, 0.52f, 0.48f));
    }

    // =====================================================
    // State (called by RestFlagSystem)
    // =====================================================

    public void SetState(bool reached, bool current)
    {
        IsReached = reached;
        IsCurrent = current;

        if (cloth != null)
            foreach (Renderer r in cloth)
                if (r != null)
                    r.sharedMaterial = current ? flagOn : flagOff;

        if (glow != null)
            glow.gameObject.SetActive(current);
    }

    public void Celebrate()
    {
        hopTime = Time.time;

        if (visual == null)
            return;

        Material[] colours =
        {
            RestFlagVisual.Mat("RestFlag_Glow", new Color(1f, 0.85f, 0.3f)),
            flagOn,
            RestFlagVisual.Mat("RestFlag_Moss", new Color(0.4f, 0.6f, 0.25f)),
        };

        for (int i = 0; i < 14; i++)
        {
            GameObject bit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bit.name = "Sparkle";
            bit.hideFlags = HideFlags.DontSave;
            Destroy(bit.GetComponent<Collider>());
            bit.GetComponent<Renderer>().sharedMaterial = colours[i % colours.Length];
            bit.transform.SetParent(visual, false);
            bit.transform.localPosition = new Vector3(-0.4f, 2.6f, 0f);
            bit.transform.localRotation = Random.rotation;
            bit.transform.localScale = Vector3.one * Random.Range(0.12f, 0.22f);

            float a = i / 14f * Mathf.PI * 2f;
            Vector3 v = new Vector3(Mathf.Cos(a) * 2.2f, Random.Range(3f, 5f), Mathf.Sin(a) * 2.2f);
            sparkles.Add(new Sparkle { t = bit.transform, velocity = v, born = Time.time });
        }
    }

    /// <summary>Is this world position inside the area that saves the flag?</summary>
    public bool Contains(Vector3 world)
    {
        if (reachArea == ReachArea.TrunkSlice)
        {
            Transform parent = transform.parent;
            Vector3 p = parent != null ? parent.InverseTransformPoint(world) : world;
            Vector3 f = transform.localPosition;

            return Mathf.Abs(p.z - f.z) <= sliceHalfDepth &&
                   new Vector2(p.x, p.y).magnitude <= sliceRadius;
        }

        Vector3 local = transform.InverseTransformPoint(world) - areaCenter;

        return Mathf.Abs(local.x) <= areaSize.x * 0.5f &&
               Mathf.Abs(local.y) <= areaSize.y * 0.5f &&
               Mathf.Abs(local.z) <= areaSize.z * 0.5f;
    }

    // =====================================================
    // Animation (play mode only)
    // =====================================================

    void Update()
    {
        if (!Application.isPlaying || visual == null)
            return;

        float t = Time.time + phase;
        float dt = Time.deltaTime;

        // Flag: up when this is the current checkpoint, and waving.
        if (flagPivot != null)
        {
            float target = IsCurrent ? FlagRaised : FlagLowered;
            flagHeight = Mathf.SmoothDamp(flagHeight, target, ref flagVelocity, 0.35f);

            Vector3 p = flagPivot.localPosition;
            p.y = flagHeight;
            flagPivot.localPosition = p;

            float wave = IsCurrent ? 16f : 5f;
            flagPivot.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 2.3f) * wave, 0f);
        }

        if (glow != null && glow.gameObject.activeSelf)
        {
            float s = 1f + Mathf.Sin(t * 3f) * 0.06f;
            glow.localScale = new Vector3(3.4f * s, 0.02f, 3.4f * s);
        }

        AnimateSquirrel(t);
        UpdateSparkles(dt);
    }

    void AnimateSquirrel(float t)
    {
        if (squirrel == null)
            return;

        // Two happy hops after being reached.
        float since = Time.time - hopTime;
        float hop = 0f;
        bool hopping = since >= 0f && since < 1f;

        if (hopping)
            hop = Mathf.Abs(Mathf.Sin(since / 1f * Mathf.PI * 2f)) * 0.45f * (1f - since);

        float breathe = Mathf.Sin(t * 2.4f) * 0.02f;
        squirrel.localPosition = squirrelBase + new Vector3(0f, hop, 0f);
        squirrel.localScale = new Vector3(1f - breathe * 0.5f, 1f + breathe, 1f - breathe * 0.5f);

        if (tail != null)
        {
            float sway = IsReached ? 10f : 4f;
            tail.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.8f) * sway, 0f, Mathf.Sin(t * 1.1f) * sway * 0.5f);
        }

        // Asleep (eyes shut, head tilted) until the player arrives.
        if (head != null)
        {
            float tilt = IsReached ? Mathf.Sin(t * 0.9f) * 6f : 14f;
            head.localRotation = Quaternion.Euler(IsReached ? 0f : 8f, Mathf.Sin(t * 0.7f) * (IsReached ? 12f : 0f), tilt);
        }

        bool blink = IsReached && Mathf.Repeat(t, 3.7f) < 0.12f;
        Vector3 eye = (!IsReached || blink)
            ? new Vector3(eyeScale.x, eyeScale.y * 0.15f, eyeScale.z)
            : eyeScale;

        if (eyeL != null) eyeL.localScale = eye;
        if (eyeR != null) eyeR.localScale = eye;

        // Arms up while hopping, holding the acorn otherwise.
        float raise = hopping ? Mathf.Lerp(-120f, 0f, since) : 0f;
        if (armL != null) armL.localRotation = Quaternion.Euler(raise, 0f, 20f);
        if (armR != null) armR.localRotation = Quaternion.Euler(raise, 0f, -20f);
    }

    void UpdateSparkles(float dt)
    {
        for (int i = sparkles.Count - 1; i >= 0; i--)
        {
            Sparkle s = sparkles[i];

            if (s.t == null)
            {
                sparkles.RemoveAt(i);
                continue;
            }

            float age = Time.time - s.born;

            if (age > 1.2f)
            {
                Destroy(s.t.gameObject);
                sparkles.RemoveAt(i);
                continue;
            }

            s.velocity += Vector3.down * 7f * dt;
            s.t.localPosition += s.velocity * dt;
            s.t.localRotation *= Quaternion.Euler(360f * dt, 200f * dt, 0f);
            s.t.localScale = Vector3.one * Mathf.Lerp(0.2f, 0f, age / 1.2f);
            sparkles[i] = s;
        }
    }

    // =====================================================
    // Editor helpers
    // =====================================================

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.75f, 0.2f, 0.35f);

        if (reachArea == ReachArea.Box)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(areaCenter, areaSize);
            Gizmos.matrix = Matrix4x4.identity;
        }

        Transform p = RespawnPoint;
        if (p != null)
        {
            Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireSphere(p.position, 0.5f);
            Gizmos.DrawLine(p.position, p.position + p.forward * 1.5f);
        }
    }
}

/// <summary>Builds the flag, sign and squirrel out of simple shapes.</summary>
public static class RestFlagVisual
{
    static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

    public static Material Mat(string name, Color fallback)
    {
        Material m;
        if (cache.TryGetValue(name, out m) && m != null)
            return m;

        m = Resources.Load<Material>("RestFlag/" + name);
        if (m == null)
            m = Resources.Load<Material>("TreeLevel/" + name);

        if (m == null)
        {
            Shader shader = Shader.Find("Toon/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(shader) { name = name, color = fallback };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", fallback);
        }

        cache[name] = m;
        return m;
    }

    public static void Build(RestFlag flag)
    {
        Transform root = flag.transform;

        Transform visual = new GameObject("Visual").transform;
        visual.SetParent(root, false);

        Material wood = Mat("Tree_Bark", new Color(0.5f, 0.29f, 0.16f));
        Material plank = Mat("Tree_Wood", new Color(0.76f, 0.48f, 0.25f));
        Material moss = Mat("RestFlag_Moss", new Color(0.4f, 0.6f, 0.25f));
        Material fur = Mat("RestFlag_Fur", new Color(0.8f, 0.45f, 0.2f));
        Material furLight = Mat("RestFlag_FurLight", new Color(0.93f, 0.62f, 0.32f));
        Material cream = Mat("RestFlag_Cream", new Color(0.98f, 0.9f, 0.76f));
        Material dark = Mat("RestFlag_Dark", new Color(0.12f, 0.08f, 0.08f));
        Material white = Mat("RestFlag_White", Color.white);
        Material sign = Mat("RestFlag_Sign", Color.white);
        Material flagOff = Mat("RestFlag_FlagOff", new Color(0.55f, 0.52f, 0.48f));
        Material glow = Mat("RestFlag_Glow", new Color(1f, 0.85f, 0.3f));
        Material nut = Mat("Tree_AcornNut", new Color(0.9f, 0.62f, 0.26f));
        Material cap = Mat("Tree_AcornCap", new Color(0.45f, 0.28f, 0.14f));

        // ---- ground: a mossy mound and a glow ring (shown when saved) ----
        Part("Mound", PrimitiveType.Cylinder, visual, new Vector3(0f, 0.06f, 0.1f),
             new Vector3(3.0f, 0.12f, 2.4f), Vector3.zero, moss);

        Transform g = Part("Glow", PrimitiveType.Cylinder, visual, new Vector3(0f, 0.02f, 0.1f),
                           new Vector3(3.4f, 0.02f, 3.4f), Vector3.zero, glow);
        g.gameObject.SetActive(false);

        // ---- pole and flag (flag faces -Z, towards the arriving player) ----
        Part("Pole", PrimitiveType.Cylinder, visual, new Vector3(0.95f, 2.15f, 0.3f),
             new Vector3(0.16f, 2.15f, 0.16f), Vector3.zero, wood);

        Transform knob = Part("Pole Acorn", PrimitiveType.Sphere, visual, new Vector3(0.95f, 4.38f, 0.3f),
                              new Vector3(0.3f, 0.36f, 0.3f), Vector3.zero, nut);
        Part("Cap", PrimitiveType.Sphere, knob, new Vector3(0f, 0.38f, 0f),
             new Vector3(1.25f, 0.55f, 1.25f), Vector3.zero, cap);

        Transform pivot = new GameObject("Flag Pivot").transform;
        pivot.SetParent(visual, false);
        pivot.localPosition = new Vector3(0.95f, 2.55f, 0.3f);

        // Flies to the right, away from the sign and the squirrel.
        Transform cloth = Part("Cloth", PrimitiveType.Cube, pivot, new Vector3(0.85f, 0f, 0f),
                               new Vector3(1.6f, 1.0f, 0.04f), Vector3.zero, flagOff);

        // A cube shows its texture upside down on the back, so each side of
        // the flag gets its own picture, the right way up from both sides.
        Part("Face Front", PrimitiveType.Quad, cloth, new Vector3(0f, 0f, -0.75f),
             Vector3.one, Vector3.zero, flagOff);
        Part("Face Back", PrimitiveType.Quad, cloth, new Vector3(0f, 0f, 0.75f),
             Vector3.one, new Vector3(0f, 180f, 0f), flagOff);

        // ---- sign: two posts, a board, and the "REST HERE" face ----
        // Posts stand behind the board (so they never poke through the
        // lettering), centred under it and running up to its top edge.
        Part("Post L", PrimitiveType.Cube, visual, new Vector3(-1.2f, 0.8f, 0.13f),
             new Vector3(0.14f, 1.6f, 0.14f), Vector3.zero, wood);
        Part("Post R", PrimitiveType.Cube, visual, new Vector3(0.4f, 0.8f, 0.13f),
             new Vector3(0.14f, 1.6f, 0.14f), Vector3.zero, wood);
        Part("Board", PrimitiveType.Cube, visual, new Vector3(-0.4f, 1.2f, 0f),
             new Vector3(2.15f, 0.82f, 0.12f), Vector3.zero, plank);
        Part("Sign Face", PrimitiveType.Quad, visual, new Vector3(-0.4f, 1.2f, -0.065f),
             new Vector3(2.1f, 0.79f, 1f), Vector3.zero, sign);

        // ---- squirrel, sitting on top of the sign holding an acorn ----
        Transform sq = new GameObject("Squirrel").transform;
        sq.SetParent(visual, false);
        sq.localPosition = new Vector3(-0.55f, 1.61f, 0.02f);

        Part("Body", PrimitiveType.Sphere, sq, new Vector3(0f, 0.3f, 0f),
             new Vector3(0.55f, 0.62f, 0.5f), Vector3.zero, fur);
        Part("Belly", PrimitiveType.Sphere, sq, new Vector3(0f, 0.28f, -0.17f),
             new Vector3(0.38f, 0.46f, 0.22f), Vector3.zero, cream);

        Part("Foot L", PrimitiveType.Sphere, sq, new Vector3(-0.15f, 0.04f, -0.17f),
             new Vector3(0.17f, 0.09f, 0.26f), Vector3.zero, fur);
        Part("Foot R", PrimitiveType.Sphere, sq, new Vector3(0.15f, 0.04f, -0.17f),
             new Vector3(0.17f, 0.09f, 0.26f), Vector3.zero, fur);

        // Head (with its own pivot so it can tilt).
        Transform head = new GameObject("Head").transform;
        head.SetParent(sq, false);
        head.localPosition = new Vector3(0f, 0.68f, -0.02f);

        Part("Skull", PrimitiveType.Sphere, head, new Vector3(0f, 0.1f, 0f),
             new Vector3(0.46f, 0.42f, 0.42f), Vector3.zero, fur);
        Part("Muzzle", PrimitiveType.Sphere, head, new Vector3(0f, 0.03f, -0.19f),
             new Vector3(0.26f, 0.19f, 0.2f), Vector3.zero, cream);
        Part("Nose", PrimitiveType.Sphere, head, new Vector3(0f, 0.08f, -0.29f),
             new Vector3(0.08f, 0.06f, 0.06f), Vector3.zero, dark);

        Transform eyeL = Part("Eye L", PrimitiveType.Sphere, head, new Vector3(-0.11f, 0.15f, -0.17f),
                              new Vector3(0.1f, 0.12f, 0.08f), Vector3.zero, dark);
        Transform eyeR = Part("Eye R", PrimitiveType.Sphere, head, new Vector3(0.11f, 0.15f, -0.17f),
                              new Vector3(0.1f, 0.12f, 0.08f), Vector3.zero, dark);
        Part("Shine", PrimitiveType.Sphere, eyeL, new Vector3(-0.2f, 0.25f, -0.4f),
             new Vector3(0.35f, 0.3f, 0.35f), Vector3.zero, white);
        Part("Shine", PrimitiveType.Sphere, eyeR, new Vector3(-0.2f, 0.25f, -0.4f),
             new Vector3(0.35f, 0.3f, 0.35f), Vector3.zero, white);

        Part("Cheek L", PrimitiveType.Sphere, head, new Vector3(-0.17f, 0.02f, -0.12f),
             new Vector3(0.12f, 0.1f, 0.1f), Vector3.zero, furLight);
        Part("Cheek R", PrimitiveType.Sphere, head, new Vector3(0.17f, 0.02f, -0.12f),
             new Vector3(0.12f, 0.1f, 0.1f), Vector3.zero, furLight);

        Transform earL = Part("Ear L", PrimitiveType.Sphere, head, new Vector3(-0.15f, 0.36f, 0.02f),
                              new Vector3(0.12f, 0.24f, 0.08f), new Vector3(0f, 0f, 18f), fur);
        Transform earR = Part("Ear R", PrimitiveType.Sphere, head, new Vector3(0.15f, 0.36f, 0.02f),
                              new Vector3(0.12f, 0.24f, 0.08f), new Vector3(0f, 0f, -18f), fur);
        Part("Inner", PrimitiveType.Sphere, earL, new Vector3(0f, -0.05f, -0.35f),
             new Vector3(0.55f, 0.65f, 0.4f), Vector3.zero, cream);
        Part("Inner", PrimitiveType.Sphere, earR, new Vector3(0f, -0.05f, -0.35f),
             new Vector3(0.55f, 0.65f, 0.4f), Vector3.zero, cream);
        Part("Tuft", PrimitiveType.Sphere, earL, new Vector3(0f, 0.55f, 0f),
             new Vector3(0.6f, 0.45f, 0.8f), Vector3.zero, furLight);
        Part("Tuft", PrimitiveType.Sphere, earR, new Vector3(0f, 0.55f, 0f),
             new Vector3(0.6f, 0.45f, 0.8f), Vector3.zero, furLight);

        // Arms holding an acorn in front of the belly.
        Transform armL = new GameObject("Arm L").transform;
        armL.SetParent(sq, false);
        armL.localPosition = new Vector3(-0.15f, 0.45f, -0.2f);
        Part("Paw", PrimitiveType.Sphere, armL, new Vector3(0.02f, -0.07f, -0.06f),
             new Vector3(0.12f, 0.2f, 0.12f), Vector3.zero, fur);

        Transform armR = new GameObject("Arm R").transform;
        armR.SetParent(sq, false);
        armR.localPosition = new Vector3(0.15f, 0.45f, -0.2f);
        Part("Paw", PrimitiveType.Sphere, armR, new Vector3(-0.02f, -0.07f, -0.06f),
             new Vector3(0.12f, 0.2f, 0.12f), Vector3.zero, fur);

        Transform acorn = Part("Acorn", PrimitiveType.Sphere, sq, new Vector3(0f, 0.36f, -0.34f),
                               new Vector3(0.15f, 0.19f, 0.15f), Vector3.zero, nut);
        Part("Cap", PrimitiveType.Sphere, acorn, new Vector3(0f, 0.42f, 0f),
             new Vector3(1.25f, 0.55f, 1.25f), Vector3.zero, cap);

        // A big fluffy tail curling up behind.
        Transform tail = new GameObject("Tail").transform;
        tail.SetParent(sq, false);
        tail.localPosition = new Vector3(0f, 0.12f, 0.22f);

        Vector3[] tailPoints =
        {
            new Vector3(0f, 0.08f, 0.1f),
            new Vector3(0f, 0.34f, 0.26f),
            new Vector3(0f, 0.66f, 0.3f),
            new Vector3(0f, 0.94f, 0.2f),
            new Vector3(0f, 1.1f, 0.02f),
        };
        float[] tailSizes = { 0.32f, 0.42f, 0.46f, 0.4f, 0.3f };

        for (int i = 0; i < tailPoints.Length; i++)
        {
            Part("Fluff " + (i + 1), PrimitiveType.Sphere, tail, tailPoints[i],
                 Vector3.one * tailSizes[i], Vector3.zero, i == tailPoints.Length - 1 ? cream : furLight);
        }

        // ---- default respawn point: on the path in front of the flag ----
        if (flag.respawnPoint == null && root.Find("Respawn Point") == null)
        {
            Transform spawn = new GameObject("Respawn Point").transform;
            spawn.SetParent(root, false);
            spawn.localPosition = new Vector3(0f, 1.8f, -2f);
        }
    }

    static Transform Part(
        string name, PrimitiveType type, Transform parent,
        Vector3 position, Vector3 scale, Vector3 euler, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;

        Collider c = go.GetComponent<Collider>();
        if (c != null)
        {
            if (Application.isPlaying) Object.Destroy(c);
            else Object.DestroyImmediate(c);
        }

        Transform t = go.transform;
        t.SetParent(parent, false);
        t.localPosition = position;
        t.localRotation = Quaternion.Euler(euler);
        t.localScale = scale;

        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        return t;
    }
}
