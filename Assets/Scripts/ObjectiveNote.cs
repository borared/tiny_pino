using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Every level's steps. Each level's list on ObjectiveNote says which of these it uses, in order.
/// Add new steps at the end, so steps already picked in the Inspector keep their meaning.
/// </summary>
public enum ObjectiveStep
{
    // First level
    StackBoxes,
    TurnOnFan,
    ClimbRope,
    CrossSticks,
    RideFan,
    ReachVent,

    // Bedroom
    ClimbDownVent,
    TurnOnLight,
    FindClue,
    FindScrewdriver,
    MoveTeddyBear,
    UnscrewVent,
    EscapeVent
}

/// <summary>
/// A paper note that lists the level's objectives as a checklist.
/// Tap Tab to open or close it, or hold Tab to show it only while held. The game keeps running while it is open;
/// it hides itself when a menu opens or Pino dies.
/// The note builds its own UI, and a copy is added to any scene with a PlayerController.
/// </summary>
public class ObjectiveNote : MonoBehaviour
{
    [System.Serializable]
    public class Step
    {
        public ObjectiveStep id;
        public string text;
        [TextArea] public string hint;
    }

    [System.Serializable]
    public class Level
    {
        [Tooltip("Name of the scene that uses this list.")]
        public string scene;
        [Tooltip("The steps in the order the player meets them.")]
        public Step[] steps;
    }

    public static ObjectiveNote Instance { get; private set; }

    [Tooltip("One step list per scene. A scene that isn't listed uses the first list.")]
    [SerializeField] private Level[] levels =
    {
        new Level
        {
            scene = "combined",
            steps = new[]
            {
                new Step { id = ObjectiveStep.StackBoxes, text = "Stack the boxes and climb up", hint = "Press F to pick up a box. Drop boxes next to each other, then jump onto them." },
                new Step { id = ObjectiveStep.TurnOnFan, text = "Turn on the ceiling fan", hint = "Find the switch and press F next to it." },
                new Step { id = ObjectiveStep.ClimbRope, text = "Grab the rope and climb up", hint = "Press F at the rope, E and Q to climb, F again to let go over the next platform." },
                new Step { id = ObjectiveStep.CrossSticks, text = "Walk across the stick", hint = "Stay in the middle, walk slowly and don't jump. Pino slips near the edges." },
                new Step { id = ObjectiveStep.RideFan, text = "Ride the fan blades", hint = "Jump onto a blade while the fan is spinning." },
                new Step { id = ObjectiveStep.ReachVent, text = "Escape through the air vent", hint = "Time your jump off the blades toward the vent." }
            }
        },
        new Level
        {
            scene = "Bedroom",
            steps = new[]
            {
                new Step { id = ObjectiveStep.ClimbDownVent, text = "Climb down from the vent", hint = "Find a safe way down to the floor." },
                new Step { id = ObjectiveStep.TurnOnLight, text = "Turn on the light", hint = "The switch is too high to reach. Find a glowing baseball on the floor (F to pick up) and throw it at the switch." },
                new Step { id = ObjectiveStep.FindClue, text = "Look for a clue on the bed", hint = "Climb onto the bed and check what's there. Press F to look closely." },
                new Step { id = ObjectiveStep.FindScrewdriver, text = "Find something to open the vent", hint = "The picture shows a hidden vent. It's screwed shut, so you'll need a tool. Search the bed." },
                new Step { id = ObjectiveStep.MoveTeddyBear, text = "Move the teddy bear", hint = "The vent from the picture must be hidden somewhere nearby. What's blocking it? Press F to grab and pull." },
                new Step { id = ObjectiveStep.UnscrewVent, text = "Unscrew the vent cover", hint = "Hold the screwdriver next to a screw and press E." },
                new Step { id = ObjectiveStep.EscapeVent, text = "Escape through the vent", hint = "The vent is open. Go!" }
            }
        }
    };

    // The list for the scene this note is in.
    private Step[] steps;

    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerController playerController;
    [SerializeField] private MouseLook mouseLook;

    [Header("Audio")]
    [Tooltip("Optional sound played when a step is completed.")]
    [SerializeField] private AudioClip stepCompleteSFX;

    [Header("Look")]
    [Tooltip("Font and paper picture. Leave empty to use Resources/UI/ObjectiveNoteStyle.")]
    [SerializeField] private ObjectiveNoteStyle style;
    [Range(0f, 1f)] [SerializeField] private float sfxVolume = 1f;

    [Header("Stick crossing")]
    [Tooltip("How far below the stick the landing spot may be and still count as crossing.")]
    [SerializeField] private float stickHeightTolerance = 2f;
    [Tooltip("The player must have walked at least this far along the sticks.")]
    [SerializeField] private float minStickDistance = 3f;

    [Header("Tab key")]
    [Tooltip("Holding Tab longer than this shows the note only while held. A shorter tap keeps it open until the next tap.")]
    [SerializeField, Min(0f)] private float holdSeconds = 0.3f;

    private int currentStep;
    private bool isOpen;
    private bool openedByThisPress;
    private float tabPressedAt;

    private bool stickSeen;
    private Vector3 stickEntry;
    private Vector3 stickLast;
    private float stickLowestY;

    private GameObject noteRoot;
    private GameObject cornerLabel;
    private TMP_Text counterText;
    private TMP_Text listText;
    private TMP_Text hintText;
    private AudioSource audioSource;

    public bool IsOpen => isOpen;
    public ObjectiveStep CurrentStep => steps[Mathf.Min(currentStep, steps.Length - 1)].id;
    public bool AllDone => currentStep >= steps.Length;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        CreateIfNeeded();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => CreateIfNeeded();

    private static void CreateIfNeeded()
    {
        if (Instance != null || FindFirstObjectByType<ObjectiveNote>() != null)
            return;

        if (FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include) == null)
            return;

        new GameObject("ObjectiveNote").AddComponent<ObjectiveNote>();
    }

    /// <summary>
    /// Marks a step, and every step before it, as done.
    /// Steps that aren't in this scene's list are ignored.
    /// </summary>
    public static void Complete(ObjectiveStep step)
    {
        if (Instance == null)
        {
            Debug.LogWarning($"ObjectiveNote: no note in the scene, so '{step}' wasn't recorded.");
            return;
        }

        int index = System.Array.FindIndex(Instance.steps, s => s.id == step);
        if (index >= 0)
            Instance.CompleteUpTo(index);
    }

    /// <summary>True once this step has been crossed off. False if there's no note or the step isn't in this scene's list.</summary>
    public static bool IsDone(ObjectiveStep step)
    {
        if (Instance == null)
            return false;
        int index = System.Array.FindIndex(Instance.steps, s => s.id == step);
        return index >= 0 && index < Instance.currentStep;
    }

    /// <summary>Marks every step in this scene's list as done, e.g. when the goal is reached.</summary>
    public static void CompleteAll()
    {
        if (Instance != null && Instance.steps.Length > 0)
            Instance.CompleteUpTo(Instance.steps.Length - 1);
    }

    /// <summary>Called by the player every frame with the surface under their feet.</summary>
    public static void ReportGround(Collider ground, Vector3 playerPosition)
    {
        if (Instance != null && ground != null)
            Instance.OnGround(ground, playerPosition);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        steps = PickSteps();

        if (playerController == null)
            playerController = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (mouseLook == null)
            mouseLook = FindFirstObjectByType<MouseLook>(FindObjectsInactive.Include);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.ignoreListenerPause = true;

        if (style == null)
            style = Resources.Load<ObjectiveNoteStyle>("UI/ObjectiveNoteStyle");

        BuildUI();
        ApplyFont();
        // Longer lists (the Bedroom has 7 steps) shrink to stay above the hint.
        listText.fontSizeMax = listText.fontSize;
        listText.fontSizeMin = listText.fontSize * 0.6f;
        listText.enableAutoSizing = true;
        Refresh();
        noteRoot.SetActive(false);
        cornerLabel.SetActive(false);
    }

    private Step[] PickSteps()
    {
        if (levels == null || levels.Length == 0)
            return new Step[0];

        string sceneName = gameObject.scene.name;
        foreach (Level level in levels)
        {
            if (level.scene == sceneName && level.steps != null)
                return level.steps;
        }

        Debug.LogWarning($"ObjectiveNote: no step list for scene '{sceneName}', using '{levels[0].scene}'.", this);
        return levels[0].steps ?? new Step[0];
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private bool GameplayActive =>
        playerController != null && playerController.isActiveAndEnabled &&
        mouseLook != null && mouseLook.isActiveAndEnabled &&
        Time.timeScale > 0f;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;

        bool tabPressed = keyboard != null && keyboard.tabKey.wasPressedThisFrame;
        bool tabReleased = keyboard != null && keyboard.tabKey.wasReleasedThisFrame;

        if (isOpen && !GameplayActive)
        {
            // The pause, win or lose screen takes over.
            SetOpen(false);
        }
        else if (tabPressed)
        {
            if (isOpen)
            {
                SetOpen(false); // second tap closes it
            }
            else if (GameplayActive)
            {
                SetOpen(true);
                openedByThisPress = true;
                tabPressedAt = Time.unscaledTime;
            }
        }
        else if (tabReleased && openedByThisPress)
        {
            // Held down: the note was only a peek, so close it on release.
            // Tapped: leave it open until the next tap.
            if (Time.unscaledTime - tabPressedAt >= holdSeconds)
                SetOpen(false);
        }

        if (tabReleased)
            openedByThisPress = false;

        cornerLabel.SetActive(!isOpen && GameplayActive);
    }

    private void SetOpen(bool open)
    {
        if (open == isOpen)
            return;

        isOpen = open;
        if (!open)
            openedByThisPress = false;
        noteRoot.SetActive(open);

        if (open)
            Refresh();
    }

    private void CompleteUpTo(int stepIndex)
    {
        if (stepIndex < currentStep)
            return;

        currentStep = Mathf.Min(stepIndex + 1, steps.Length);
        stickSeen = false;
        Refresh();

        if (stepCompleteSFX != null)
            audioSource.PlayOneShot(stepCompleteSFX, sfxVolume);
    }

    private void OnGround(Collider ground, Vector3 position)
    {
        if (AllDone || CurrentStep != ObjectiveStep.CrossSticks)
            return;

        if (ground.GetComponentInParent<SlipperyStick>() != null)
        {
            if (!stickSeen)
            {
                stickSeen = true;
                stickEntry = position;
                stickLowestY = position.y;
            }

            stickLast = position;
            stickLowestY = Mathf.Min(stickLowestY, position.y);
            return;
        }

        if (!stickSeen)
            return;

        // Landed off the sticks: it counts if Pino is at stick height,
        // walked far enough along them, and ended up nearer the far end than the start.
        float walked = Flat(stickLast - stickEntry).magnitude;
        bool atStickHeight = position.y >= stickLowestY - stickHeightTolerance;
        bool pastTheMiddle = Flat(position - stickLast).sqrMagnitude < Flat(position - stickEntry).sqrMagnitude;

        if (atStickHeight && walked >= minStickDistance && pastTheMiddle)
            Complete(ObjectiveStep.CrossSticks);
        else
            stickSeen = false;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private void Refresh()
    {
        if (listText == null)
            return;

        var list = new StringBuilder();
        for (int i = 0; i < steps.Length; i++)
        {
            if (i < currentStep)
                list.Append("<color=#9C6A2E><s>[x]  ").Append(steps[i].text).Append("</s></color>");
            else if (i == currentStep)
                list.Append("<b><color=#3A1F05>>  ").Append(steps[i].text).Append("</color></b>");
            else
                list.Append("<color=#7A5420>[  ]  ").Append(steps[i].text).Append("</color>");

            if (i < steps.Length - 1)
                list.Append('\n');
        }

        listText.text = list.ToString();
        counterText.text = $"{Mathf.Min(currentStep, steps.Length)} of {steps.Length} done";
        hintText.text = AllDone ? "Everything's done!" : "Hint: " + steps[currentStep].hint;
    }

    // ---------- UI ----------

    // Left edge of the text on the paper.
    private const float PadX = 90f;

    private static readonly Color PaperColor = new Color(0.98f, 0.93f, 0.85f);
    private static readonly Color PaperEdge = new Color(0.73f, 0.46f, 0.09f);
    private static readonly Color InkColor = new Color(0.25f, 0.14f, 0.01f);
    private static readonly Color FadedInk = new Color(0.52f, 0.31f, 0.04f);

    private void BuildUI()
    {
        var canvasObject = new GameObject("ObjectiveCanvas", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        var scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        RectTransform canvasRect = (RectTransform)canvasObject.transform;

        // Note: dimmed backdrop with the paper on top
        noteRoot = NewRect("Note", canvasRect);
        Stretch(noteRoot.GetComponent<RectTransform>());
        AddImage(noteRoot, new Color(0f, 0f, 0f, 0.2f));

        GameObject paper = NewRect("Paper", noteRoot.transform);
        RectTransform paperRect = paper.GetComponent<RectTransform>();
        paperRect.sizeDelta = new Vector2(740f, 700f);
        paperRect.localRotation = Quaternion.Euler(0f, 0f, -1.5f);

        Texture paperTexture = style != null && style.paper != null
            ? style.paper
            : Resources.Load<Texture2D>("UI/PaperRaggy");

        if (paperTexture != null)
        {
            RawImage paperImage = paper.AddComponent<RawImage>();
            paperImage.texture = paperTexture;
            paperImage.raycastTarget = false;
        }
        else
        {
            // Plain paper if the picture is missing.
            AddImage(paper, PaperColor);
            var edge = paper.AddComponent<Outline>();
            edge.effectColor = PaperEdge;
            edge.effectDistance = new Vector2(3f, -3f);
        }

        // Text sits inside the torn edges of the paper picture.

        TMP_Text title = AddText(paper, "Title", "Pino's note", 46, InkColor, TextAlignmentOptions.TopLeft);
        Place(title, new Vector2(PadX, -52f), new Vector2(400f, 60f));
        title.fontStyle = FontStyles.Bold;

        counterText = AddText(paper, "Counter", "", 24, FadedInk, TextAlignmentOptions.TopRight);
        Place(counterText, new Vector2(PadX + 300f, -68f), new Vector2(260f, 40f));

        AddLine(paper, -120f);

        listText = AddText(paper, "Steps", "", 30, InkColor, TextAlignmentOptions.TopLeft);
        Place(listText, new Vector2(PadX, -142f), new Vector2(560f, 300f));
        listText.lineSpacing = 28f;
        listText.richText = true;

        AddLine(paper, -465f);

        hintText = AddText(paper, "Hint", "", 24, FadedInk, TextAlignmentOptions.TopLeft);
        Place(hintText, new Vector2(PadX, -483f), new Vector2(560f, 110f));
        hintText.fontStyle = FontStyles.Italic;
        hintText.textWrappingMode = TextWrappingModes.Normal;

        TMP_Text footer = AddText(paper, "Footer", "Press Tab to close", 22, FadedInk, TextAlignmentOptions.Center);
        Place(footer, new Vector2(PadX, -612f), new Vector2(560f, 36f));

        // Corner reminder, top right
        cornerLabel = NewRect("TabLabel", canvasRect);
        RectTransform cornerRect = cornerLabel.GetComponent<RectTransform>();
        cornerRect.anchorMin = cornerRect.anchorMax = cornerRect.pivot = new Vector2(1f, 1f);
        cornerRect.anchoredPosition = new Vector2(-28f, -24f);
        cornerRect.sizeDelta = new Vector2(200f, 44f);
        AddImage(cornerLabel, new Color(0f, 0f, 0f, 0.35f));
        TMP_Text cornerText = AddText(cornerLabel, "Text", "<b>Tab</b>  Note", 24, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Center);
        Stretch(cornerText.rectTransform);

    }

    private void ApplyFont()
    {
        if (style == null || style.font == null)
            return;

        foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true))
        {
            text.font = style.font;
            text.fontSize *= style.fontScale;
            // Handwriting fonts have no real italic; the faked slant looks odd.
            text.fontStyle &= ~FontStyles.Italic;
        }

        // Handwriting fonts already have tall lines.
        listText.lineSpacing = 5f;
    }

    private static GameObject NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image AddImage(GameObject go, Color color)
    {
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text AddText(GameObject parent, string name, string text, float size, Color color, TextAlignmentOptions alignment)
    {
        GameObject go = NewRect(name, parent.transform);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        return tmp;
    }

    // Positions a text box from the paper's top-left corner.
    private static void Place(TMP_Text text, Vector2 topLeft, Vector2 size)
    {
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = topLeft;
        rect.sizeDelta = size;
    }

    private static void AddLine(GameObject paper, float y)
    {
        GameObject line = NewRect("Line", paper.transform);
        RectTransform rect = line.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(PadX, y);
        rect.sizeDelta = new Vector2(560f, 2f);
        AddImage(line, new Color(PaperEdge.r, PaperEdge.g, PaperEdge.b, 0.6f));
    }
}
