using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MushroomLevelUIInjector : MonoBehaviour
{
    [Header("Level Start Menu Content")]
    [SerializeField] private string levelTitle = "MUSHROOM WALK";
    [TextArea(2, 4)]
    [SerializeField] private string levelSubtitle = "Navigate the rotating platforms and reach the goal!";
    [TextArea(3, 6)]
    [SerializeField]
    private string controlsMessage =
        "WASD - Move\n" +
        "Space - Jump\n" +
        "Shift - Run\n" +
        "Q / E // M1 / M2 - Rotate Obstacles\n" +
        "ESC - Pause";

    [Header("Optional Story / Intro Screen")]
    [SerializeField] private bool showIntroMessage = false;
    [TextArea(4, 8)]
    [SerializeField]
    private string introMessage =
        "Write your level intro or story message here.";

    IEnumerator Start()
    {
        // Wait 1 frame so GameManager.Start() finishes creating "Game UI Canvas"
        yield return null;

        GameObject canvasObj = GameObject.Find("Game UI Canvas");
        if (canvasObj == null)
        {
            Debug.LogWarning("[MushroomLevelUIInjector] Game UI Canvas not found.");
            yield break;
        }

        Transform startMenuTransform = canvasObj.transform.Find("Start Menu");
        if (startMenuTransform == null)
            yield break;

        // Keep the "Start Menu" GameObject alive so GameManager's reference stays valid,
        // and stretch it to fill the screen.
        RectTransform root = startMenuTransform.GetComponent<RectTransform>();
        GameUIStyle.Stretch(root);

        // Remove only the default children inside Start Menu
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            Destroy(root.GetChild(i).gameObject);
        }

        // Build the styled UI inside the existing Start Menu container
        BuildStyledStartMenu(root);
    }

    void BuildStyledStartMenu(RectTransform root)
    {
        // 1. Dark backdrop + vignette matching the main menu style
        GameUIStyle.Panel(root, GameUIStyle.WithAlpha(GameUIStyle.Ink, 0.78f), rounded: false, blocksClicks: true);

        RectTransform vig = GameUIStyle.Rect("Vignette", root);
        GameUIStyle.Stretch(vig);
        Image vigImg = vig.gameObject.AddComponent<Image>();
        vigImg.sprite = GameUIStyle.Vignette;
        vigImg.color = GameUIStyle.WithAlpha(GameUIStyle.Ink, 0.65f);
        vigImg.raycastTarget = false;

        // 2. Main Start Card
        RectTransform mainCard = GameUIStyle.Rect("Start Card", root);
        GameUIStyle.Center(mainCard, Vector2.zero, new Vector2(760f, 540f));
        GameUIStyle.Panel(mainCard, GameUIStyle.CardBg, rounded: true, blocksClicks: true);

        // Card border outline
        RectTransform border = GameUIStyle.Rect("Border", mainCard);
        GameUIStyle.Stretch(border);
        Image borderImg = border.gameObject.AddComponent<Image>();
        borderImg.sprite = GameUIStyle.RoundedRing;
        borderImg.type = Image.Type.Sliced;
        borderImg.color = GameUIStyle.CardEdge;
        borderImg.raycastTarget = false;

        // Title
        TextMeshProUGUI titleLabel = GameUIStyle.Label(
            mainCard, "Title", levelTitle.ToUpperInvariant(), 48f, GameUIStyle.Cream, FontStyles.Bold);
        GameUIStyle.Center(titleLabel.rectTransform, new Vector2(0f, 185f), new Vector2(680f, 70f));
        titleLabel.characterSpacing = 4f;

        // Subtitle / Objective
        TextMeshProUGUI subLabel = GameUIStyle.Label(
            mainCard, "Subtitle", levelSubtitle, 24f, GameUIStyle.Leaf, FontStyles.Normal);
        GameUIStyle.Center(subLabel.rectTransform, new Vector2(0f, 120f), new Vector2(660f, 60f));
        subLabel.textWrappingMode = TextWrappingModes.Normal;

        // Controls Box
        RectTransform controlsBox = GameUIStyle.Rect("Controls Box", mainCard);
        GameUIStyle.Center(controlsBox, new Vector2(0f, -15f), new Vector2(620f, 175f));
        GameUIStyle.Panel(controlsBox, GameUIStyle.WithAlpha(GameUIStyle.Chip, 0.55f), rounded: true);

        TextMeshProUGUI controlsLabel = GameUIStyle.Label(
            controlsBox, "Controls Text", controlsMessage, 24f, GameUIStyle.Muted, FontStyles.Normal);
        GameUIStyle.Center(controlsLabel.rectTransform, Vector2.zero, new Vector2(580f, 155f));
        controlsLabel.textWrappingMode = TextWrappingModes.Normal;

        // Start Game Button
        GameUIStyle.MakeCenteredButton(
            mainCard,
            "Start Game",
            new Vector2(0f, -175f),
            () =>
            {
                if (GameManager.Instance != null)
                    GameManager.Instance.StartGame();
            },
            primary: true,
            width: 320f,
            height: 68f
        );

        // 3. Optional Intro / Story Card shown first
        if (showIntroMessage)
        {
            mainCard.gameObject.SetActive(false);

            RectTransform introCard = GameUIStyle.Rect("Intro Card", root);
            GameUIStyle.Center(introCard, Vector2.zero, new Vector2(820f, 520f));
            GameUIStyle.Panel(introCard, GameUIStyle.CardBg, rounded: true, blocksClicks: true);

            TextMeshProUGUI introText = GameUIStyle.Label(
                introCard, "Intro Text", introMessage, 26f, GameUIStyle.Cream, FontStyles.Normal);
            GameUIStyle.Center(introText.rectTransform, new Vector2(0f, 45f), new Vector2(720f, 300f));
            introText.textWrappingMode = TextWrappingModes.Normal;

            GameUIStyle.MakeCenteredButton(
                introCard,
                "Continue",
                new Vector2(0f, -175f),
                () =>
                {
                    introCard.gameObject.SetActive(false);
                    mainCard.gameObject.SetActive(true);
                },
                primary: true,
                width: 300f,
                height: 64f
            );
        }
    }
}
