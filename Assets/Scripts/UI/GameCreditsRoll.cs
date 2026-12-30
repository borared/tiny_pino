using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Movie-style scrolling game credits that roll from bottom to top when Pino wins.
/// Builds its own UI automatically when started by WinMenuManager.
/// Add it to a GameObject in the scene only if you want to customize the credits text or speed in the Inspector.
/// </summary>
public class GameCreditsRoll : MonoBehaviour
{
    private const int FirstSceneIndex = 0;

    [Header("Credits Content")]
    [TextArea(12, 30)]
    public string creditsText =
        "<size=160%><b><color=#F4FF00>TINY LITTLE PINO</color></b></size>\n" +
        "<size=90%>Thanks for Playing!</size>\n\n\n" +
        "<size=75%><color=#AAAAAA>CREATED BY</color></size>\n" +
        "<b>Team Zinko</b>\n\n\n" +
        "<size=75%><color=#AAAAAA>WORLD BUILDING, CAMERA & AUDIO</color></size>\n" +
        "<b>Bora Red</b>\n" +
        "<size=75%>Kitchen & Bedroom Layouts, Obstacle Design\n" +
        "Camera Follow & Occlusion, Rope Climbing\n" +
        "SFX, BGM & UI Objectives</size>\n\n\n" +
        "<size=75%><color=#AAAAAA>CHARACTER, OBJECT PHYSICS & UI</color></size>\n" +
        "<b>Syna Sokunketana</b>\n" +
        "<size=75%>Player Movement & Core Physics\n" +
        "Pickup, Throw & Pull Mechanics, Box Physics\n" +
        "Start, Pause & Win Menus</size>\n\n\n" +
        "<size=75%><color=#AAAAAA>CHECKPOINTS, LIGHTING & LOSE FLOW</color></size>\n" +
        "<b>Tep Khengmengkhim</b>\n" +
        "<size=75%>Checkpoint & Respawn System\n" +
        "Scene Lighting, Fall Detection & Lose Menu</size>\n\n\n" +
        "<size=75%><color=#AAAAAA>LECTURED BY</color></size>\n" +
        "Dr. Va Hongly\n" +
        "Ms. Lim Chanvina\n\n\n" +
        "<size=75%><color=#AAAAAA>3D ASSET CREDITS</color></size>\n" +
        "<size=80%>Poly by Google  ·  Kenney  ·  Quaternius\n" +
        "J-Toastie  ·  Jarlan Perez  ·  Isa Lousberg\n" +
        "Zsky  ·  Don Carson  ·  jeremy\n" +
        "Kavan Bahrami  ·  Damori</size>\n\n\n" +
        "<size=75%><color=#AAAAAA>SPECIAL THANKS</color></size>\n" +
        "Everyone who played and tested Tiny Little Pino!\n\n\n\n" +
        "<size=110%><b><color=#F4FF00>THE END</color></b></size>";

    [Header("Scroll Settings")]
    [Tooltip("Scroll speed in reference-canvas pixels per second.")]
    [SerializeField, Min(10f)] private float scrollSpeed = 95f;
    [Tooltip("Speed multiplier while holding Space or Left Mouse Button.")]
    [SerializeField, Min(1f)] private float fastForwardMultiplier = 3f;

    [Header("Look")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Color backgroundColor = Color.black;
    [SerializeField] private Color textColor = Color.white;
    [SerializeField] private Color accentColor = new(0.958f, 1f, 0f);

    private Canvas canvas;
    private RectTransform creditsRect;
    private GameObject endControls;
    private TMP_Text hintText;
    private float endY;
    private bool rolling;
    private bool finished;
    private bool loading;

    public static GameCreditsRoll Show(TMP_FontAsset fallbackFont = null)
    {
        GameCreditsRoll roll = FindFirstObjectByType<GameCreditsRoll>();
        if (roll == null)
            roll = new GameObject("GameCreditsRoll").AddComponent<GameCreditsRoll>();

        if (roll.font == null && fallbackFont != null)
            roll.font = fallbackFont;

        roll.Begin();
        return roll;
    }

    private void Begin()
    {
        if (canvas == null)
            BuildUI();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        canvas.enabled = true;
        finished = false;
        rolling = true;

        if (endControls != null)
            endControls.SetActive(false);
        if (hintText != null)
            hintText.gameObject.SetActive(true);

        // Position the credits block just below the bottom of the 1080p reference screen.
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(creditsRect);
        float textHeight = creditsRect.rect.height;
        creditsRect.anchoredPosition = new Vector2(0f, -540f - textHeight * 0.5f);
        endY = 540f + textHeight * 0.5f + 80f;
    }

    private void Update()
    {
        if (!rolling || finished)
            return;

        float multiplier = 1f;
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if ((keyboard != null && keyboard.spaceKey.isPressed) ||
            (mouse != null && mouse.leftButton.isPressed))
        {
            multiplier = fastForwardMultiplier;
        }

        Vector2 pos = creditsRect.anchoredPosition;
        pos.y += scrollSpeed * multiplier * Time.unscaledDeltaTime;
        creditsRect.anchoredPosition = pos;

        if (pos.y >= endY)
        {
            finished = true;
            rolling = false;
            if (hintText != null)
                hintText.gameObject.SetActive(false);
            if (endControls != null)
                endControls.SetActive(true);
        }
    }

    private void PlayAgain()
    {
        if (loading)
            return;
        loading = true;

        string firstScene = SceneUtility.GetScenePathByBuildIndex(FirstSceneIndex);
        Time.timeScale = 1f;
        MainMenuManager.StartImmediatelyOnReload(firstScene);
        SceneManager.LoadScene(FirstSceneIndex);
    }

    private void BuildUI()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        RectTransform root = (RectTransform)transform;

        // Solid dark background
        GameObject bgObj = new("Background", typeof(RectTransform), typeof(Image));
        bgObj.transform.SetParent(root, false);
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        bgObj.GetComponent<Image>().color = backgroundColor;

        // Scrolling credits text
        GameObject textObj = new("CreditsText", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(ContentSizeFitter));
        textObj.transform.SetParent(root, false);
        creditsRect = textObj.GetComponent<RectTransform>();
        creditsRect.anchorMin = new Vector2(0.5f, 0.5f);
        creditsRect.anchorMax = new Vector2(0.5f, 0.5f);
        creditsRect.pivot = new Vector2(0.5f, 0.5f);
        creditsRect.sizeDelta = new Vector2(1400f, 0f);

        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        if (font != null)
            tmp.font = font;
        // The run's time and deaths lead the roll, above the credits themselves.
        tmp.text =
            "<size=75%><color=#AAAAAA>YOUR TIME</color></size>\n" +
            $"<size=160%><b>{GameTimer.FinalTime}</b></size>\n\n" +
            "<size=75%><color=#AAAAAA>DEATHS</color></size>\n" +
            $"<size=160%><b>{GameTimer.Deaths}</b></size>\n\n\n" +
            creditsText;
        tmp.fontSize = 46f;
        tmp.lineSpacing = 18f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = textColor;
        tmp.richText = true;
        tmp.raycastTarget = false;

        ContentSizeFitter fitter = textObj.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Subtle fast-forward hint at bottom-right
        GameObject hintObj = new("FastForwardHint", typeof(RectTransform), typeof(TextMeshProUGUI));
        hintObj.transform.SetParent(root, false);
        RectTransform hintRect = hintObj.GetComponent<RectTransform>();
        hintRect.anchorMin = new Vector2(1f, 0f);
        hintRect.anchorMax = new Vector2(1f, 0f);
        hintRect.pivot = new Vector2(1f, 0f);
        hintRect.anchoredPosition = new Vector2(-40f, 30f);
        hintRect.sizeDelta = new Vector2(500f, 50f);
        hintText = hintObj.GetComponent<TextMeshProUGUI>();
        if (font != null)
            hintText.font = font;
        hintText.text = "Hold Space / Click to fast forward";
        hintText.fontSize = 24f;
        hintText.alignment = TextAlignmentOptions.BottomRight;
        hintText.color = new Color(1f, 1f, 1f, 0.45f);
        hintText.raycastTarget = false;

        // End screen Play Again button (appears once credits finish scrolling)
        endControls = new GameObject("EndControls", typeof(RectTransform));
        endControls.transform.SetParent(root, false);
        RectTransform endRect = endControls.GetComponent<RectTransform>();
        endRect.anchorMin = new Vector2(0.5f, 0.5f);
        endRect.anchorMax = new Vector2(0.5f, 0.5f);
        endRect.pivot = new Vector2(0.5f, 0.5f);
        endRect.sizeDelta = new Vector2(600f, 160f);

        GameObject btnObj = new("PlayAgainButton", typeof(RectTransform), typeof(Image), typeof(Button));
        btnObj.transform.SetParent(endRect, false);
        RectTransform btnRect = btnObj.GetComponent<RectTransform>();
        btnRect.anchorMin = new Vector2(0.5f, 0.5f);
        btnRect.anchorMax = new Vector2(0.5f, 0.5f);
        btnRect.pivot = new Vector2(0.5f, 0.5f);
        btnRect.sizeDelta = new Vector2(420f, 90f);

        Image btnBg = btnObj.GetComponent<Image>();
        btnBg.color = new Color(1f, 1f, 1f, 0.1f);

        Button btn = btnObj.GetComponent<Button>();
        ColorBlock colors = btn.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0.12f);
        colors.highlightedColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.3f);
        colors.pressedColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.5f);
        btn.colors = colors;
        btn.onClick.AddListener(PlayAgain);

        GameObject btnTextObj = new("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        btnTextObj.transform.SetParent(btnRect, false);
        RectTransform btnTextRect = btnTextObj.GetComponent<RectTransform>();
        btnTextRect.anchorMin = Vector2.zero;
        btnTextRect.anchorMax = Vector2.one;
        btnTextRect.offsetMin = Vector2.zero;
        btnTextRect.offsetMax = Vector2.zero;

        TextMeshProUGUI btnText = btnTextObj.GetComponent<TextMeshProUGUI>();
        if (font != null)
            btnText.font = font;
        btnText.text = "PLAY AGAIN";
        btnText.fontSize = 42f;
        btnText.fontStyle = FontStyles.Bold;
        btnText.alignment = TextAlignmentOptions.Center;
        btnText.color = accentColor;

        endControls.SetActive(false);
    }
}
