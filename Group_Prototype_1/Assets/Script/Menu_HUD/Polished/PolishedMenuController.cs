using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Drives the polished main menu.
///
/// Flow:  Main  ->  Choose character  ->  Select level  ->  (fade) level
///
/// Every button in the scene calls one of the public methods below from
/// its OnClick() list, so the wiring is visible in the Inspector.
/// </summary>
public class PolishedMenuController : MonoBehaviour
{
    public static PolishedMenuController Instance { get; private set; }

    [Header("Panels")]
    public CanvasGroup mainPanel;
    public CanvasGroup characterPanel;
    public CanvasGroup levelPanel;
    public CanvasGroup controlsPanel;

    [Tooltip("Full screen black image used to fade in and out.")]
    public CanvasGroup fader;

    [Header("Button focused when a panel opens (keyboard / gamepad)")]
    public Selectable mainFirst;
    public Selectable characterFirst;
    public Selectable levelFirst;
    public Selectable controlsFirst;

    [Header("Characters")]
    public List<CharacterCard> characterCards = new List<CharacterCard>();

    [Tooltip("Text that shows who you are playing as.")]
    public List<TMP_Text> playingAsLabels = new List<TMP_Text>();

    [Tooltip("The 3D preview stages. Switched on while the main or " +
             "character panel (which show them) is open.")]
    public GameObject previewsRoot;

    [Header("Transitions")]
    public float panelFadeTime = 0.26f;
    public float slideDistance = 90f;
    public float sceneFadeTime = 0.45f;

    [Header("Background cylinder (optional)")]
    public CylinderMenuRotation cylinder;
    public float spinBurstMultiplier = 10f;

    [Header("Levels")]
    [Tooltip("Skip the extra 'Start Game' screen inside the level, " +
             "since the player already pressed Play here.")]
    public bool skipInLevelStartScreen = true;

    [Header("Other")]
    [Tooltip("Hidden in WebGL builds, where quitting does nothing.")]
    public GameObject quitButton;

    public AudioSource audioSource;

    [Range(0f, 1f)]
    public float sfxVolume = 0.3f;

    private CanvasGroup current;
    private bool busy;
    private AudioClip hoverClip;
    private AudioClip clickClip;

    void Awake()
    {
        Instance = this;

        // We may arrive here from a paused level.
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        hoverClip = MakeBlip("MenuHover", 880f, 990f, 0.045f);
        clickClip = MakeBlip("MenuClick", 520f, 880f, 0.10f);
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void Start()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (quitButton != null)
            quitButton.SetActive(false);
#endif

        // Refresh existing authored menu labels without replacing the moved scene.
        foreach (var label in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (label.text.Contains("Rotate World: Q / E"))
                label.text = label.text.Replace("Rotate World: Q / E", "Rotate World: Q / E or M1 / M2");
            if (label.text.Contains("with Q/E,"))
                label.text = label.text.Replace("with Q/E,", "with Q/E or M1/M2,");
        }
        SetPanel(mainPanel, true);
        SetPanel(characterPanel, false);
        SetPanel(levelPanel, false);
        SetPanel(controlsPanel, false);
        current = mainPanel;

        if (previewsRoot != null)
            previewsRoot.SetActive(true);

        // Make sure the saved choice is one that exists in this menu.
        string id = CharacterSelection.SelectedId;

        if (FindCard(id) == null && characterCards.Count > 0 &&
            characterCards[0] != null)
        {
            id = characterCards[0].characterId;
            CharacterSelection.SelectedId = id;
        }

        RefreshCharacterUI(id, false);

        Focus(mainFirst);
        StartCoroutine(IntroRoutine());
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
            Back();
    }

    // =====================================================
    // Called by buttons
    // =====================================================

    public void ShowMain()
    {
        Go(mainPanel, mainFirst, -1);
    }

    public void ShowCharacters()
    {
        Go(characterPanel, characterFirst, current == levelPanel ? -1 : 1);
    }

    public void ShowLevels()
    {
        Go(levelPanel, levelFirst, 1);
    }

    public void ShowControls()
    {
        Go(controlsPanel, controlsFirst, 1);
    }

    public void Back()
    {
        if (current == levelPanel)
            ShowCharacters();
        else if (current == characterPanel || current == controlsPanel)
            ShowMain();
    }

    /// <summary>Clicking a character card calls this with its id.</summary>
    public void SelectCharacter(string id)
    {
        if (busy || FindCard(id) == null)
            return;

        bool changed = CharacterSelection.SelectedId != id;

        CharacterSelection.SelectedId = id;
        RefreshCharacterUI(id, true);

        if (changed)
            PlayClick();
    }

    public void LoadLevel(string sceneName)
    {
        if (busy)
            return;

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError(
                "[Menu] Scene '" + sceneName + "' is not in the Build " +
                "Settings scene list, so it cannot be loaded.");
            return;
        }

        StartCoroutine(LoadRoutine(sceneName));
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // =====================================================
    // Sounds (tiny generated blips, no audio files needed)
    // =====================================================

    public void PlayHover()
    {
        if (audioSource != null && hoverClip != null)
            audioSource.PlayOneShot(hoverClip, sfxVolume * 0.6f);
    }

    public void PlayClick()
    {
        if (audioSource != null && clickClip != null)
            audioSource.PlayOneShot(clickClip, sfxVolume);
    }

    static AudioClip MakeBlip(
        string clipName, float fromHz, float toHz, float seconds)
    {
        const int rate = 44100;
        int count = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        float[] data = new float[count];
        float angle = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            float hz = Mathf.Lerp(fromHz, toHz, t);

            angle += 2f * Mathf.PI * hz / rate;

            // Quick attack, smooth fade out, so there is no click.
            float envelope =
                Mathf.Clamp01(t * 30f) * (1f - t) * (1f - t);

            data[i] = Mathf.Sin(angle) * envelope;
        }

        AudioClip clip = AudioClip.Create(clipName, count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // =====================================================
    // Internals
    // =====================================================

    CharacterCard FindCard(string id)
    {
        foreach (CharacterCard card in characterCards)
        {
            if (card != null && card.characterId == id)
                return card;
        }

        return null;
    }

    void RefreshCharacterUI(string id, bool celebrate)
    {
        string shownName = id;

        foreach (CharacterCard card in characterCards)
        {
            if (card == null)
                continue;

            bool selected = card.characterId == id;
            card.SetSelected(selected, selected && celebrate);

            if (selected && !string.IsNullOrEmpty(card.displayName))
                shownName = card.displayName;
        }

        foreach (TMP_Text label in playingAsLabels)
        {
            if (label != null)
            {
                label.text =
                    "Playing as  <color=#FF8A2B><b>" + shownName + "</b></color>";
            }
        }
    }

    void Go(CanvasGroup next, Selectable focus, int direction)
    {
        if (busy || next == null || next == current)
            return;

        StartCoroutine(SwitchRoutine(current, next, focus, direction));
    }

    IEnumerator SwitchRoutine(
        CanvasGroup from, CanvasGroup to, Selectable focus, int direction)
    {
        busy = true;

        float baseSpin = cylinder != null ? cylinder.normalSpeed : 0f;
        float half = Mathf.Max(0.01f, panelFadeTime * 0.5f);

        RectTransform fromRect = from != null
            ? from.transform as RectTransform
            : null;

        RectTransform toRect = to.transform as RectTransform;

        if (from != null)
        {
            from.interactable = false;
            from.blocksRaycasts = false;
        }

        // Old panel slides away and fades out.
        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            float k = Smooth(t / half);

            if (from != null)
                from.alpha = 1f - k;

            if (fromRect != null)
            {
                fromRect.anchoredPosition =
                    new Vector2(-direction * slideDistance * k, 0f);
            }

            SpinBurst(baseSpin, 0.5f * t / half);
            yield return null;
        }

        if (from != null)
            SetPanel(from, false);

        if (previewsRoot != null)
            previewsRoot.SetActive(to == characterPanel || to == mainPanel);

        // New panel slides in from the other side.
        to.gameObject.SetActive(true);
        to.alpha = 0f;

        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            float k = Smooth(t / half);

            to.alpha = k;

            if (toRect != null)
            {
                toRect.anchoredPosition =
                    new Vector2(direction * slideDistance * (1f - k), 0f);
            }

            SpinBurst(baseSpin, 0.5f + 0.5f * t / half);
            yield return null;
        }

        SetPanel(to, true);

        if (cylinder != null)
            cylinder.currentSpeed = baseSpin;

        current = to;
        busy = false;

        Focus(focus);
    }

    IEnumerator IntroRoutine()
    {
        if (fader == null)
            yield break;

        fader.gameObject.SetActive(true);
        fader.blocksRaycasts = false;
        fader.alpha = 1f;

        float duration = Mathf.Max(0.01f, sceneFadeTime);

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            fader.alpha = 1f - Smooth(t / duration);
            yield return null;
        }

        fader.alpha = 0f;
    }

    IEnumerator LoadRoutine(string sceneName)
    {
        busy = true;

        // Only Level 2 gets the dedicated non-black asynchronous load transition.
        string requestedLevel = System.IO.Path.GetFileNameWithoutExtension(sceneName);
        if (string.Equals(requestedLevel, "Level-ThornFinal-narges", System.StringComparison.OrdinalIgnoreCase))
        {
            yield return LoadThornRoutine(sceneName);
            yield break;
        }

        if (fader != null)
        {
            fader.gameObject.SetActive(true);
            fader.blocksRaycasts = true;

            float duration = Mathf.Max(0.01f, sceneFadeTime);

            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                fader.alpha = Smooth(t / duration);
                yield return null;
            }

            fader.alpha = 1f;
        }

        // Our story levels must show their introduction on menu entry.
        string levelName = System.IO.Path.GetFileNameWithoutExtension(sceneName);
        bool showStory = string.Equals(levelName, "Level-platformerFinal-narges", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(levelName, "Level-platformer", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(levelName, "Level-Thorn-Reconstruction", System.StringComparison.OrdinalIgnoreCase);

        bool finalLevel = string.Equals(levelName, "Mushroom_Walk_max", System.StringComparison.OrdinalIgnoreCase) || string.Equals(levelName, "Level-ThornFinal-narges", System.StringComparison.OrdinalIgnoreCase) || string.Equals(levelName, "Level-Tutorial-v2-narges", System.StringComparison.OrdinalIgnoreCase);
        PlayerPrefs.SetInt("SkipStartMenu", skipInLevelStartScreen && !showStory && !finalLevel ? 1 : 0);
        PlayerPrefs.Save();

        SceneManager.LoadScene(sceneName);
    }

    IEnumerator LoadThornRoutine(string sceneName)
    {
        // Ensure normal menu entry displays the new pre-game card, not a story.
        PlayerPrefs.SetInt("SkipStartMenu", 0);
        PlayerPrefs.Save();
        float started = Time.realtimeSinceStartup;

        // Independent overlay so the other menu transitions and the original fader stay intact.
        GameObject overlay = new GameObject("Thorn Trunks Loading", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        var root = (RectTransform)overlay.transform;
        var bg = GameUIStyle.Rect("Background", root);
        GameUIStyle.Stretch(bg);
        GameUIStyle.Panel(bg, GameUIStyle.CardBg, false, true);
        var title = GameUIStyle.Label(root, "Title", "THORN TRUNKS", 64f, GameUIStyle.Cream, FontStyles.Bold);
        GameUIStyle.Center(title.rectTransform, new Vector2(0f, 66f), new Vector2(1200f, 100f));
        title.characterSpacing = 8f;
        var status = GameUIStyle.Label(root, "Status", "Loading...", 30f, GameUIStyle.Muted);
        GameUIStyle.Center(status.rectTransform, new Vector2(0f, -24f), new Vector2(900f, 50f));
        var track = GameUIStyle.Rect("Progress Track", root);
        GameUIStyle.Center(track, new Vector2(0f, -85f), new Vector2(420f, 12f));
        GameUIStyle.Panel(track, GameUIStyle.Chip);
        var bar = GameUIStyle.Rect("Progress Fill", track);
        bar.anchorMin = Vector2.zero;
        bar.anchorMax = new Vector2(0f, 1f);
        bar.offsetMin = bar.offsetMax = Vector2.zero;
        GameUIStyle.Panel(bar, GameUIStyle.Orange);

        if (current != null) { current.interactable = false; current.blocksRaycasts = false; }
        // Present the overlay before Unity starts integrating scene objects.
        yield return null;
        AsyncOperation operation = null;
        try { operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single); }
        catch (System.Exception error) { Debug.LogError("Thorn Trunks load failed: " + error.Message); }
        if (operation == null)
        {
            Destroy(overlay);
            if (current != null) { current.interactable = true; current.blocksRaycasts = true; }
            busy = false;
            yield break;
        }
        operation.allowSceneActivation = false;
        while (operation.progress < 0.9f)
        {
            bar.anchorMax = new Vector2(Mathf.Clamp01(operation.progress / 0.9f), 1f);
            yield return null;
        }
        bar.anchorMax = Vector2.one;
        status.text = "Preparing level...";
        Debug.Log($"[Thorn Trunks] Ready for scene activation after {Time.realtimeSinceStartup - started:0.00} s.");
        yield return null;
        operation.allowSceneActivation = true;
        // Scene activation unloads the menu and its loading overlay.
    }

    void SpinBurst(float baseSpin, float progress01)
    {
        if (cylinder == null)
            return;

        float burst = Mathf.Pow(Mathf.Sin(progress01 * Mathf.PI), 2f);

        cylinder.currentSpeed = Mathf.Lerp(
            baseSpin, baseSpin * spinBurstMultiplier, burst);
    }

    static void SetPanel(CanvasGroup panel, bool visible)
    {
        if (panel == null)
            return;

        panel.gameObject.SetActive(visible);
        panel.alpha = visible ? 1f : 0f;
        panel.interactable = visible;
        panel.blocksRaycasts = visible;

        RectTransform rect = panel.transform as RectTransform;

        if (rect != null)
            rect.anchoredPosition = Vector2.zero;
    }

    static void Focus(Selectable selectable)
    {
        if (selectable != null && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(
                selectable.gameObject);
        }
    }

    static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
