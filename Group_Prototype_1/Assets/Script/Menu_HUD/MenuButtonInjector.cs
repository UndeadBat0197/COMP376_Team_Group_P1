using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MenuButtonInjector : MonoBehaviour
{
    // Automatically runs in EVERY scene without needing to attach it manually
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoInject()
    {
        if (SceneManager.GetActiveScene().name == "Main_Menu")
            return;

        if (FindFirstObjectByType<MenuButtonInjector>() == null)
        {
            GameObject injectorObj = new GameObject("MenuButtonInjector_Auto");
            injectorObj.AddComponent<MenuButtonInjector>();
        }
    }

    IEnumerator Start()
    {
        // Wait one frame so GameManager.Start() finishes building Game UI Canvas
        yield return null;

        GameObject canvasObj = GameObject.Find("Game UI Canvas");
        if (canvasObj == null) yield break;

        // 1. Add Main Menu button to Pause Menu (if not already added)
        Transform pauseMenu = canvasObj.transform.Find("Pause Menu");
        // (The styled pause menu, PauseMenuView, already has one.)
        if (pauseMenu != null && pauseMenu.GetComponent<PauseMenuView>() == null &&
            pauseMenu.Find("Main Menu Button") == null)
        {
            CreateMenuButton(pauseMenu, "Main Menu", new Vector2(0, -240));
        }

        // 2. Add Main Menu button to Win Screen (if not already added)
        Transform winRestart = canvasObj.transform.Find("Restart Button");
        if (winRestart != null && canvasObj.transform.Find("Main Menu Button") == null)
        {
            GameObject winMenuBtn = CreateMenuButton(canvasObj.transform, "Main Menu", new Vector2(0, -150));
            winMenuBtn.SetActive(false);

            // Attach watcher to the active canvasObj so Update() keeps running
            ButtonVisibilitySync sync = canvasObj.AddComponent<ButtonVisibilitySync>();
            sync.targetToWatch = winRestart.gameObject;
            sync.buttonToControl = winMenuBtn;
        }
    }

    GameObject CreateMenuButton(Transform parent, string label, Vector2 position)
    {
        // Same rounded, animated style as the rest of the in-level menus.
        return GameUIStyle.MakeCenteredButton(parent, label, position, GoToMainMenu);
    }

    void GoToMainMenu()
    {
        GameUIStyle.ResetGameState();

        SceneLoader loader = FindFirstObjectByType<SceneLoader>();
        if (loader != null)
        {
            loader.ReturnToMainMenu();
        }
        else
        {
            SceneManager.LoadScene("Main_Menu");
        }
    }
}

public class ButtonVisibilitySync : MonoBehaviour
{
    public GameObject targetToWatch;
    public GameObject buttonToControl;

    void Update()
    {
        if (targetToWatch != null && buttonToControl != null &&
            buttonToControl.activeSelf != targetToWatch.activeSelf)
        {
            buttonToControl.SetActive(targetToWatch.activeSelf);
        }
    }
}
