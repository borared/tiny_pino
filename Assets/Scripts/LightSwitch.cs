using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A wall switch too high for Pino to reach: throw a pickupable (like the ball) at it to turn the light on.
/// Until then the bulb is grey, the listed lights are off and the room is dark and foggy. When hit, the bulb
/// gets its bright material back, the lights come on and the darkness and fog fade away.
/// The fog limits how far Pino can see; the darkness (a lower camera exposure) is what makes the room look dark.
/// The switch stays hidden in the fog until "Climb down from the vent" is ticked off, then shows faintly.
/// Once Pino is down from the vent, each ball has a glowing ring (through the fog) so it's easy to find, and
/// while Pino holds a ball the switch's outline glows instead, to show where to throw it.
/// It stays on, and crosses off "Turn on the light" on the objective note.
/// Needs a non-trigger collider for the ball to hit, on this object or a child of it.
/// </summary>
public class LightSwitch : MonoBehaviour
{
    [Header("Bulb")]
    [Tooltip("The bulb's renderers. Slots using the Lit Material are grey until the switch is hit.")]
    [SerializeField] private Renderer[] bulbRenderers;
    [Tooltip("The bright material the bulb has when on, e.g. blueLight.")]
    [SerializeField] private Material litMaterial;
    [Tooltip("Colour of the bulb while off.")]
    [SerializeField] private Color offColor = new Color(0.45f, 0.45f, 0.47f);

    [Header("Lights")]
    [Tooltip("Lights that are off until the switch is hit. The scene's directional lights are added automatically.")]
    [SerializeField] private Light[] lights;

    [Header("Fog")]
    [Tooltip("Colour of the fog. Keep it a neutral grey: blue blends into the room's blue light, near-black looks like darkness.")]
    [SerializeField] private Color fogColor = new Color(0.5f, 0.5f, 0.5f);
    [Tooltip("Distance from the camera that is still clear of fog.")]
    [SerializeField, Min(0f)] private float roomClearDistance = 80f;
    [Tooltip("Distance from the camera where the fog is solid.")]
    [SerializeField, Min(0f)] private float roomFogDistance = 100f;
    [Tooltip("How visible the switch is once Pino has climbed down from the vent (0 = hidden, 1 = clear). Before that it is hidden.")]
    [SerializeField, Range(0f, 1f)] private float switchVisibilityFromFloor = 0.2f;
    [Tooltip("How much darker the room is until the switch is hit, in exposure stops (0 = normal, 1 = half as bright, 2 = a quarter as bright).")]
    [SerializeField, Range(0f, 6f)] private float roomDarkness = 1f;
    [Tooltip("How much darker than the scene's own exposure the room stays once the light is on, in stops (0 = as bright as the scene is set up).")]
    [SerializeField, Range(0f, 6f)] private float litRoomDarkness = 1.5f;
    [Tooltip("Seconds the fog and darkness take to fade once the switch is hit.")]
    [SerializeField, Min(0f)] private float fogClearSeconds = 1.5f;

    [Header("Hints")]
    [Tooltip("Colour of the glowing rings around the balls.")]
    [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("highlightColor")] private Color ballHighlightColor = new Color(0f, 0.95f, 1f);
    [Tooltip("Colour of the glowing frame around the light switch while Pino holds a ball.")]
    [SerializeField] private Color switchHighlightColor = new Color(0f, 0.95f, 1f);
    [Tooltip("Brightness of the switch frame and the ball rings in the dark room (they're capped so they never flare).")]
    [SerializeField, Range(0f, 1f)] private float highlightBrightness = 0.12f;

    [Header("Lever")]
    [Tooltip("The part that flips when hit (optional).")]
    [SerializeField] private Transform leverPivot;
    [SerializeField] private Vector3 flipAngles = new Vector3(0f, 0f, 90f);

    [Header("Audio SFX")]
    public AudioClip switchSFX;
    [Range(0f, 2f)] public float sfxVolume = 1f;

    public bool IsOn { get; private set; }

    private Material[][] litMaterials;
    private Material offMaterial;

    // The scene's fog settings, put back when leaving the scene.
    private bool savedFog;
    private FogMode savedFogMode;
    private Color savedFogColor;
    private float savedFogDensity, savedFogStart, savedFogEnd;

    // Fallback distances (from the switch) if the vent start or the floor landing spot can't be found.
    private const float DefaultVentDistance = 1005f;
    private const float DefaultFloorDistance = 870f;

    private static readonly int FogParamsId = Shader.PropertyToID("unity_FogParams");

    private bool foggy;
    private bool clearing;
    private float ventDistance = DefaultVentDistance;
    private float floorDistance = DefaultFloorDistance;
    private Renderer[] switchRenderers;
    private MaterialPropertyBlock switchFogBlock;
    private Camera mainCamera;
    private float switchReveal;            // 0 until Pino is down from the vent, then eases up to 1.
    private const float SwitchRevealSeconds = 1f;

    // The highlight while Pino holds a ball: the switch's own InteractionOutline.
    private InteractionOutline outline;
    private Renderer[] outlineRenderers = new Renderer[0];
    private PlayerPickup pickup;
    private bool highlighted;
    private Material outlineMaterial;
    private GameObject switchHalo;
    private Renderer switchHaloRenderer;
    private Mesh frameMesh;
    private Vector3? floorSpot;                // Where Pino lands from the vent, to tell which side of the wall is the room.
    private const float SwitchFrameOffset = 0.6f;   // How far the switch frame floats in front of the plate.
    // Highest glow values: the scene's bloom starts at 1, so the rings only just pass it and the far-away
    // switch only blooms a little.
    private const float MaxRingGlow = 1.4f;
    private const float MaxSwitchGlow = 2.4f;
    private MaterialPropertyBlock highlightBlock;
    private float currentDarkness;

    // A glowing ring around each ball, shown once Pino is down until the light is on.
    private struct BallRing
    {
        public Rigidbody ball;
        public GameObject ring;
        public Renderer renderer;
    }
    private readonly System.Collections.Generic.List<BallRing> ballRings = new System.Collections.Generic.List<BallRing>();

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // The darkness: a global volume that lowers the exposure on top of the scene's own post-processing.
    private Volume darkVolume;
    private VolumeProfile darkProfile;
    private ColorAdjustments darkAdjustments;
    public float RoomPostExposure => darkAdjustments != null ? darkAdjustments.postExposure.value : 0f;
    private float sceneExposure;

    void Awake()
    {
        savedFog = RenderSettings.fog;
        savedFogMode = RenderSettings.fogMode;
        savedFogColor = RenderSettings.fogColor;
        savedFogDensity = RenderSettings.fogDensity;
        savedFogStart = RenderSettings.fogStartDistance;
        savedFogEnd = RenderSettings.fogEndDistance;

        // Only the switch's own renderers get the thinner fog. The bulb hangs elsewhere in the room
        // (much closer to the vent), so it stays in the room fog like everything else.
        switchFogBlock = new MaterialPropertyBlock();
        highlightBlock = new MaterialPropertyBlock();
        FindOutline();
        var parts = new System.Collections.Generic.List<Renderer>(GetComponentsInChildren<Renderer>(true));
        parts.RemoveAll(r => System.Array.IndexOf(outlineRenderers, r) >= 0);
        switchRenderers = parts.ToArray();

        AddDirectionalLights();
        SetLights(false);
        SetBulb(false);

        // A hit on a child collider is only reported to that child, so pass it up to here.
        foreach (Collider part in GetComponentsInChildren<Collider>(true))
        {
            if (part.gameObject != gameObject && !part.TryGetComponent(out LightSwitchHitRelay _))
                part.gameObject.AddComponent<LightSwitchHitRelay>().owner = this;
        }
    }

    void Start()
    {
        mainCamera = Camera.main;
        pickup = FindFirstObjectByType<PlayerPickup>();
        CreateBallRings();
        MeasureDistances();
        CreateSwitchHalo();
        CreateDarkness();

        foggy = true;
        ApplyFog(1f);

        Debug.Log($"LightSwitch fog: colour {fogColor}, room linear {roomClearDistance}..{roomFogDistance}, " +
                  $"darkness {roomDarkness} stops (scene exposure {sceneExposure}), " +
                  $"switch hidden until ClimbDownVent then {switchVisibilityFromFloor:0.00} visible " +
                  $"(vent {ventDistance:0} away, floor {floorDistance:0} away), " +
                  $"clears in {fogClearSeconds}s. Thin switch fog on: " +
                  string.Join(", ", System.Array.ConvertAll(switchRenderers, r => r.name)) +
                  ". Lights off until hit: " +
                  string.Join(", ", System.Array.ConvertAll(lights, l => l != null ? l.name : "(none)")) +
                  $". Lit room darkness {litRoomDarkness} stops. " +
                   (switchHalo != null ? "Switch frame while holding a ball, " : "No outline material on the switch, so no highlights, ") +
                  $"rings on {ballRings.Count} ball(s): " + string.Join(", ", ballRings.ConvertAll(b => b.ball.name)) +
                  $", brightness {highlightBrightness}.", this);
    }

    void Update()
    {
        UpdateHighlight();

        // Once the light is on, keep the room's lit brightness live-tunable too.
        if (IsOn && !clearing && darkAdjustments != null)
            darkAdjustments.postExposure.value = sceneExposure - litRoomDarkness;

        if (!foggy)
            return;

        // Once Pino is down from the vent, ease the switch into view.
        if (PinoIsDown())
            switchReveal = Mathf.MoveTowards(switchReveal, 1f, Time.deltaTime / SwitchRevealSeconds);

        // Keep using the Inspector values so they can be tuned in Play mode.
        ApplyFog(1f);
    }

    private void FindOutline()
    {
        outline = GetComponentInChildren<InteractionOutline>(true);
        if (outline == null || outline.Visual == null)
            return;

        outlineRenderers = outline.Visual.GetComponentsInChildren<Renderer>(true);
        if (outlineRenderers.Length > 0)
            outlineMaterial = outlineRenderers[0].sharedMaterial;   // Its shader settings; the colours are set in the Inspector.
        // The outline always shows through the fog (fog factor 1 = no fog).
        foreach (Renderer r in outlineRenderers)
        {
            r.GetPropertyBlock(switchFogBlock);
            switchFogBlock.SetVector(FogParamsId, new Vector4(0f, 0f, 0f, 1f));
            r.SetPropertyBlock(switchFogBlock);
        }
        outline.SetVisible(false);
    }

    // Puts a glowing ring (a slightly bigger sphere in the switch's outline material) around each ball.
    private void CreateBallRings()
    {
        if (outlineMaterial == null)
            return;

        foreach (Rigidbody body in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
        {
            if (!IsBall(body))
                continue;
            Renderer ballRenderer = body.GetComponentInChildren<Renderer>();
            if (ballRenderer == null)
                continue;

            // The renderer's world box grows when the ball is turned (a turned box needs a bigger box around it),
            // so measure the mesh itself instead: then every ball gets the same size ring however it lies.
            Bounds bounds = ballRenderer.bounds;
            MeshFilter filter = ballRenderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                Bounds local = filter.sharedMesh.bounds;
                Vector3 scale = ballRenderer.transform.lossyScale;
                Vector3 size = Vector3.Scale(local.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                bounds = new Bounds(ballRenderer.transform.TransformPoint(local.center), size);
            }

            GameObject ring = CreateHalo(body.transform, bounds, 1.2f, "Ball Hint Ring (LightSwitch)");
            ballRings.Add(new BallRing { ball = body, ring = ring, renderer = ring.GetComponent<Renderer>() });
        }
    }

    // The switch's highlight: a flat rectangular frame the shape of the switch plate, floating a little in front
    // of it. It's off the wall, so unlike the prefab's box outline (which sits flat on the wall) it can't flicker.
    private void CreateSwitchHalo()
    {
        if (outlineMaterial == null)
            return;

        // The plate: the biggest of the switch's meshes.
        MeshFilter plate = null;
        float biggest = -1f;
        foreach (Renderer part in switchRenderers)
        {
            if (part == null || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                continue;
            Vector3 size = part.bounds.size;
            float volume = size.x * size.y * size.z + size.sqrMagnitude;
            if (volume > biggest)
            {
                biggest = volume;
                plate = filter;
            }
        }
        if (plate == null)
            return;

        // The plate's three axes and their lengths in world units; the shortest one points out of the wall.
        Transform t = plate.transform;
        Bounds local = plate.sharedMesh.bounds;
        Vector3 scale = t.lossyScale;
        Vector3[] axes = { t.right, t.up, t.forward };
        float[] lengths = { local.size.x * Mathf.Abs(scale.x), local.size.y * Mathf.Abs(scale.y), local.size.z * Mathf.Abs(scale.z) };
        int thin = 0;
        for (int a = 1; a < 3; a++)
        {
            if (lengths[a] < lengths[thin])
                thin = a;
        }
        int widthAxis = (thin + 1) % 3;
        int heightAxis = (thin + 2) % 3;

        Vector3 center = t.TransformPoint(local.center);
        Vector3 normal = axes[thin];
        Vector3 roomPoint = floorSpot ?? (mainCamera != null ? mainCamera.transform.position : center - normal);
        if (Vector3.Dot(normal, roomPoint - center) < 0f)
            normal = -normal;

        float width = lengths[widthAxis];
        float height = lengths[heightAxis];
        float gap = Mathf.Min(width, height) * 0.08f;      // Space between the plate and the frame.
        float border = Mathf.Min(width, height) * 0.22f;   // How thick the frame is.

        switchHalo = new GameObject("Switch Hint Frame (LightSwitch)");
        switchHalo.layer = 2;                              // Ignore Raycast.
        switchHalo.transform.SetPositionAndRotation(
            center + normal * (lengths[thin] * 0.5f + SwitchFrameOffset),
            Quaternion.LookRotation(normal, axes[heightAxis]));

        switchHalo.AddComponent<MeshFilter>().sharedMesh = FrameMesh(width * 0.5f + gap, height * 0.5f + gap, border);
        switchHaloRenderer = switchHalo.AddComponent<MeshRenderer>();
        switchHaloRenderer.sharedMaterial = outlineMaterial;
        switchHaloRenderer.shadowCastingMode = ShadowCastingMode.Off;
        switchHaloRenderer.receiveShadows = false;
        switchHalo.SetActive(false);
    }

    // A flat rectangular frame in the XY plane: inner half-size (x, y), border thickness. Both sides are drawn,
    // since the outline material hides front faces.
    private Mesh FrameMesh(float innerX, float innerY, float border)
    {
        float outerX = innerX + border;
        float outerY = innerY + border;
        var vertices = new[]
        {
            new Vector3(-outerX, -outerY), new Vector3(outerX, -outerY), new Vector3(outerX, outerY), new Vector3(-outerX, outerY),
            new Vector3(-innerX, -innerY), new Vector3(innerX, -innerY), new Vector3(innerX, innerY), new Vector3(-innerX, innerY),
        };
        var oneSide = new System.Collections.Generic.List<int>();
        for (int side = 0; side < 4; side++)
        {
            int next = (side + 1) % 4;
            oneSide.AddRange(new[] { side, next, 4 + next, side, 4 + next, 4 + side });
        }
        var triangles = new System.Collections.Generic.List<int>(oneSide);
        for (int k = 0; k < oneSide.Count; k += 3)
            triangles.AddRange(new[] { oneSide[k], oneSide[k + 2], oneSide[k + 1] });

        frameMesh = new Mesh { name = "Switch Hint Frame" };
        frameMesh.SetVertices(vertices);
        frameMesh.SetTriangles(triangles, 0);
        frameMesh.RecalculateBounds();
        return frameMesh;
    }

    // An inside-out sphere (the outline material culls front faces) around these bounds, hidden to start with.
    private GameObject CreateHalo(Transform parent, Bounds bounds, float sizeFactor, string haloName)
    {
        GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        DestroyImmediate(halo.GetComponent<Collider>());   // Must never bump into anything.
        halo.name = haloName;
        halo.layer = 2;                                     // Ignore Raycast.

        halo.transform.SetParent(parent, false);
        halo.transform.position = bounds.center;
        halo.transform.rotation = Quaternion.identity;
        float diameter = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) * sizeFactor;
        Vector3 parentScale = parent.lossyScale;
        halo.transform.localScale = new Vector3(
            diameter / Mathf.Max(Mathf.Abs(parentScale.x), 0.0001f),
            diameter / Mathf.Max(Mathf.Abs(parentScale.y), 0.0001f),
            diameter / Mathf.Max(Mathf.Abs(parentScale.z), 0.0001f));

        Renderer haloRenderer = halo.GetComponent<Renderer>();
        haloRenderer.sharedMaterial = outlineMaterial;
        haloRenderer.shadowCastingMode = ShadowCastingMode.Off;
        haloRenderer.receiveShadows = false;
        halo.SetActive(false);
        return halo;
    }

    // A ball is a pickupable with "ball" in its name (the boxes and the screwdriver are pickupable too).
    private static bool IsBall(Rigidbody body) =>
        body.CompareTag("Pickupable") && body.name.IndexOf("ball", System.StringComparison.OrdinalIgnoreCase) >= 0;

    // Until the light is on: rings on the balls once Pino is down, and the switch outline while a ball is held.
    // Both pulse and show through the fog. They're boosted to make up for the room's darkness, but capped near
    // the bloom threshold so they don't flare.
    private void UpdateHighlight()
    {
        Rigidbody held = pickup != null ? pickup.HeldBox : null;
        bool holdingBall = held != null && IsBall(held);

        float pulse = 0.8f + 0.2f * Mathf.Sin(Time.time * 3f);
        float boost = highlightBrightness * pulse * Mathf.Pow(2f, currentDarkness - sceneExposure);
        Color glow = ballHighlightColor * Mathf.Min(boost, MaxRingGlow);
        glow.a = 1f;
        Color switchGlow = switchHighlightColor * Mathf.Min(boost * 1.5f, MaxSwitchGlow);
        switchGlow.a = 1f;

        if (switchHalo != null)
        {
            bool show = !IsOn && holdingBall;
            if (show != highlighted)
            {
                highlighted = show;
                switchHalo.SetActive(show);
            }
            if (show)
                SetHighlightColor(switchHaloRenderer, switchGlow);
        }

        bool ringsOn = !IsOn && !holdingBall && PinoIsDown();
        foreach (BallRing ballRing in ballRings)
        {
            if (ballRing.ring == null)
                continue;
            bool show = ringsOn && ballRing.ball != null && ballRing.ball.gameObject.activeInHierarchy;
            if (ballRing.ring.activeSelf != show)
                ballRing.ring.SetActive(show);
            if (show)
                SetHighlightColor(ballRing.renderer, glow);
        }
    }

    // Glow colour, and no fog (fog factor 1), on one highlight renderer.
    private void SetHighlightColor(Renderer r, Color color)
    {
        r.GetPropertyBlock(highlightBlock);
        highlightBlock.SetColor(BaseColorId, color);
        highlightBlock.SetVector(FogParamsId, new Vector4(0f, 0f, 0f, 1f));
        r.SetPropertyBlock(highlightBlock);
    }

    // How far the switch is from the camera at the start (in the vent) and from the floor landing spot.
    private void MeasureDistances()
    {
        if (mainCamera != null)
            ventDistance = Vector3.Distance(mainCamera.transform.position, transform.position);

        foreach (ObjectiveTrigger trigger in FindObjectsByType<ObjectiveTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (trigger.Step == ObjectiveStep.ClimbDownVent && trigger.TryGetComponent(out BoxCollider box))
            {
                floorSpot = box.bounds.center;
                floorDistance = Vector3.Distance(box.bounds.center, transform.position);
                break;
            }
        }

        // The landing spot has to be closer than the vent for the fog to tell them apart.
        if (floorDistance >= ventDistance - 1f)
        {
            ventDistance = DefaultVentDistance;
            floorDistance = DefaultFloorDistance;
        }
    }

    // Beyond this camera distance the switch is fully hidden: halfway between the floor spot and the vent.
    // Only used if the scene has no objective note to say when Pino is down.
    private float SwitchHiddenDistance() => Mathf.Lerp(floorDistance, ventDistance, 0.5f);

    private bool PinoIsDown()
    {
        if (ObjectiveNote.Instance != null)
            return ObjectiveNote.IsDone(ObjectiveStep.ClimbDownVent);

        float distance = mainCamera != null ? Vector3.Distance(mainCamera.transform.position, transform.position) : ventDistance;
        return distance < SwitchHiddenDistance();
    }

    // How visible the switch is (0 hidden, 1 clear): the room fog by real camera distance, or the faint
    // floor visibility once Pino is down, whichever is clearer.
    private float SwitchVisibility(float distance, float roomStart, float roomEnd)
    {
        float room = (roomEnd - distance) / (roomEnd - roomStart);
        return Mathf.Clamp01(Mathf.Max(room, switchVisibilityFromFloor * switchReveal));
    }

    // thickness 1 = full fog; it gets pushed further away as thickness drops towards 0.
    private void ApplyFog(float thickness)
    {
        float push = 1f + 20f * (1f - thickness) * (1f - thickness);

        float roomStart = roomClearDistance;
        float roomEnd = Mathf.Max(roomFogDistance, roomStart + 0.01f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogStartDistance = roomStart * push;
        RenderSettings.fogEndDistance = roomEnd * push;

        if (mainCamera == null)
            mainCamera = Camera.main;
        float distance = mainCamera != null ? Vector3.Distance(mainCamera.transform.position, transform.position) : ventDistance;
        float visibility = SwitchVisibility(distance, roomStart, roomEnd);
        SetSwitchFog(1f - (1f - visibility) * thickness);

        // Dark while foggy, easing to the (lighter) lit-room darkness as the fog clears.
        currentDarkness = Mathf.Lerp(litRoomDarkness, roomDarkness, thickness);
        if (darkAdjustments != null)
            darkAdjustments.postExposure.value = sceneExposure - currentDarkness;
    }

    // A global volume, above the scene's own, that lowers the exposure. It stays after the light comes on,
    // at litRoomDarkness, to keep the lit room from being too bright.
    private void CreateDarkness()
    {
        // Start from the exposure the scene's own volumes already use, so only the extra darkness is added.
        Volume source = null;
        foreach (Volume volume in FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (!volume.isGlobal || volume.sharedProfile == null)
                continue;
            if (volume.sharedProfile.TryGet(out ColorAdjustments adjustments) && adjustments.active
                && adjustments.postExposure.overrideState && (source == null || volume.priority > source.priority))
            {
                source = volume;
                sceneExposure = adjustments.postExposure.value;
            }
        }

        var go = new GameObject("Dark Room Volume (LightSwitch)");
        if (source != null)
            go.layer = source.gameObject.layer;

        darkProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        darkAdjustments = darkProfile.Add<ColorAdjustments>(false);
        darkAdjustments.postExposure.Override(sceneExposure - roomDarkness);

        darkVolume = go.AddComponent<Volume>();
        darkVolume.isGlobal = true;
        darkVolume.priority = 1000f;
        darkVolume.sharedProfile = darkProfile;

        if (mainCamera != null && mainCamera.TryGetComponent(out UniversalAdditionalCameraData cameraData) && !cameraData.renderPostProcessing)
            Debug.LogWarning("LightSwitch: the main camera has Post Processing off, so the room won't look dark. Tick Rendering > Post Processing on it.", this);
    }

    private void RemoveDarkness()
    {
        if (darkVolume != null)
            Destroy(darkVolume.gameObject);
        if (darkProfile != null)
            Destroy(darkProfile);
        darkVolume = null;
        darkProfile = null;
        darkAdjustments = null;
    }

    // Gives the whole switch the same fog amount (linear fog with no depth term: factor = w).
    private void SetSwitchFog(float visibility)
    {
        var fogParams = new Vector4(0f, 0f, 0f, visibility);

        foreach (Renderer part in switchRenderers)
        {
            if (part == null)
                continue;
            part.GetPropertyBlock(switchFogBlock);
            switchFogBlock.SetVector(FogParamsId, fogParams);
            part.SetPropertyBlock(switchFogBlock);
        }
    }

    private void RemoveSwitchFog()
    {
        if (switchRenderers == null)
            return;
        foreach (Renderer part in switchRenderers)
        {
            if (part != null)
                part.SetPropertyBlock(null);
        }
    }

    private void OnCollisionEnter(Collision collision) => OnHit(collision);

    public void OnHit(Collision collision)
    {
        if (!IsOn && collision.rigidbody != null && collision.rigidbody.CompareTag("Pickupable"))
            TurnOn();
    }

    public void TurnOn()
    {
        if (IsOn)
            return;
        IsOn = true;

        SetLights(true);
        SetBulb(true);

        if (foggy)
            StartCoroutine(ClearFog());

        if (leverPivot != null)
            leverPivot.localRotation *= Quaternion.Euler(flipAngles);

        if (switchSFX != null)
            AudioSource.PlayClipAtPoint(switchSFX, transform.position, sfxVolume);

        ObjectiveNote.Complete(ObjectiveStep.TurnOnLight);
    }

    // Pushes the fog away and lifts the darkness over fogClearSeconds, then turns the fog off.
    private IEnumerator ClearFog()
    {
        foggy = false;
        clearing = true;

        for (float t = 0f; t < fogClearSeconds; t += Time.deltaTime)
        {
            ApplyFog(1f - t / fogClearSeconds);
            yield return null;
        }

        RenderSettings.fog = false;
        RemoveSwitchFog();
        if (darkAdjustments != null)
            darkAdjustments.postExposure.value = sceneExposure - litRoomDarkness;
        clearing = false;
    }

    void OnDestroy()
    {
        // Runtime changes to the fog can stick in the editor; put the scene's own settings back.
        RenderSettings.fog = savedFog;
        RenderSettings.fogMode = savedFogMode;
        RenderSettings.fogColor = savedFogColor;
        RenderSettings.fogDensity = savedFogDensity;
        RenderSettings.fogStartDistance = savedFogStart;
        RenderSettings.fogEndDistance = savedFogEnd;

        RemoveDarkness();

        foreach (BallRing ballRing in ballRings)
        {
            if (ballRing.ring != null)
                Destroy(ballRing.ring);
        }
        ballRings.Clear();
        if (switchHalo != null)
            Destroy(switchHalo);
        if (frameMesh != null)
            Destroy(frameMesh);

        if (offMaterial != null)
            Destroy(offMaterial);
    }

    private void SetBulb(bool on)
    {
        if (bulbRenderers == null || litMaterial == null)
            return;

        if (litMaterials == null)
        {
            litMaterials = new Material[bulbRenderers.Length][];
            for (int i = 0; i < bulbRenderers.Length; i++)
                litMaterials[i] = bulbRenderers[i] != null ? bulbRenderers[i].sharedMaterials : null;
        }

        for (int i = 0; i < bulbRenderers.Length; i++)
        {
            if (bulbRenderers[i] == null || litMaterials[i] == null)
                continue;

            var shown = (Material[])litMaterials[i].Clone();
            if (!on)
            {
                for (int slot = 0; slot < shown.Length; slot++)
                {
                    if (shown[slot] == litMaterial)
                        shown[slot] = OffMaterial();
                }
            }
            bulbRenderers[i].sharedMaterials = shown;
        }
    }

    // A copy of the lit material in plain grey with no glow.
    private Material OffMaterial()
    {
        if (offMaterial != null)
            return offMaterial;

        offMaterial = new Material(litMaterial) { name = litMaterial.name + " (off)" };
        offMaterial.DisableKeyword("_EMISSION");
        if (offMaterial.HasProperty("_EmissionColor"))
            offMaterial.SetColor("_EmissionColor", Color.black);
        if (offMaterial.HasProperty("_BaseColor"))
            offMaterial.SetColor("_BaseColor", offColor);
        offMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        return offMaterial;
    }

    // The scene's directional lights also stay off until the switch is hit.
    private void AddDirectionalLights()
    {
        var all = new System.Collections.Generic.List<Light>();
        if (lights != null)
            all.AddRange(lights);
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type == LightType.Directional && light.enabled && !all.Contains(light))
                all.Add(light);
        }
        lights = all.ToArray();
    }

    private void SetLights(bool on)
    {
        if (lights == null)
            return;
        foreach (Light light in lights)
        {
            if (light != null)
                light.enabled = on;
        }
    }
}

/// <summary>Added by LightSwitch at runtime to child colliders, to pass ball hits up to the switch.</summary>
public class LightSwitchHitRelay : MonoBehaviour
{
    [System.NonSerialized] public LightSwitch owner;

    private void OnCollisionEnter(Collision collision)
    {
        if (owner != null)
            owner.OnHit(collision);
    }
}
