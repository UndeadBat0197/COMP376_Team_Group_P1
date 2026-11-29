using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Add only to Level-platformer. The GameManager calls PlayEnding after a valid finish.
public sealed class PlatformerBloomEnding : MonoBehaviour
{
    [Header("Scene references")]
    public Transform tree;
    public Transform[] bloomBranches = new Transform[4];
    public Transform finalCameraPose;
    public Behaviour rotator;
    public ThirdPersonMovement playerMovement;
    public Camera cinematicCamera;
    [Header("Animation")]
    [Min(0f)] public float cameraTravel = 1.2f;
    [Min(0f)] public float revealHold = 0.4f;
    [Min(0f)] public float bloomDuration = 0.65f;
    [Min(0f)] public float bloomInterval = 0.2f;
    [Min(0f)] public float finalHold = 2.5f;
    [Min(1f)] public float framingPadding = 1.2f;
    public AudioClip bloomSound;
    [Header("Tree reconstruction")]
    public Transform[] trunkPieces; // Optional: auto-detect five direct woodenPipe children.
    public GameObject[] hideForEnding; // Optional additional objects.
    [Min(0f)] public float disappearanceHold = 0.5f;
    [Min(0f)] public float joinDuration = 0.9f;
    [Min(0f)] public float joinInterval = 0.15f;
    [Min(0f)] public float reframeDuration = 1f;
    public AudioClip joinSound;

    Transform FindNamed(string name)
    {
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }

    List<Transform> FindPieces()
    {
        var pieces = new List<Transform>();
        if (trunkPieces != null)
            foreach (var t in trunkPieces) if (t != null && !pieces.Contains(t)) pieces.Add(t);
        if (pieces.Count == 0)
        {
            var parent = FindNamed("modularpipes");
            if (parent != null)
                foreach (Transform t in parent)
                    if (t.gameObject.activeInHierarchy && t.name.StartsWith("woodenPipe", System.StringComparison.OrdinalIgnoreCase)) pieces.Add(t);
        }
        pieces.Sort((a, b) => a.position.z.CompareTo(b.position.z));
        return pieces;
    }

    static bool TryBounds(Transform t, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return found;
    }

    IEnumerator MoveCamera(Camera cam, Vector3 pos, Quaternion rotation, float duration, float orthoSize)
    {
        if (cam == null) yield break;
        Vector3 start = cam.transform.position;
        Quaternion startRot = cam.transform.rotation;
        float startSize = cam.orthographicSize;
        for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / Mathf.Max(.01f, duration));
            cam.transform.SetPositionAndRotation(Vector3.Lerp(start, pos, u), Quaternion.Slerp(startRot, rotation, u));
            if (cam.orthographic) cam.orthographicSize = Mathf.Lerp(startSize, orthoSize, u);
            yield return null;
        }
        cam.transform.SetPositionAndRotation(pos, rotation);
        if (cam.orthographic) cam.orthographicSize = orthoSize;
    }

    IEnumerator FramePieces(Camera cam, List<Transform> pieces, float duration)
    {
        if (cam == null) yield break;
        if (finalCameraPose != null)
        {
            if (tree != null) cam.farClipPlane = Mathf.Max(cam.farClipPlane, Vector3.Distance(finalCameraPose.position, tree.position) + 1000f);
            yield return MoveCamera(cam, finalCameraPose.position, finalCameraPose.rotation, duration, cam.orthographicSize);
            yield break;
        }
        Bounds bounds = default;
        bool found = false;
        foreach (var piece in pieces)
            if (TryBounds(piece, out var b)) { if (!found) { bounds = b; found = true; } else bounds.Encapsulate(b); }
        // Include full-size crown while computing framing, without rendering it for a frame.
        foreach (var branch in bloomBranches ?? new Transform[0])
        {
            if (branch == null) continue;
            bool active = branch.gameObject.activeSelf;
            branch.gameObject.SetActive(true);
            if (TryBounds(branch, out var b)) { if (!found) { bounds = b; found = true; } else bounds.Encapsulate(b); }
            branch.gameObject.SetActive(active);
        }
        if (!found) yield break;
        float padding = Mathf.Max(1f, framingPadding);
        float aspect = Mathf.Max(.01f, cam.aspect);
        float halfHeight = Mathf.Max(bounds.extents.z, bounds.extents.x / aspect) * padding;
        float distance = bounds.extents.y + halfHeight / Mathf.Max(.01f, Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f)) + 2f;
        cam.farClipPlane = Mathf.Max(cam.farClipPlane, distance + bounds.extents.y + 20f);
        yield return MoveCamera(cam, bounds.center + Vector3.up * distance, Quaternion.LookRotation(Vector3.down, Vector3.forward), duration, Mathf.Max(1f, halfHeight));
    }

    IEnumerator Reconnect(List<Transform> pieces)
    {
        if (pieces.Count < 2) { Debug.LogWarning("Bloom ending: assign trunk pieces or check modularpipes.", this); yield break; }
        // Validate geometry before moving anything.
        foreach (var piece in pieces)
            if (!TryBounds(piece, out _)) { Debug.LogWarning("Missing trunk renderer: " + piece.name, this); yield break; }
        // Preserve the head piece and crown. Join the other pieces from head to base.
        var minOffsets = new float[pieces.Count];
        var maxOffsets = new float[pieces.Count];
        for (int i = 0; i < pieces.Count; i++) { TryBounds(pieces[i], out var bb); minOffsets[i] = bb.min.z - pieces[i].position.z; maxOffsets[i] = bb.max.z - pieces[i].position.z; }
        var caps = FindNamed("TREE END CAPS - keep travel ends open");
        Transform baseCap = null, headCap = null;
        if (caps != null)
        {
            foreach (Transform cap in caps)
            {
                if (!cap.gameObject.activeSelf) continue;
                if (baseCap == null || cap.position.z < baseCap.position.z) baseCap = cap;
                if (headCap == null || cap.position.z > headCap.position.z) headCap = cap;
            }
            foreach (Transform cap in caps)
                if (cap != baseCap && cap != headCap) cap.gameObject.SetActive(false);
            // Attach the original outer cap so it follows the base piece.
            if (baseCap != null) baseCap.SetParent(pieces[0], true);
            if (headCap != null && headCap != baseCap) headCap.SetParent(pieces[pieces.Count - 1], true);
        }
        Vector3 headCenter = pieces[pieces.Count - 1].position;
        for (int i = pieces.Count - 2; i >= 0; i--)
        {
            Transform piece = pieces[i];
            Vector3 from = piece.position;
            Vector3 to = new Vector3(headCenter.x, headCenter.y, pieces[i + 1].position.z + minOffsets[i + 1] - maxOffsets[i]);
            for (float t = 0; t < joinDuration; t += Time.unscaledDeltaTime)
            {
                piece.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / Mathf.Max(.01f, joinDuration)));
                yield return null;
            }
            piece.position = to;
            if (joinSound != null) AudioSource.PlayClipAtPoint(joinSound, to);
            yield return new WaitForSecondsRealtime(joinInterval);
        }
    }

    Vector3[] scales;
    bool playing;

    void Awake()
    {
        scales = new Vector3[bloomBranches == null ? 0 : bloomBranches.Length];
        for (int i = 0; i < scales.Length; i++)
        {
            var branch = bloomBranches[i];
            if (branch == null) continue;
            scales[i] = branch.localScale;
            branch.gameObject.SetActive(false);
        }
    }

    public IEnumerator PlayEnding()
    {
        if (playing) yield break;
        playing = true;
        if (playerMovement == null) playerMovement = FindFirstObjectByType<ThirdPersonMovement>();
        if (playerMovement != null) playerMovement.enabled = false;
        if (rotator != null) rotator.enabled = false;
        // Freeze physics and gameplay; cinematic uses unscaled time.
        Time.timeScale = 0f;
        Camera cam = cinematicCamera != null ? cinematicCamera : Camera.main;
        if (cam != null)
        {
            foreach (var b in cam.GetComponents<Behaviour>())
                if (b != null && (b.GetType().Name == "CinemachineBrain" || b.GetType().Name == "CameraOcclusionGuard")) b.enabled = false;
        }
        var pieces = FindPieces();
        yield return FramePieces(cam, pieces, cameraTravel);
        yield return new WaitForSecondsRealtime(revealHold);
        // Hide both rotating and fixed platforms, and any leftover acorns (including preview).
        foreach (string name in new[] { "obstacles", "Fixedobstacles", "Acorns", "AcornsFixed" })
        {
            var group = FindNamed(name);
            if (group != null) group.gameObject.SetActive(false);
        }
        if (hideForEnding != null)
            foreach (var obj in hideForEnding) if (obj != null) obj.SetActive(false);
        // The player is frozen in world space; hide its visual meshes during reconstruction.
        if (playerMovement != null)
            foreach (var r in playerMovement.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        yield return new WaitForSecondsRealtime(disappearanceHold);
        yield return Reconnect(pieces);
        yield return FramePieces(cam, pieces, reframeDuration);
        yield return new WaitForSecondsRealtime(revealHold);
        for (int i = 0; i < scales.Length; i++)
        {
            Transform branch = bloomBranches[i];
            if (branch == null) continue;
            branch.localScale = Vector3.zero;
            branch.gameObject.SetActive(true);
            if (bloomSound != null) AudioSource.PlayClipAtPoint(bloomSound, branch.position);
            for (float t = 0; t < bloomDuration; t += Time.unscaledDeltaTime)
            {
                branch.localScale = scales[i] * Mathf.SmoothStep(0f, 1f, t / Mathf.Max(.01f, bloomDuration));
                yield return null;
            }
            branch.localScale = scales[i];
            if (i < scales.Length - 1) yield return new WaitForSecondsRealtime(bloomInterval);
        }
        yield return new WaitForSecondsRealtime(finalHold);
    }

#if UNITY_EDITOR
    [ContextMenu("Preview Bloom Ending (Play Mode)")]
    void PreviewBloomEnding()
    {
        if (!Application.isPlaying || GameManager.Instance == null)
        {
            Debug.LogWarning("Enter Play Mode and start the platformer first.", this);
            return;
        }
        GameManager.Instance.PreviewPlatformerBloom(this);
    }
#endif
}
