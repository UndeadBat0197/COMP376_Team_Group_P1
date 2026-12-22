using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    private int applesCollected = 0;
    private int totalApples;

    private Text appleText;
    private GUIStyle acornCounterStyle;
    private Text winText;

    private GameObject startMenu;
    private GameObject pauseMenu;
    private PauseMenuView pauseView;
    private PauseMenuView thornStartView;
    private GameObject winRestartButton;

    private bool gameStarted = false;
    private bool gameWon = false;
    private bool gamePaused = false;

    private Transform player;

    private float fallDeathY = -30f;
    private bool restarting = false;

    // True when the scene has a GoalAcorn. Then reaching the acorn wins
    // the level and apples are only optional pickups.
    private bool hasGoal = false;
    private bool isAcornPlatformer;
    private bool isThornReconstruction;
    private bool isMushroomWalk;
    private GameObject resultMenu;
    public const string UnifiedCanvasName = "Forest Level UI";
    public bool UsesUnifiedMenus => isThornReconstruction || isMushroomWalk;
    public bool IsPlayingLevel => gameStarted && !gamePaused && !gameWon && !endingInProgress;
    private bool endingInProgress;
    private TreeRotator speedRotator;
    private System.Reflection.FieldInfo durationField;
    private Text rotationSpeedLabel;
    private float selectedHalfTurn;
    private string RotationSpeedKey => "Narges.HalfTurn." + SceneManager.GetActiveScene().name;

    void InitializeRotationSpeed()
    {
        if (!isAcornPlatformer && !isThornReconstruction) return;
        speedRotator = FindFirstObjectByType<TreeRotator>();
        if (speedRotator == null) return;
        // Locate the serialized Half Turn Duration field without changing the shared rotator.
        foreach (var field in speedRotator.GetType().GetFields(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
        {
            if (field.FieldType == typeof(float) &&
                field.Name.Replace("_", "").Equals("halfTurnDuration", System.StringComparison.OrdinalIgnoreCase))
            {
                durationField = field;
                break;
            }
        }
        if (durationField == null)
        {
            Debug.LogWarning("Rotation speed menu: Half Turn Duration field not found on TreeRotator.");
            return;
        }
        float original = (float)durationField.GetValue(speedRotator);
        selectedHalfTurn = isThornReconstruction ? original : PlayerPrefs.GetFloat(RotationSpeedKey, original);
        if (isThornReconstruction) PlayerPrefs.DeleteKey(RotationSpeedKey);
        if (isThornReconstruction) selectedHalfTurn = Mathf.Clamp(selectedHalfTurn, 3f, 20f);
        durationField.SetValue(speedRotator, selectedHalfTurn);
    }

    // Only ThornFinal uses the new compact, shared start/pause selector.
    public bool HasThornRotationSelector => isThornReconstruction && speedRotator != null && durationField != null;
    public float ThornHalfTurnDuration => selectedHalfTurn;
    public void ChangeThornRotationSpeed(float delta)
    {
        if (HasThornRotationSelector) ChangeRotationSpeed(delta);
    }

    void ChangeRotationSpeed(float delta)
    {
        if (speedRotator == null || durationField == null) return;
        float previous = selectedHalfTurn;
        selectedHalfTurn = Mathf.Clamp(selectedHalfTurn + delta, 3f, 20f);
        // Preserve interpolation progress if the player pauses halfway through a turn.
        if (isThornReconstruction && previous > 0f)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var elapsed = speedRotator.GetType().GetField("keyboardTurnElapsed", flags);
            var active = speedRotator.GetType().GetField("keyboardTurnActive", flags);
            if (elapsed != null && elapsed.FieldType == typeof(float) && active != null &&
                active.FieldType == typeof(bool) && (bool)active.GetValue(speedRotator))
                elapsed.SetValue(speedRotator, (float)elapsed.GetValue(speedRotator) * selectedHalfTurn / previous);
        }
        durationField.SetValue(speedRotator, selectedHalfTurn);
        if (!isThornReconstruction) { PlayerPrefs.SetFloat(RotationSpeedKey, selectedHalfTurn); PlayerPrefs.Save(); }
        RefreshRotationSpeedLabel();
    }

    void RefreshRotationSpeedLabel()
    {
        if (rotationSpeedLabel != null)
            rotationSpeedLabel.text = $"Rotation: {selectedHalfTurn:0.#} s / 180°";
    }

    GameObject BuildRotationSpeedSelector(Transform parent, Font font)
    {
        if (durationField == null) return null;
        var group = new GameObject("Rotation Speed Selector", typeof(RectTransform));
        group.transform.SetParent(parent, false);
        var rect = group.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(860, 80);
        rect.anchoredPosition = new Vector2(0, -125);
        var label = new GameObject("Rotation Duration", typeof(RectTransform), typeof(Text));
        label.transform.SetParent(group.transform, false);
        rotationSpeedLabel = label.GetComponent<Text>();
        rotationSpeedLabel.font = font;
        rotationSpeedLabel.fontSize = 30;
        rotationSpeedLabel.alignment = TextAnchor.MiddleCenter;
        rotationSpeedLabel.color = Color.white;
        rotationSpeedLabel.raycastTarget = false;
        rotationSpeedLabel.rectTransform.sizeDelta = new Vector2(340, 70);
        rotationSpeedLabel.rectTransform.anchoredPosition = Vector2.zero;
        var slower = CreateButton(group.transform, "Slower", new Vector2(-300, 0), () => ChangeRotationSpeed(1f));
        var faster = CreateButton(group.transform, "Faster", new Vector2(300, 0), () => ChangeRotationSpeed(-1f));
        slower.GetComponent<RectTransform>().sizeDelta = new Vector2(210, 60);
        faster.GetComponent<RectTransform>().sizeDelta = new Vector2(210, 60);
        RefreshRotationSpeedLabel();
        return group;
    }


    void Awake()
    {
        Instance = this;

        // Always restore normal time (and sound) when the scene loads.
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    void Start()
    {
        isAcornPlatformer = string.Equals(
            SceneManager.GetActiveScene().name,
            "Level-platformerFinal-narges",
            System.StringComparison.OrdinalIgnoreCase);

        isThornReconstruction = string.Equals(
            SceneManager.GetActiveScene().name,
            "Level-ThornFinal-narges",
            System.StringComparison.OrdinalIgnoreCase);

        isMushroomWalk = string.Equals(SceneManager.GetActiveScene().name, "Mushroom_Walk_max", System.StringComparison.OrdinalIgnoreCase);

        // Automatically count all fruits in the current scene.
        totalApples =
            FindObjectsByType<Fruit>(FindObjectsSortMode.None).Length;

        Debug.Log("Total apples in scene: " + totalApples);

        hasGoal =
            FindObjectsByType<GoalAcorn>(FindObjectsSortMode.None).Length > 0;

        // Find the player.
        GameObject playerObject =
            GameObject.Find("Third Person Player");

        if (playerObject != null)
        {
            player = playerObject.transform;
        }
        else
        {
            Debug.LogError("Third Person Player not found!");
        }

        InitializeRotationSpeed();

        // Create all UI.
        CreateUI();

        // Set initial apple counter.
        UpdateAppleText();
        if (isAcornPlatformer || isThornReconstruction) appleText.gameObject.SetActive(false);

        // Check whether this scene load came from our RestartGame().
        if (PlayerPrefs.GetInt("SkipStartMenu", 0) == 1)
        {
            // Clear the flag immediately so it only works once.
            PlayerPrefs.SetInt("SkipStartMenu", 0);
            PlayerPrefs.Save();

            // Restart directly into gameplay.
            StartGameplay();
        }
        else
        {
            // Normal first launch.
            ShowStartMenu();
        }
    }

    void Update()
    {
        // Esc returns from the pre-game Controls page without starting gameplay.
        if (!gameStarted && thornStartView != null && Input.GetKeyDown(KeyCode.Escape))
            thornStartView.HandleBack();
        // Do not run gameplay logic before Start Game is pressed.
        if (!gameStarted || endingInProgress)
            return;

        // Respawn at the activated checkpoint
        // when the fox falls below the map.
        if (player != null &&
            player.position.y < fallDeathY &&
            !gameWon)
        {
            PlayerHealth health = player.GetComponent<PlayerHealth>();

            if (health != null && !health.IsDead)
            {
                // Kill() also works during the short invincibility
                // after a hit (a hit then a fall used to restart the
                // whole level). onDied lets the checkpoint system pick
                // where to respawn.
                health.Kill();
            }

            return;
        }

        // ESC opens/closes the pause menu.
        if (Input.GetKeyDown(KeyCode.Escape) && !gameWon)
        {
            if (gamePaused)
            {
                // Esc on the Controls page goes back instead of resuming.
                if (pauseView == null || !pauseView.HandleBack())
                    ResumeGame();
            }
            else
            {
                PauseGame();
            }
        }
    }

    // =========================================
    // Text shown in the menus
    // =========================================

    /// <summary>What the player has to do in this level (one line).</summary>
    public string ObjectiveText
    {
        get
        {
            if (isMushroomWalk) return "Navigate the mushrooms and reach the end";
            if (isAcornPlatformer)
                return "Collect all acorns and reach the finish";
            if (isThornReconstruction)
                return "Collect the acorns and reconnect the trunks";
            if (hasGoal)
                return "Find your way through the tree to the acorn";
            return totalApples > 0 ? "Collect all the apples" : "";
        }
    }

    /// <summary>Short progress line, e.g. "Apples 2 / 5". Empty if none.</summary>
    public string ProgressText
    {
        get
        {
            if (isAcornPlatformer)
            {
                int remaining = Mathf.Max(0, totalApples - applesCollected);
                return remaining == 0
                    ? "All acorns found"
                    : remaining + (remaining == 1 ? " acorn left" : " acorns left");
            }

            if (totalApples > 0 && !isThornReconstruction)
                return "Apples  " + applesCollected + " / " + totalApples;

            return "";
        }
    }

    /// <summary>"Key - action" lines, one per line.</summary>
    public string ControlsText
    {
        get
        {
            if (UsesUnifiedMenus) return "WASD - Move\nSpace - Jump\nQ / E / M1 / M2 - Rotate\nESC - Pause";
            return
                "WASD - Move\n" +
                (isAcornPlatformer
                    ? "Space - Jump\nQ / E - Rotate\nCollect all acorns and reach the finish\n"
                    : isThornReconstruction
                    ? "Q / E - Rotate\nCollect all acorns in each trunk\nReach the end to reconnect the next trunk\n"
                    : hasGoal
                    ? "Space - Jump\nStep on buttons to turn the tree\n"
                    : "Q / E - Rotate\n") +
                "ESC - Pause";
        }
    }

    // =========================================
    // Apple Collection
    // =========================================

    public void CollectApple()
    {
        // Do not collect apples before starting,
        // while paused, or after winning.
        if (!gameStarted || gamePaused || gameWon || endingInProgress)
            return;

        applesCollected++;

        UpdateAppleText();

        if (!isAcornPlatformer && !isThornReconstruction && !hasGoal && applesCollected >= totalApples)
        {
            WinGame();
        }
    }

    // Called by GoalAcorn when the player touches the acorn.
    public void ReachGoal()
    {
        if (!gameStarted || gameWon || gamePaused || endingInProgress)
            return;

        if (isAcornPlatformer && applesCollected < totalApples)
            return;

        if (isAcornPlatformer)
        {
            var bloom = FindFirstObjectByType<PlatformerBloomEnding>();
            if (bloom != null && bloom.isActiveAndEnabled)
            {
                BeginPlatformerBloom(bloom);
                return;
            }
        }
        WinGame();
    }

    void BeginPlatformerBloom(PlatformerBloomEnding bloom)
    {
        endingInProgress = true;
        if (appleText != null) appleText.gameObject.SetActive(false);
        StartCoroutine(PlayPlatformerBloom(bloom));
    }

    System.Collections.IEnumerator PlayPlatformerBloom(PlatformerBloomEnding bloom)
    {
        yield return bloom.PlayEnding();
        endingInProgress = false;
        WinGame();
    }

#if UNITY_EDITOR
    public void PreviewPlatformerBloom(PlatformerBloomEnding bloom)
    {
        if (!isAcornPlatformer || !gameStarted || gamePaused || gameWon || endingInProgress)
        {
            Debug.LogWarning("Start or resume the platformer before previewing its ending.");
            return;
        }
        BeginPlatformerBloom(bloom);
    }
#endif

    void OnGUI()
    {
        if (!isAcornPlatformer || !gameStarted || gameWon || endingInProgress || gamePaused)
            return;
        if (Event.current.type != EventType.Repaint) return;
        Matrix4x4 oldMatrix = GUI.matrix;
        Color oldColor = GUI.color;
        Color oldContent = GUI.contentColor;
        int oldDepth = GUI.depth;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.color = GUI.contentColor = Color.white;
            GUI.depth = -100;
            if (acornCounterStyle == null) acornCounterStyle = new GUIStyle(GUI.skin.label);
            acornCounterStyle.fontSize = Mathf.Max(24, Mathf.RoundToInt(Screen.height * 0.052f));
            acornCounterStyle.fontStyle = FontStyle.Bold;
            acornCounterStyle.alignment = TextAnchor.MiddleRight;
            acornCounterStyle.normal.textColor = Color.white;
            acornCounterStyle.wordWrap = false;
            int remaining = Mathf.Max(0, totalApples - applesCollected);
            string message = remaining + (remaining == 1 ? " acorn left" : " acorns left");
            DrawAcornLabel(message, 12f);
            if (remaining == 0) DrawAcornLabel("Reach the finish!", 12f + acornCounterStyle.fontSize + 20f);
        }
        finally
        {
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
            GUI.contentColor = oldContent;
            GUI.depth = oldDepth;
        }
    }

    void DrawAcornLabel(string message, float y)
    {
        float width = Mathf.Min(Screen.width - 24f, acornCounterStyle.CalcSize(new GUIContent(message)).x + 24f);
        float height = acornCounterStyle.fontSize + 16f;
        Rect rect = new Rect(Screen.width - width - 12f, y, width, height);
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 16f, height), message, acornCounterStyle);
    }

    void UpdateAppleText()
    {
        // Levels without apples do not show the counter.
        if (isAcornPlatformer)
        {
            int remaining = Mathf.Max(0, totalApples - applesCollected);
            appleText.text = remaining == 0
                ? "0 acorns left - Reach the finish!"
                : remaining + (remaining == 1 ? " acorn left" : " acorns left");
            return;
        }

        appleText.text = totalApples > 0
            ? "Apples: " + applesCollected + "/" + totalApples
            : "";
    }

    // =========================================
    // Start Menu
    // =========================================

    void ShowStartMenu()
    {
        gameStarted = false;
        gamePaused = false;

        startMenu.SetActive(true);
        pauseMenu.SetActive(false);

        // Freeze the game while the start menu is open.
        Time.timeScale = 0f;

        // Release mouse for the Start button.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void StartGame()
    {
        StartGameplay();
    }

    void StartGameplay()
    {
        gameStarted = true;
        gamePaused = false;

        startMenu.SetActive(false);
        pauseMenu.SetActive(false);
        winRestartButton.SetActive(false);

        // Start/resume gameplay.
        Time.timeScale = 1f;
        AudioListener.pause = false;

        // Lock mouse for gameplay.
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // =========================================
    // Win
    // =========================================

    void WinGame()
    {
        gameWon = true;

        if (UsesUnifiedMenus && resultMenu != null) resultMenu.SetActive(true);
        else { winText.text = "YOU WIN!"; winText.gameObject.SetActive(true); winRestartButton.SetActive(true); }

        // Freeze the game.
        Time.timeScale = 0f;

        // Release the mouse.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // =========================================
    // Pause
    // =========================================

    void PauseGame()
    {
        gamePaused = true;

        pauseMenu.SetActive(true);

        // Freeze the game, and its sounds (footsteps, saws...).
        // Menu clicks ignore this pause.
        Time.timeScale = 0f;
        AudioListener.pause = true;

        // Release mouse for buttons.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ResumeGame()
    {
        gamePaused = false;

        pauseMenu.SetActive(false);

        // Resume the game.
        Time.timeScale = 1f;
        AudioListener.pause = false;

        // Lock mouse again.
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // =========================================
    // Restart
    // =========================================

    public void RestartGame()
    {
        // Tell the next scene load to skip the start menu.
        PlayerPrefs.SetInt("SkipStartMenu", 1);
        PlayerPrefs.Save();

        // Restore time and sound before reloading.
        Time.timeScale = 1f;
        AudioListener.pause = false;

        SceneManager.LoadScene(
            SceneManager.GetActiveScene().buildIndex
        );
    }

    // =========================================
    // Create UI
    // =========================================

    void CreateUI()
    {
        // =====================================
        // Canvas
        // =====================================

        GameObject canvasObject =
            new GameObject(UsesUnifiedMenus ? UnifiedCanvasName : "Game UI Canvas");

        Canvas canvas =
            canvasObject.AddComponent<Canvas>();

        canvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler =
            canvasObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920, 1080);

        canvasObject.AddComponent<GraphicRaycaster>();


        // =====================================
        // Apple Counter
        // =====================================

        GameObject appleObject =
            new GameObject("Apple Counter");

        appleObject.transform.SetParent(
            canvasObject.transform,
            false
        );

        appleText =
            appleObject.AddComponent<Text>();

        appleText.font =
            Resources.GetBuiltinResource<Font>(
                "LegacyRuntime.ttf"
            );

        appleText.fontSize = 32;
        appleText.color = Color.white;

        RectTransform appleRect =
            appleText.rectTransform;

        appleRect.anchorMin =
            new Vector2(1, 1);

        appleRect.anchorMax =
            new Vector2(1, 1);

        appleRect.pivot =
            new Vector2(1, 1);

        appleRect.anchoredPosition =
            new Vector2(-30, -30);

        appleRect.sizeDelta =
            new Vector2(300, 60);


        // =====================================
        // Win Text
        // =====================================

        GameObject winObject =
            new GameObject("Win Text");

        winObject.transform.SetParent(
            canvasObject.transform,
            false
        );

        winText =
            winObject.AddComponent<Text>();

        winText.font =
            Resources.GetBuiltinResource<Font>(
                "LegacyRuntime.ttf"
            );

        winText.fontSize = 70;
        winText.alignment =
            TextAnchor.MiddleCenter;

        winText.color = Color.white;

        RectTransform winRect =
            winText.rectTransform;

        winRect.anchorMin =
            new Vector2(0.5f, 0.5f);

        winRect.anchorMax =
            new Vector2(0.5f, 0.5f);

        winRect.pivot =
            new Vector2(0.5f, 0.5f);

        winRect.anchoredPosition =
            new Vector2(0, 60);

        winRect.sizeDelta =
            new Vector2(600, 150);

        winObject.SetActive(false);


        // =====================================
        // Win Restart Button
        // =====================================

        winRestartButton =
            CreateButton(
                canvasObject.transform,
                "Restart",
                new Vector2(0, -70),
                RestartGame
            );

        winRestartButton.SetActive(false);


        // =====================================
        // START MENU
        // =====================================

        // ThornFinal no longer repeats the story. Reuse the actual pause-card builder.
        if (UsesUnifiedMenus)
        {
            resultMenu = PauseMenuView.CreateResult(canvasObject.transform, "YOU WIN", RestartGame).gameObject;
            thornStartView = PauseMenuView.Create(canvasObject.transform, this, true);
            startMenu = thornStartView.gameObject;
            pauseView = PauseMenuView.Create(canvasObject.transform, this);
            pauseMenu = pauseView.gameObject;
            return;
        }

        startMenu =
            new GameObject("Start Menu");

        startMenu.transform.SetParent(
            canvasObject.transform,
            false
        );

        RectTransform startMenuRect =
            startMenu.AddComponent<RectTransform>();

        startMenuRect.anchorMin =
            new Vector2(0.5f, 0.5f);

        startMenuRect.anchorMax =
            new Vector2(0.5f, 0.5f);

        startMenuRect.pivot =
            new Vector2(0.5f, 0.5f);

        startMenuRect.anchoredPosition =
            Vector2.zero;

        startMenuRect.sizeDelta =
            new Vector2(700, 600);


        // =====================================
        // Start Menu Title
        // =====================================

        GameObject titleObject =
            new GameObject("Title");

        titleObject.transform.SetParent(
            startMenu.transform,
            false
        );

        Text titleText =
            titleObject.AddComponent<Text>();

        titleText.font =
            Resources.GetBuiltinResource<Font>(
                "LegacyRuntime.ttf"
            );

        titleText.fontSize = 60;
        titleText.alignment =
            TextAnchor.MiddleCenter;

        titleText.color = Color.white;

        titleText.text = (isAcornPlatformer || isThornReconstruction)
            ? "COLLECT ALL ACORNS!"
            : hasGoal ? "REACH THE ACORN!" : "COLLECT ALL APPLES!";

        RectTransform titleRect =
            titleText.rectTransform;

        titleRect.anchorMin =
            new Vector2(0.5f, 0.5f);

        titleRect.anchorMax =
            new Vector2(0.5f, 0.5f);

        titleRect.pivot =
            new Vector2(0.5f, 0.5f);

        titleRect.anchoredPosition =
            new Vector2(0, 180);

        titleRect.sizeDelta =
            new Vector2(700, 100);


        // =====================================
        // Start Menu Instructions
        // =====================================

        GameObject instructionsObject =
            new GameObject("Instructions");

        instructionsObject.transform.SetParent(
            startMenu.transform,
            false
        );

        Text instructionsText =
            instructionsObject.AddComponent<Text>();

        instructionsText.font =
            Resources.GetBuiltinResource<Font>(
                "LegacyRuntime.ttf"
            );

        instructionsText.fontSize = 30;

        instructionsText.alignment =
            TextAnchor.MiddleCenter;

        instructionsText.color =
            Color.white;

        instructionsText.text = ControlsText;

        RectTransform instructionsRect =
            instructionsText.rectTransform;

        instructionsRect.anchorMin =
            new Vector2(0.5f, 0.5f);

        instructionsRect.anchorMax =
            new Vector2(0.5f, 0.5f);

        instructionsRect.pivot =
            new Vector2(0.5f, 0.5f);

        instructionsRect.anchoredPosition =
            new Vector2(0, 20);

        instructionsRect.sizeDelta =
            new Vector2(640, 200);


        // =====================================
        // Start Button
        // =====================================

        GameObject startButton = CreateButton(
            startMenu.transform,
            "Start Game",
            new Vector2(0, -140),
            StartGame
        );

        // The legacy platformer retains its original story screen.
        if (isAcornPlatformer)
        {
            GameObject speedSelector = BuildRotationSpeedSelector(startMenu.transform, instructionsText.font);
            if (speedSelector != null)
            {
                titleRect.anchoredPosition = new Vector2(0, 220);
                instructionsRect.anchoredPosition = new Vector2(0, 65);
                startButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -220);
                speedSelector.SetActive(false);
            }
            GameObject story = new GameObject("Forest Backstory", typeof(RectTransform), typeof(Image));
            story.transform.SetParent(canvasObject.transform, false);
            RectTransform panel = story.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.08f, 0.16f);
            panel.anchorMax = new Vector2(0.92f, 0.84f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            story.GetComponent<Image>().color = new Color(1f, 0.98f, 0.93f, 0.95f);

            GameObject textObject = new GameObject("Story Text", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(story.transform, false);
            Text storyText = textObject.GetComponent<Text>();
            storyText.font = instructionsText.font;
            storyText.fontSize = 52;
            storyText.resizeTextForBestFit = true;
            storyText.resizeTextMinSize = 24;
            storyText.resizeTextMaxSize = 52;
            storyText.color = new Color(0.18f, 0.15f, 0.12f);
            storyText.alignment = TextAnchor.MiddleCenter;
            storyText.raycastTarget = false;
            storyText.text =
                "The humans came for timber, unaware of what lived within the forest. " +
                "As they cut the trees apart, the severed trunks began to turn, and thorns grew from within. " +
                "The humans fled, leaving the forest in pieces.\n\n" +
                "The trees buried the last of their magic in their acorns.\n\n" +
                "Recover them, reconnect the broken trunks, and bring the forest back to life.";
            RectTransform storyRect = storyText.rectTransform;
            storyRect.anchorMin = new Vector2(0.05f, 0.22f);
            storyRect.anchorMax = new Vector2(0.95f, 0.95f);
            storyRect.offsetMin = storyRect.offsetMax = Vector2.zero;

            titleObject.SetActive(false);
            instructionsObject.SetActive(false);
            startButton.SetActive(false);
            GameObject continueButton = CreateButton(story.transform, "Continue", Vector2.zero, () =>
            {
                story.SetActive(false);
                titleObject.SetActive(true);
                instructionsObject.SetActive(true);
                startButton.SetActive(true);
                if (speedSelector != null) speedSelector.SetActive(true);
            });
            RectTransform continueRect = continueButton.GetComponent<RectTransform>();
            continueRect.anchorMin = continueRect.anchorMax = new Vector2(0.5f, 0.11f);
            continueRect.anchoredPosition = Vector2.zero;
            continueRect.sizeDelta = new Vector2(310, 76);
            // Parent to the start menu so restarting directly cannot leave the story visible.
            // Keep the full-screen layout by stretching the start menu to the canvas.
            startMenuRect.anchorMin = Vector2.zero;
            startMenuRect.anchorMax = Vector2.one;
            startMenuRect.offsetMin = startMenuRect.offsetMax = Vector2.zero;
            story.transform.SetParent(startMenu.transform, false);

        }


        // =====================================
        // PAUSE MENU (built by PauseMenuView, starts hidden)
        // =====================================

        pauseView = PauseMenuView.Create(canvasObject.transform, this);
        pauseMenu = pauseView.gameObject;
    }


    // =========================================
    // Button Creator
    // =========================================

    GameObject CreateButton(
        Transform parent,
        string buttonText,
        Vector2 position,
        UnityEngine.Events.UnityAction action)
    {
        // Same rounded, animated buttons as the main menu.
        // Named "<text> Button" like before, so other scripts still
        // find them (InGameMenuExtras looks for "Restart Button").
        bool primary =
            buttonText == "Start Game" ||
            buttonText == "Continue" ||
            buttonText == "Restart";

        return GameUIStyle.MakeCenteredButton(
            parent, buttonText, position, action, primary);
    }
}