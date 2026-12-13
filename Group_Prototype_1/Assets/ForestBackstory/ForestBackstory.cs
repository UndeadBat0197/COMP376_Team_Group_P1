using UnityEngine;
using UnityEngine.SceneManagement;

// Isolated story scene: four visual-only tableaux and one camera.
// No player, hazards, physics, Cinemachine, or gameplay scripts are required.
public sealed class ForestBackstory : MonoBehaviour
{
    public Camera view;
    public Light sun;
    public GameObject[] tableaux;
    public Transform turningTrunk;
    public Transform[] growingThorns;
    public Transform acorn;
    [Tooltip("The existing tutorial scene. The installer disables its old story page, not the Start Game panel.")]
    public string tutorialScene = "Assets/Scenes/Level-Tutorial-v2-narges.unity";
    [Range(1, 4)] public int previewSlide = 1;

    static readonly string[] Lines = {
        "The humans came for timber,\nunaware of what lived within the forest.",
        "As they cut the trees apart, the severed trunks began to turn,\nand thorns grew from within.",
        "The humans fled, leaving the forest in pieces.",
        "The trees buried the last of their magic in their acorns.\nRecover them, reconnect the broken trunks, and bring the forest back to life."
    };
    static readonly float[] ShotSeconds = { 12f, 7.5f, 9f, 9f };
    int slide;
    float shotTime;
    bool ready, loading;
    string loadError;
    Quaternion baseRotation;
    Vector3[] thornScales;
    GUIStyle storyStyle, buttonStyle, smallStyle, errorStyle;

    void Awake()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (!view || !sun || tableaux == null || tableaux.Length != 4)
        {
            Debug.LogError("Forest backstory: expected camera, light and four tableaux.", this);
            enabled = false;
            return;
        }
        foreach (var group in tableaux)
            if (!group) { Debug.LogError("Forest backstory: missing tableau.", this); enabled = false; return; }
        if (turningTrunk) baseRotation = turningTrunk.localRotation;
        thornScales = new Vector3[growingThorns == null ? 0 : growingThorns.Length];
        for (int i = 0; i < thornScales.Length; i++)
            if (growingThorns[i]) thornScales[i] = growingThorns[i].localScale;
        ready = true;
        ShowSlide(Mathf.Clamp(previewSlide - 1, 0, 3));
    }

    void Update()
    {
        if (!ready || loading) return;
        shotTime += Time.unscaledDeltaTime;
        AnimateShot();
        // Match the project's keyboard support, including new-input-only projects.
#if ENABLE_INPUT_SYSTEM
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Advance();
            else if (keyboard.leftArrowKey.wasPressedThisFrame) Back();
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Advance();
        else if (Input.GetKeyDown(KeyCode.LeftArrow)) Back();
#endif
    }

    public void ShowSlide(int index)
    {
        if (!ready || loading) return;
        slide = Mathf.Clamp(index, 0, Lines.Length - 1);
        shotTime = 0;
        loadError = null;
        for (int i = 0; i < tableaux.Length; i++) tableaux[i].SetActive(i == slide);
        if (turningTrunk) turningTrunk.localRotation = baseRotation;
        for (int i = 0; i < thornScales.Length; i++)
        {
            if (!growingThorns[i]) continue;
            growingThorns[i].localScale = thornScales[i];
            growingThorns[i].gameObject.SetActive(false);
        }
        view.orthographic = slide == 2;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = new Color(.075f, .13f, .12f);
        view.nearClipPlane = .1f;
        view.farClipPlane = 400f;
        RenderSettings.fog = slide != 2;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.10f, .17f, .16f);
        RenderSettings.fogStartDistance = slide == 0 ? 55f : 65f;
        RenderSettings.fogEndDistance = 190f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.48f, .57f, .54f);
        RenderSettings.ambientEquatorColor = new Color(.36f, .43f, .38f);
        RenderSettings.ambientGroundColor = new Color(.22f, .25f, .20f);
        sun.color = slide == 3 ? new Color(1f, .88f, .67f) : new Color(.91f, .96f, .89f);
        sun.intensity = slide == 2 ? .83f : 1.15f;
        sun.shadows = LightShadows.None;
        AnimateShot();
    }

    static float Ease(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
    void Pose(Vector3 position, Vector3 target, float fieldOfView, Vector3 up)
    {
        view.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, up));
        if (!view.orthographic) view.fieldOfView = fieldOfView;
    }

    void AnimateShot()
    {
        float t = Ease(shotTime / ShotSeconds[slide]);
        switch (slide)
        {
            case 0: // Slow lateral drift through the intact forest.
                Pose(Vector3.Lerp(new Vector3(48,34,-81), new Vector3(29,33,-72), t),
                     new Vector3(0,19,15), 43, Vector3.up);
                break;
            case 1: // Turn the original pipe, then look through its open end.
                if (turningTrunk)
                    turningTrunk.localRotation = baseRotation * Quaternion.AngleAxis(shotTime * 20f, Vector3.forward);
                for (int i = 0; i < thornScales.Length; i++)
                {
                    var layer = growingThorns[i]; if (!layer) continue;
                    float grow = Ease((shotTime - (1.15f + i * .65f)) / 1.4f);
                    layer.gameObject.SetActive(grow > 0f);
                    // Radial motion exposes the original inward-facing thorn mesh.
                    float radial = Mathf.Lerp(1.12f, 1f, grow);
                    var scale = thornScales[i];
                    layer.localScale = new Vector3(scale.x * radial, scale.y * radial, scale.z);
                }
                Pose(Vector3.Lerp(new Vector3(31,25,-43), new Vector3(1.8f,12.6f,-29), t),
                     Vector3.Lerp(new Vector3(0,11.8f,0), new Vector3(0,11.3f,3), t),
                     Mathf.Lerp(45, 48, t), Vector3.up);
                break;
            case 2: // Straight-down view, slowly revealing the scattered trunks.
                view.orthographicSize = Mathf.Lerp(49f, 58f, t);
                Pose(new Vector3(0,115,4), new Vector3(0,0,4), 45, Vector3.forward);
                break;
            case 3: // Gentle dolly towards the actual acorn on top of the pipe.
                Vector3 target = acorn ? acorn.position + Vector3.up * .7f : new Vector3(0,24,0);
                Pose(Vector3.Lerp(new Vector3(17,34,-24), new Vector3(4.8f,27,-8.5f), t),
                     target, Mathf.Lerp(44, 36, t), Vector3.up);
                break;
        }
    }

    void Advance()
    {
        if (!ready || loading) return;
        if (slide < 3) { ShowSlide(slide + 1); return; }
        string path = (tutorialScene ?? "").Trim().Replace('\\', '/');
        if (!path.EndsWith(".unity", System.StringComparison.OrdinalIgnoreCase)) path += ".unity";
        // Use the canonical asset path, not a scene name that could match an old duplicate.
        int index = -1;
        var registered = new System.Text.StringBuilder();
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string candidate = SceneUtility.GetScenePathByBuildIndex(i);
            registered.AppendLine(i + ": " + candidate);
            if (string.Equals(candidate, path, System.StringComparison.OrdinalIgnoreCase)) index = i;
        }
        if (index < 0)
        {
            loadError = "Tutorial not found in the active build scene list. Check the Console for the registered paths.";
            Debug.LogError("Forest Backstory: cannot find " + path + "\nActive build scenes:\n" + registered, this);
            return;
        }
        loading = true;
        PlayerPrefs.DeleteKey("SkipStartMenu");
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Debug.Log("Forest Backstory: loading tutorial at build index " + index + " (" + path + ")", this);
        SceneManager.LoadScene(index, LoadSceneMode.Single);
    }
    void Back() { if (slide > 0 && !loading) ShowSlide(slide - 1); }

    void Styles()
    {
        if (storyStyle != null) return;
        storyStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter, wordWrap = true, fontStyle = FontStyle.Normal };
        storyStyle.normal.textColor = GameUIStyle.Cream;
        smallStyle = new GUIStyle(storyStyle) { fontSize = 15, wordWrap = false };
        smallStyle.normal.textColor = GameUIStyle.Muted;
        buttonStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        errorStyle = new GUIStyle(storyStyle) { fontSize = 15 };
        errorStyle.normal.textColor = GameUIStyle.Danger;
    }
    static void Panel(Rect rect, Color color, float radius = 12f)
    {
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
    }
    bool Button(Rect rect, string title, bool primary)
    {
        Panel(rect, primary ? (rect.Contains(Event.current.mousePosition) ? GameUIStyle.OrangeHot : GameUIStyle.Orange) : GameUIStyle.Chip, 9f);
        Color c = primary ? GameUIStyle.Ink : GameUIStyle.Cream;
        buttonStyle.normal.textColor = buttonStyle.hover.textColor = buttonStyle.active.textColor = c;
        return GUI.Button(rect, title, buttonStyle);
    }
    void OnGUI()
    {
        if (!ready || loading) return;
        Matrix4x4 old = GUI.matrix;
        Color oldColor = GUI.color, oldContent = GUI.contentColor;
        int oldDepth = GUI.depth;
        try
        {
            GUI.depth = -100;
            GUI.color = GUI.contentColor = Color.white;
            Styles();
            float k = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280*k)*.5f, (Screen.height - 720*k)*.5f, 0), Quaternion.identity, new Vector3(k,k,1));
            // One compact low panel; preserve the animated scene as the main visual.
            Rect panel = new Rect(200, 548, 880, 156);
            Panel(panel, GameUIStyle.CardEdge, 14f);
            Color card = GameUIStyle.CardBg; card.a = .97f;
            Panel(new Rect(202,550,876,152), card, 12f);
            for (int i = 0; i < 4; i++)
                Panel(new Rect(607+i*20,559,10,6), i == slide ? GameUIStyle.Orange : GameUIStyle.Chip, 3f);
            GUI.Label(new Rect(230,570,820,74), Lines[slide], storyStyle);
            GUI.Label(new Rect(330,653,260,38), "Space / Enter to continue", smallStyle);
            bool back = slide > 0 && Button(new Rect(218,650,100,40), "Back", false);
            bool next = Button(new Rect(884,650,176,40), slide == 3 ? "Continue" : "Next", true);
            if (!string.IsNullOrEmpty(loadError))
            {
                Panel(new Rect(210,492,860,50), GameUIStyle.CardBg, 8);
                GUI.Label(new Rect(220,495,840,44), loadError, errorStyle);
            }
            if (back) Back(); else if (next) Advance();
        }
        finally { GUI.matrix = old; GUI.color = oldColor; GUI.contentColor = oldContent; GUI.depth = oldDepth; }
    }

#if UNITY_EDITOR
    [ContextMenu("Preview selected slide (Play Mode)")]
    void Preview()
    {
        if (Application.isPlaying) ShowSlide(previewSlide - 1);
        else Debug.Log("Set Preview Slide and press Play to preview the shot.", this);
    }
#endif
}
