using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Only present in the generated thorn scene. Existing shared scripts remain unchanged.
public sealed class ThornReconstruction : MonoBehaviour
{
    public Transform[] trunks, checkpoints;
    public GameObject[] acorns, caps; // legacy builder references
    public Transform[] acornGroups = new Transform[4];
    public ThornMazeExit[] mazeExits = new ThornMazeExit[4];
    readonly HashSet<ThornTrunkPickup> remaining = new HashSet<ThornTrunkPickup>();
    bool configured, finished;
    string notice;
    float noticeUntil;
    public CharacterController player;
    public Behaviour rotator;
    public float gap = 12, trunkLength = 67.5f;
    public float cameraTravel = 0.9f, moveDuration = 1.6f, revealHold = 0.4f;
    public float acornHeight = -8.7f, checkpointHeight = -9.5f;
    public AudioClip collectSound, connectionSound;
    [Header("Scene optimization")]
    public bool unloadCompletedMazes = false;
    [Header("Final blooming cinematic")]
    public Transform[] bloomBranches = new Transform[4];
    public Transform finalCameraPose;
    public float bloomDuration = 0.65f, bloomInterval = 0.2f, finalHold = 2.5f;
    public float finalCameraPadding = 35f;
    public AudioClip bloomSound;
    [Header("Final tree alignment")]
    public Transform bloomTreeRoot; // Optional: defaults to the shared trunk parent.
    [Min(0f)] public float bloomAlignmentDuration = 1.5f;
    Quaternion originalBloomTreeRotation;
    Vector3[] bloomScales;
    bool finalCinematic;
    const string MazeName = "THORNS - editable layers";
    GameObject[] mazes;
    GUIStyle counterStyle;
    void Awake()
    {
        if (bloomTreeRoot == null && trunks != null && trunks.Length > 0 && trunks[0] != null)
            bloomTreeRoot = trunks[0].parent;
        if (bloomTreeRoot != null)
            originalBloomTreeRotation = bloomTreeRoot.localRotation;
        bloomScales = new Vector3[bloomBranches == null ? 0 : bloomBranches.Length];
        for (int i = 0; i < bloomScales.Length; i++)
        {
            if (bloomBranches[i] == null) continue;
            bloomScales[i] = bloomBranches[i].localScale;
            bloomBranches[i].gameObject.SetActive(false);
        }
        if (trunks == null) return;
        mazes = new GameObject[trunks.Length];
        for (int i = 0; i < trunks.Length; i++)
        {
            Transform maze = trunks[i] != null ? trunks[i].Find(MazeName) : null;
            if (maze == null) { Debug.LogWarning("Missing thorn maze on trunk " + i, this); continue; }
            mazes[i] = maze.gameObject;
            mazes[i].SetActive(i == 0);
        }
    }
    void Start()
    {
        if (trunks == null || trunks.Length == 0 || player == null)
        { Debug.LogError("Thorn setup: missing trunks or player.", this); return; }
        int n = trunks.Length;
        if (acornGroups == null || acornGroups.Length != n) acornGroups = new Transform[n];
        if (mazeExits == null || mazeExits.Length != n) mazeExits = new ThornMazeExit[n];
        if (caps == null || caps.Length != n * 2) caps = new GameObject[n * 2];
        for (int i = 0; i < n; i++)
        {
            if (trunks[i] == null) { Debug.LogError("Missing trunk " + (i + 1), this); return; }
            if (acornGroups[i] == null) acornGroups[i] = trunks[i].Find("Acorns");
            if (mazeExits[i] == null) mazeExits[i] = trunks[i].GetComponentInChildren<ThornMazeExit>(true);
            Transform startCap = trunks[i].Find("TreeEnd_Start");
            if (caps[i * 2] == null && startCap != null) caps[i * 2] = startCap.gameObject;
            if (caps[i * 2 + 1] == null && mazeExits[i] != null) caps[i * 2 + 1] = mazeExits[i].gameObject;
            if (acornGroups[i] == null || mazeExits[i] == null || caps[i * 2] == null || caps[i * 2 + 1] == null)
            { Debug.LogError("Thorn setup: missing group, exit or cap on trunk " + (i + 1), this); return; }
            foreach (Transform child in acornGroups[i])
            {
                var pickup = child.GetComponent<ThornTrunkPickup>();
                if (pickup == null) pickup = child.gameObject.AddComponent<ThornTrunkPickup>();
                pickup.manager = this;
                pickup.index = i;
                pickup.enabled = true;
                var collider = child.GetComponent<Collider>();
                if (collider == null) collider = child.gameObject.AddComponent<SphereCollider>();
                collider.enabled = true;
                collider.isTrigger = true;
            }
            var exit = mazeExits[i];
            exit.manager = this;
            exit.index = i;
            exit.enabled = true;
            // Keep the end cap solid; use its separate box for progression.
            foreach (var mesh in exit.GetComponents<MeshCollider>()) { mesh.enabled = true; mesh.isTrigger = false; }
            var box = exit.GetComponent<BoxCollider>();
            box.enabled = true; box.isTrigger = true;
            // The cap's local Y axis is longitudinal in this scene.
            var t = exit.transform;
            float sx = t.TransformVector(Vector3.right).magnitude;
            float sy = t.TransformVector(Vector3.up).magnitude;
            float sz = t.TransformVector(Vector3.forward).magnitude;
            box.size = new Vector3(24f / Mathf.Max(sx, .001f), 4f / Mathf.Max(sy, .001f), 24f / Mathf.Max(sz, .001f));
            box.center = t.InverseTransformVector(-trunks[i].forward * 1.5f);
            acornGroups[i].gameObject.SetActive(i == 0);
        }
        configured = true;
        LoadAcorns(0);
        Debug.Log("Thorn setup ready: Maze 1 has " + remaining.Count + " acorns.", this);
    }
    void LoadAcorns(int index)
    {
        remaining.Clear();
        foreach (var pickup in acornGroups[index].GetComponentsInChildren<ThornTrunkPickup>(true))
            if (pickup.gameObject.activeSelf) remaining.Add(pickup);
        notice = null;
    }
    void SetMazeActive(int index, bool active)
    {
        if (mazes != null && index >= 0 && index < mazes.Length && mazes[index] != null)
            mazes[index].SetActive(active);
    }
    int next;
    bool busy;
    void LateUpdate() { UpdateAnchors(); }
    void UpdateAnchors()
    {
        if (trunks == null) return;
        for (int i = 0; i < trunks.Length; i++)
        {
            if (checkpoints != null && i < checkpoints.Length && checkpoints[i] != null) checkpoints[i].position = trunks[i].position + new Vector3(0, checkpointHeight, -trunkLength / 2 + 4);
        }
    }
    public void Collect(ThornTrunkPickup pickup)
    {
        if (!configured || finished || busy || Time.timeScale <= 0 || pickup.index != next || !remaining.Remove(pickup)) return;
        if (collectSound != null) AudioSource.PlayClipAtPoint(collectSound, player.transform.position);
        pickup.gameObject.SetActive(false);
    }
    public void TryFinish(int index)
    {
        if (!configured || finished || busy || index != next || Time.timeScale <= 0) return;
        if (remaining.Count > 0) { notice = "Collect all acorns before leaving!"; noticeUntil = Time.time + 2; return; }
        busy = true;
        if (index == trunks.Length - 1) { StartCoroutine(BloomEnding()); return; }
        StartCoroutine(Connect(index));
    }
    IEnumerator Connect(int index)
    {
        var movement = player.GetComponent<ThirdPersonMovement>();
        bool moveEnabled = movement != null && movement.enabled, rotEnabled = rotator != null && rotator.enabled;
        if (movement != null) movement.enabled = false;
        if (rotator != null) rotator.enabled = false;
        Camera cam = Camera.main;
        Vector3 oldPosition = Vector3.zero; Quaternion oldRotation = Quaternion.identity;
        float oldFar = 0; var disabled = new List<Behaviour>();
        if (cam != null)
        {
            oldPosition = cam.transform.position; oldRotation = cam.transform.rotation; oldFar = cam.farClipPlane;
            foreach (var b in cam.GetComponents<Behaviour>())
            {
                if (b != null && b.enabled && (b.GetType().Name == "CinemachineBrain" || b.GetType().Name == "CameraOcclusionGuard")) { b.enabled = false; disabled.Add(b); }
            }
            float start = trunks[0].position.z - trunkLength / 2, end = trunks[trunks.Length - 1].position.z + trunkLength / 2;
            float height = (end - start + 20) / (2 * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f)) + 12;
            cam.farClipPlane = Mathf.Max(oldFar, height + 100);
            yield return MoveCamera(cam, new Vector3(0, height, (start + end) / 2), Quaternion.LookRotation(Vector3.down, Vector3.forward));
        }
        yield return new WaitForSeconds(revealHold);
        Transform moving = trunks[index + 1]; Vector3 from = moving.localPosition, to = trunks[index].localPosition + Vector3.forward * trunkLength;
        for (float t = 0; t < moveDuration; t += Time.deltaTime) { moving.localPosition = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, t / Mathf.Max(.01f, moveDuration))); UpdateAnchors(); Physics.SyncTransforms(); yield return null; }
        moving.localPosition = to; UpdateAnchors();
        // Keep the next maze inactive until its trunk has finished moving.
        SetMazeActive(index + 1, true);
        acornGroups[index + 1].gameObject.SetActive(true);
        if (unloadCompletedMazes) SetMazeActive(index, false);
        caps[index * 2 + 1].SetActive(false); caps[(index + 1) * 2].SetActive(false);
        Physics.SyncTransforms();
        if (connectionSound != null) AudioSource.PlayClipAtPoint(connectionSound, moving.position);
        var respawn = player.GetComponent<NearestRespawn>(); if (respawn != null) respawn.ActivateCheckpoint(checkpoints[index + 1]);
        else { var health = player.GetComponent<PlayerHealth>(); if (health != null) health.respawnPoint = checkpoints[index + 1]; }
        yield return new WaitForSeconds(revealHold);
        if (cam != null) { yield return MoveCamera(cam, oldPosition, oldRotation); cam.farClipPlane = oldFar; foreach (var b in disabled) if (b != null) b.enabled = true; }
        if (movement != null) movement.enabled = moveEnabled;
        if (rotator != null) rotator.enabled = rotEnabled;
        next = index + 1;
        LoadAcorns(next);
        busy = false;
    }
#if UNITY_EDITOR
    [ContextMenu("Preview Bloom Ending (Play Mode)")]
    void PreviewBloomEnding()
    {
        if (!Application.isPlaying || !configured || busy || finished)
        {
            Debug.LogWarning("Start the level in Play Mode before previewing the ending.", this);
            return;
        }
        if (Time.timeScale <= 0f)
        {
            Debug.LogWarning("Resume the game before previewing the ending.", this);
            return;
        }
        busy = true;
        var movement = player.GetComponent<ThirdPersonMovement>();
        if (movement != null) movement.enabled = false;
        if (rotator != null) rotator.enabled = false;
        for (int i = 0; i < trunks.Length; i++)
        {
            if (i > 0)
            {
                trunks[i].localPosition = trunks[i - 1].localPosition + Vector3.forward * trunkLength;
                caps[2 * i - 1].SetActive(false);
                caps[2 * i].SetActive(false);
            }
            SetMazeActive(i, false);
            acornGroups[i].gameObject.SetActive(false);
        }
        next = trunks.Length - 1;
        remaining.Clear();
        UpdateAnchors();
        Physics.SyncTransforms();
        StartCoroutine(BloomEnding());
    }
#endif
    IEnumerator BloomEnding()
    {
        finalCinematic = true;
        var movement = player.GetComponent<ThirdPersonMovement>();
        if (movement != null) movement.enabled = false;
        if (rotator != null) rotator.enabled = false;
        Camera cam = Camera.main;
        if (cam != null)
        {
            foreach (var b in cam.GetComponents<Behaviour>())
                if (b != null && b.enabled && (b.GetType().Name == "CinemachineBrain" || b.GetType().Name == "CameraOcclusionGuard")) b.enabled = false;
            Vector3 first = trunks[0].position;
            Vector3 last = trunks[trunks.Length - 1].position;
            Vector3 center = (first + last) * 0.5f;
            float length = Vector3.Distance(first, last) + trunkLength;
            float padding = Mathf.Max(0f, finalCameraPadding);
            // Extra space at the head for the newly grown crown.
            center += (last - first).normalized * (padding * 0.25f);
            float height = (length + padding * 2f) / (2f * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f));
            height *= Mathf.Max(1f, 1f / Mathf.Max(0.1f, cam.aspect));
            Vector3 position = finalCameraPose != null ? finalCameraPose.position : center + Vector3.up * height;
            Quaternion rotation = finalCameraPose != null ? finalCameraPose.rotation : Quaternion.LookRotation(Vector3.down, Vector3.forward);
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, Vector3.Distance(position, center) + length + padding);
            yield return MoveCamera(cam, position, rotation);
        }
        // The overhead view is in place. Return the entire connected tree
        // to its authored orientation before revealing the crown.
        if (bloomTreeRoot != null)
        {
            Quaternion from = bloomTreeRoot.localRotation;
            // The final shot is about the tree, not the frozen player.
            foreach (var renderer in player.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            for (float t = 0f; t < bloomAlignmentDuration; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / Mathf.Max(.01f, bloomAlignmentDuration));
                bloomTreeRoot.localRotation = Quaternion.Slerp(from, originalBloomTreeRotation, u);
                yield return null;
            }
            bloomTreeRoot.localRotation = originalBloomTreeRotation;
            Physics.SyncTransforms();
        }
        yield return new WaitForSeconds(revealHold);
        for (int i = 0; i < bloomScales.Length; i++)
        {
            Transform branch = bloomBranches[i];
            if (branch == null) continue;
            branch.localScale = Vector3.zero;
            branch.gameObject.SetActive(true);
            if (bloomSound != null) AudioSource.PlayClipAtPoint(bloomSound, branch.position);
            float duration = Mathf.Max(0.01f, bloomDuration);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float u = Mathf.Clamp01(elapsed / duration);
                branch.localScale = bloomScales[i] * Mathf.SmoothStep(0f, 1f, u);
                yield return null;
            }
            branch.localScale = bloomScales[i];
            if (i < bloomScales.Length - 1) yield return new WaitForSeconds(Mathf.Max(0f, bloomInterval));
        }
        yield return new WaitForSeconds(Mathf.Max(0f, finalHold));
        finished = true;
        busy = false;
        if (GameManager.Instance != null) GameManager.Instance.ReachGoal();
    }
    IEnumerator MoveCamera(Camera cam, Vector3 pos, Quaternion rot)
    {
        Vector3 from = cam.transform.position; Quaternion r = cam.transform.rotation;
        for (float t = 0; t < cameraTravel; t += Time.deltaTime) { float u = Mathf.SmoothStep(0, 1, t / Mathf.Max(.01f, cameraTravel)); cam.transform.SetPositionAndRotation(Vector3.Lerp(from, pos, u), Quaternion.Slerp(r, rot, u)); yield return null; }
        cam.transform.SetPositionAndRotation(pos, rot);
    }
    void OnGUI()
    {
        if (!configured || finished || finalCinematic) return;
        if (Event.current.type != EventType.Repaint) return;

        Matrix4x4 oldMatrix = GUI.matrix;
        Color oldColor = GUI.color;
        Color oldContentColor = GUI.contentColor;
        int oldDepth = GUI.depth;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.depth = -100;

            if (counterStyle == null)
                counterStyle = new GUIStyle(GUI.skin.label);
            counterStyle.fontSize = Mathf.Max(24, Mathf.RoundToInt(Screen.height * 0.052f));
            counterStyle.fontStyle = FontStyle.Bold;
            counterStyle.alignment = TextAnchor.MiddleRight;
            counterStyle.normal.textColor = Color.white;
            counterStyle.clipping = TextClipping.Clip;
            counterStyle.wordWrap = false;

            string message = $"Maze {next + 1}/{trunks.Length} — {remaining.Count} acorns left";
            float padding = 12f;
            float height = counterStyle.fontSize + 16f;
            float width = Mathf.Min(Screen.width - 2 * padding,
                counterStyle.CalcSize(new GUIContent(message)).x + 24f);
            Rect rect = new Rect(Screen.width - width - padding, padding, width, height);
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 16f, height), message, counterStyle);

            string hint = null;
            if (!busy && remaining.Count == 0) hint = "Reach the end of the trunk!";
            else if (!busy && notice != null && Time.time < noticeUntil) hint = notice;
            if (!string.IsNullOrEmpty(hint))
            {
                width = Mathf.Min(Screen.width - 2 * padding,
                    counterStyle.CalcSize(new GUIContent(hint)).x + 24f);
                rect = new Rect(Screen.width - width - padding, padding + height + 4f, width, height);
                GUI.color = new Color(0f, 0f, 0f, 0.75f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 16f, height), hint, counterStyle);
            }
        }
        finally
        {
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
            GUI.contentColor = oldContentColor;
            GUI.depth = oldDepth;
        }
    }
}
