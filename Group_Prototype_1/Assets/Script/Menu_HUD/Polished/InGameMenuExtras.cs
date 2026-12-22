using System.Collections;
using UnityEngine;
using TMPro;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Adds the missing ways out of a level, without changing GameManager:
///
///  - Pause menu (Esc):  "Main Menu" and "Quit" under Resume / Restart
///                       (only for an old-style pause menu; PauseMenuView
///                       already has them)
///  - Win screen:        "Main Menu" and "Quit" under Restart
///  - Death screen:      "Try Again", "Main Menu", "Quit" when the
///                       player's health runs out or it falls off
///                       the level
///
/// It adds itself to every level automatically (any scene with a
/// GameManager), so nothing has to be placed in the scenes.
/// </summary>
[DefaultExecutionOrder(-50)]
public class InGameMenuExtras : MonoBehaviour
{
    private const string MenuSceneName = "Main_Menu";
    private const string CanvasName = "Game UI Canvas";

    private GameObject pauseMenu;
    private GameObject winRestartButton;
    private GameObject winMainMenuButton;
    private GameObject winQuitButton;
    private GameObject deathScreen;
    private PlayerHealth health;
    private Transform player;
    private bool deathShown;
    private bool restartOnRetry;
    private bool ready;

    // GameManager restarts the level by itself below y = -45. Catching
    // the fall a little earlier lets the death screen show first.
    private const float FallDeathY = -40f;

    // =====================================================
    // Automatic set-up
    // =====================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AfterFirstScene()
    {
        EnsureInScene(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureInScene(scene);
    }

    static void EnsureInScene(Scene scene)
    {
        if (scene.name == MenuSceneName)
            return;

        if (FindFirstObjectByType<GameManager>() == null)
            return;

        if (FindFirstObjectByType<InGameMenuExtras>() != null)
            return;

        new GameObject("InGameMenuExtras").AddComponent<InGameMenuExtras>();
    }

    IEnumerator Start()
    {
        // GameManager builds its canvas in Start; wait until it exists.
        yield return null;
        yield return null;

        bool unified = GameManager.Instance != null && GameManager.Instance.UsesUnifiedMenus;
        GameObject canvas = GameObject.Find(unified ? GameManager.UnifiedCanvasName : CanvasName);

        if (canvas == null)
            yield break;

        Transform canvasT = canvas.transform;

        // ---- pause menu ----
        Transform pause = canvasT.Find(unified ? PauseMenuView.SharedPauseName : "Pause Menu");

        if (pause != null)
        {
            pauseMenu = pause.gameObject;
        }

        // The styled pause menu (PauseMenuView) already has these.
        if (pause != null && pause.GetComponent<PauseMenuView>() == null)
        {
            if (pause.Find("Main Menu Button") == null)
            {
                CreateButton(pause, "Main Menu",
                    new Vector2(0f, -240f), GoToMainMenu);
            }

            if (CanQuit() && pause.Find("Quit Button") == null)
            {
                CreateButton(pause, "Quit",
                    new Vector2(0f, -320f), QuitGame);
            }
        }

        // ---- win screen ----
        Transform winRestart = canvasT.Find("Restart Button");

        if (winRestart != null && (GameManager.Instance == null || !GameManager.Instance.UsesUnifiedMenus))
        {
            winRestartButton = winRestart.gameObject;

            Transform existing = canvasT.Find("Main Menu Button");

            winMainMenuButton = existing != null
                ? existing.gameObject
                : CreateButton(canvasT, "Main Menu",
                    new Vector2(0f, -150f), GoToMainMenu);

            if (CanQuit())
            {
                winQuitButton = CreateButton(canvasT, "Quit",
                    new Vector2(0f, -230f), QuitGame);
            }

            SyncWinButtons();
        }

        // ---- death screen ----
        BuildDeathScreen(canvasT);

        health = FindFirstObjectByType<PlayerHealth>();

        if (health != null)
        {
            if (GameManager.Instance != null && GameManager.Instance.UsesUnifiedMenus && health.onDeath == PlayerHealth.DeathAction.ReloadScene)
                health.onDeath = PlayerHealth.DeathAction.Nothing; // Retry reloads when still dead.
            if (health.onDied == null)
                health.onDied = new UnityEvent();

            health.onDied.AddListener(OnPlayerDied);
        }

        GameObject playerObject = GameObject.Find("Third Person Player");

        if (playerObject != null)
            player = playerObject.transform;

        ready = true;
    }

    void Update()
    {
        // Fell off the level (only while the game is actually running).
        if (ready && !deathShown && player != null &&
            Time.timeScale > 0f && player.position.y < FallDeathY)
        {
            // Respawn at the saved checkpoint instead of restarting the
            // whole level; only restart if there is no health to kill.
            if (health != null && !health.IsDead)
                health.Kill();
            else
                ShowDeathScreen(true);
        }
    }

    void OnDestroy()
    {
        if (health != null && health.onDied != null)
            health.onDied.RemoveListener(OnPlayerDied);
    }

    void LateUpdate()
    {
        SyncWinButtons();

        if (!deathShown)
            return;

        // Esc should not open the pause menu on top of the death screen.
        if (pauseMenu != null && pauseMenu.activeSelf &&
            GameManager.Instance != null)
        {
            GameManager.Instance.ResumeGame();
        }

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void SyncWinButtons()
    {
        if (winRestartButton == null)
            return;

        bool show = winRestartButton.activeSelf;

        if (winMainMenuButton != null && winMainMenuButton.activeSelf != show)
            winMainMenuButton.SetActive(show);

        if (winQuitButton != null && winQuitButton.activeSelf != show)
            winQuitButton.SetActive(show);
    }

    // =====================================================
    // Death
    // =====================================================

    void OnPlayerDied()
    {
        // That mode reloads the level by itself straight away.
        if (health != null &&
            health.onDeath == PlayerHealth.DeathAction.ReloadScene)
            return;

        ShowDeathScreen(false);
    }

    void ShowDeathScreen(bool restartLevelOnRetry)
    {
        if (deathScreen == null || deathShown)
            return;

        deathShown = true;
        restartOnRetry = restartLevelOnRetry;
        deathScreen.SetActive(true);
        deathScreen.transform.SetAsLastSibling();

        // Focus "Try Again" so Enter / a gamepad works straight away.
        Transform retry = deathScreen.transform.Find("Try Again Button");
        if (retry != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(retry.gameObject);

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void TryAgain()
    {
        deathShown = false;

        if (deathScreen != null)
            deathScreen.SetActive(false);

        // After losing all health, PlayerHealth has normally respawned
        // the player already. After a fall, or if it is set to do nothing
        // on death, restart the level instead.
        bool stillDead = health != null && health.IsDead;

        if ((restartOnRetry || stillDead) && GameManager.Instance != null)
        {
            GameManager.Instance.RestartGame();
            return;
        }

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void BuildDeathScreen(Transform canvas)
    {
        if (GameManager.Instance != null && GameManager.Instance.UsesUnifiedMenus)
        {
            deathScreen = PauseMenuView.CreateResult(canvas, "YOU DIED", TryAgain).gameObject;
            return;
        }
        deathScreen = new GameObject("Death Screen", typeof(RectTransform));
        deathScreen.transform.SetParent(canvas, false);

        RectTransform rect = (RectTransform)deathScreen.transform;
        GameUIStyle.Stretch(rect);

        // Dark red wash over the game, darker at the edges.
        Image dim = deathScreen.AddComponent<Image>();
        dim.color = new Color(0.10f, 0.02f, 0.03f, 0.72f);

        RectTransform edges = GameUIStyle.Rect("Vignette", rect);
        GameUIStyle.Stretch(edges);
        Image vignette = edges.gameObject.AddComponent<Image>();
        vignette.sprite = GameUIStyle.Vignette;
        vignette.color = new Color(0f, 0f, 0f, 0.75f);
        vignette.raycastTarget = false;

        TextMeshProUGUI title = GameUIStyle.Label(
            rect, "Title", "YOU DIED", 110f, GameUIStyle.Danger,
            FontStyles.Bold);
        title.characterSpacing = 16f;
        GameUIStyle.Center(title.rectTransform,
            new Vector2(0f, 170f), new Vector2(1000f, 140f));

        TextMeshProUGUI hint = GameUIStyle.Label(
            rect, "Hint", "Shake it off and try again!", 30f,
            GameUIStyle.Cream);
        GameUIStyle.Center(hint.rectTransform,
            new Vector2(0f, 90f), new Vector2(1000f, 44f));

        GameUIStyle.MakeCenteredButton(deathScreen.transform, "Try Again",
            new Vector2(0f, -10f), TryAgain, true, 380f, 68f);

        GameUIStyle.MakeCenteredButton(deathScreen.transform, "Main Menu",
            new Vector2(0f, -92f), GoToMainMenu, false, 380f, 68f);

        if (CanQuit())
        {
            GameUIStyle.MakeCenteredButton(deathScreen.transform, "Quit",
                new Vector2(0f, -174f), QuitGame, false, 380f, 68f);
        }

        deathScreen.SetActive(false);
    }

    // =====================================================
    // Actions
    // =====================================================

    void GoToMainMenu()
    {
        GameUIStyle.LoadMainMenu();
    }

    void QuitGame()
    {
        GameUIStyle.QuitGame();
    }

    static bool CanQuit()
    {
        return GameUIStyle.CanQuit;
    }

    // Same look as the buttons GameManager makes.
    static GameObject CreateButton(
        Transform parent, string label, Vector2 position, UnityAction action)
    {
        return GameUIStyle.MakeCenteredButton(parent, label, position, action);
    }
}
