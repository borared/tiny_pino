using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The settings panel, opened from the start and pause menus by SettingsMenuButton.
/// It builds its own UI. The menu behind it is hidden while it is open, so the room shows
/// next to the panel and brightness, field of view and quality can be judged as they change.
/// The values themselves live in GameSettings.
/// </summary>
public class SettingsMenu : MonoBehaviour
{
    private const float PanelWidth = 800f;
    private const float PanelHeight = 980f;
    private const float PadX = 56f;
    private const float RowHeight = 54f;
    private const float ControlX = 350f;
    private const float ControlWidth = PanelWidth - PadX - ControlX;
    private const float ValueWidth = 84f;
    private const float RowFontSize = 40f;
    // Waits for the last click before changing the screen, which flickers.
    private const float ScreenApplyDelay = 0.6f;

    private static readonly Color PanelColor = new(0.07f, 0.035f, 0.03f, 0.93f);
    private static readonly Color TextColor = Color.white;
    private static readonly Color MutedColor = new(1f, 1f, 1f, 0.6f);
    private static readonly Color AccentColor = new(0.958f, 1f, 0f); // the menu titles' yellow
    private static readonly Color TrackColor = new(1f, 1f, 1f, 0.22f);

    private static readonly (string keys, string action)[] Controls =
    {
        ("W A S D", "Walk"),
        ("Mouse", "Look around"),
        ("Space", "Jump"),
        ("F", "Pick up, drop, grab or use"),
        ("Hold left click or G", "Aim, let go to throw"),
        ("Q / E", "Climb a rope"),
        ("E", "Unscrew, with the screwdriver"),
        ("Tab", "Pino's note"),
        ("Esc", "Pause"),
    };

    private static SettingsMenu instance;

    private readonly List<Action> refreshers = new();
    private Canvas canvas;
    private Canvas menuCanvas;
    private TMP_FontAsset titleFont;
    private TMP_FontAsset textFont;
    private TMP_Text title;
    private TMP_Text pageButtonText;
    private GameObject resetButton;
    private GameObject settingsPage;
    private GameObject controlsPage;

    private readonly List<Vector2Int> screenSizes = new();
    private Vector2Int screenSize;
    private bool fullscreen;
    private float applyScreenAt = -1f;

    public static bool IsOpen => instance != null && instance.canvas.enabled;

    /// <param name="menuCanvas">The menu to hide until the panel closes. Its fonts are used for the panel.</param>
    public static void Open(Canvas menuCanvas)
    {
        if (IsOpen)
            return;

        if (instance == null)
        {
            instance = new GameObject("SettingsMenu").AddComponent<SettingsMenu>();
            instance.PickFonts(menuCanvas);
            instance.BuildUI();
        }

        instance.Show(menuCanvas);
    }

    private void Show(Canvas menu)
    {
        menuCanvas = menu;
        menuCanvas.enabled = false;
        canvas.enabled = true;
        ReadScreen();
        ShowControls(false);
        Refresh();
    }

    private void Close()
    {
        if (applyScreenAt >= 0f)
            ApplyScreen();

        GameSettings.Save();
        canvas.enabled = false;
        if (menuCanvas != null)
            menuCanvas.enabled = true;
    }

    private void Update()
    {
        if (!canvas.enabled)
            return;

        // The menu went away underneath, e.g. Start was clicked just before Settings.
        if (menuCanvas == null || !menuCanvas.gameObject.activeInHierarchy)
        {
            Close();
            return;
        }

        if (applyScreenAt >= 0f && Time.unscaledTime >= applyScreenAt)
            ApplyScreen();

        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            if (controlsPage.activeSelf)
                ShowControls(false);
            else
                Close();
        }
    }

    private void Refresh()
    {
        foreach (Action refresh in refreshers)
            refresh();
    }

    private void ShowControls(bool show)
    {
        controlsPage.SetActive(show);
        settingsPage.SetActive(!show);
        resetButton.SetActive(!show);
        title.text = show ? "Controls" : "Settings";
        pageButtonText.text = show ? "Settings" : "Controls";
    }

    private void ResetToDefaults()
    {
        GameSettings.ResetToDefaults();

        Vector2Int display = DisplaySize();
        if (!fullscreen || screenSize != display)
        {
            fullscreen = true;
            screenSize = display;
            applyScreenAt = Time.unscaledTime;
        }

        Refresh();
    }

    // ---------- screen ----------

    private static Vector2Int DisplaySize() => new(Display.main.systemWidth, Display.main.systemHeight);

    private void ReadScreen()
    {
        applyScreenAt = -1f;
        fullscreen = Screen.fullScreen;
        screenSize = new Vector2Int(Screen.width, Screen.height);

        screenSizes.Clear();
        foreach (Resolution resolution in Screen.resolutions)
            AddScreenSize(new Vector2Int(resolution.width, resolution.height));
        AddScreenSize(DisplaySize());
        AddScreenSize(screenSize);
        screenSizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
    }

    // The same size is listed once per refresh rate, and the tiny ones are too small to play in.
    private void AddScreenSize(Vector2Int size)
    {
        if (!screenSizes.Contains(size) && (size == screenSize || size.x >= 1024 && size.y >= 576))
            screenSizes.Add(size);
    }

    private void StepScreenSize(int step)
    {
        int index = screenSizes.IndexOf(screenSize);
        screenSize = screenSizes[(index + step + screenSizes.Count) % screenSizes.Count];
        applyScreenAt = Time.unscaledTime + ScreenApplyDelay;
    }

    private void ToggleFullscreen()
    {
        fullscreen = !fullscreen;
        Vector2Int display = DisplaySize();
        if (fullscreen)
        {
            screenSize = display;
        }
        else
        {
            // A window as big as the display wouldn't fit, with its title bar and the taskbar.
            int fits = screenSizes.FindLastIndex(size => size.x <= display.x * 0.9f && size.y <= display.y * 0.9f);
            if (fits >= 0)
                screenSize = screenSizes[fits];
        }

        applyScreenAt = Time.unscaledTime + ScreenApplyDelay;
    }

    // Unity remembers the screen mode itself between runs. In the editor's Game view this does nothing.
    private void ApplyScreen()
    {
        applyScreenAt = -1f;
        Screen.SetResolution(screenSize.x, screenSize.y,
            fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }

    // ---------- UI ----------

    // The menu's largest text is its title; the buttons share the other font.
    private void PickFonts(Canvas menu)
    {
        TMP_Text largest = null;
        foreach (TMP_Text text in menu.GetComponentsInChildren<TMP_Text>(true))
        {
            if (largest == null || text.fontSize > largest.fontSize)
                largest = text;
            if (text.GetComponentInParent<Button>(true) != null)
                textFont = text.font;
        }

        if (largest != null)
            titleFont = largest.font;
    }

    private void BuildUI()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500; // above the menus and the objective note
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f; // the panel is tall, so its height has to fit
        gameObject.AddComponent<GraphicRaycaster>();

        RectTransform panel = NewRect("Panel", transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 0.5f);
        panel.anchoredPosition = new Vector2(50f, 0f);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        AddImage(panel, PanelColor).raycastTarget = true;

        title = AddText(panel, "Title", "", 84f, AccentColor, TextAlignmentOptions.Left);
        if (titleFont != null)
            title.font = titleFont;
        Place(title.rectTransform, PadX, 24f, PanelWidth - PadX * 2f, 110f);

        BuildSettingsPage(panel);
        BuildControlsPage(panel);

        const float buttonY = PanelHeight - 92f;
        const float buttonWidth = (PanelWidth - PadX * 2f) / 3f;
        pageButtonText = AddButton(panel, "Page", "Controls", PadX, buttonY, buttonWidth, 64f,
            () => ShowControls(!controlsPage.activeSelf));
        resetButton = AddButton(panel, "Reset", "Reset all", PadX + buttonWidth, buttonY, buttonWidth, 64f, ResetToDefaults).gameObject;
        AddButton(panel, "Back", "Back", PadX + buttonWidth * 2f, buttonY, buttonWidth, 64f, Close);
    }

    private void BuildSettingsPage(RectTransform panel)
    {
        RectTransform page = NewRect("Settings Page", panel);
        Stretch(page);
        settingsPage = page.gameObject;
        float y = 140f;

        AddHeader(page, "Sound", ref y);
        AddSlider(page, "Master volume", ref y, 0, 100, value => value + "%",
            () => GameSettings.MasterVolume * 100f, value => GameSettings.MasterVolume = value / 100f);
        AddSlider(page, "Music", ref y, 0, 100, value => value + "%",
            () => GameSettings.MusicVolume * 100f, value => GameSettings.MusicVolume = value / 100f);
        AddSlider(page, "Sound effects", ref y, 0, 100, value => value + "%",
            () => GameSettings.SfxVolume * 100f, value => GameSettings.SfxVolume = value / 100f);

        AddHeader(page, "Camera", ref y);
        AddSlider(page, "Mouse sensitivity", ref y,
            Mathf.RoundToInt(GameSettings.MinSensitivity * 10f), Mathf.RoundToInt(GameSettings.MaxSensitivity * 10f),
            value => (value / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
            () => GameSettings.MouseSensitivity * 10f, value => GameSettings.MouseSensitivity = value / 10f);
        AddSlider(page, "Field of view", ref y,
            Mathf.RoundToInt(GameSettings.MinFieldOfView), Mathf.RoundToInt(GameSettings.MaxFieldOfView),
            value => value.ToString(),
            () => GameSettings.FieldOfView, value => GameSettings.FieldOfView = value);

        AddHeader(page, "Display", ref y);
        int brightnessRange = Mathf.RoundToInt(GameSettings.MaxBrightness * 100f);
        AddSlider(page, "Brightness", ref y, 100 - brightnessRange, 100 + brightnessRange, value => value + "%",
            () => 100f + GameSettings.Brightness * 100f, value => GameSettings.Brightness = (value - 100) / 100f);
        AddChoice(page, "Fullscreen", ref y, () => OnOff(fullscreen), _ => ToggleFullscreen());
        AddChoice(page, "Resolution", ref y, () => $"{screenSize.x} x {screenSize.y}", StepScreenSize);
        AddChoice(page, "Quality", ref y, () => GameSettings.Quality.ToString(), StepQuality);
        AddChoice(page, "VSync", ref y, () => OnOff(GameSettings.VSync), _ => GameSettings.VSync = !GameSettings.VSync);
    }

    private static string OnOff(bool on) => on ? "On" : "Off";

    private static void StepQuality(int step)
    {
        int count = Enum.GetValues(typeof(GameSettings.QualityPreset)).Length;
        GameSettings.Quality = (GameSettings.QualityPreset)(((int)GameSettings.Quality + step + count) % count);
    }

    private void BuildControlsPage(RectTransform panel)
    {
        RectTransform page = NewRect("Controls Page", panel);
        Stretch(page);
        controlsPage = page.gameObject;

        float y = 170f;
        foreach ((string keys, string action) in Controls)
        {
            TMP_Text keyText = AddText(page, keys, keys, RowFontSize, AccentColor, TextAlignmentOptions.Left);
            Place(keyText.rectTransform, PadX, y, 290f, 64f);
            TMP_Text actionText = AddText(page, action, action, RowFontSize, TextColor, TextAlignmentOptions.Left);
            Place(actionText.rectTransform, ControlX, y, ControlWidth, 64f);
            y += 70f;
        }
    }

    private void AddHeader(RectTransform page, string text, ref float y)
    {
        y += 10f;
        TMP_Text header = AddText(page, text, text, 34f, MutedColor, TextAlignmentOptions.BottomLeft);
        Place(header.rectTransform, PadX, y, PanelWidth - PadX * 2f, 44f);
        RectTransform line = NewRect("Line", page);
        Place(line, PadX, y + 46f, PanelWidth - PadX * 2f, 2f);
        AddImage(line, TrackColor);
        y += 54f;
    }

    private void AddLabel(RectTransform page, string text, float y)
    {
        TMP_Text label = AddText(page, text, text, RowFontSize, TextColor, TextAlignmentOptions.Left);
        Place(label.rectTransform, PadX, y, ControlX - PadX, RowHeight);
    }

    // Every slider moves in whole steps; get and set convert to and from the setting's own unit.
    private void AddSlider(RectTransform page, string label, ref float y, int min, int max,
        Func<int, string> format, Func<float> get, Action<int> set)
    {
        AddLabel(page, label, y);

        const float trackWidth = ControlWidth - ValueWidth;
        const float handleWidth = 16f;
        RectTransform root = NewRect(label + " Slider", page);
        Place(root, ControlX, y, trackWidth, RowHeight);
        AddImage(root, Color.clear).raycastTarget = true; // so the whole row height can be clicked

        RectTransform track = NewRect("Track", root);
        StretchWide(track, 8f);
        AddImage(track, TrackColor);

        RectTransform area = NewRect("Area", root);
        StretchWide(area, 32f);
        area.offsetMin += new Vector2(handleWidth * 0.5f, 0f);
        area.offsetMax -= new Vector2(handleWidth * 0.5f, 0f);

        RectTransform fillArea = NewRect("Fill Area", area);
        StretchWide(fillArea, 8f);
        fillArea.offsetMin -= new Vector2(handleWidth * 0.5f, 0f); // start at the end of the track
        RectTransform fill = NewRect("Fill", fillArea);
        fill.sizeDelta = Vector2.zero;
        AddImage(fill, AccentColor);

        RectTransform handle = NewRect("Handle", area);
        handle.sizeDelta = new Vector2(handleWidth, 0f);
        Image handleImage = AddImage(handle, Color.white);

        Slider slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = true;

        TMP_Text valueText = AddText(page, label + " Value", "", RowFontSize, TextColor, TextAlignmentOptions.Right);
        Place(valueText.rectTransform, ControlX + trackWidth, y, ValueWidth, RowHeight);

        slider.onValueChanged.AddListener(value =>
        {
            int whole = Mathf.RoundToInt(value);
            set(whole);
            valueText.text = format(whole);
        });
        refreshers.Add(() =>
        {
            int whole = Mathf.RoundToInt(get());
            slider.SetValueWithoutNotify(whole);
            valueText.text = format(whole);
        });

        y += RowHeight;
    }

    // "<  value  >": change is called with -1 or 1.
    private void AddChoice(RectTransform page, string label, ref float y, Func<string> get, Action<int> change)
    {
        AddLabel(page, label, y);

        const float arrowWidth = 60f;
        TMP_Text valueText = AddText(page, label + " Value", "", RowFontSize, TextColor, TextAlignmentOptions.Center);
        Place(valueText.rectTransform, ControlX + arrowWidth, y, ControlWidth - arrowWidth * 2f, RowHeight);

        AddButton(page, label + " Previous", "<", ControlX, y, arrowWidth, RowHeight, () => Change(-1));
        AddButton(page, label + " Next", ">", ControlX + ControlWidth - arrowWidth, y, arrowWidth, RowHeight, () => Change(1));
        refreshers.Add(() => valueText.text = get());

        y += RowHeight;

        void Change(int step)
        {
            change(step);
            Refresh();
        }
    }

    private TMP_Text AddButton(RectTransform parent, string name, string text, float x, float y, float width, float height,
        UnityEngine.Events.UnityAction onClick)
    {
        TMP_Text label = AddText(parent, name, text, 46f, Color.white, TextAlignmentOptions.Center);
        Place(label.rectTransform, x, y, width, height);
        label.raycastTarget = true;

        Button button = label.gameObject.AddComponent<Button>();
        button.targetGraphic = label;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.highlightedColor = AccentColor;
        colors.pressedColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.6f);
        colors.selectedColor = Color.white;
        button.colors = colors;
        button.onClick.AddListener(onClick);
        return label;
    }

    private TMP_Text AddText(RectTransform parent, string name, string text, float size, Color color, TextAlignmentOptions alignment)
    {
        var tmp = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        if (textFont != null)
            tmp.font = textFont;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    // Positions from the parent's top-left corner, y going down.
    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    // Full width, fixed height, centred vertically.
    private static void StretchWide(RectTransform rect, float height)
    {
        rect.anchorMin = new Vector2(0f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, height);
    }
}
