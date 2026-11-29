using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The in-level pause menu (Esc), in the same style as the main menu:
/// the game dims behind a card that pops in, showing the level, the
/// goal, progress and who you are playing as, with
///
///     Resume / Restart / Controls / Main Menu / Quit
///
/// "Controls" swaps the buttons for a list of keys. Esc goes back from
/// there, and resumes from the main list.
///
/// GameManager builds it in CreateUI(); it is the "Pause Menu" object
/// GameManager turns on and off. Nothing needs placing in the scenes.
/// </summary>
public class PauseMenuView : MonoBehaviour
{
    private GameManager game;

    private CanvasGroup group;
    private RectTransform card;
    private RectTransform mainPage;
    private RectTransform controlsPage;
    private TextMeshProUGUI progressLabel;
    private TextMeshProUGUI characterLabel;
    private Button resumeButton;
    private Button controlsBackButton;
    private Image fader;

    private bool leaving;

    private const float CardWidth = 640f;

    // =====================================================
    // Build
    // =====================================================

    public static PauseMenuView Create(Transform canvas, GameManager game)
    {
        RectTransform root = GameUIStyle.Rect("Pause Menu", canvas);
        GameUIStyle.Stretch(root);

        PauseMenuView view = root.gameObject.AddComponent<PauseMenuView>();
        view.game = game;
        view.Build(root);
        root.gameObject.SetActive(false);
        return view;
    }

    void Build(RectTransform root)
    {
        group = root.gameObject.AddComponent<CanvasGroup>();

        // ---- backdrop: dim the game, darker at the edges ----
        RectTransform dim = GameUIStyle.Rect("Dim", root);
        GameUIStyle.Stretch(dim);
        GameUIStyle.Panel(dim, GameUIStyle.WithAlpha(GameUIStyle.Ink, 0.62f), false, true);

        RectTransform edges = GameUIStyle.Rect("Vignette", root);
        GameUIStyle.Stretch(edges);
        Image vignette = edges.gameObject.AddComponent<Image>();
        vignette.sprite = GameUIStyle.Vignette;
        vignette.color = GameUIStyle.WithAlpha(Color.black, 0.7f);
        vignette.raycastTarget = false;

        // ---- the card ----
        card = GameUIStyle.Rect("Card", root);
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
        card.sizeDelta = new Vector2(CardWidth, 760f);

        // Soft shadow, then the card itself with a thin edge.
        RectTransform shadow = GameUIStyle.Rect("Shadow", card);
        GameUIStyle.Stretch(shadow);
        shadow.offsetMin = new Vector2(-6f, -14f);
        shadow.offsetMax = new Vector2(6f, -2f);
        GameUIStyle.Panel(shadow, new Color(0f, 0f, 0f, 0.45f));

        RectTransform body = GameUIStyle.Rect("Body", card);
        GameUIStyle.Stretch(body);
        GameUIStyle.Panel(body, GameUIStyle.WithAlpha(GameUIStyle.CardBg, 0.97f), true, true)
            .pixelsPerUnitMultiplier = 0.6f;

        RectTransform edge = GameUIStyle.Rect("Edge", card);
        GameUIStyle.Stretch(edge);
        Image ring = edge.gameObject.AddComponent<Image>();
        ring.sprite = GameUIStyle.RoundedRing;
        ring.type = Image.Type.Sliced;
        ring.pixelsPerUnitMultiplier = 0.6f;
        ring.color = GameUIStyle.WithAlpha(GameUIStyle.CardEdge, 0.9f);
        ring.raycastTarget = false;

        // Orange tab on top of the card.
        RectTransform tab = GameUIStyle.Rect("Accent", card);
        tab.anchorMin = tab.anchorMax = tab.pivot = new Vector2(0.5f, 1f);
        tab.anchoredPosition = new Vector2(0f, 8f);
        tab.sizeDelta = new Vector2(150f, 16f);
        GameUIStyle.Panel(tab, GameUIStyle.Orange).pixelsPerUnitMultiplier = 3f;

        BuildHeader();

        mainPage = GameUIStyle.Rect("Main Page", card);
        GameUIStyle.Stretch(mainPage);
        mainPage.offsetMax = new Vector2(0f, -268f);
        BuildMainPage();

        controlsPage = GameUIStyle.Rect("Controls Page", card);
        GameUIStyle.Stretch(controlsPage);
        controlsPage.offsetMax = new Vector2(0f, -268f);
        BuildControlsPage();
        controlsPage.gameObject.SetActive(false);

        // Black fade used when leaving for the main menu.
        RectTransform fade = GameUIStyle.Rect("Fader", root);
        GameUIStyle.Stretch(fade);
        fader = fade.gameObject.AddComponent<Image>();
        fader.color = new Color(0f, 0f, 0f, 0f);
        fader.raycastTarget = false;
    }

    void BuildHeader()
    {
        TextMeshProUGUI title = GameUIStyle.Label(
            card, "Title", "PAUSED", 84f, GameUIStyle.Cream, FontStyles.Bold);
        Place(title.rectTransform, 40f, 100f);
        title.characterSpacing = 14f;

        TextMeshProUGUI level = GameUIStyle.Label(
            card, "Level", LevelDisplayName().ToUpperInvariant(), 26f,
            GameUIStyle.Orange, FontStyles.Bold);
        Place(level.rectTransform, 140f, 36f);
        level.characterSpacing = 8f;

        string objective = game != null ? game.ObjectiveText : "";

        TextMeshProUGUI goal = GameUIStyle.Label(
            card, "Objective", objective, 24f, GameUIStyle.Muted);
        Place(goal.rectTransform, 180f, 32f);

        // Two little chips: progress and the character.
        RectTransform chips = GameUIStyle.Rect("Chips", card);
        Place(chips, 222f, 44f);

        HorizontalLayoutGroup row = chips.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 12f;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;

        progressLabel = ChipLabel(chips, "Progress Chip", GameUIStyle.Leaf);
        characterLabel = ChipLabel(chips, "Character Chip", GameUIStyle.Orange);
    }

    TextMeshProUGUI ChipLabel(Transform parent, string name, Color dot)
    {
        RectTransform chip = GameUIStyle.Rect(name, parent);
        GameUIStyle.Panel(chip, GameUIStyle.Chip);

        HorizontalLayoutGroup row = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.padding = new RectOffset(16, 20, 6, 6);
        row.spacing = 10f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;

        RectTransform marker = GameUIStyle.Rect("Dot", chip);
        GameUIStyle.Panel(marker, dot).pixelsPerUnitMultiplier = 3f;
        LayoutElement markerSize = marker.gameObject.AddComponent<LayoutElement>();
        markerSize.preferredWidth = 14f;
        markerSize.preferredHeight = 14f;

        TextMeshProUGUI label = GameUIStyle.Label(
            chip, "Text", "", 22f, GameUIStyle.Cream, FontStyles.Bold,
            TextAlignmentOptions.Left);

        return label;
    }

    void BuildMainPage()
    {
        RectTransform list = GameUIStyle.Rect("Buttons", mainPage);
        list.anchorMin = list.anchorMax = list.pivot = new Vector2(0.5f, 1f);
        list.anchoredPosition = new Vector2(0f, -8f);
        list.sizeDelta = new Vector2(460f, 420f);

        VerticalLayoutGroup column = list.gameObject.AddComponent<VerticalLayoutGroup>();
        column.spacing = 12f;
        column.childAlignment = TextAnchor.UpperCenter;
        column.childControlWidth = false;
        column.childControlHeight = false;
        column.childForceExpandWidth = false;
        column.childForceExpandHeight = false;

        Vector2 size = new Vector2(440f, 66f);

        resumeButton = GameUIStyle.MakeButton(
            list, "Resume Button", "Resume", size, Resume, true);

        GameUIStyle.MakeButton(list, "Restart Button", "Restart", size, Restart);
        GameUIStyle.MakeButton(list, "Controls Button", "Controls", size, ShowControls);
        GameUIStyle.MakeButton(list, "Main Menu Button", "Main Menu", size, MainMenu);

        if (GameUIStyle.CanQuit)
            GameUIStyle.MakeButton(list, "Quit Button", "Quit", size, Quit);

        Footer(mainPage, "Esc", "Resume");
    }

    void BuildControlsPage()
    {
        TextMeshProUGUI heading = GameUIStyle.Label(
            controlsPage, "Heading", "CONTROLS", 30f, GameUIStyle.Cream, FontStyles.Bold);
        heading.characterSpacing = 10f;
        RectTransform h = heading.rectTransform;
        h.anchorMin = h.anchorMax = h.pivot = new Vector2(0.5f, 1f);
        h.anchoredPosition = new Vector2(0f, -4f);
        h.sizeDelta = new Vector2(CardWidth, 40f);

        RectTransform list = GameUIStyle.Rect("Rows", controlsPage);
        list.anchorMin = list.anchorMax = list.pivot = new Vector2(0.5f, 1f);
        list.anchoredPosition = new Vector2(0f, -58f);
        list.sizeDelta = new Vector2(480f, 300f);

        VerticalLayoutGroup column = list.gameObject.AddComponent<VerticalLayoutGroup>();
        column.spacing = 8f;
        column.childAlignment = TextAnchor.UpperCenter;
        column.childControlWidth = true;
        column.childControlHeight = false;
        column.childForceExpandWidth = true;
        column.childForceExpandHeight = false;

        foreach (KeyValuePair<string, string> control in ControlList())
            ControlRow(list, control.Key, control.Value);

        controlsBackButton = GameUIStyle.MakeButton(
            controlsPage, "Back Button", "Back", new Vector2(440f, 66f), ShowMain, true);
        RectTransform b = (RectTransform)controlsBackButton.transform;
        b.anchorMin = b.anchorMax = b.pivot = new Vector2(0.5f, 0f);
        b.anchoredPosition = new Vector2(0f, 82f);

        Footer(controlsPage, "Esc", "Back");
    }

    void ControlRow(Transform parent, string keys, string action)
    {
        RectTransform row = GameUIStyle.Rect("Row " + action, parent);
        row.sizeDelta = new Vector2(480f, 42f);

        GameUIStyle.Panel(row, GameUIStyle.WithAlpha(GameUIStyle.Chip, 0.45f));

        RectTransform keyGroup = GameUIStyle.Rect("Keys", row);
        keyGroup.anchorMin = new Vector2(0f, 0f);
        keyGroup.anchorMax = new Vector2(0.5f, 1f);
        keyGroup.offsetMin = new Vector2(10f, 4f);
        keyGroup.offsetMax = new Vector2(0f, -4f);

        HorizontalLayoutGroup keyRow = keyGroup.gameObject.AddComponent<HorizontalLayoutGroup>();
        keyRow.spacing = 6f;
        keyRow.childAlignment = TextAnchor.MiddleLeft;
        keyRow.childControlWidth = false;
        keyRow.childControlHeight = false;
        keyRow.childForceExpandWidth = false;
        keyRow.childForceExpandHeight = false;

        foreach (string key in keys.Split('/'))
        {
            string k = key.Trim();
            if (k.Length > 0)
                GameUIStyle.KeyCap(keyGroup, k, 32f);
        }

        TextMeshProUGUI label = GameUIStyle.Label(
            row, "Action", action, 24f, GameUIStyle.Cream, FontStyles.Normal,
            TextAlignmentOptions.Right);
        RectTransform l = label.rectTransform;
        l.anchorMin = new Vector2(0.5f, 0f);
        l.anchorMax = new Vector2(1f, 1f);
        l.offsetMin = Vector2.zero;
        l.offsetMax = new Vector2(-18f, 0f);
    }

    void Footer(Transform page, string key, string action)
    {
        RectTransform footer = GameUIStyle.Rect("Footer", page);
        footer.anchorMin = footer.anchorMax = footer.pivot = new Vector2(0.5f, 0f);
        footer.anchoredPosition = new Vector2(0f, 24f);
        footer.sizeDelta = new Vector2(CardWidth, 36f);

        HorizontalLayoutGroup row = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 10f;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = false;
        row.childControlHeight = false;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;

        GameUIStyle.KeyCap(footer, key, 30f);

        TextMeshProUGUI text = GameUIStyle.Label(
            footer, "Text", action, 20f, GameUIStyle.Muted);
        text.rectTransform.sizeDelta = new Vector2(120f, 30f);
        text.alignment = TextAlignmentOptions.Left;
    }

    /// <summary>Full-width strip of the card, "top" units below its top edge.</summary>
    void Place(RectTransform rt, float top, float height)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -top);
        rt.sizeDelta = new Vector2(CardWidth - 40f, height);
    }

    // =====================================================
    // Showing
    // =====================================================

    void OnEnable()
    {
        if (card == null)
            return;

        leaving = false;

        if (fader != null)
            fader.color = new Color(0f, 0f, 0f, 0f);

        if (mainPage != null && controlsPage != null)
        {
            mainPage.gameObject.SetActive(true);
            controlsPage.gameObject.SetActive(false);
        }

        RefreshInfo();
        StopAllCoroutines();
        StartCoroutine(Intro());
        Select(resumeButton);
    }

    void OnDisable()
    {
        // Do not leave a hidden button selected while playing.
        if (EventSystem.current != null &&
            EventSystem.current.currentSelectedGameObject != null &&
            EventSystem.current.currentSelectedGameObject.transform.IsChildOf(transform))
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    void RefreshInfo()
    {
        if (progressLabel != null)
        {
            string progress = game != null ? game.ProgressText : "";
            progressLabel.text = progress;
            progressLabel.transform.parent.gameObject.SetActive(
                !string.IsNullOrEmpty(progress));
        }

        if (characterLabel != null)
            characterLabel.text = "Playing as " + CharacterName();
    }

    IEnumerator Intro()
    {
        const float duration = 0.28f;

        group.alpha = 0f;
        card.localScale = Vector3.one * 0.9f;
        card.anchoredPosition = new Vector2(0f, -40f);

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float k = t / duration;
            group.alpha = GameUIStyle.Smooth(k * 1.6f);

            float pop = GameUIStyle.EaseOutBack(k);
            card.localScale = Vector3.one * Mathf.LerpUnclamped(0.9f, 1f, pop);
            card.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(-40f, 0f, pop));
            yield return null;
        }

        group.alpha = 1f;
        card.localScale = Vector3.one;
        card.anchoredPosition = Vector2.zero;
    }

    IEnumerator SwapPage(RectTransform from, RectTransform to, Selectable focus)
    {
        CanvasGroup fromGroup = Group(from);
        CanvasGroup toGroup = Group(to);
        const float half = 0.1f;

        fromGroup.interactable = false;

        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            fromGroup.alpha = 1f - t / half;
            yield return null;
        }

        from.gameObject.SetActive(false);
        fromGroup.alpha = 1f;
        fromGroup.interactable = true;

        to.gameObject.SetActive(true);
        toGroup.alpha = 0f;
        Select(focus);

        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            toGroup.alpha = t / half;
            yield return null;
        }

        toGroup.alpha = 1f;
    }

    static CanvasGroup Group(RectTransform rt)
    {
        CanvasGroup g = rt.GetComponent<CanvasGroup>();
        return g != null ? g : rt.gameObject.AddComponent<CanvasGroup>();
    }

    static void Select(Selectable selectable)
    {
        if (selectable == null || EventSystem.current == null)
            return;

        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(selectable.gameObject);
    }

    // =====================================================
    // Buttons
    // =====================================================

    /// <summary>
    /// Called by GameManager when Esc is pressed while paused.
    /// Returns true if it went back a page instead of resuming.
    /// </summary>
    public bool HandleBack()
    {
        if (leaving)
            return true;

        if (controlsPage != null && controlsPage.gameObject.activeSelf)
        {
            ShowMain();
            return true;
        }

        return false;
    }

    void Resume()
    {
        if (!leaving && game != null)
            game.ResumeGame();
    }

    void Restart()
    {
        if (!leaving && game != null)
            game.RestartGame();
    }

    void ShowControls()
    {
        if (leaving || controlsPage.gameObject.activeSelf)
            return;

        StopAllCoroutines();
        ResetCard();
        StartCoroutine(SwapPage(mainPage, controlsPage, controlsBackButton));
    }

    void ShowMain()
    {
        if (leaving || mainPage.gameObject.activeSelf)
            return;

        StopAllCoroutines();
        ResetCard();
        StartCoroutine(SwapPage(controlsPage, mainPage, resumeButton));
    }

    void ResetCard()
    {
        group.alpha = 1f;
        card.localScale = Vector3.one;
        card.anchoredPosition = Vector2.zero;
    }

    void MainMenu()
    {
        if (leaving)
            return;

        StopAllCoroutines();
        ResetCard();
        StartCoroutine(FadeOutThen(GameUIStyle.LoadMainMenu));
    }

    void Quit()
    {
        if (leaving)
            return;

        GameUIStyle.QuitGame();
    }

    IEnumerator FadeOutThen(System.Action action)
    {
        leaving = true;
        group.interactable = false;

        const float duration = 0.3f;

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            fader.color = new Color(0f, 0f, 0f, GameUIStyle.Smooth(t / duration));
            yield return null;
        }

        fader.color = Color.black;
        group.interactable = true;
        action();
    }

    // =====================================================
    // Text
    // =====================================================

    /// <summary>Name shown for the current level.</summary>
    static string LevelDisplayName()
    {
        string scene = SceneManager.GetActiveScene().name;

        switch (scene)
        {
            case "Tree_Level": return "The Trunk";
            case "GetOver_level_2_by max": return "The Wall";
            case "Level_Thorn_Maze": return "Thorn Maze";
            case "Rotation_test_scene": return "Rotation Lab";
            case "Level-ThornFinal-narges": return "Thorn Trunks";
            case "Level-platformerFinal-narges": return "Acorn Platformer";
            case "Mushroom_Walk_max": return "Mushroom Walk";
        }

        string name = scene.Replace("_", " ").Replace("-", " ");
        return name.Trim();
    }

    static string CharacterName()
    {
        PlayerCharacterSwitcher switcher =
            FindFirstObjectByType<PlayerCharacterSwitcher>();

        string id = switcher != null && !string.IsNullOrEmpty(switcher.ActiveId)
            ? switcher.ActiveId
            : CharacterSelection.SelectedId;

        return string.IsNullOrEmpty(id) ? "Fox" : id;
    }

    /// <summary>
    /// Keys and what they do, from GameManager's instructions
    /// ("WASD - Move" lines), with Run added (Shift works everywhere).
    /// </summary>
    List<KeyValuePair<string, string>> ControlList()
    {
        List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();

        string text = game != null ? game.ControlsText : "WASD - Move\nESC - Pause";

        foreach (string raw in text.Split('\n'))
        {
            int dash = raw.IndexOf(" - ");
            if (dash <= 0)
                continue;

            string keys = raw.Substring(0, dash).Trim();
            string action = raw.Substring(dash + 3).Trim();

            if (keys.ToUpperInvariant() == "ESC")
                keys = "Esc";

            list.Add(new KeyValuePair<string, string>(keys, action));

            if (action == "Move")
                list.Add(new KeyValuePair<string, string>("Shift", "Run (hold)"));
        }

        return list;
    }
}
