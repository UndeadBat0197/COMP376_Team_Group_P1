using System.Collections;
using UnityEngine;

/// <summary>
/// Makes a model with no animation clips look alive: it hops and leans
/// while running, stretches on the way up, squashes when it lands and
/// breathes when idle. On a character that has walk clips but no jump
/// (the cat) only the jump / landing part is used.
///
/// In a level it follows ThirdPersonMovement's own grounded / jump
/// state (the same one the fox's animator uses), not the raw
/// CharacterController, whose velocity and isGrounded jump around when
/// the player is snapped to the floor or pushed by the turning tree.
///
/// Put it on the character's wrapper object and point "target" at the
/// child that should move (its origin should be at the feet).
/// </summary>
// After ThirdPersonMovement, so it reads this frame's state.
[DefaultExecutionOrder(50)]
public class ProceduralCharacterAnimator : MonoBehaviour
{
    [Tooltip("The child that gets moved / rotated / scaled. Pivot at the feet.")]
    public Transform target;

    [Tooltip("Found on a parent automatically. With no controller " +
             "(menu preview) the manual speed below is used.")]
    public CharacterController controller;

    [Tooltip("Found on a parent automatically. Used instead of the " +
             "controller when present (in levels).")]
    public ThirdPersonMovement movement;

    [Tooltip("Planar speed that counts as a full run.")]
    public float runSpeedReference = 9f;

    [Header("Running")]
    [Tooltip("Height of each running hop, in world units.")]
    public float hopHeight = 0.16f;
    public float walkStepsPerSecond = 2.4f;
    public float runStepsPerSecond = 3.8f;
    public float leanAngle = 13f;
    public float waddleAngle = 6f;
    [Tooltip("How much it squashes and stretches with each step.")]
    public float strideSquash = 0.10f;

    [Header("Jumping")]
    public float airStretch = 0.16f;
    public float landSquash = 0.28f;
    public float airTilt = 10f;
    [Tooltip("Landings after less time in the air than this (steps, " +
             "bumps, the tree turning) do not squash.")]
    public float minAirTimeForSquash = 0.18f;

    [Header("Idle")]
    public float breatheAmount = 0.02f;
    public float breatheSpeed = 2.2f;

    [Header("Feet")]
    [Tooltip("When it starts, move the model up or down so its lowest " +
             "point (in its idle pose) touches the ground. Fixes a " +
             "model that floats or sinks because its import bounds " +
             "are bigger than the mesh.")]
    public bool snapFeetToGround = true;
    [Tooltip("Extra height after snapping (negative = lower).")]
    public float feetOffset = 0f;
    [Tooltip("Print how far the model was moved, in the Console.")]
    public bool logFeetSnap = true;

    [Header("Menu preview")]
    [Range(0f, 1f)]
    public float manualSpeed01 = 0f;
    public float previewHopHeight = 0.35f;
    public float previewHopTime = 0.45f;

    private Vector3 basePosition;
    private Quaternion baseRotation;
    private Vector3 baseScale;
    private bool hasBase;

    private float phase;
    private float moveBlend;
    private float airBlend;
    private float springPos;
    private float springVel;
    private float lastGroundedTime = -10f;
    private float lastAirVertical;
    private float airTime;
    private float lastSeenJumpTime = -10f;
    private bool wasGrounded = true;
    private float previewHop = -1f;

    void Awake()
    {
        if (target == null && transform.childCount > 0)
            target = transform.GetChild(0);

        if (controller == null)
            controller = GetComponentInParent<CharacterController>();

        if (movement == null)
            movement = GetComponentInParent<ThirdPersonMovement>();

        CaptureBase();
    }

    void CaptureBase()
    {
        if (target == null || hasBase)
            return;

        basePosition = target.localPosition;
        baseRotation = target.localRotation;
        baseScale = target.localScale;
        hasBase = true;
    }

    IEnumerator Start()
    {
        if (!snapFeetToGround)
            yield break;

        // Wait for the Animator to pose the model once (idle).
        yield return null;
        SnapFeet();
    }

    /// <summary>
    /// Puts the lowest point of the model on this object's origin (the
    /// feet point at the bottom of the player's capsule). Only the
    /// "Fit" child under "target" is moved, so the procedural animation
    /// on "target" keeps working.
    /// </summary>
    public void SnapFeet()
    {
        if (target == null || target.childCount == 0)
            return;

        Transform fit = target.GetChild(0);

        // Measure in a clean setting: the rig in its rest pose and this
        // wrapper briefly taken out of the player. The player object is
        // stretched (scale 1.2, 1.8, 1.2) and the rig squashes while
        // jumping; Unity's mesh snapshot gets heights wrong under that
        // kind of scale, which made the cat float even higher.
        Transform parent = transform.parent;
        int sibling = transform.GetSiblingIndex();
        Vector3 localPos = transform.localPosition;
        Quaternion localRot = transform.localRotation;
        Vector3 localScale = transform.localScale;

        Vector3 rigPos = target.localPosition;
        Quaternion rigRot = target.localRotation;
        Vector3 rigScale = target.localScale;

        if (hasBase)
        {
            target.localPosition = basePosition;
            target.localRotation = baseRotation;
            target.localScale = baseScale;
        }

        float delta = 0f;
        bool measured = false;

        try
        {
            transform.SetParent(null, true);

            float lowest = LowestPoint(fit);

            if (lowest < float.MaxValue)
            {
                delta = transform.position.y - lowest + feetOffset;

                if (Mathf.Abs(delta) > 0.001f)
                    fit.position += Vector3.up * delta;

                measured = true;
            }
        }
        finally
        {
            // Put everything back exactly as it was.
            transform.SetParent(parent, false);
            transform.SetSiblingIndex(sibling);
            transform.localPosition = localPos;
            transform.localRotation = localRot;
            transform.localScale = localScale;

            target.localPosition = rigPos;
            target.localRotation = rigRot;
            target.localScale = rigScale;
        }

        if (measured && logFeetSnap)
        {
            Debug.Log("[" + name + "] Feet snapped to the ground: model moved " +
                      (delta >= 0f ? "up " : "down ") +
                      Mathf.Abs(delta).ToString("0.000") + " units.", this);
        }
    }

    /// <summary>World height of the lowest point of the posed model.</summary>
    float LowestPoint(Transform root)
    {
        float lowest = float.MaxValue;

        foreach (SkinnedMeshRenderer skinned in
                 root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh baked = new Mesh();

            try
            {
                // The mesh as it is posed right now, in the renderer's
                // own (unscaled) space; its transform takes it to the world.
                skinned.BakeMesh(baked, false);

                Matrix4x4 toWorld = skinned.transform.localToWorldMatrix;

                foreach (Vector3 v in baked.vertices)
                    lowest = Mathf.Min(lowest, toWorld.MultiplyPoint3x4(v).y);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Could not measure " + skinned.name +
                                 " to put its feet on the ground: " + e.Message, this);
            }

            Destroy(baked);
        }

        // Plain (not skinned) meshes: their bounds are exact enough.
        foreach (MeshRenderer plain in root.GetComponentsInChildren<MeshRenderer>())
            lowest = Mathf.Min(lowest, plain.bounds.min.y);

        return lowest;
    }

    void OnEnable()
    {
        // Start every level / respawn from a clean pose.
        springPos = 0f;
        springVel = 0f;
        airBlend = 0f;
        moveBlend = 0f;
        airTime = 0f;
        wasGrounded = true;

        if (movement != null)
            lastSeenJumpTime = movement.LastJumpTime;
    }

    void OnDisable()
    {
        if (target != null && hasBase)
        {
            target.localPosition = basePosition;
            target.localRotation = baseRotation;
            target.localScale = baseScale;
        }
    }

    /// <summary>A single hop on the spot (used by the menu when picked).</summary>
    public void PlayHop()
    {
        previewHop = 0f;
    }

    void Update()
    {
        if (target == null)
            return;

        CaptureBase();

        bool usingMovement = movement != null && movement.isActiveAndEnabled;
        bool usingController =
            usingMovement || (controller != null && controller.enabled);

        // Unscaled time in the menu so it still moves if time is frozen.
        float dt = usingController ? Time.deltaTime : Time.unscaledDeltaTime;
        if (dt <= 0f)
            return;

        dt = Mathf.Min(dt, 1f / 30f);

        // ---- what is the character doing? ----
        float speed01;
        float vertical;
        bool grounded;
        bool tookOff = false;
        float extraHeight = 0f;

        if (usingMovement)
        {
            float reference = movement.runSpeed > 0f
                ? movement.runSpeed
                : runSpeedReference;

            speed01 = reference > 0f
                ? Mathf.Clamp01(movement.PlanarSpeed / reference)
                : 0f;

            grounded = movement.IsGroundedForAnimation;
            vertical = grounded ? 0f : movement.VerticalSpeed;

            // A real jump (not just walking off an edge).
            if (movement.LastJumpTime > lastSeenJumpTime)
            {
                lastSeenJumpTime = movement.LastJumpTime;
                tookOff = true;
                grounded = false;
                vertical = Mathf.Max(vertical, movement.VerticalSpeed);
            }
        }
        else if (usingController)
        {
            Vector3 v = controller.velocity;
            float planar = new Vector2(v.x, v.z).magnitude;

            speed01 = runSpeedReference > 0f
                ? Mathf.Clamp01(planar / runSpeedReference)
                : 0f;

            vertical = v.y;

            if (controller.isGrounded)
                lastGroundedTime = Time.time;

            // Short grace so tiny bumps do not count as being in the air.
            grounded =
                Time.time - lastGroundedTime < 0.1f && vertical < 1.5f;
        }
        else
        {
            speed01 = manualSpeed01;
            vertical = 0f;
            grounded = true;
        }

        if (previewHop >= 0f)
        {
            previewHop += dt / Mathf.Max(0.05f, previewHopTime);

            if (previewHop >= 1f)
            {
                previewHop = -1f;
            }
            else
            {
                grounded = false;
                extraHeight =
                    Mathf.Sin(previewHop * Mathf.PI) * previewHopHeight;
                vertical = Mathf.Cos(previewHop * Mathf.PI) * 7f;
            }
        }

        // ---- take-off and landing kicks ----
        if (!grounded)
        {
            airTime += dt;
            lastAirVertical = Mathf.Min(lastAirVertical, vertical);
        }

        if (grounded && !wasGrounded)
        {
            // Only a real fall or jump squashes, scaled by how hard
            // the landing was. Tiny drops just settle.
            if (airTime >= minAirTimeForSquash)
            {
                float impact = Mathf.Clamp01(
                    Mathf.Abs(lastAirVertical) / 14f + 0.25f);

                springVel -= landSquash * 14f * impact;
            }

            airTime = 0f;
            lastAirVertical = 0f;
        }
        else if (tookOff || (!grounded && wasGrounded && vertical > 1f))
        {
            springVel += 2.5f;
            airTime = 0f;
            lastAirVertical = 0f;
        }

        wasGrounded = grounded;

        // Damped spring that settles the squash back to normal.
        const float stiffness = 240f;
        const float damping = 17f;

        springVel += (-stiffness * springPos - damping * springVel) * dt;
        springPos += springVel * dt;

        // ---- blends ----
        moveBlend = Mathf.MoveTowards(
            moveBlend, grounded ? speed01 : 0f, dt * 6f);

        airBlend = Mathf.MoveTowards(
            airBlend, grounded ? 0f : 1f, dt * 10f);

        if (moveBlend > 0.02f)
        {
            float steps = Mathf.Lerp(
                walkStepsPerSecond, runStepsPerSecond, speed01);

            phase += dt * Mathf.PI * steps;
        }

        float stride = Mathf.Abs(Mathf.Sin(phase));

        // ---- pose ----
        float hop = stride * hopHeight * moveBlend + extraHeight;

        float scaleY = 1f;

        scaleY +=
            Mathf.Sin(Time.unscaledTime * breatheSpeed) *
            breatheAmount * (1f - moveBlend) * (1f - airBlend);

        scaleY += (stride - 0.5f) * strideSquash * moveBlend;

        scaleY +=
            Mathf.Clamp(vertical * 0.025f, -0.10f, airStretch) * airBlend;

        scaleY += springPos;
        scaleY = Mathf.Clamp(scaleY, 0.6f, 1.4f);

        // Keep the volume: thinner when taller, wider when squashed.
        float scaleXZ = 1f / Mathf.Sqrt(scaleY);

        float pitch =
            leanAngle * moveBlend +
            airTilt * Mathf.Clamp(-vertical / 10f, -1f, 1f) * airBlend;

        float roll = Mathf.Sin(phase) * waddleAngle * moveBlend;

        // hopHeight is in world units; convert to the target's parent space.
        float parentScale = target.parent != null
            ? Mathf.Abs(target.parent.lossyScale.y)
            : 1f;

        if (parentScale < 0.0001f)
            parentScale = 1f;

        target.localPosition =
            basePosition + Vector3.up * (hop / parentScale);

        target.localRotation =
            baseRotation * Quaternion.Euler(pitch, 0f, roll);

        target.localScale = new Vector3(
            baseScale.x * scaleXZ,
            baseScale.y * scaleY,
            baseScale.z * scaleXZ);
    }
}
