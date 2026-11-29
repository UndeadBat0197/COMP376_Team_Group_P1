using UnityEngine;

[RequireComponent(typeof(Collider))]
public class TreeButton : MonoBehaviour
{
    [Tooltip("How far this button turns the tree.")]
    public float turnDegrees = 90f;

    [Tooltip("0 = stays turned. Above 0 = timed return.")]
    public float returnAfterSeconds = 0f;

    public TreeRotator rotator;

    [Header("Visuals (optional)")]
    public Transform cap;
    public Renderer capRenderer;
    public Material idleMaterial;
    public Material pressedMaterial;
    public float pressDepth = 0.22f;

    [Header("Audio")]
    public AudioClip buttonClickSound;
    public AudioClip countdownSound;

    [Range(0f, 1f)]
    public float clickVolume = 0.6f;

    [Range(0f, 1f)]
    public float countdownVolume = 0.4f;

    public bool playCountdown = false;

    private AudioSource clickSource;
    private AudioSource countdownSource;

    private int lastCountdownSecond = -1;
    private bool countdownArmed;

    private Vector3 capRestPosition;
    private bool showingPressed;

    private bool hasBeenPressed;
    private float pressedTargetAngle;

    void Awake()
    {
        if (rotator == null)
            rotator = GetComponentInParent<TreeRotator>();

        Collider trigger = GetComponent<Collider>();
        trigger.isTrigger = true;

        if (cap != null)
            capRestPosition = cap.localPosition;
    }

    void Start()
    {
        if (cap != null)
            capRestPosition = cap.localPosition;

        SetupAudio();
    }

    void SetupAudio()
    {
        if (buttonClickSound == null)
        {
            buttonClickSound =
                Resources.Load<AudioClip>("Audio/ButtonClick");
        }

        if (countdownSound == null)
        {
            countdownSound =
                Resources.Load<AudioClip>("Audio/CountdownTick");
        }

        // Automatically create a 3D source for button clicks.
        clickSource = gameObject.AddComponent<AudioSource>();

        clickSource.playOnAwake = false;
        clickSource.loop = false;
        clickSource.spatialBlend = 1f;
        clickSource.dopplerLevel = 0f;

        clickSource.rolloffMode = AudioRolloffMode.Linear;
        clickSource.minDistance = 3f;
        clickSource.maxDistance = 25f;

        // Countdown stays audible when the player runs away.
        countdownSource = gameObject.AddComponent<AudioSource>();

        countdownSource.playOnAwake = false;
        countdownSource.loop = false;
        countdownSource.spatialBlend = 0f;

        // Also recognize existing blue buttons in saved scenes.
        if (idleMaterial != null &&
            idleMaterial.name.Contains("Tree_ButtonTimed"))
        {
            playCountdown = true;
        }
    }

    bool IsPressed
    {
        get
        {
            return hasBeenPressed &&
                   rotator != null &&
                   Mathf.Abs(
                       rotator.TargetAngle - pressedTargetAngle
                   ) < 0.5f;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        TryPress(other);
    }

    void OnTriggerStay(Collider other)
    {
        TryPress(other);
    }

    void TryPress(Collider other)
    {
        if (rotator == null || rotator.Busy || IsPressed)
            return;

        CharacterController player =
            other.GetComponentInParent<CharacterController>();

        if (player == null || !player.CompareTag("Player"))
            return;

        float target = rotator.TargetAngle - turnDegrees;

        if (returnAfterSeconds > 0f)
        {
            rotator.TurnAndReturn(
                target,
                returnAfterSeconds
            );
        }
        else
        {
            rotator.RotateTo(target);
        }

        pressedTargetAngle = target;
        hasBeenPressed = true;

        countdownArmed =
            playCountdown && returnAfterSeconds > 0f;

        lastCountdownSecond = -1;
    }

    void Update()
    {
        bool pressed = IsPressed;

        // Original button movement.
        if (cap != null)
        {
            Vector3 goal = capRestPosition;

            if (pressed)
                goal += Vector3.down * pressDepth;

            cap.localPosition = Vector3.MoveTowards(
                cap.localPosition,
                goal,
                Time.deltaTime * 1.5f
            );
        }

        // Play sound whenever the button changes state.
        if (pressed != showingPressed)
        {
            PlayClickSound();

            if (capRenderer != null)
            {
                Material next =
                    pressed ? pressedMaterial : idleMaterial;

                if (next != null)
                    capRenderer.sharedMaterial = next;
            }

            if (!pressed)
            {
                StopCountdown();
            }
        }

        showingPressed = pressed;

        UpdateCountdown(pressed);
    }

    void PlayClickSound()
    {
        if (clickSource != null && buttonClickSound != null)
        {
            clickSource.PlayOneShot(
                buttonClickSound,
                clickVolume
            );
        }
    }

   void UpdateCountdown(bool pressed)
{
    bool shouldPlay =
        countdownArmed &&
        pressed &&
        rotator != null &&
        rotator.IsTimedHoldActive &&
        rotator.TimedHoldRemaining > 0f &&
        Time.timeScale > 0f;

    if (countdownSource == null || countdownSound == null)
        return;

    if (shouldPlay)
    {
        if (!countdownSource.isPlaying)
        {
            countdownSource.clip = countdownSound;
            countdownSource.loop = true;
            countdownSource.volume = countdownVolume;
            countdownSource.pitch = 1f;
            countdownSource.Play();
        }
    }
    else
    {
        if (countdownSource.isPlaying)
        {
            countdownSource.Stop();
        }
    }
}

    void StopCountdown()
    {
        countdownArmed = false;
        lastCountdownSecond = -1;

        if (countdownSource != null)
            countdownSource.Stop();
    }

    void OnDisable()
    {
        StopCountdown();

        if (clickSource != null)
            clickSource.Stop();
    }
}