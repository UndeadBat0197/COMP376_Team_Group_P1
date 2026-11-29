using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The main menu's look (colours, rounded panels, animated buttons,
/// little click sounds) for the UI that levels build at runtime:
/// the pause menu, the death screen and the win / start buttons.
///
/// Everything is generated in code, so nothing has to be added to the
/// level scenes.
/// </summary>
public static class GameUIStyle
{
    // ---------------- palette (same as the main menu) ----------------
    public static readonly Color Ink = Hex(0x0C1813);
    public static readonly Color CardBg = Hex(0x14261F);
    public static readonly Color CardEdge = Hex(0x27503A);
    public static readonly Color Chip = Hex(0x2A4C3A);
    public static readonly Color Cream = Hex(0xFFF3DA);
    public static readonly Color Muted = Hex(0xB4C4B2);
    public static readonly Color Orange = Hex(0xFF8A2B);
    public static readonly Color OrangeHot = Hex(0xFFA95C);
    public static readonly Color Leaf = Hex(0x7BD05A);
    public static readonly Color Danger = Hex(0xFF5A4E);

    public const string MenuSceneName = "Main_Menu";

    private static Sprite rounded;
    private static Sprite roundedRing;
    private static Sprite vignette;

    // =====================================================
    // Sprites (made once, kept for the whole session)
    // =====================================================

    /// <summary>White rounded rectangle, 9-sliced.</summary>
    public static Sprite Rounded
    {
        get
        {
            if (rounded == null)
                rounded = MakeRounded("UI_Rounded", 64, 20f, 0f, 24);
            return rounded;
        }
    }

    /// <summary>Outline of a rounded rectangle, 9-sliced.</summary>
    public static Sprite RoundedRing
    {
        get
        {
            if (roundedRing == null)
                roundedRing = MakeRounded("UI_RoundedRing", 64, 20f, 3f, 24);
            return roundedRing;
        }
    }

    /// <summary>Clear in the middle, dark towards the edges.</summary>
    public static Sprite Vignette
    {
        get
        {
            if (vignette == null)
                vignette = MakeVignette();
            return vignette;
        }
    }

    static Sprite MakeRounded(
        string name, int size, float radius, float stroke, int border)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = name;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = Mathf.Abs(x + 0.5f - half) - (half - radius);
                float py = Mathf.Abs(y + 0.5f - half) - (half - radius);

                float outside = new Vector2(
                    Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude;
                float inside = Mathf.Min(Mathf.Max(px, py), 0f);

                // Signed distance to the edge: negative = inside.
                float d = outside + inside - radius;

                float alpha = stroke > 0f
                    ? Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(0.5f + d + stroke)
                    : Mathf.Clamp01(0.5f - d);

                pixels[y * size + x] = new Color32(
                    255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        Sprite sprite = Sprite.Create(
            tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect,
            new Vector4(border, border, border, border));
        sprite.name = name;
        return sprite;
    }

    static Sprite MakeVignette()
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "UI_Vignette";
        tex.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) / 1.414f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 1f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        return Sprite.Create(
            tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    // =====================================================
    // Building blocks
    // =====================================================

    public static RectTransform Rect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    public static void Center(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    public static Image Panel(
        RectTransform rt, Color color, bool rounded = true, bool blocksClicks = false)
    {
        Image image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = blocksClicks;

        if (rounded)
        {
            image.sprite = Rounded;
            image.type = Image.Type.Sliced;
        }

        return image;
    }

    public static TextMeshProUGUI Label(
        Transform parent, string name, string text, float size, Color color,
        FontStyles style = FontStyles.Normal,
        TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        RectTransform rt = Rect(name, parent);

        TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }

    /// <summary>
    /// Rounded button with the main menu's hover / press animation.
    /// Primary = orange; otherwise dark green.
    /// </summary>
    public static Button MakeButton(
        Transform parent, string objectName, string text, Vector2 size,
        UnityAction onClick, bool primary = false)
    {
        RectTransform rt = Rect(objectName, parent);
        rt.sizeDelta = size;

        Color normal = primary ? Orange : WithAlpha(Chip, 0.95f);

        Image background = Panel(rt, normal, true, true);

        Button button = rt.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = background;

        if (onClick != null)
            button.onClick.AddListener(onClick);

        TextMeshProUGUI label = Label(
            rt, "Text", text.ToUpperInvariant(),
            Mathf.Clamp(size.y * 0.42f, 20f, 32f),
            primary ? Ink : Cream, FontStyles.Bold);
        Stretch(label.rectTransform);
        label.characterSpacing = 6f;

        MenuButtonFX fx = rt.gameObject.AddComponent<MenuButtonFX>();
        fx.background = background;
        fx.label = label;
        fx.labelRect = label.rectTransform;
        fx.normalBackground = normal;
        fx.highlightBackground = primary ? OrangeHot : Orange;
        fx.normalText = primary ? Ink : Cream;
        fx.highlightText = Ink;
        fx.labelShift = 0f;

        return button;
    }

    /// <summary>
    /// Same as MakeButton, placed by its centre like the old white
    /// buttons were (anchored to the middle of the parent).
    /// </summary>
    public static GameObject MakeCenteredButton(
        Transform parent, string text, Vector2 position, UnityAction onClick,
        bool primary = false, float width = 300f, float height = 64f)
    {
        Button button = MakeButton(
            parent, text + " Button", text, new Vector2(width, height),
            onClick, primary);

        Center((RectTransform)button.transform, position, new Vector2(width, height));
        return button.gameObject;
    }

    /// <summary>A small rounded key, e.g. [ Esc ].</summary>
    public static RectTransform KeyCap(Transform parent, string key, float height = 44f)
    {
        RectTransform rt = Rect("Key " + key, parent);

        float width = Mathf.Max(height, 22f + key.Length * height * 0.36f);
        rt.sizeDelta = new Vector2(width, height);

        Panel(rt, Cream);

        RectTransform shadow = Rect("Edge", rt);
        Stretch(shadow);
        Image ring = shadow.gameObject.AddComponent<Image>();
        ring.sprite = RoundedRing;
        ring.type = Image.Type.Sliced;
        ring.color = WithAlpha(Ink, 0.35f);
        ring.raycastTarget = false;

        TextMeshProUGUI label = Label(
            rt, "Text", key, height * 0.5f, Ink, FontStyles.Bold);
        Stretch(label.rectTransform);

        LayoutElement layout = rt.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = height;
        return rt;
    }

    public static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    static Color Hex(int rgb)
    {
        return new Color(
            ((rgb >> 16) & 0xFF) / 255f,
            ((rgb >> 8) & 0xFF) / 255f,
            (rgb & 0xFF) / 255f,
            1f);
    }

    public static float EaseOutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    public static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // =====================================================
    // Sounds: the same tiny generated blips as the main menu.
    // They ignore AudioListener.pause, so they work while the
    // game is paused.
    // =====================================================

    private static AudioSource sfx;
    private static AudioClip hoverClip;
    private static AudioClip clickClip;

    public static void PlayHover()
    {
        Play(ref hoverClip, "UI_Hover", 880f, 990f, 0.045f, 0.18f);
    }

    public static void PlayClick()
    {
        Play(ref clickClip, "UI_Click", 520f, 880f, 0.10f, 0.3f);
    }

    static void Play(
        ref AudioClip clip, string name, float fromHz, float toHz,
        float seconds, float volume)
    {
        if (sfx == null)
        {
            GameObject go = new GameObject("UI Sounds");
            Object.DontDestroyOnLoad(go);
            sfx = go.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.spatialBlend = 0f;
            sfx.ignoreListenerPause = true;
        }

        if (clip == null)
            clip = MakeBlip(name, fromHz, toHz, seconds);

        sfx.PlayOneShot(clip, volume);
    }

    static AudioClip MakeBlip(string name, float fromHz, float toHz, float seconds)
    {
        const int rate = 44100;
        int count = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        float[] data = new float[count];
        float angle = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            angle += 2f * Mathf.PI * Mathf.Lerp(fromHz, toHz, t) / rate;
            float envelope = Mathf.Clamp01(t * 30f) * (1f - t) * (1f - t);
            data[i] = Mathf.Sin(angle) * envelope;
        }

        AudioClip result = AudioClip.Create(name, count, 1, rate, false);
        result.SetData(data, 0);
        return result;
    }

    // =====================================================
    // Leaving a level
    // =====================================================

    /// <summary>Restores time, sound and the mouse before a scene change.</summary>
    public static void ResetGameState()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public static void LoadMainMenu()
    {
        if (!Application.CanStreamedLevelBeLoaded(MenuSceneName))
        {
            Debug.LogError(
                "[Menu] '" + MenuSceneName + "' is not in the Build " +
                "Settings scene list. Run Tools > Foxy Adventure > " +
                "Build Polished Main Menu, or add it by hand.");
            return;
        }

        ResetGameState();
        SceneManager.LoadScene(MenuSceneName);
    }

    public static void QuitGame()
    {
        ResetGameState();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>Quitting does nothing in a browser build.</summary>
    public static bool CanQuit
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            return true;
#endif
        }
    }
}
