using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A picture Pino can look at up close. Put it on the picture's GameObject (the one with the SpriteRenderer).
/// When Pino stands near it, PlayerPickup shows "Press F to look at the picture"; pressing F zooms the picture
/// up to fill the screen. Scroll to zoom in, hold the left mouse button and drag to move it around.
/// F, Esc or a right click puts it back. Pino can't move or look around while it's open.
/// It builds its own UI. With Show Frame on, the 3D frame the picture hangs in is shown around it too: a camera
/// films just the frame (moved to Frame Layer for that) into a texture while the picture is open.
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

    [Header("Looking closer")]
    [Tooltip("How far the scroll wheel zooms in (1 = no zoom).")]
    [SerializeField, Range(1f, 8f)] private float maxViewZoom = 3f;
    [Tooltip("How much one scroll wheel notch zooms.")]
    [SerializeField, Range(1.02f, 2f)] private float zoomPerNotch = 1.2f;
    [Tooltip("How fast the picture follows the mouse while dragging.")]
    [SerializeField, Min(0f)] private float dragSpeed = 1f;
    [Tooltip("How quickly zooming eases in (higher is snappier).")]
    [SerializeField, Min(1f)] private float viewSmoothing = 14f;

    [Header("Frame")]
    [Tooltip("Show the 3D frame around the picture, not just the picture.")]
    [SerializeField] private bool showFrame = true;
    [Tooltip("The frame object (everything under it is shown). Leave empty to use this object's topmost parent.")]
    [SerializeField] private Transform frame;
    [Tooltip("An empty layer the frame is moved to while it's filmed. Nothing else should use it.")]
    [SerializeField, Range(8, 31)] private int frameLayer = 31;
    [Tooltip("Height in pixels of the filmed frame.")]
    [SerializeField, Range(256, 4096)] private int frameResolution = 2048;
    [Tooltip("Space left around the frame, as a fraction of its size.")]
    [SerializeField, Range(0f, 0.5f)] private float framePadding = 0.04f;

    [Header("Audio SFX")]
    [Tooltip("Sound played when the picture opens (optional), like a paper rustle.")]
    public AudioClip openSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    private Renderer pictureRenderer;
    private Collider pictureCollider;

    private Canvas canvas;
    private Image backdrop;
    private RectTransform pictureRect;
    private Image pictureImage;
    private RawImage frameImage;
    private Camera frameCamera;
    private RenderTexture frameTexture;
    private readonly List<(GameObject go, int layer)> movedLayers = new();
    private CanvasGroup group;
    private AudioSource audioSource;

    private PlayerController playerController;
    private MouseLook mouseLook;
    private bool playerWasEnabled;
    private bool lookWasEnabled;
    private int openedFrame;
    private float zoom;     // 0 = closed, 1 = fully open
    private float viewZoom = 1f;        // scroll wheel zoom, eased toward targetViewZoom
    private float targetViewZoom = 1f;
    private Vector2 pan;                // how far the picture is dragged from the centre, in canvas units
    private static readonly Vector2 restingPosition = new(0f, 30f);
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
        if (frameCamera != null)
            Destroy(frameCamera.gameObject);
        if (frameTexture != null)
            frameTexture.Release();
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
        viewZoom = targetViewZoom = 1f;
        pan = Vector2.zero;

        // Freeze Pino and the camera while looking.
        playerController = FindFirstObjectByType<PlayerController>();
        mouseLook = FindFirstObjectByType<MouseLook>();
        playerWasEnabled = playerController != null && playerController.enabled;
        lookWasEnabled = mouseLook != null && mouseLook.enabled;
        if (playerController != null)
            playerController.enabled = false;
        if (mouseLook != null)
            mouseLook.enabled = false;

        bool framed = showFrame && StartFilmingFrame();
        pictureImage.enabled = !framed;
        frameImage.enabled = framed;
        pictureRect = framed ? frameImage.rectTransform : pictureImage.rectTransform;

        ApplyZoom();
        canvas.enabled = true;

        ObjectiveNote.Complete(ObjectiveStep.FindClue);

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

        // The F press that opened it shouldn't close it too.
        if (!closing && Time.frameCount != openedFrame && ClosePressed())
            closing = true;

        if (!closing)
            HandleLookInput();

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
            || (mouse != null && mouse.rightButton.wasPressedThisFrame);
    }

    /// <summary>Scroll wheel zooms in and out about the middle of the screen; left mouse drag moves the picture.</summary>
    private void HandleLookInput()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
            return;

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f)
            targetViewZoom = Mathf.Clamp(targetViewZoom * Mathf.Pow(zoomPerNotch, Mathf.Sign(scroll)), 1f, maxViewZoom);
        if (mouse.middleButton.wasPressedThisFrame)
            targetViewZoom = 1f; // middle click: back to the whole picture

        // Ease toward the wanted zoom, keeping the point in the middle of the screen where it is.
        float previous = viewZoom;
        viewZoom = Mathf.Lerp(viewZoom, targetViewZoom, 1f - Mathf.Exp(-viewSmoothing * Time.unscaledDeltaTime));
        if (Mathf.Abs(viewZoom - targetViewZoom) < 0.001f)
            viewZoom = targetViewZoom;
        pan *= viewZoom / previous;

        // The cursor stays locked, but the mouse still reports how far it moved.
        if (mouse.leftButton.isPressed)
            pan += mouse.delta.ReadValue() / Mathf.Max(canvas.scaleFactor, 0.01f) * dragSpeed;

        pan = ClampPan(pan);
    }

    /// <summary>Keeps the picture's edges from being dragged past the edges of the screen.</summary>
    private Vector2 ClampPan(Vector2 wanted)
    {
        Vector2 size = pictureRect.sizeDelta * viewZoom;
        bool sideways = Mathf.Abs(Mathf.DeltaAngle(screenRotation, 90f)) < 45f ||
                        Mathf.Abs(Mathf.DeltaAngle(screenRotation, -90f)) < 45f;
        if (sideways)
            size = new Vector2(size.y, size.x);

        Rect screen = ((RectTransform)canvas.transform).rect;
        float limitX = Mathf.Max(0f, (size.x - screen.width) * 0.5f);
        float limitY = Mathf.Max(0f, (size.y - screen.height) * 0.5f);
        return new Vector2(Mathf.Clamp(wanted.x, -limitX, limitX), Mathf.Clamp(wanted.y, -limitY, limitY));
    }

    private void Finish()
    {
        openPicture = null;
        closedFrame = Time.frameCount;
        if (canvas != null)
            canvas.enabled = false;
        StopFilmingFrame();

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
        pictureRect.localScale = Vector3.one * (Mathf.Lerp(0.4f, 1f, t) * viewZoom);
        pictureRect.anchoredPosition = restingPosition + pan;
    }

    // ---------- Frame ----------

    /// <summary>Points a camera at the frame and shows what it sees. False if there's no frame to show.</summary>
    private bool StartFilmingFrame()
    {
        Transform root = frame != null ? frame : transform.root;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return false;

        // Look at the picture face on, from the side the player is on, with the picture's up as up.
        Vector3 forward = transform.forward;
        Vector3 up = transform.up;
        Camera viewer = Camera.main;
        if (viewer != null && Vector3.Dot(viewer.transform.position - transform.position, forward) > 0f)
            forward = -forward;
        Quaternion look = Quaternion.LookRotation(forward, up);
        Quaternion toLocal = Quaternion.Inverse(look);

        // The frame's extent in that view, from the meshes themselves (tighter than world bounds).
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (Renderer r in renderers)
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy)
                continue;
            Bounds local; Matrix4x4 toWorld;
            if (r is SpriteRenderer sr && sr.sprite != null) { local = sr.sprite.bounds; toWorld = r.localToWorldMatrix; }
            else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) { local = mf.sharedMesh.bounds; toWorld = r.localToWorldMatrix; }
            else { local = r.bounds; toWorld = Matrix4x4.identity; }

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = toLocal * toWorld.MultiplyPoint3x4(corner);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }
        if (float.IsInfinity(min.x))
            return false;

        Vector3 size = max - min;
        float halfW = size.x * 0.5f * (1f + framePadding * 2f);
        float halfH = size.y * 0.5f * (1f + framePadding * 2f);
        if (halfW <= 0f || halfH <= 0f)
            return false;
        float aspect = halfW / halfH;

        int height = frameResolution;
        int width = Mathf.Clamp(Mathf.RoundToInt(height * aspect), 16, 4096);
        if (frameTexture == null || frameTexture.width != width || frameTexture.height != height)
        {
            if (frameTexture != null)
                frameTexture.Release();
            frameTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = $"{name} Frame" };
        }

        if (frameCamera == null)
        {
            GameObject camObject = new($"{name} Frame Camera");
            frameCamera = camObject.AddComponent<Camera>();
            frameCamera.clearFlags = CameraClearFlags.SolidColor;
            frameCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            frameCamera.orthographic = true;
            frameCamera.allowHDR = false;
            frameCamera.enabled = false;
        }

        Vector3 centre = new((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, min.z);
        float margin = Mathf.Max(size.z, 0.01f) + 0.1f;
        frameCamera.transform.SetPositionAndRotation(look * (centre - Vector3.forward * margin), look);
        frameCamera.orthographicSize = halfH;
        frameCamera.aspect = aspect;
        frameCamera.nearClipPlane = 0.01f;
        frameCamera.farClipPlane = margin + size.z + 0.1f;
        frameCamera.cullingMask = 1 << frameLayer;
        frameCamera.targetTexture = frameTexture;

        // Only the frame goes on the filmed layer. Every scene camera and light still sees that layer.
        movedLayers.Clear();
        foreach (Renderer r in renderers)
        {
            movedLayers.Add((r.gameObject, r.gameObject.layer));
            r.gameObject.layer = frameLayer;
        }
        frameCamera.enabled = true;

        frameImage.texture = frameTexture;
        frameImage.rectTransform.sizeDelta = FitOnScreen(new Vector2(width, height));
        return true;
    }

    private void StopFilmingFrame()
    {
        if (frameCamera != null)
            frameCamera.enabled = false;
        foreach ((GameObject go, int layer) in movedLayers)
            if (go != null)
                go.layer = layer;
        movedLayers.Clear();
    }

    /// <summary>Size for something of this shape to fit in screenFill of the height, allowing for screenRotation.</summary>
    private Vector2 FitOnScreen(Vector2 size)
    {
        float maxHeight = 1080f * screenFill;
        float maxWidth = 1920f * 0.9f;
        bool sideways = Mathf.Abs(Mathf.DeltaAngle(screenRotation, 90f)) < 45f ||
                        Mathf.Abs(Mathf.DeltaAngle(screenRotation, -90f)) < 45f;
        // When turned sideways the width runs up the screen.
        float onScreenW = sideways ? size.y : size.x;
        float onScreenH = sideways ? size.x : size.y;
        return size * Mathf.Min(maxWidth / onScreenW, maxHeight / onScreenH);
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
        pictureImage = NewImage("Picture", rootRect);
        pictureImage.sprite = picture;
        pictureImage.preserveAspect = true;
        PlaceInCentre(pictureImage.rectTransform);
        pictureImage.rectTransform.sizeDelta = FitOnScreen(picture.rect.size);
        pictureRect = pictureImage.rectTransform;

        // The filmed frame, used instead of the plain picture when there is one.
        GameObject frameObject = new("Framed Picture", typeof(RectTransform), typeof(RawImage));
        frameObject.transform.SetParent(rootRect, false);
        frameImage = frameObject.GetComponent<RawImage>();
        frameImage.raycastTarget = false;
        frameImage.enabled = false;
        PlaceInCentre(frameImage.rectTransform);

        TMP_Text hint = NewText("Hint", rootRect, 34f);
        RectTransform hintRect = hint.rectTransform;
        hintRect.anchorMin = hintRect.anchorMax = new Vector2(0.5f, 0f);
        hintRect.anchoredPosition = new Vector2(0f, 45f);
        hintRect.sizeDelta = new Vector2(1600f, 60f);
        hint.text = "<size=80%>Scroll to zoom, drag to move  ·  F, Esc or right click to put it down</size>";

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

    private void PlaceInCentre(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = restingPosition;
        rect.localRotation = Quaternion.Euler(0f, 0f, screenRotation);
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
