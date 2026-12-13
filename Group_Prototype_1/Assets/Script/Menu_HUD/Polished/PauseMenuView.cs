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
    private ForestTutorialV2 tutorial;
    private string resultTitle;
    private System.Action resultAction;
    private int nextLevelIndex=-1;
    private Button nextLevelButton;
    private bool IsResult => !string.IsNullOrEmpty(resultTitle);

    private CanvasGroup group;
    private RectTransform card;
    private RectTransform mainPage;
    private RectTransform controlsPage;
    private TextMeshProUGUI progressLabel;
    private TextMeshProUGUI characterLabel;
    private Button resumeButton;
    private Button controlsBackButton;
    private Image fader;
    private RectTransform mainList;
    private RectTransform controlList;
    private bool swapping;
    public const string SharedPauseName = "Forest Pause Panel";
    private const float HeaderHeight = 268f;
    private const float MainListTop = 8f;
    private const float ControlsListTop = 58f;
    private const float BottomPadding = 34f;
    private const float FooterSpace = 78f;

    private bool leaving;
    private bool startMode;
    private TextMeshProUGUI rotationLabel;
    private Button slowerButton;
    private Button fasterButton;
    private bool HasRotation => !IsResult && game != null && game.HasThornRotationSelector;

    private const float CardWidth = 640f;

    // =====================================================
    // Build
    // =====================================================

    public static PauseMenuView Create(Transform canvas, GameManager game, bool startMode = false)
    {
        // Final levels use private names, so old start-menu skinning scripts
        // cannot find and replace the live shared card by its legacy name.
        string name = game != null && game.UsesUnifiedMenus
            ? (startMode ? "Forest Ready Panel" : SharedPauseName)
            : (startMode ? "Start Menu" : "Pause Menu");
        RectTransform root = GameUIStyle.Rect(name, canvas);
        GameUIStyle.Stretch(root);

        PauseMenuView view = root.gameObject.AddComponent<PauseMenuView>();
        view.game = game;
        view.startMode = startMode;
        view.Build(root);
        root.gameObject.SetActive(false);
        return view;
    }

    public static PauseMenuView CreateTutorial(Transform canvas, ForestTutorialV2 tutorial, bool startMode = false)
    {
        var root = GameUIStyle.Rect(startMode ? "Forest Ready Panel" : SharedPauseName, canvas);
        GameUIStyle.Stretch(root);
        var view = root.gameObject.AddComponent<PauseMenuView>();
        view.tutorial = tutorial; view.startMode = startMode;
        view.Build(root); root.gameObject.SetActive(false); return view;
    }

    public static PauseMenuView CreateResult(Transform canvas, string title, System.Action retry)
    {
        var root = GameUIStyle.Rect(title == "YOU DIED" ? "Forest Death Panel" : "Forest Victory Panel", canvas);
        GameUIStyle.Stretch(root);
        var view = root.gameObject.AddComponent<PauseMenuView>();
        view.resultTitle = title; view.resultAction = retry;
        if(title=="YOU WIN") {
            var active=SceneManager.GetActiveScene();
            if(string.Equals(active.name,"Mushroom_Walk_max",System.StringComparison.OrdinalIgnoreCase))
                view.resultTitle="GAME COMPLETE";
            else view.nextLevelIndex=FindNextLevel(active);
        }
        view.Build(root); root.gameObject.SetActive(false); return view;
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
        card.sizeDelta = new Vector2(CardWidth, HeaderHeight + BottomPadding);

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
        mainPage.offsetMax = new Vector2(0f, -HeaderHeight);
        BuildMainPage();

        controlsPage = GameUIStyle.Rect("Controls Page", card);
        GameUIStyle.Stretch(controlsPage);
        controlsPage.offsetMax = new Vector2(0f, -HeaderHeight);
        BuildControlsPage();
        controlsPage.gameObject.SetActive(false);
        FitCard(false);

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
            card, "Title", IsResult ? resultTitle : startMode ? "READY?" : "PAUSED", resultTitle=="GAME COMPLETE"?52f:84f, GameUIStyle.Cream, FontStyles.Bold);
        Place(title.rectTransform, 40f, 100f);
        title.characterSpacing = resultTitle=="GAME COMPLETE"?3f:14f;

        TextMeshProUGUI level = GameUIStyle.Label(
            card, "Level", LevelDisplayName().ToUpperInvariant(), 26f,
            GameUIStyle.Orange, FontStyles.Bold);
        Place(level.rectTransform, 140f, 36f);
        level.characterSpacing = 8f;

        string objective = IsResult ? (resultTitle == "YOU DIED" ? "Try again" : "Level completed") : tutorial != null ? "Collect acorns and reconnect the tree" : game != null ? game.ObjectiveText : "";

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
        list.anchoredPosition = new Vector2(0f, -MainListTop);
        list.sizeDelta = new Vector2(460f, 0f);
        mainList = list;

        VerticalLayoutGroup column = list.gameObject.AddComponent<VerticalLayoutGroup>();
        column.spacing = 12f;
        column.childAlignment = TextAnchor.UpperCenter;
        column.childControlWidth = false;
        column.childControlHeight = false;
        column.childForceExpandWidth = false;
        column.childForceExpandHeight = false;

        Vector2 size = new Vector2(440f, 66f);

        if (HasRotation) BuildRotationSelector(list);

        if(nextLevelIndex>=0)
            nextLevelButton=GameUIStyle.MakeButton(list,"Next Level Button","Next Level",size,NextLevel,true);
        resumeButton = GameUIStyle.MakeButton(
            list, IsResult ? "Retry Button" : startMode ? "Start Game Button" : "Resume Button",
            IsResult ? (resultTitle == "YOU DIED" ? "Try Again" : "Restart") : startMode ? "Start Game" : "Resume", size, Resume, nextLevelIndex<0);

        if (!startMode && !IsResult)
            GameUIStyle.MakeButton(list, "Restart Button", "Restart", size, Restart);
        if (!IsResult) GameUIStyle.MakeButton(list, "Controls Button", "Controls", size, ShowControls);
        GameUIStyle.MakeButton(list, "Main Menu Button", "Main Menu", size, MainMenu);

        if (GameUIStyle.CanQuit)
            GameUIStyle.MakeButton(list, "Quit Button", "Quit", size, Quit);

        if (!IsResult)
        {
            if (!startMode) Footer(mainPage, "Esc", "Resume");
            else Footer(mainPage, "Q/E or M1/M2", "Rotate");
        }
    }

    void BuildRotationSelector(Transform parent)
    {
        RectTransform strip = GameUIStyle.Rect("Rotation Speed", parent);
        strip.sizeDelta = new Vector2(440f, 76f);
        GameUIStyle.Panel(strip, GameUIStyle.WithAlpha(GameUIStyle.Chip, 0.72f));
        var heading = GameUIStyle.Label(strip, "Heading", "ROTATION SPEED", 19f, GameUIStyle.Muted, FontStyles.Bold);
        GameUIStyle.Center(heading.rectTransform, new Vector2(0f, 22f), new Vector2(260f, 24f));
        heading.characterSpacing = 2f;
        rotationLabel = GameUIStyle.Label(strip, "Duration", "", 24f, GameUIStyle.Cream, FontStyles.Bold);
        GameUIStyle.Center(rotationLabel.rectTransform, new Vector2(0f, -13f), new Vector2(210f, 32f));
        slowerButton = GameUIStyle.MakeButton(strip, "Slower Button", "Slower", new Vector2(112f, 38f), () => AdjustRotation(1f));
        fasterButton = GameUIStyle.MakeButton(strip, "Faster Button", "Faster", new Vector2(112f, 38f), () => AdjustRotation(-1f));
        GameUIStyle.Center((RectTransform)slowerButton.transform, new Vector2(-156f, -9f), new Vector2(112f, 38f));
        GameUIStyle.Center((RectTransform)fasterButton.transform, new Vector2(156f, -9f), new Vector2(112f, 38f));
        foreach (Button button in new[] { slowerButton, fasterButton })
        {
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            if (text != null) { text.fontSize = 17f; text.characterSpacing = 0f; }
        }
        RefreshRotationSelector();
    }

    void AdjustRotation(float delta)
    {
        if (leaving || !HasRotation) return;
        game.ChangeThornRotationSpeed(delta);
        RefreshRotationSelector();
    }

    void RefreshRotationSelector()
    {
        if (!HasRotation || rotationLabel == null) return;
        float duration = game.ThornHalfTurnDuration;
        rotationLabel.text = $"{duration:0.#} s / 180°";
        slowerButton.interactable = duration < 20f;
        fasterButton.interactable = duration > 3f;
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
        list.anchoredPosition = new Vector2(0f, -ControlsListTop);
        list.sizeDelta = new Vector2(480f, 0f);
        controlList = list;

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

    // Size each page to its actual visible content, not to a fixed menu height.
    // The layout groups retain the existing font/button sizes and spacing.
    static float FitList(RectTransform list)
    {
        if (list == null) return 0f;
        var layout = list.GetComponent<VerticalLayoutGroup>();
        float height = layout != null ? layout.padding.vertical : 0f;
        int count = 0;
        foreach (Transform child in list)
        {
            if (!child.gameObject.activeSelf || !(child is RectTransform rt)) continue;
            var element = rt.GetComponent<LayoutElement>();
            if (element != null && element.ignoreLayout) continue;
            if (count++ > 0 && layout != null) height += layout.spacing;
            height += rt.sizeDelta.y;
        }
        list.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        if (list.gameObject.activeInHierarchy)
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
        return height;
    }

    void FitCard(bool controls)
    {
        if (card == null) return;
        float bodyHeight;
        if (controls)
        {
            // Rows, gap, Back button (top at 82 + 66), and footer.
            bodyHeight = ControlsListTop + FitList(controlList) + 22f + 148f;
        }
        else
        {
            bodyHeight = MainListTop + FitList(mainList) + (IsResult ? BottomPadding : FooterSpace);
        }
        card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, HeaderHeight + bodyHeight);
    }

    bool CanAnimate => isActiveAndEnabled && card != null && group != null;

    // =====================================================
    // Showing
    // =====================================================

    void OnEnable()
    {
        if (card == null)
            return;

        leaving = false;
        swapping = false;
        StopAllCoroutines();
        group.interactable = true;

        if (fader != null)
            fader.color = new Color(0f, 0f, 0f, 0f);

        if (mainPage != null && controlsPage != null)
        {
            mainPage.gameObject.SetActive(true);
            controlsPage.gameObject.SetActive(false);
            CanvasGroup mainGroup = Group(mainPage);
            mainGroup.alpha = 1f;
            mainGroup.interactable = true;
            CanvasGroup controlsGroup = Group(controlsPage);
            controlsGroup.alpha = 1f;
            controlsGroup.interactable = true;
        }

        RefreshInfo();
        RefreshRotationSelector();
        FitCard(false);
        StartCoroutine(Intro());
        Select(nextLevelButton!=null?nextLevelButton:resumeButton);
    }

    void OnDisable()
    {
        // A menu can be hidden or torn down mid-animation on scene changes.
        StopAllCoroutines();
        swapping = false;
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
        if (!CanAnimate) yield break;

        group.alpha = 0f;
        card.localScale = Vector3.one * 0.9f;
        card.anchoredPosition = new Vector2(0f, -40f);

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            if (!CanAnimate) yield break;
            float k = t / duration;
            group.alpha = GameUIStyle.Smooth(k * 1.6f);

            float pop = GameUIStyle.EaseOutBack(k);
            card.localScale = Vector3.one * Mathf.LerpUnclamped(0.9f, 1f, pop);
            card.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(-40f, 0f, pop));
            yield return null;
        }

        if (!CanAnimate) yield break;
        ResetCard();
    }

    IEnumerator SwapPage(RectTransform from, RectTransform to, Selectable focus)
    {
        if (!CanAnimate || from == null || to == null) { swapping = false; yield break; }
        swapping = true;
        CanvasGroup fromGroup = Group(from);
        CanvasGroup toGroup = Group(to);
        const float half = 0.1f;

        fromGroup.interactable = false;

        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            if (!CanAnimate || fromGroup == null || toGroup == null) { swapping = false; yield break; }
            fromGroup.alpha = 1f - t / half;
            yield return null;
        }

        if (!CanAnimate || fromGroup == null || toGroup == null) { swapping = false; yield break; }
        from.gameObject.SetActive(false);
        fromGroup.alpha = 1f;
        fromGroup.interactable = true;

        to.gameObject.SetActive(true);
        FitCard(to == controlsPage);
        toGroup.alpha = 0f;
        Select(focus);

        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            if (!CanAnimate || toGroup == null) { swapping = false; yield break; }
            toGroup.alpha = t / half;
            yield return null;
        }

        if (CanAnimate && toGroup != null) toGroup.alpha = 1f;
        swapping = false;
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
        if (leaving || swapping)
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
        if (leaving) return;
        if (IsResult) { resultAction?.Invoke(); return; }
        if (tutorial != null) { tutorial.ResumeFromMenu(); return; }
        if (game != null) { if (startMode) game.StartGame(); else game.ResumeGame(); }
    }

    void Restart()
    {
        if (leaving) return;
        if (tutorial != null) tutorial.RestartFromMenu();
        else if (game != null) game.RestartGame();
    }

    void ShowControls()
    {
        if (leaving || swapping || !CanAnimate || controlsPage == null || controlsPage.gameObject.activeSelf)
            return;

        StopAllCoroutines();
        ResetCard();
        StartCoroutine(SwapPage(mainPage, controlsPage, controlsBackButton));
    }

    void ShowMain()
    {
        if (leaving || swapping || !CanAnimate || mainPage == null || mainPage.gameObject.activeSelf)
            return;

        StopAllCoroutines();
        ResetCard();
        StartCoroutine(SwapPage(controlsPage, mainPage, resumeButton));
    }

    void ResetCard()
    {
        if (!CanAnimate) return;
        group.alpha = 1f;
        card.localScale = Vector3.one;
        card.anchoredPosition = Vector2.zero;
    }

    static int FindNextLevel(Scene active)
    {
        string target=string.Equals(active.name,"Level-Tutorial-v2-narges",System.StringComparison.OrdinalIgnoreCase)?"Level-ThornFinal-narges":
            string.Equals(active.name,"Level-ThornFinal-narges",System.StringComparison.OrdinalIgnoreCase)?"Mushroom_Walk_max":null;
        if(target==null) return -1;
        string folder=System.IO.Path.GetDirectoryName(active.path)?.Replace('\\','/');
        int fallback=-1, matches=0;
        for(int i=0;i<SceneManager.sceneCountInBuildSettings;i++) {
            string path=SceneUtility.GetScenePathByBuildIndex(i);
            if(!string.Equals(System.IO.Path.GetFileNameWithoutExtension(path),target,System.StringComparison.OrdinalIgnoreCase)) continue;
            if(string.Equals(System.IO.Path.GetDirectoryName(path)?.Replace('\\','/'),folder,System.StringComparison.OrdinalIgnoreCase)) return i;
            fallback=i; matches++;
        }
        if(matches==1)return fallback;
        Debug.LogWarning("Next Level: add the intended "+target+" scene to the active Build Profile (avoid ambiguous duplicates).");
        return -1;
    }
    void NextLevel()
    {
        if(leaving || nextLevelIndex<0 || !CanAnimate) return;
        StartCoroutine(LoadNextLevel());
    }
    IEnumerator LoadNextLevel()
    {
        leaving=true;
        group.interactable=false;
        var label=nextLevelButton!=null?nextLevelButton.GetComponentInChildren<TextMeshProUGUI>():null;
        if(label!=null)label.text="Loading...";
        PlayerPrefs.DeleteKey("SkipStartMenu");
        PlayerPrefs.Save();
        // Keep the result card visible while loading, instead of fading to black.
        yield return null;
        var operation=SceneManager.LoadSceneAsync(nextLevelIndex,LoadSceneMode.Single);
        if(operation==null) {
            leaving=false; group.interactable=true;
            if(label!=null) label.text="Next Level";
            yield break;
        }
        // Unpause after the new scene activates; its own start menu will pause it.
        // The departing scene's tutorial OnDestroy and incoming GameManager
        // initialize the clock, so do not unfreeze gameplay behind this card.
        while(!operation.isDone) yield return null;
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
        if (!CanAnimate || fader == null) yield break;
        leaving = true;
        group.interactable = false;

        const float duration = 0.3f;

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            if (!CanAnimate || fader == null) yield break;
            fader.color = new Color(0f, 0f, 0f, GameUIStyle.Smooth(t / duration));
            yield return null;
        }

        if (!CanAnimate || fader == null) yield break;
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
            case "Level-Tutorial-v2-narges": return "Tutorial";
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

        string text = tutorial != null ? "WASD - Move\nSpace - Jump\nQ / E / M1 / M2 - Rotate\nESC - Pause" : game != null ? game.ControlsText : "WASD - Move\nESC - Pause";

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
