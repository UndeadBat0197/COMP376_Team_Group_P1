using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Saves progress at "Rest Here" flags (RestFlag) and respawns the player
/// at the last one reached. Created automatically by the first RestFlag in
/// a level; nothing to set up.
///
/// In a level that has flags it takes over from the old invisible
/// checkpoints: NearestRespawn is switched off and old RespawnCheckpoint
/// triggers stop counting. (The Thorn Trunks connection cutscene still
/// sets the next trunk's entrance; that simply saves the flag there.)
/// </summary>
public class RestFlagSystem : MonoBehaviour
{
    static RestFlagSystem instance;

    readonly List<RestFlag> flags = new List<RestFlag>();
    RestFlag current;
    float currentAngle;

    PlayerHealth health;
    CharacterController player;
    TreeRotator rotator;
    bool ready;

    // UI
    CanvasGroup toast;
    TextMeshProUGUI toastText;
    Image fader;
    float toastUntil;
    AudioSource sfx;
    AudioClip chime;

    // =====================================================
    // Registration
    // =====================================================

    public static void Register(RestFlag flag)
    {
        if (instance == null)
        {
            GameObject go = new GameObject("Rest Flag System");
            instance = go.AddComponent<RestFlagSystem>();
            instance.TakeOverOldCheckpoints();
        }

        if (!instance.flags.Contains(flag))
            instance.flags.Add(flag);
    }

    public static void Unregister(RestFlag flag)
    {
        if (instance != null)
            instance.flags.Remove(flag);
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;

        if (health != null && health.onDied != null)
            health.onDied.RemoveListener(OnDied);
    }

    /// <summary>
    /// Runs while the scene is still loading (from the first flag's Awake),
    /// so the old system never gets to Start.
    /// </summary>
    void TakeOverOldCheckpoints()
    {
        foreach (NearestRespawn old in FindObjectsByType<NearestRespawn>(FindObjectsSortMode.None))
            old.enabled = false;

        foreach (RespawnCheckpoint old in FindObjectsByType<RespawnCheckpoint>(FindObjectsSortMode.None))
        {
            Collider c = old.GetComponent<Collider>();
            if (c != null)
                c.enabled = false;
        }
    }

    // =====================================================
    // Start
    // =====================================================

    void Start()
    {
        health = FindFirstObjectByType<PlayerHealth>();

        if (health == null)
        {
            Debug.LogWarning("[Rest Flag] No PlayerHealth in this level.", this);
            return;
        }

        player = health.GetComponent<CharacterController>();
        rotator = FindFirstObjectByType<TreeRotator>();
        health.onDied.AddListener(OnDied);

        BuildUI();

        // The flag already saved at the start, if any.
        flags.Sort((a, b) => a.order.CompareTo(b.order));

        RestFlag start = null;
        foreach (RestFlag f in flags)
            if (f != null && f.activeAtStart)
                start = f;

        if (start != null)
            Save(start, false);
        else
            RefreshFlags();

        ready = true;
    }

    // =====================================================
    // Reaching flags
    // =====================================================

    void Update()
    {
        if (!ready || health == null)
            return;

        int reached = current != null ? current.order : int.MinValue;

        // Walked into a flag further along than the saved one?
        if (player != null && player.enabled && !health.IsDead)
        {
            Vector3 body = player.bounds.center;

            foreach (RestFlag f in flags)
            {
                if (f != null && f.order > reached && f.isActiveAndEnabled && f.Contains(body))
                {
                    Save(f, true);
                    break;
                }
            }
        }

        // Something else moved the respawn point onto a flag further on
        // (the Thorn Trunks connection cutscene does this).
        Transform point = health.respawnPoint;
        if (point != null && (current == null || point != current.RespawnPoint))
        {
            foreach (RestFlag f in flags)
            {
                if (f != null && f.order > reached && f.RespawnPoint == point)
                {
                    Save(f, true);
                    break;
                }
            }
        }

        if (toast != null)
        {
            float target = Time.unscaledTime < toastUntil ? 1f : 0f;
            toast.alpha = Mathf.MoveTowards(toast.alpha, target, Time.unscaledDeltaTime * 4f);
        }
    }

    void Save(RestFlag flag, bool celebrate)
    {
        current = flag;
        health.respawnPoint = flag.RespawnPoint;
        currentAngle = AngleFor(flag);

        if (rotator != null)
            rotator.checkpointAngle = currentAngle;

        if (flag.healOnReach && !health.IsDead)
            health.Heal(health.maxHealth);

        RefreshFlags();

        if (celebrate)
        {
            flag.Celebrate();
            PlayChime();
            ShowToast("Checkpoint saved!");
        }

        Debug.Log("[Rest Flag] Saved at '" + flag.name + "' (order " + flag.order + ").", flag);
    }

    void RefreshFlags()
    {
        int reached = current != null ? current.order : int.MinValue;

        foreach (RestFlag f in flags)
            if (f != null)
                f.SetState(f.order <= reached, f == current);
    }

    /// <summary>
    /// The level rotation to restore on respawn. For a flag that turns
    /// with the level (inside a trunk), the angle that puts the flag back
    /// at the bottom; otherwise the angle the level had when it was saved.
    /// </summary>
    float AngleFor(RestFlag flag)
    {
        if (rotator == null)
            return 0f;

        Transform r = rotator.transform;

        if (!flag.transform.IsChildOf(r))
            return rotator.CurrentAngle;

        Vector3 axisLocal =
            rotator.rotationAxis == TreeRotator.RotationAxis.X ? Vector3.right :
            rotator.rotationAxis == TreeRotator.RotationAxis.Y ? Vector3.up :
            Vector3.forward;

        Vector3 axis = r.rotation * axisLocal;
        Vector3 toFlag = Vector3.ProjectOnPlane(flag.transform.position - r.position, axis);
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, axis);

        if (toFlag.sqrMagnitude < 0.0001f || down.sqrMagnitude < 0.0001f)
            return rotator.CurrentAngle;

        return rotator.CurrentAngle + Vector3.SignedAngle(toFlag, down, axis);
    }

    // =====================================================
    // Dying
    // =====================================================

    /// <summary>
    /// Runs before PlayerHealth moves the player, so the player comes
    /// back at the saved flag (or the level start if none yet).
    /// </summary>
    void OnDied()
    {
        if (health == null)
            return;

        health.respawnPoint = current != null ? current.RespawnPoint : null;

        if (rotator != null && current != null)
            rotator.checkpointAngle = currentAngle;

        if (fader != null)
        {
            StopCoroutine("FadeIn");
            StartCoroutine("FadeIn");
        }
    }

    IEnumerator FadeIn()
    {
        fader.color = new Color(0f, 0f, 0f, 1f);
        yield return null;

        const float duration = 0.6f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            fader.color = new Color(0f, 0f, 0f, 1f - t / duration);
            yield return null;
        }

        fader.color = new Color(0f, 0f, 0f, 0f);
    }

    // =====================================================
    // UI and sound
    // =====================================================

    void BuildUI()
    {
        GameObject canvasGo = new GameObject("Rest Flag UI", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);

        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Toast, top centre.
        RectTransform box = GameUIStyle.Rect("Checkpoint Toast", canvasGo.transform);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 1f);
        box.anchoredPosition = new Vector2(0f, -150f);
        box.sizeDelta = new Vector2(520f, 76f);
        GameUIStyle.Panel(box, GameUIStyle.WithAlpha(GameUIStyle.CardBg, 0.92f));

        toast = box.gameObject.AddComponent<CanvasGroup>();
        toast.alpha = 0f;
        toast.blocksRaycasts = false;

        RectTransform stripe = GameUIStyle.Rect("Accent", box);
        stripe.anchorMin = new Vector2(0f, 0f);
        stripe.anchorMax = new Vector2(0f, 1f);
        stripe.pivot = new Vector2(0f, 0.5f);
        stripe.offsetMin = new Vector2(10f, 12f);
        stripe.offsetMax = new Vector2(20f, -12f);
        GameUIStyle.Panel(stripe, GameUIStyle.Orange).pixelsPerUnitMultiplier = 3f;

        toastText = GameUIStyle.Label(box, "Text", "", 34f, GameUIStyle.Cream, FontStyles.Bold);
        GameUIStyle.Stretch(toastText.rectTransform);
        toastText.characterSpacing = 4f;

        // Black fade used when respawning.
        RectTransform fade = GameUIStyle.Rect("Respawn Fade", canvasGo.transform);
        GameUIStyle.Stretch(fade);
        fader = fade.gameObject.AddComponent<Image>();
        fader.color = new Color(0f, 0f, 0f, 0f);
        fader.raycastTarget = false;

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;
        chime = MakeChime();
    }

    void ShowToast(string message)
    {
        if (toastText == null)
            return;

        toastText.text = message;
        toastUntil = Time.unscaledTime + 2.2f;
    }

    void PlayChime()
    {
        if (sfx != null && chime != null)
            sfx.PlayOneShot(chime, 0.55f);
    }

    /// <summary>A short, bright three-note arpeggio (made in code).</summary>
    static AudioClip MakeChime()
    {
        const int rate = 44100;
        float[] notes = { 659.25f, 830.61f, 987.77f, 1318.5f };   // E5 G#5 B5 E6
        const float step = 0.09f, ring = 0.55f;

        int count = Mathf.CeilToInt((step * (notes.Length - 1) + ring) * rate);
        float[] data = new float[count];

        for (int n = 0; n < notes.Length; n++)
        {
            int start = Mathf.RoundToInt(step * n * rate);
            int length = Mathf.RoundToInt(ring * rate);

            for (int i = 0; i < length && start + i < count; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t * 200f) * Mathf.Exp(-t * 7f);
                float tone = Mathf.Sin(2f * Mathf.PI * notes[n] * t) +
                             0.3f * Mathf.Sin(4f * Mathf.PI * notes[n] * t);
                data[start + i] += tone * env * 0.3f;
            }
        }

        AudioClip clip = AudioClip.Create("RestFlag_Chime", count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
