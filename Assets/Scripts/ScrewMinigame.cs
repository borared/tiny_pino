using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The first-person unscrew minigame. Started by PlayerPickup when Pino carries the screwdriver to a VentScrew and presses E.
/// The camera swoops in close to the screw (Pino is hidden, like a first-person view), the screwdriver slots into the
/// screw head, and the player moves the mouse in circles, counter-clockwise, to turn it out. Going clockwise tightens it again.
/// The game doesn't pause: Pino keeps falling and standing as normal, so it only works while Pino stands in reach
/// (on the floor or on a box). Falling or getting knocked out of reach, Esc, or a movement key (W, A, S, D) stops it;
/// the screw keeps its progress.
/// It builds its own UI. Add it to a GameObject yourself only to change its settings; otherwise one is made when needed.
/// </summary>
public class ScrewMinigame : MonoBehaviour
{
    private enum Phase { Off, Entering, Turning, Done, Leaving }

    private static ScrewMinigame instance;

    /// <summary>True while the minigame runs (and for the frame after it ends).</summary>
    public static bool IsOpen => instance != null && (instance.phase != Phase.Off || instance.closedFrame >= Time.frameCount - 1);

    [Header("Turning")]
    [Tooltip("Full mouse circles needed to take a screw all the way out.")]
    [SerializeField, Min(0.25f)] private float circlesToUnscrew = 4f;
    [Tooltip("Mouse movement (pixels per frame) below this is ignored, so a resting hand doesn't turn the screw.")]
    [SerializeField, Min(0f)] private float minMouseMove = 1.5f;

    [Header("Camera")]
    [Tooltip("How far the camera sits from the screw. 0 = work it out from the screwdriver's length.")]
    [SerializeField, Min(0f)] private float cameraDistance = 0f;
    [Tooltip("How much the camera looks down at the screw, and in from Pino's side, so the screwdriver handle doesn't block the view.")]
    [SerializeField] private float cameraRaise = 0.45f;
    [SerializeField] private float cameraSideways = 0.35f;
    [Tooltip("Seconds to fly the camera in and out.")]
    [SerializeField, Min(0.01f)] private float blendTime = 0.4f;
    [Tooltip("Seconds to stay on the screw after it comes out.")]
    [SerializeField, Min(0f)] private float finishDelay = 0.6f;

    [Header("Look")]
    [Tooltip("Optional font for the on-screen text. Leave empty for the TextMesh Pro default.")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Color fillColor = new(0.45f, 0.85f, 0.4f);
    [SerializeField] private Color tightenColor = new(0.95f, 0.45f, 0.35f);

    [Header("Audio SFX")]
    [Tooltip("Looping sound while the screw turns (optional).")]
    public AudioClip turnSFX;
    [Tooltip("Sound played when the screw comes out (optional).")]
    public AudioClip doneSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    private Canvas canvas;
    private RectTransform fillRect;
    private Image fillImage;
    private TMP_Text hintText;
    private TMP_Text counterText;
    private AudioSource audioSource;
    private AudioSource loopSource;

    private Phase phase;
    private float phaseTime;
    private int closedFrame = -10;

    // What is being worked on.
    private VentScrew screw;
    private Screwdriver screwdriver;
    private Rigidbody screwdriverBody;
    private Vector3 screwHeadLocal;
    private Vector3 outDirection;
    private Quaternion insertedBaseRotation;
    private float progress;
    private Vector2 lastMouseDirection;
    private bool hasMouseDirection;
    private float turnFeedback; // > 0 loosening, < 0 tightening, fades out

    // What gets put back afterwards.
    private Func<bool> stillInReach;
    private MouseLook mouseLook;
    private Transform cameraTransform;
    private Vector3 cameraLocalPosition;
    private Quaternion cameraLocalRotation;
    private Vector3 cameraStartPosition;
    private Quaternion cameraStartRotation;
    private Vector3 cameraTargetPosition;
    private Quaternion cameraTargetRotation;
    private Vector3 cameraLeavePosition;
    private Quaternion cameraLeaveRotation;
    private Vector3 screwdriverStartPosition;
    private Quaternion screwdriverStartRotation;
    private bool screwdriverWasKinematic;
    private readonly List<Renderer> hiddenRenderers = new();

    /// <summary>Starts the minigame on a screw, with the screwdriver Pino is carrying.</summary>
    /// <param name="inReach">Checked every frame; the minigame stops once it returns false (Pino fell or got pushed away).</param>
    public static void Open(VentScrew target, Rigidbody heldScrewdriver, GameObject pino, Func<bool> inReach)
    {
        if (target == null || target.IsRemoved || heldScrewdriver == null || pino == null)
            return;
        if (!heldScrewdriver.TryGetComponent(out Screwdriver tool))
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        if (instance == null)
            instance = FindFirstObjectByType<ScrewMinigame>();
        if (instance == null)
            instance = new GameObject("ScrewMinigame").AddComponent<ScrewMinigame>();

        instance.stillInReach = inReach;
        instance.Begin(target, tool, heldScrewdriver, pino, cam.transform);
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
        loopSource = gameObject.AddComponent<AudioSource>();
        loopSource.playOnAwake = false;
        loopSource.loop = true;
        loopSource.spatialBlend = 0f;

        BuildUI();
        canvas.enabled = false;
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void Begin(VentScrew target, Screwdriver tool, Rigidbody toolBody, GameObject pino, Transform cam)
    {
        if (phase != Phase.Off)
            return;

        screw = target;
        screwdriver = tool;
        screwdriverBody = toolBody;
        progress = screw.Progress;
        hasMouseDirection = false;
        turnFeedback = 0f;

        // The game keeps running: Pino still falls and stands like normal (so Pino has to be standing
        // somewhere in reach, like on a box). Only the normal camera is switched off; the minigame drives it now.
        mouseLook = FindFirstObjectByType<MouseLook>();
        if (mouseLook != null)
            mouseLook.enabled = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        cameraTransform = cam;
        cameraLocalPosition = cam.localPosition;
        cameraLocalRotation = cam.localRotation;
        cameraStartPosition = cam.position;
        cameraStartRotation = cam.rotation;

        // First person: hide Pino so the view is only the screwdriver and the screw.
        hiddenRenderers.Clear();
        foreach (Renderer r in pino.GetComponentsInChildren<Renderer>())
        {
            if (r.enabled && !r.transform.IsChildOf(toolBody.transform))
            {
                r.enabled = false;
                hiddenRenderers.Add(r);
            }
        }

        // The screwdriver stops following Pino's hands and is placed by hand from here on.
        screwdriverWasKinematic = toolBody.isKinematic;
        toolBody.linearVelocity = Vector3.zero;
        toolBody.angularVelocity = Vector3.zero;
        toolBody.isKinematic = true;
        screwdriverStartPosition = toolBody.transform.position;
        screwdriverStartRotation = toolBody.transform.rotation;

        // The tip sits inside the screw head; don't let it kick the screw away when it drops out.
        SetToolHitsScrew(false);

        // Where the screw head is, and the screwdriver pointing straight into it.
        outDirection = screw.OutDirection.normalized;
        screwHeadLocal = screw.transform.InverseTransformPoint(ScrewHeadWorld(screw, outDirection));
        Vector3 tipAxisWorld = toolBody.transform.TransformDirection(tool.LocalTipAxis);
        // Keep the screwdriver's current roll, so it slides in without flipping round.
        insertedBaseRotation = Quaternion.FromToRotation(tipAxisWorld, -outDirection) * toolBody.transform.rotation;

        // Camera: a little above and to Pino's side of the screw, looking at it past the handle.
        Vector3 head = screw.transform.TransformPoint(screwHeadLocal);
        Vector3 side = Vector3.Cross(Vector3.up, outDirection).normalized;
        if (Vector3.Dot(pino.transform.position - head, side) < 0f)
            side = -side;
        Vector3 viewDirection = (outDirection + Vector3.up * cameraRaise + side * cameraSideways).normalized;
        float distance = cameraDistance > 0f ? cameraDistance : Mathf.Max(2f, tool.WorldHalfLength * 2.6f);
        cameraTargetPosition = head + viewDirection * distance;
        cameraTargetRotation = Quaternion.LookRotation(head - cameraTargetPosition, Vector3.up);

        VentCover cover = VentCover.For(screw);
        string count = cover != null
            ? $"Screw {Mathf.Min(cover.RemovedCount + 1, cover.ScrewCount)}/{cover.ScrewCount}\n"
            : "";
        counterText.text = count + "<size=70%>Esc or W A S D to stop</size>";
        hintText.text = "Hold <b>left click</b> and move your mouse in circles <b>counter-clockwise</b> to unscrew";
        UpdateBar();
        canvas.enabled = true;

        SetPhase(Phase.Entering);
    }

    void Update()
    {
        if (phase == Phase.Off || Time.timeScale == 0f)
            return;

        phaseTime += Time.deltaTime;

        switch (phase)
        {
            case Phase.Entering:
            {
                float t = Ease(phaseTime / blendTime);
                cameraTransform.SetPositionAndRotation(
                    Vector3.Lerp(cameraStartPosition, cameraTargetPosition, t),
                    Quaternion.Slerp(cameraStartRotation, cameraTargetRotation, t));

                InsertedPose(out Vector3 position, out Quaternion rotation);
                // Come in from a little way out, then push home into the slot.
                position += outDirection * (screwdriver.WorldHalfLength * 0.3f * (1f - t));
                screwdriverBody.transform.SetPositionAndRotation(
                    Vector3.Lerp(screwdriverStartPosition, position, t),
                    Quaternion.Slerp(screwdriverStartRotation, rotation, t));

                if (OutOfReach())
                    SetPhase(Phase.Leaving);
                else if (phaseTime >= blendTime)
                    SetPhase(Phase.Turning);
                break;
            }

            case Phase.Turning:
                if (StopPressed() || screw == null || OutOfReach())
                {
                    SetPhase(Phase.Leaving);
                    break;
                }

                ReadMouseCircles();
                screw.SetProgress(progress);

                if (screw.IsRemoved)
                {
                    hintText.text = "Got it!";
                    if (doneSFX != null)
                        audioSource.PlayOneShot(doneSFX, sfxVolume);
                    SetPhase(Phase.Done);
                    break;
                }

                PlaceScrewdriver();
                UpdateBar();
                break;

            case Phase.Done:
                // The screw has dropped out; the screwdriver stays where it was.
                turnFeedback = 0f;
                UpdateBar();
                if (phaseTime >= finishDelay)
                    SetPhase(Phase.Leaving);
                break;

            case Phase.Leaving:
            {
                float t = Ease(phaseTime / blendTime);
                Transform parent = cameraTransform.parent;
                Vector3 homePosition = parent != null ? parent.TransformPoint(cameraLocalPosition) : cameraLocalPosition;
                Quaternion homeRotation = parent != null ? parent.rotation * cameraLocalRotation : cameraLocalRotation;
                cameraTransform.SetPositionAndRotation(
                    Vector3.Lerp(cameraLeavePosition, homePosition, t),
                    Quaternion.Slerp(cameraLeaveRotation, homeRotation, t));

                if (phaseTime >= blendTime)
                    Finish();
                break;
            }
        }

        UpdateLoopSound();
    }

    // ---------- turning ----------

    // Turns how the mouse moves into how far the screw turns: the change in the mouse's
    // direction of travel between frames. Going round in a circle adds up to 360° a lap.
    private void ReadMouseCircles()
    {
        Mouse mouse = Mouse.current;
        turnFeedback = Mathf.MoveTowards(turnFeedback, 0f, Time.deltaTime * 4f);
        // Only while left click is held: let go, and the mouse moves freely without turning anything.
        if (mouse == null || !mouse.leftButton.isPressed)
        {
            hasMouseDirection = false;
            return;
        }

        Vector2 delta = mouse.delta.ReadValue();
        if (delta.magnitude < minMouseMove)
            return;

        Vector2 direction = delta.normalized;
        if (hasMouseDirection)
        {
            // Big jumps are a flick, not a circle.
            float angle = Mathf.Clamp(Vector2.SignedAngle(lastMouseDirection, direction), -60f, 60f);
            progress = Mathf.Clamp01(progress + angle / (360f * circlesToUnscrew));
            if (Mathf.Abs(angle) > 1f)
                turnFeedback = Mathf.Sign(angle);
        }

        lastMouseDirection = direction;
        hasMouseDirection = true;
    }

    private bool StopPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return false;
        return keyboard.escapeKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame ||
               keyboard.aKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame ||
               keyboard.dKey.wasPressedThisFrame;
    }

    // ---------- screwdriver ----------

    // Tip in the screw head, pointing into the wall, turned as far as the screw has turned.
    private void InsertedPose(out Vector3 position, out Quaternion rotation)
    {
        Vector3 head = screw.transform.TransformPoint(screwHeadLocal);
        rotation = Quaternion.AngleAxis(screw.SpinDegrees, outDirection) * insertedBaseRotation;
        Vector3 tipOffset = rotation * Vector3.Scale(screwdriver.LocalTip, screwdriverBody.transform.lossyScale);
        position = head - tipOffset;
    }

    private void PlaceScrewdriver()
    {
        InsertedPose(out Vector3 position, out Quaternion rotation);
        screwdriverBody.transform.SetPositionAndRotation(position, rotation);
    }

    private void SetToolHitsScrew(bool hits)
    {
        if (screw == null || screwdriverBody == null)
            return;

        foreach (Collider toolCollider in screwdriverBody.GetComponentsInChildren<Collider>())
        {
            foreach (Collider screwCollider in screw.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(toolCollider, screwCollider, !hits);
        }
    }

    private static Vector3 ScrewHeadWorld(VentScrew target, Vector3 outward)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return target.transform.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        float reach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(outward.x), Mathf.Abs(outward.y), Mathf.Abs(outward.z)));
        return bounds.center + outward * reach;
    }

    // ---------- phases ----------

    private void SetPhase(Phase next)
    {
        phase = next;
        phaseTime = 0f;
        if (next == Phase.Leaving)
        {
            canvas.enabled = false;
            // Fly back from wherever the camera is (it may not have finished flying in).
            cameraLeavePosition = cameraTransform.position;
            cameraLeaveRotation = cameraTransform.rotation;
        }
    }

    private bool OutOfReach() => stillInReach != null && !stillInReach();

    private void Finish()
    {
        phase = Phase.Off;
        closedFrame = Time.frameCount;
        loopSource.Stop();

        if (cameraTransform != null)
        {
            cameraTransform.localPosition = cameraLocalPosition;
            cameraTransform.localRotation = cameraLocalRotation;
        }

        foreach (Renderer r in hiddenRenderers)
        {
            if (r != null)
                r.enabled = true;
        }
        hiddenRenderers.Clear();

        // Hand the screwdriver back; PlayerPickup carries it from here.
        SetToolHitsScrew(true);
        if (screwdriverBody != null)
            screwdriverBody.isKinematic = screwdriverWasKinematic;

        if (mouseLook != null)
            mouseLook.enabled = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        screw = null;
        screwdriver = null;
        screwdriverBody = null;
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

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void UpdateLoopSound()
    {
        AudioClip clip = turnSFX != null ? turnSFX : (screw != null ? screw.unscrewSFX : null);
        if (clip == null)
            return;

        bool turning = phase == Phase.Turning && Mathf.Abs(turnFeedback) > 0.1f;
        if (turning && (!loopSource.isPlaying || loopSource.clip != clip))
        {
            loopSource.clip = clip;
            loopSource.volume = turnSFX != null ? sfxVolume : screw.sfxVolume;
            loopSource.Play();
        }
        else if (!turning && loopSource.isPlaying)
        {
            loopSource.Stop();
        }
    }

    // ---------- UI ----------

    private void UpdateBar()
    {
        fillRect.anchorMax = new Vector2(progress, 1f);
        fillImage.color = turnFeedback < -0.1f ? tightenColor : fillColor;
    }

    private void BuildUI()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform root = (RectTransform)transform;

        // Hint at the top, progress bar and counter at the bottom; the middle stays clear for the screw.
        hintText = NewText("Hint", root, 48f);
        Anchor(hintText.rectTransform, 1f, new Vector2(0f, -90f), new Vector2(1600f, 100f));

        Image barBack = NewImage("Bar", root, new Color(0f, 0f, 0f, 0.45f));
        Anchor(barBack.rectTransform, 0f, new Vector2(0f, 170f), new Vector2(640f, 36f));
        fillImage = NewImage("Fill", barBack.rectTransform, fillColor);
        fillRect = fillImage.rectTransform;
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.offsetMin = new Vector2(4f, 4f);
        fillRect.offsetMax = new Vector2(-4f, -4f);

        counterText = NewText("Counter", root, 40f);
        Anchor(counterText.rectTransform, 0f, new Vector2(0f, 80f), new Vector2(1000f, 120f));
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
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 200);
        text.raycastTarget = false;
        return text;
    }

    // Centred horizontally, pinned to the top (anchorY = 1) or bottom (anchorY = 0) of the screen.
    private static void Anchor(RectTransform rect, float anchorY, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, anchorY);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
