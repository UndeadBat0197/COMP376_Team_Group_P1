using UnityEngine;

/// <summary>
/// Trigger volume that hurts the player (thorns and similar).
/// Uses the project's PlayerHealth, which handles the short
/// invincibility after a hit and plays the hurt sound.
///
/// Hitbox fixes:
///  - On a thorn patch, the box is fitted to the thorns you can see
///    (the lower, solid part of each spike) instead of covering the
///    whole patch, so the hit area matches the art.
///  - A hit only counts when the thorns reach the character's body,
///    not just the edge of the player's collision capsule, which is a
///    lot wider and taller than the fox or the cat.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ToonHazard : MonoBehaviour
{
    public float damage = 1f;

    [Header("Thorn Hit Audio")]
    [Tooltip("Optional extra sound. Skipped when the player already " +
             "has a hurt sound (PlayerHealth), so it never plays twice.")]
    public AudioClip hitSound;

    [Range(0f, 1f)]
    public float hitVolume = 0.8f;

    [Header("Hitbox")]
    [Tooltip("Fit this object's box collider to its child thorns " +
             "when the level starts.")]
    public bool fitBoxToThorns = true;

    [Tooltip("How much of each thorn's height hurts (the very tips " +
             "are left out, so brushing a tip is forgiven).")]
    [Range(0.3f, 1f)] public float thornHitHeight = 0.85f;

    [Tooltip("How much of each thorn's base width hurts.")]
    [Range(0.2f, 1f)] public float thornHitWidth = 0.65f;

    [Tooltip("Only hurt when the thorns reach the character's body, " +
             "not just the player's (bigger) collision capsule.")]
    public bool hitBodyOnly = true;

    [Tooltip("Half the width of the fox / cat body.")]
    public float bodyRadius = 0.4f;

    [Tooltip("Height of the fox / cat body above its feet.")]
    public float bodyHeight = 1.7f;

    private Collider[] ownColliders;

    void Awake()
    {
        GetComponent<Collider>().isTrigger = true;

        if (fitBoxToThorns)
            FitBoxToThorns();

        ownColliders = GetComponents<Collider>();
    }

    void OnTriggerEnter(Collider other)
    {
        Hurt(other);
    }

    void OnTriggerStay(Collider other)
    {
        Hurt(other);
    }

    void Hurt(Collider other)
    {
        PlayerHealth health =
            other.GetComponentInParent<PlayerHealth>();

        if (health == null || health.IsDead || health.IsInvincible)
            return;

        if (hitBodyOnly && !ReachesBody(other, health))
            return;

        Vector3 hitPosition = health.transform.position;

        if (health.TakeDamage(damage))
        {
            // PlayerHealth plays the shared hurt sound; only use this
            // hazard's own sound when there is none.
            if (hitSound != null && health.hurtSound == null)
            {
                AudioSource.PlayClipAtPoint(
                    hitSound,
                    hitPosition,
                    hitVolume
                );
            }
        }
    }

    // =====================================================
    // Hitbox
    // =====================================================

    /// <summary>
    /// Shrinks / grows the box collider to cover the child thorns
    /// (cone meshes standing on this object). Does nothing for hazards
    /// that have no thorn children.
    /// </summary>
    void FitBoxToThorns()
    {
        BoxCollider box = GetComponent<BoxCollider>();

        if (box == null)
            return;

        bool found = false;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

        foreach (Transform child in transform)
        {
            if (!child.name.StartsWith("Thorn"))
                continue;

            MeshFilter filter = child.GetComponent<MeshFilter>();

            if (filter == null || filter.sharedMesh == null)
                continue;

            // Only upright spikes; anything tilted is left to the old box.
            if (Quaternion.Angle(child.localRotation, Quaternion.identity) > 10f)
                continue;

            Bounds mesh = filter.sharedMesh.bounds;
            Vector3 p = child.localPosition;
            Vector3 s = child.localScale;

            float radiusX = mesh.extents.x * Mathf.Abs(s.x) * thornHitWidth;
            float radiusZ = mesh.extents.z * Mathf.Abs(s.z) * thornHitWidth;
            float bottom = p.y + mesh.min.y * s.y;
            float top = p.y + (mesh.min.y + mesh.size.y * thornHitHeight) * s.y;

            min = Vector3.Min(min, new Vector3(p.x - radiusX, bottom, p.z - radiusZ));
            max = Vector3.Max(max, new Vector3(p.x + radiusX, top, p.z + radiusZ));
            found = true;
        }

        if (!found)
            return;

        box.center = (min + max) * 0.5f;
        box.size = max - min;
    }

    /// <summary>
    /// True when this hazard's colliders come within bodyRadius of the
    /// character's body: a short column from the feet up to bodyHeight.
    /// </summary>
    bool ReachesBody(Collider other, PlayerHealth health)
    {
        CharacterController controller = other as CharacterController;

        if (controller == null)
            controller = health.GetComponent<CharacterController>();

        if (controller == null || ownColliders == null)
            return true;

        Transform t = controller.transform;
        Vector3 up = t.up;
        float scaleY = Mathf.Abs(t.lossyScale.y);
        float halfHeight = controller.height * 0.5f * scaleY;

        Vector3 centre = t.TransformPoint(controller.center);
        Vector3 feet = centre - up * halfHeight;

        float low = bodyRadius;
        float high = Mathf.Max(low, Mathf.Min(bodyHeight, halfHeight * 2f) - bodyRadius);

        for (int i = 0; i < 3; i++)
        {
            Vector3 point = feet + up * Mathf.Lerp(low, high, i * 0.5f);

            foreach (Collider c in ownColliders)
            {
                if (c == null || !c.enabled)
                    continue;

                // ClosestPoint only works on simple / convex shapes.
                MeshCollider meshCollider = c as MeshCollider;
                if (meshCollider != null && !meshCollider.convex)
                    return true;

                Vector3 closest = c.ClosestPoint(point);

                if ((closest - point).sqrMagnitude <= bodyRadius * bodyRadius)
                    return true;
            }
        }

        return false;
    }
}
