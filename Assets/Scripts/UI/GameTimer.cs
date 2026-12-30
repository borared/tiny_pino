using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One clock and death counter for the whole run. The clock starts when the player leaves the start menu,
/// carries on from the first level into the Bedroom, and stops at the last goal.
/// The credits show the final time and deaths.
/// It stands still while paused and during the fade between levels, but keeps going while Pino dies and respawns.
/// Creates itself and its on-screen display, so nothing needs to be placed in a scene.
/// </summary>
public class GameTimer : MonoBehaviour
{
    private const int FirstSceneIndex = 0;

    private static double elapsed;
    // The level being played. Once it unloads the clock waits for the next StartLevel.
    private static Scene level;
    private static bool levelFinished;

    private GameObject display;
    private TMP_Text timeText;
    private TMP_Text deathsText;
    private int shownSeconds = -1;
    private int shownDeaths = -1;

    /// <summary>How many times Pino has died this run, in every level together.</summary>
    public static int Deaths { get; private set; }

    /// <summary>The run's time with hundredths, e.g. 04:07.52.</summary>
    public static string FinalTime
    {
        get
        {
            int hundredths = (int)(elapsed * 100.0);
            return $"{FormatSeconds(hundredths / 100)}.{hundredths % 100:00}";
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        elapsed = 0.0;
        Deaths = 0;
        level = default;
        levelFinished = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        var host = new GameObject("GameTimer");
        DontDestroyOnLoad(host);
        host.AddComponent<GameTimer>();
    }

    /// <summary>
    /// The player got control in this level. The first level starts a new run from zero;
    /// any other level carries on from the time and deaths so far.
    /// </summary>
    public static void StartLevel(Scene scene)
    {
        if (level == scene)
            return;

        level = scene;
        levelFinished = false;
        if (scene.buildIndex == FirstSceneIndex)
        {
            elapsed = 0.0;
            Deaths = 0;
        }
    }

    public static void CountDeath() => Deaths++;

    /// <summary>The level's goal was reached, so the clock stops.</summary>
    public static void FinishLevel() => levelFinished = true;

    private void Awake()
    {
        BuildUI();
        display.SetActive(false);
    }

    private void Update()
    {
        bool playing = level.IsValid() && level.isLoaded && Time.timeScale > 0f;
        if (display.activeSelf != playing)
            display.SetActive(playing);

        if (!playing)
            return;

        if (!levelFinished)
            elapsed += Time.deltaTime;

        int seconds = (int)elapsed;
        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            timeText.text = FormatSeconds(seconds);
        }

        if (Deaths != shownDeaths)
        {
            shownDeaths = Deaths;
            deathsText.text = $"Deaths: {Deaths}";
        }
    }

    private static string FormatSeconds(int seconds)
    {
        int hours = seconds / 3600;
        string minutesAndSeconds = $"{seconds / 60 % 60:00}:{seconds % 60:00}";
        return hours > 0 ? $"{hours}:{minutesAndSeconds}" : minutesAndSeconds;
    }

    private void BuildUI()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40; // same as the objective note: under the pop-ups and fades

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        display = new GameObject("Display", typeof(RectTransform));
        display.transform.SetParent(transform, false);
        Stretch((RectTransform)display.transform);

        ObjectiveNoteStyle style = Resources.Load<ObjectiveNoteStyle>("UI/ObjectiveNoteStyle");

        // Top centre, just above where the checkpoint banner appears.
        timeText = AddLabel("Time", new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(170f, 48f), 32f, style);
        // Top left, mirroring the note's "Tab  Note" label in the top right.
        deathsText = AddLabel("Deaths", new Vector2(0f, 1f), new Vector2(28f, -24f), new Vector2(200f, 44f), 24f, style);
    }

    // A dark box with centred text, pinned to a corner or edge of the screen.
    private TMP_Text AddLabel(string name, Vector2 anchor, Vector2 position, Vector2 size, float fontSize, ObjectiveNoteStyle style)
    {
        var box = new GameObject(name, typeof(RectTransform), typeof(Image));
        box.transform.SetParent(display.transform, false);
        RectTransform rect = (RectTransform)box.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image background = box.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.35f);
        background.raycastTarget = false;

        var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(rect, false);
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        Stretch(text.rectTransform);
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(1f, 1f, 1f, 0.95f);
        text.raycastTarget = false;

        if (style != null && style.font != null)
        {
            text.font = style.font;
            text.fontSize *= style.fontScale;
        }

        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
