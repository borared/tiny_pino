using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The click-to-unscrew minigame. Opened by PlayerPickup when Pino carries the screwdriver to a VentScrew and presses E.
/// Click as fast as you can: each click unscrews it a bit, and it slowly tightens again while you stop.
/// It fills the screen, but the game doesn't freeze: the camera and Pino keep moving behind the dimmed overlay.
/// Walking out of reach, dropping the screwdriver or pressing Esc stops it, and the screw keeps its progress.
/// It builds its own UI. Add it to a GameObject yourself only to change its settings; otherwise one is made when needed.
/// </summary>
public class ScrewMinigame : MonoBehaviour
{
    private static ScrewMinigame instance;

    /// <summary>True while the minigame is running (and for the frame after it stops).</summary>
    public static bool IsOpen => instance != null && (instance.open || instance.closedFrame >= Time.frameCount - 1);

    [Header("Tuning")]
    [Tooltip("Progress added by one click (1 = fully out).")]
    [SerializeField, Range(0.01f, 0.5f)] private float progressPerClick = 0.07f;
    [Tooltip("Progress lost per second once you stop clicking.")]
    [SerializeField, Min(0f)] private float drainPerSecond = 0.15f;
    [Tooltip("Seconds after a click before the screw starts tightening again.")]
    [SerializeField, Min(0f)] private float drainDelay = 0.3f;
    [Tooltip("Seconds the panel stays up after the screw comes out.")]
    [SerializeField, Min(0f)] private float finishDelay = 0.5f;

    [Header("Look")]
    [Tooltip("Optional font for the panel text. Leave empty for the TextMesh Pro default.")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Color screwColor = new(0.72f, 0.74f, 0.78f);
    [SerializeField] private Color fillColor = new(0.45f, 0.85f, 0.4f);
    [SerializeField] private Color drainColor = new(0.95f, 0.45f, 0.35f);

    [Header("Audio SFX")]
    [Tooltip("Sound played on every click (optional).")]
    public AudioClip clickSFX;
    [Tooltip("Sound played when the screw comes out (optional).")]
    public AudioClip doneSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    private const float ScrewSize = 320f;

    private Canvas canvas;
    private RectTransform screwRect;
    private RectTransform fillRect;
    private Image fillImage;
    private TMP_Text titleText;
    private TMP_Text counterText;
    private AudioSource audioSource;

    private VentScrew screw;
    private Func<bool> stillInReach;
    private bool open;
    private float progress;
    private float lastClickTime;
    private float punch;
    private float shownSpin;
    private float finishedTime = -1f;
    private int closedFrame = -10;

    /// <param name="inReach">Checked every frame; the minigame stops once it returns false (Pino walked off or dropped the screwdriver).</param>
    public static void Open(VentScrew target, Func<bool> inReach)
    {
        if (target == null || target.IsRemoved)
            return;

        if (instance == null)
            instance = FindFirstObjectByType<ScrewMinigame>();
        if (instance == null)
            instance = new GameObject("ScrewMinigame").AddComponent<ScrewMinigame>();

        instance.Show(target, inReach);
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        BuildUI();
        canvas.enabled = false;
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void Show(VentScrew target, Func<bool> inReach)
    {
        if (open)
            return;

        screw = target;
        stillInReach = inReach;
        progress = screw.Progress;
        lastClickTime = Time.time;
        punch = 0f;
        shownSpin = progress;
        finishedTime = -1f;
        open = true;

        titleText.text = "Click fast to unscrew!";
        VentCover cover = VentCover.For(screw);
        string count = cover != null
            ? $"Screw {Mathf.Min(cover.RemovedCount + 1, cover.ScrewCount)}/{cover.ScrewCount}"
            : "";
        counterText.text = (count.Length > 0 ? count + "\n" : "") + "<size=70%>Esc to stop</size>";

        UpdateVisuals();
        canvas.enabled = true;
    }

    void Update()
    {
        if (!open)
            return;

        // The pause menu stops time; wait for it like the rest of the game.
        if (Time.timeScale == 0f)
            return;

        float now = Time.time;
        float dt = Time.deltaTime;

        if (finishedTime >= 0f)
        {
            punch = Mathf.MoveTowards(punch, 0f, dt * 4f);
            UpdateVisuals();
            if (now - finishedTime >= finishDelay)
                Close();
            return;
        }

        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
            screw == null || (stillInReach != null && !stillInReach()))
        {
            Close();
            return;
        }

        // Any click counts: the cursor stays locked to the camera, so there is nothing to aim at.
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            progress += progressPerClick;
            lastClickTime = now;
            punch = 1f;
            if (clickSFX != null)
                audioSource.PlayOneShot(clickSFX, sfxVolume);
        }
        else if (now - lastClickTime > drainDelay)
        {
            progress = Mathf.Max(0f, progress - drainPerSecond * dt);
        }

        progress = Mathf.Clamp01(progress);
        screw.SetProgress(progress);
        punch = Mathf.MoveTowards(punch, 0f, dt * 6f);

        if (screw.IsRemoved)
        {
            finishedTime = now;
            punch = 1f;
            titleText.text = "Got it!";
            if (doneSFX != null)
                audioSource.PlayOneShot(doneSFX, sfxVolume);
        }

        UpdateVisuals();
    }

    // Esc also reaches MouseLook, which unlocks the cursor in its own Update; lock it again after everyone has run.
    void LateUpdate()
    {
        if (closedFrame == Time.frameCount && Cursor.lockState != CursorLockMode.Locked && Time.timeScale != 0f)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void UpdateVisuals()
    {
        // The head turns counter-clockwise as it loosens, and catches up smoothly after each click.
        shownSpin = Mathf.Lerp(shownSpin, progress, 1f - Mathf.Exp(-18f * Time.deltaTime));
        screwRect.localRotation = Quaternion.Euler(0f, 0f, shownSpin * 4f * 360f);

        float scale = 1f + 0.15f * punch;
        screwRect.localScale = new Vector3(scale, scale, 1f);
        screwRect.anchoredPosition = punch > 0.01f
            ? UnityEngine.Random.insideUnitCircle * (8f * punch)
            : Vector2.zero;

        fillRect.anchorMax = new Vector2(progress, 1f);
        bool draining = finishedTime < 0f && progress > 0f && Time.time - lastClickTime > drainDelay;
        fillImage.color = draining ? drainColor : fillColor;
    }

    private void Close()
    {
        if (!open)
            return;

        open = false;
        canvas.enabled = false;
        screw = null;
        stillInReach = null;
        closedFrame = Time.frameCount;
    }

    // ---------- UI ----------

    private void BuildUI()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Full screen, dimmed just enough that the game stays visible (and keeps running) behind it.
        RectTransform root = (RectTransform)transform;
        Image dim = NewImage("Dim", root, new Color(0f, 0f, 0f, 0.5f));
        Stretch(dim.rectTransform);

        titleText = NewText("Title", root, 64f);
        Place(titleText.rectTransform, new Vector2(0f, 330f), new Vector2(1400f, 120f));

        // The screw head: a round head with a cross slot, turned as a whole.
        Sprite circle = MakeCircleSprite(256);
        // The holder keeps the screw in the middle of the screen; the head inside it shakes and turns.
        RectTransform holder = new GameObject("ScrewHolder", typeof(RectTransform)).GetComponent<RectTransform>();
        holder.SetParent(root, false);
        Place(holder, Vector2.zero, new Vector2(ScrewSize, ScrewSize));

        Image head = NewImage("Screw", holder, screwColor);
        head.sprite = circle;
        screwRect = head.rectTransform;
        Place(screwRect, Vector2.zero, new Vector2(ScrewSize, ScrewSize));

        Image rim = NewImage("Rim", screwRect, new Color(0f, 0f, 0f, 0.25f));
        rim.sprite = circle;
        Place(rim.rectTransform, Vector2.zero, new Vector2(ScrewSize * 0.86f, ScrewSize * 0.86f));
        Image face = NewImage("Face", screwRect, screwColor * 1.08f);
        face.sprite = circle;
        Place(face.rectTransform, Vector2.zero, new Vector2(ScrewSize * 0.8f, ScrewSize * 0.8f));

        Color slot = new(0.18f, 0.18f, 0.2f);
        Place(NewImage("SlotA", screwRect, slot).rectTransform, Vector2.zero, new Vector2(ScrewSize * 0.62f, ScrewSize * 0.11f));
        Place(NewImage("SlotB", screwRect, slot).rectTransform, Vector2.zero, new Vector2(ScrewSize * 0.11f, ScrewSize * 0.62f));

        // Progress bar under the screw.
        Image barBack = NewImage("Bar", root, new Color(1f, 1f, 1f, 0.2f));
        Place(barBack.rectTransform, new Vector2(0f, -260f), new Vector2(640f, 36f));
        fillImage = NewImage("Fill", barBack.rectTransform, fillColor);
        fillRect = fillImage.rectTransform;
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;

        counterText = NewText("Counter", root, 44f);
        Place(counterText.rectTransform, new Vector2(0f, -360f), new Vector2(1000f, 140f));
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Image NewImage(string name, RectTransform parent, Color color)
    {
        GameObject go = new(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TMP_Text NewText(string name, RectTransform parent, float size)
    {
        GameObject go = new(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static Sprite MakeCircleSprite(int size)
    {
        Texture2D texture = new(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        float radius = size * 0.5f;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius));
                byte alpha = (byte)(Mathf.Clamp01(radius - distance) * 255f); // soft 1px edge
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
