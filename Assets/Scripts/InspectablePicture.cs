using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A picture Pino can look at up close. Put it on the picture's GameObject (the one with the SpriteRenderer).
/// When Pino stands near it, PlayerPickup shows "Press E to look at the picture"; pressing E zooms the picture
/// up to fill the screen. E, Esc or a click puts it back. Pino can't move or look around while it's open.
/// It builds its own UI.
/// </summary>
public class InspectablePicture : MonoBehaviour
{
    private static readonly List<InspectablePicture> pictures = new();
    private static InspectablePicture openPicture;
    private static int closedFrame = -10;

    /// <summary>True while a picture is open (and for the frame after it closes, so the same key press does nothing else).</summary>
    public static bool IsOpen => openPicture != null || closedFrame >= Time.frameCount - 1;

    [Tooltip("The picture to show. Leave empty to use this object's SpriteRenderer sprite.")]
    [SerializeField] private Sprite picture;
    [Tooltip("Turns the picture on screen, in degrees, if it comes out sideways.")]
    [SerializeField] private float screenRotation = 0f;
    [Tooltip("How much of the screen height the picture fills (0 to 1).")]
    [SerializeField, Range(0.2f, 1f)] private float screenFill = 0.8f;
    [Tooltip("Text under the picture. Leave empty for none.")]
    [SerializeField, TextArea] private string caption = "";
    [Tooltip("Seconds for the zoom in and out.")]
    [SerializeField, Min(0.01f)] private float zoomTime = 0.25f;
    [Tooltip("Optional font for the text. Leave empty for the TextMesh Pro default.")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Audio SFX")]
    [Tooltip("Sound played when the picture opens (optional), like a paper rustle.")]
    public AudioClip openSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    private Renderer pictureRenderer;
    private Collider pictureCollider;

    private Canvas canvas;
    private Image backdrop;
    private RectTransform pictureRect;
    private CanvasGroup group;
    private AudioSource audioSource;

    private PlayerController playerController;
    private MouseLook mouseLook;
    private bool playerWasEnabled;
    private bool lookWasEnabled;
    private int openedFrame;
    private float zoom;     // 0 = closed, 1 = fully open
    private bool closing;

    void Awake()
    {
        pictureRenderer = GetComponent<Renderer>();
        pictureCollider = GetComponent<Collider>();
        if (picture == null && TryGetComponent(out SpriteRenderer sr))
            picture = sr.sprite;
    }

    void OnEnable() => pictures.Add(this);

    void OnDisable()
    {
        pictures.Remove(this);
        if (openPicture == this)
            Finish();
    }

    void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    /// <summary>The nearest picture within maxDistance of Pino, or null.</summary>
    public static InspectablePicture FindNearest(Func<Vector3, Vector3> closestPointOnReacher, float maxDistance)
    {
        InspectablePicture nearest = null;
        float closest = maxDistance;

        foreach (InspectablePicture p in pictures)
        {
            float distance = p.DistanceTo(closestPointOnReacher(p.transform.position));
            if (distance <= closest)
            {
                closest = distance;
                nearest = p;
            }
        }

        return nearest;
    }

    public float DistanceTo(Vector3 position)
    {
        Vector3 nearestPoint;
        if (pictureCollider != null && pictureCollider.enabled)
            nearestPoint = pictureCollider.bounds.ClosestPoint(position);
        else if (pictureRenderer != null)
            nearestPoint = pictureRenderer.bounds.ClosestPoint(position);
        else
            nearestPoint = transform.position;
        return Vector3.Distance(position, nearestPoint);
    }

    /// <summary>Zooms the picture up onto the screen.</summary>
    public void Open()
    {
        if (openPicture != null || picture == null)
            return;

        if (canvas == null)
            BuildUI();

        openPicture = this;
        openedFrame = Time.frameCount;
        closing = false;
        zoom = 0f;

        // Freeze Pino and the camera while looking.
        playerController = FindFirstObjectByType<PlayerController>();
        mouseLook = FindFirstObjectByType<MouseLook>();
        playerWasEnabled = playerController != null && playerController.enabled;
        lookWasEnabled = mouseLook != null && mouseLook.enabled;
        if (playerController != null)
            playerController.enabled = false;
        if (mouseLook != null)
            mouseLook.enabled = false;

        ApplyZoom();
        canvas.enabled = true;

        if (openSFX != null)
            audioSource.PlayOneShot(openSFX, sfxVolume);
    }

    public void Close()
    {
        if (openPicture == this)
            closing = true;
    }

    void Update()
    {
        if (openPicture != this || Time.timeScale == 0f)
            return;

        // The E press that opened it shouldn't close it too.
        if (!closing && Time.frameCount != openedFrame && ClosePressed())
            closing = true;

        float step = Time.unscaledDeltaTime / zoomTime;
        zoom = Mathf.Clamp01(zoom + (closing ? -step : step));
        ApplyZoom();

        if (closing && zoom <= 0f)
            Finish();
    }

    // Esc also reaches MouseLook (which unlocks the cursor) once it's back on; lock it again after everyone has run.
    void LateUpdate()
    {
        if (closedFrame == Time.frameCount && Cursor.lockState != CursorLockMode.Locked && Time.timeScale != 0f)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private static bool ClosePressed()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        return (keyboard != null && (keyboard.eKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame ||
                                     keyboard.fKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
            || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
    }

    private void Finish()
    {
        openPicture = null;
        closedFrame = Time.frameCount;
        if (canvas != null)
            canvas.enabled = false;

        if (playerController != null && playerWasEnabled)
            playerController.enabled = true;
        if (mouseLook != null && lookWasEnabled)
            mouseLook.enabled = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void ApplyZoom()
    {
        float t = 1f - Mathf.Pow(1f - zoom, 3f); // ease out
        group.alpha = t;
        pictureRect.localScale = Vector3.one * Mathf.Lerp(0.4f, 1f, t);
    }

    // ---------- UI ----------

    private void BuildUI()
    {
        // Its own object so it isn't scaled or turned with the picture in the room.
        GameObject root = new($"{name} Inspect UI", typeof(RectTransform));
        canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 450; // under the screw minigame and pause menu fades
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f; // size by height, so the picture fits any aspect ratio
        group = root.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        audioSource = root.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        canvas.enabled = false;

        RectTransform rootRect = (RectTransform)root.transform;

        backdrop = NewImage("Backdrop", rootRect);
        backdrop.color = new Color(0f, 0f, 0f, 0.75f);
        RectTransform back = backdrop.rectTransform;
        back.anchorMin = Vector2.zero;
        back.anchorMax = Vector2.one;
        back.offsetMin = back.offsetMax = Vector2.zero;

        // Fit the picture in a box of screenFill of the height, keeping its shape; turned if asked.
        Image image = NewImage("Picture", rootRect);
        image.sprite = picture;
        image.preserveAspect = true;
        pictureRect = image.rectTransform;
        pictureRect.anchorMin = pictureRect.anchorMax = new Vector2(0.5f, 0.5f);
        pictureRect.anchoredPosition = new Vector2(0f, 30f);
        pictureRect.localRotation = Quaternion.Euler(0f, 0f, screenRotation);

        float maxHeight = 1080f * screenFill;
        float maxWidth = 1920f * 0.9f;
        Vector2 size = picture.rect.size;
        bool sideways = Mathf.Abs(Mathf.DeltaAngle(screenRotation, 90f)) < 45f ||
                        Mathf.Abs(Mathf.DeltaAngle(screenRotation, -90f)) < 45f;
        // When turned sideways the picture's width runs up the screen.
        float onScreenW = sideways ? size.y : size.x;
        float onScreenH = sideways ? size.x : size.y;
        float fit = Mathf.Min(maxWidth / onScreenW, maxHeight / onScreenH);
        pictureRect.sizeDelta = size * fit;

        TMP_Text hint = NewText("Hint", rootRect, 34f);
        RectTransform hintRect = hint.rectTransform;
        hintRect.anchorMin = hintRect.anchorMax = new Vector2(0.5f, 0f);
        hintRect.anchoredPosition = new Vector2(0f, 45f);
        hintRect.sizeDelta = new Vector2(1600f, 60f);
        hint.text = "<size=80%>Press E, Esc or click to put it down</size>";

        if (!string.IsNullOrWhiteSpace(caption))
        {
            TMP_Text captionText = NewText("Caption", rootRect, 44f);
            RectTransform captionRect = captionText.rectTransform;
            captionRect.anchorMin = captionRect.anchorMax = new Vector2(0.5f, 0f);
            captionRect.anchoredPosition = new Vector2(0f, 110f);
            captionRect.sizeDelta = new Vector2(1600f, 80f);
            captionText.text = caption;
        }
    }

    private static Image NewImage(string objectName, RectTransform parent)
    {
        GameObject go = new(objectName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private TMP_Text NewText(string objectName, RectTransform parent, float size)
    {
        GameObject go = new(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 200);
        text.raycastTarget = false;
        return text;
    }
}
