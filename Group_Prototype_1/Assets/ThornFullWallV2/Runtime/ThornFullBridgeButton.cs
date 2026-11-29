using UnityEngine;

[RequireComponent(typeof(Collider))]
public class ThornFullBridgeButton : MonoBehaviour
{
    [Header("Connections")]
    public GameObject bridge;
    public ThornBridgeOverheadShot overheadShot;
    public CharacterController playerController;
    public PlayerHealth playerHealth;

    [HideInInspector]
    public Transform remoteGoal;

    [Header("Button appearance")]
    public Transform buttonCap;
    public Renderer buttonCapRenderer;
    public Material pressedMaterial;

    [Min(0f)]
    public float pressedOffset = 0.13f;

    [Header("Contact detection")]
    [Tooltip("Also check overlap every frame, so an unreliable trigger event cannot prevent activation.")]
    public bool useBoundsFallback = true;

    [Tooltip("Secondary proximity radius (in the ground plane) if capsule bounds miss the trigger.")]
    [Min(0.5f)]
    public float proximityRadius = 2.1f;

    [Tooltip("Maximum separation between the fox's feet and the button's world height.")]
    [Min(0.5f)]
    public float feetHeightTolerance = 2f;

    [SerializeField]
    private bool pressed;

    [Header("Button Audio")]
    public AudioClip buttonClickSound;

    [Range(0f, 1f)]
    public float clickVolume = 0.6f;

    private AudioSource clickAudio;

    private Vector3 unpressedCapLocalPosition;
    private Material unpressedMaterial;
    private Collider triggerCollider;

    private void Awake()
    {
        triggerCollider = GetComponent<Collider>();

        if (triggerCollider != null)
            triggerCollider.isTrigger = true;

        if (buttonCap != null)
            unpressedCapLocalPosition = buttonCap.localPosition;

        if (buttonCapRenderer != null)
            unpressedMaterial = buttonCapRenderer.sharedMaterial;

        ResolveReferences();

        if (bridge != null)
            bridge.SetActive(false);

        SetupAudio();
    }

    private void SetupAudio()
    {
        if (buttonClickSound == null)
        {
            buttonClickSound =
                Resources.Load<AudioClip>("Audio/ButtonClick");
        }

        clickAudio = gameObject.AddComponent<AudioSource>();

        clickAudio.playOnAwake = false;
        clickAudio.loop = false;
        clickAudio.spatialBlend = 0f;
        clickAudio.volume = 1f;
        clickAudio.dopplerLevel = 0f;
    }

    private void PlayButtonSound()
    {
        if (clickAudio != null && buttonClickSound != null)
        {
            clickAudio.PlayOneShot(
                buttonClickSound,
                clickVolume
            );
        }
    }

    private void Start()
    {
        ResolveReferences();

        if (bridge == null)
            Debug.LogError(
                "[Thorn Button] Missing bridge! Use Tools > Thorn Full Wall v2 > Reconnect Button + LEFT Bridge (v4).",
                this
            );

        if (overheadShot == null)
            Debug.LogWarning(
                "[Thorn Button] Overhead shot not connected: bridge can still appear, but no camera reveal.",
                this
            );

        if (playerController == null)
            Debug.LogError(
                "[Thorn Button] Fox CharacterController not assigned or found.",
                this
            );
    }

    private void Update()
    {
        if (pressed ||
            Time.timeScale <= 0f ||
            !useBoundsFallback)
            return;

        if (playerController == null ||
            !playerController.enabled)
            return;

        Bounds foxBounds = playerController.bounds;

        if (triggerCollider != null &&
            triggerCollider.enabled &&
            triggerCollider.gameObject.activeInHierarchy &&
            triggerCollider.bounds.Intersects(foxBounds))
        {
            Activate("capsule/button bounds overlap");
            return;
        }

        Vector3 p = transform.position;
        Vector3 c = foxBounds.center;

        float dx = p.x - c.x;
        float dz = p.z - c.z;
        float feet = foxBounds.min.y;

        if (dx * dx + dz * dz <=
            proximityRadius * proximityRadius &&
            Mathf.Abs(feet - p.y) <= feetHeightTolerance)
        {
            Activate("fox standing near button");
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TryActivateFromCollider(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryActivateFromCollider(other);
    }

    private void TryActivateFromCollider(Collider other)
    {
        if (pressed || other == null)
            return;

        CharacterController fox =
            other.GetComponentInParent<CharacterController>();

        if (fox != null &&
            (playerController == null ||
             fox == playerController))
        {
            Activate("OnTriggerEnter/Stay");
        }
    }

    private void ResolveReferences()
    {
        if (playerController == null)
        {
            playerController =
                FindFirstObjectByType<CharacterController>();
        }

        if (playerHealth == null &&
            playerController != null)
        {
            playerHealth =
                playerController.GetComponent<PlayerHealth>();
        }

        if (bridge == null || overheadShot == null)
        {
            foreach (
                GameObject root in
                gameObject.scene.GetRootGameObjects())
            {
                foreach (
                    Transform t in
                    root.GetComponentsInChildren<Transform>(true))
                {
                    if (bridge == null &&
                        t.name == "BRIDGE - appears on LEFT")
                    {
                        bridge = t.gameObject;
                    }

                    if (overheadShot == null)
                    {
                        ThornBridgeOverheadShot shot =
                            t.GetComponent<ThornBridgeOverheadShot>();

                        if (shot != null)
                            overheadShot = shot;
                    }

                    if (bridge != null &&
                        overheadShot != null)
                        return;
                }
            }
        }
    }

    private void Activate(string reason)
    {
        if (pressed)
            return;

        ResolveReferences();

        if (bridge == null)
        {
            Debug.LogError(
                "[Thorn Button] Fox reached button, but no bridge object could be found!",
                this
            );

            return;
        }

        pressed = true;

        // Play sound when the button is pressed.
        PlayButtonSound();

        if (buttonCap != null)
        {
            buttonCap.localPosition =
                unpressedCapLocalPosition +
                Vector3.down * pressedOffset;
        }

        if (buttonCapRenderer != null &&
            pressedMaterial != null)
        {
            buttonCapRenderer.sharedMaterial =
                pressedMaterial;
        }

        bridge.SetActive(true);

        Physics.SyncTransforms();

        Debug.Log(
            "[Thorn Button] ACTIVATED via " + reason +
            ". LEFT bridge is now active at " +
            bridge.transform.position,
            this
        );

        if (overheadShot != null)
        {
            overheadShot.ShowBridge(bridge);
        }
        else
        {
            Debug.LogWarning(
                "[Thorn Button] Bridge active, but no overhead camera was linked.",
                this
            );
        }
    }

    [ContextMenu("TEST - Reveal Bridge + Camera (Play Mode)")]
    public void TestReveal()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning(
                "[Thorn Button] Enter Play Mode to use this test.",
                this
            );

            return;
        }

        Activate("manual Inspector test");
    }

    public void ResetBridge()
    {
        bool wasPressed = pressed;

        pressed = false;

        // Play sound only when the button changes state.
        if (wasPressed)
        {
            PlayButtonSound();
        }

        if (overheadShot != null)
            overheadShot.CancelReveal();

        if (bridge != null)
            bridge.SetActive(false);

        if (buttonCap != null)
            buttonCap.localPosition = unpressedCapLocalPosition;

        if (buttonCapRenderer != null)
            buttonCapRenderer.sharedMaterial = unpressedMaterial;
    }
}