using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

/// <summary>
/// Builds a wooden-base, brass-framed glass display box on a checkpoint and spawns
/// a static visual clone of Tiny Pino inside it when the checkpoint is activated.
/// </summary>
public class CheckpointGlassDisplay : MonoBehaviour
{
    private static readonly int StoreState = Animator.StringToHash("Base Layer.Store Pino");
    private static readonly int ReturnState = Animator.StringToHash("Base Layer.Respawn Pino");
    private const float DisplayScale = 1.25f;

    private Vector3 boxSize = new Vector3(9.2f, 12.88f, 9.2f);

    [Header("Checkpoint Sign & Light")]
    [SerializeField] private bool showWorldLabel = true;
    [SerializeField] private bool showStatusLight = true;
    [SerializeField] private string unactivatedLabel = "CHECKPOINT";
    [SerializeField] private string activatedLabel = "CHECKPOINT SAVED";
    [SerializeField] private Color idleLightColor = new Color(1f, 0.78f, 0.28f, 1f);
    [SerializeField] private Color savedLightColor = new Color(0.28f, 1f, 0.52f, 1f);

    [Header("Optional Material Overrides")]
    [SerializeField] private Material outerWoodMaterial;
    [SerializeField] private Material innerWoodMaterial;
    [SerializeField] private Material brassMaterial;
    [SerializeField] private Material glassMaterial;

    private readonly List<Material> runtimeMaterials = new();

    private Transform capsule;
    private GameObject displayRoot;
    private Transform cloneSpace;
    private Transform cloneSlot;
    private GameObject pinoClone;
    private TextMeshPro worldLabelText;
    private LightSwitch roomLight;
    private Material labelMaterial;
    private float lastExposure = float.NaN;
    private Light statusLight;
    private float baseLightIntensity;
    private bool isActivated;
    private Vector3 fittedSize;
    private SplineExtrude transferPipe;
    private Transform storageCapsule;
    private Coroutine storingClone;
    private Animator cloneAnimator;
    private Transform carrier;
    private bool stored;
    public bool CanReturnClone => isActiveAndEnabled && cloneSlot && pinoClone && cloneSpace &&
        storageCapsule && transferPipe && transferPipe.Container && carrier && cloneAnimator &&
        cloneAnimator.isActiveAndEnabled && cloneAnimator.HasState(0, ReturnState) && (stored || storingClone != null);
    private float innerPedestalTopY;
    private Vector3 interiorSize;
    private bool initialized;

    public void Initialize(Transform sceneCapsule, Transform lookTarget, bool showBeforeActivation)
    {
        if (initialized)
            return;

        capsule = sceneCapsule;
        initialized = true;
        if (capsule == null)
            EnsureMaterials();
        BuildDisplayBox(lookTarget);
        displayRoot.SetActive(showBeforeActivation);
    }

    public void ShowClone(GameObject playerObject, Transform storage, SplineExtrude pipe, Animator animator)
    {
        if (displayRoot != null && !displayRoot.activeSelf)
            displayRoot.SetActive(true);

        SetActivatedVisualState(true);

        if (pinoClone != null || playerObject == null || cloneSlot == null)
            return;

        OrientCloneTowardPlayer(playerObject.transform);
        pinoClone = BuildVisualClone(playerObject);
        if (pinoClone == null)
            return;

        storageCapsule = storage;
        transferPipe = pipe;
        cloneAnimator = animator;
        carrier = animator ? animator.transform.Find("Carrier") : null;
        if (storage && carrier && animator.isActiveAndEnabled && animator.runtimeAnimatorController &&
            animator.HasState(0, StoreState))
            storingClone = StartCoroutine(StoreClone(storage));
    }

    private void LateUpdate()
    {
        if (worldLabelText != null && worldLabelText.gameObject.activeInHierarchy)
        {
            // Limit the boost so the bedroom's bloom doesn't wash out the letters.
            float exposure = roomLight ? Mathf.Min(0f, roomLight.RoomPostExposure) : 0f;
            if (exposure != lastExposure)
            {
                float gain = Mathf.Min(1.6f, Mathf.Pow(2f, -exposure));
                labelMaterial.SetVector(ShaderUtilities.ID_FaceColor, new Vector4(gain, gain, gain, 1f));
                lastExposure = exposure;
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = worldLabelText.transform.position - cam.transform.position;
                float visibility = Mathf.InverseLerp(65f, 35f, toCam.magnitude);
                worldLabelText.alpha = Mathf.SmoothStep(0f, 1f, visibility);
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.001f)
                    worldLabelText.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }
        }

        if (statusLight != null && statusLight.gameObject.activeInHierarchy)
        {
            float pulse = isActivated
                ? 1f
                : 0.85f + 0.2f * Mathf.Sin(Time.unscaledTime * 3.5f);
            statusLight.intensity = baseLightIntensity * pulse;
        }
    }

    private void SetActivatedVisualState(bool activated)
    {
        isActivated = activated;

        if (worldLabelText != null)
        {
            worldLabelText.text = activated ? activatedLabel : unactivatedLabel;
            worldLabelText.color = activated
                ? new Color32(140, 255, 177, 255)
                : new Color32(100, 244, 255, 255);
        }

        if (statusLight != null)
        {
            statusLight.color = activated ? savedLightColor : idleLightColor;
            baseLightIntensity = activated ? Mathf.Max(8f, boxSize.y * 1.4f) : Mathf.Max(5f, boxSize.y * 0.9f);
        }
    }

    private void OnDestroy()
    {
        if (capsule == null && displayRoot != null)
            Destroy(displayRoot);

        foreach (Material mat in runtimeMaterials)
        {
            if (mat != null)
                Destroy(mat);
        }
        runtimeMaterials.Clear();
    }

    private void BuildDisplayBox(Transform lookTarget)
    {
        float width, depth, lightY;
        if (capsule != null)
        {
            displayRoot = capsule.gameObject;
            Transform platform = capsule.Find("InnerWoodPlatform");
            Transform ceiling = capsule.Find("Glass_Top");
            Transform rail = capsule.Find("Frame_Top_F");
            if (platform == null || ceiling == null || rail == null)
            {
                Debug.LogWarning("Checkpoint capsule is missing its platform, glass top or top rail.", this);
                return;
            }

            innerPedestalTopY = platform.localPosition.y + platform.localScale.y * 0.5f;
            interiorSize = ceiling.localScale;
            interiorSize.y = rail.localPosition.y - rail.localScale.y * 0.5f - innerPedestalTopY;
            width = rail.localScale.x;
            depth = interiorSize.z + 2f * rail.localScale.y;
            boxSize = new Vector3(width, rail.localPosition.y + rail.localScale.y * 0.5f, depth);
            lightY = innerPedestalTopY + interiorSize.y * 0.65f;
        }
        else
        {
            displayRoot = new GameObject($"{name}_GlassDisplayBox");
            Pose pose = GetDisplayPose(transform, lookTarget, null, true,
                1.67f, 1.40f, Vector3.zero, ref boxSize);
            displayRoot.transform.SetPositionAndRotation(pose.position, pose.rotation);
            displayRoot.transform.localScale = Vector3.one * DisplayScale;
            var layout = BuildParts(this, boxSize, true);
            interiorSize = layout.interior;
            innerPedestalTopY = layout.pedestal;
            width = layout.width;
            depth = layout.depth;
            lightY = layout.lightY;
        }

        // Cancel case scaling before turning Pino so independent axis edits don't stretch the clone.
        cloneSpace = new GameObject("CloneSpace").transform;
        cloneSpace.SetParent(displayRoot.transform, false);
        Vector3 scale = displayRoot.transform.lossyScale;
        scale = Vector3.Max(scale, Vector3.one * 0.0001f);
        cloneSpace.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
        interiorSize = Vector3.Scale(interiorSize, scale);
        cloneSlot = new GameObject("PinoCloneSlot").transform;
        cloneSlot.SetParent(cloneSpace, false);
        cloneSlot.localPosition = Vector3.up * (innerPedestalTopY * scale.y);

        float height = boxSize.y;
        if (showStatusLight)
        {
            GameObject lightObj = new GameObject("CheckpointStatusLight");
            lightObj.transform.SetParent(displayRoot.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, lightY, 0f);
            statusLight = lightObj.AddComponent<Light>();
            statusLight.type = LightType.Point;
            statusLight.range = Mathf.Max(10f, Mathf.Max(width, height) * 1.8f);
            statusLight.shadows = LightShadows.None;
        }

        if (showWorldLabel)
        {
            GameObject labelObj = new GameObject("CheckpointLabel");
            labelObj.transform.SetParent(displayRoot.transform, false);
            labelObj.transform.localPosition = new Vector3(0f, height + Mathf.Max(1.0f, height * 0.12f), 0f);

            worldLabelText = labelObj.AddComponent<TextMeshPro>();
            worldLabelText.alignment = TextAlignmentOptions.Center;
            worldLabelText.fontSize = Mathf.Clamp(Mathf.Max(width, depth) * 1.35f, 6f, 18f);
            worldLabelText.fontStyle = FontStyles.Bold;
            worldLabelText.rectTransform.sizeDelta = new Vector2(Mathf.Max(12f, width * 2.2f), 4f);

            ObjectiveNoteStyle style = Resources.Load<ObjectiveNoteStyle>("UI/ObjectiveNoteStyle");
            if (style != null && style.font != null)
                worldLabelText.font = style.font;

            worldLabelText.outlineWidth = 0.2f;
            worldLabelText.outlineColor = new Color32(8, 17, 34, 255);
            labelMaterial = worldLabelText.fontMaterial;
            roomLight = FindFirstObjectByType<LightSwitch>();
        }

        SetActivatedVisualState(false);
    }

    private static (Vector3 interior, float pedestal, float width, float depth, float lightY)
        BuildParts(CheckpointGlassDisplay display, Vector3 boxSize, bool matchCheckpointShape)
    {
        Transform parent = display.displayRoot.transform;
        Material outerWoodMaterial = display.outerWoodMaterial;
        Material innerWoodMaterial = display.innerWoodMaterial;
        Material brassMaterial = display.brassMaterial;
        Material glassMaterial = display.glassMaterial;
        const float outerLipFactor = 1.12f;
        float width = matchCheckpointShape ? boxSize.x / outerLipFactor : boxSize.x;
        float depth = matchCheckpointShape ? boxSize.z / outerLipFactor : boxSize.z;
        float height = boxSize.y;

        float outerWoodHeight = Mathf.Max(0.08f, height * 0.065f);
        float innerWoodHeight = Mathf.Max(0.05f, height * 0.045f);
        float chamberHeight = Mathf.Max(0.4f, height - outerWoodHeight);
        float frameThickness = Mathf.Clamp(Mathf.Min(width, depth) * 0.032f, 0.04f, 0.22f);
        float glassThickness = Mathf.Clamp(frameThickness * 0.45f, 0.015f, 0.08f);

        // Outer walnut base plinth
        CreateBoxPart(
            "OuterWoodBase",
            parent,
            new Vector3(0f, outerWoodHeight * 0.5f, 0f),
            new Vector3(width * outerLipFactor, outerWoodHeight, depth * outerLipFactor),
            outerWoodMaterial,
            castShadows: true
        );

        // Inner raised wood platform
        CreateBoxPart(
            "InnerWoodPlatform",
            parent,
            new Vector3(0f, outerWoodHeight + innerWoodHeight * 0.5f, 0f),
            new Vector3(width * 0.90f, innerWoodHeight, depth * 0.90f),
            innerWoodMaterial,
            castShadows: true
        );

        float innerPedestalTopY = outerWoodHeight + innerWoodHeight;
        Vector3 interiorSize = new Vector3(
            width - frameThickness * 2f,
            chamberHeight - frameThickness - innerWoodHeight,
            depth - frameThickness * 2f
        );

        float halfW = width * 0.5f - frameThickness * 0.5f;
        float halfD = depth * 0.5f - frameThickness * 0.5f;
        float bottomRailY = outerWoodHeight + frameThickness * 0.5f;
        float topRailY = outerWoodHeight + chamberHeight - frameThickness * 0.5f;
        float postCenterY = outerWoodHeight + chamberHeight * 0.5f;

        // 4 vertical brass corner posts
        CreateBoxPart("Frame_Post_FL", parent, new Vector3(-halfW, postCenterY, -halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Post_FR", parent, new Vector3(halfW, postCenterY, -halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Post_BL", parent, new Vector3(-halfW, postCenterY, halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Post_BR", parent, new Vector3(halfW, postCenterY, halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);

        // 4 bottom brass rails
        CreateBoxPart("Frame_Bottom_F", parent, new Vector3(0f, bottomRailY, -halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Bottom_B", parent, new Vector3(0f, bottomRailY, halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Bottom_L", parent, new Vector3(-halfW, bottomRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);
        CreateBoxPart("Frame_Bottom_R", parent, new Vector3(halfW, bottomRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);

        // 4 top brass rails
        CreateBoxPart("Frame_Top_F", parent, new Vector3(0f, topRailY, -halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Top_B", parent, new Vector3(0f, topRailY, halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Top_L", parent, new Vector3(-halfW, topRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);
        CreateBoxPart("Frame_Top_R", parent, new Vector3(halfW, topRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);

        // Transparent glass panes (no shadows so Pino inside stays brightly lit)
        float glassHeight = Mathf.Max(0.1f, chamberHeight - frameThickness * 2f);
        float glassSpanX = Mathf.Max(0.1f, width - frameThickness * 2f);
        float glassSpanZ = Mathf.Max(0.1f, depth - frameThickness * 2f);

        CreateBoxPart("Glass_Front", parent, new Vector3(0f, postCenterY, -halfD), new Vector3(glassSpanX, glassHeight, glassThickness), glassMaterial, false);
        CreateBoxPart("Glass_Back", parent, new Vector3(0f, postCenterY, halfD), new Vector3(glassSpanX, glassHeight, glassThickness), glassMaterial, false);
        CreateBoxPart("Glass_Left", parent, new Vector3(-halfW, postCenterY, 0f), new Vector3(glassThickness, glassHeight, glassSpanZ), glassMaterial, false);
        CreateBoxPart("Glass_Right", parent, new Vector3(halfW, postCenterY, 0f), new Vector3(glassThickness, glassHeight, glassSpanZ), glassMaterial, false);
        CreateBoxPart("Glass_Top", parent, new Vector3(0f, topRailY, 0f), new Vector3(glassSpanX, glassThickness, glassSpanZ), glassMaterial, false);

        return (interiorSize, innerPedestalTopY, width, depth, outerWoodHeight + chamberHeight * 0.65f);
    }

    private static Pose GetDisplayPose(Transform transform, Transform lookTarget, Transform customAnchor,
        bool matchCheckpointShape, float footprintScale, float heightToFootprintRatio,
        Vector3 positionOffset, ref Vector3 boxSize)
    {
        if (customAnchor != null)
        {
            return new Pose(customAnchor.position, Quaternion.Euler(0f, customAnchor.eulerAngles.y, 0f));
        }

        Vector3 centerWorld = transform.position;
        float topY = transform.position.y;
        Vector3 localCubeSize = Vector3.zero;
        Vector3 localCubeCenter = Vector3.zero;
        bool hasShapeReference = false;

        BoxCollider boxCol = transform.GetComponent<BoxCollider>();
        MeshFilter meshFilter = transform.GetComponent<MeshFilter>();
        Renderer padRenderer = transform.GetComponent<Renderer>();

        if (padRenderer != null && padRenderer.enabled && meshFilter != null && meshFilter.sharedMesh != null)
        {
            localCubeSize = meshFilter.sharedMesh.bounds.size;
            localCubeCenter = meshFilter.sharedMesh.bounds.center;
            hasShapeReference = true;
        }
        else if (boxCol != null)
        {
            localCubeSize = boxCol.size;
            localCubeCenter = boxCol.center;
            hasShapeReference = true;
        }

        if (hasShapeReference)
        {
            Vector3 lossy = transform.lossyScale;
            float worldWidth = Mathf.Abs(localCubeSize.x * lossy.x);
            float worldHeight = Mathf.Abs(localCubeSize.y * lossy.y);
            float worldDepth = Mathf.Abs(localCubeSize.z * lossy.z);

            if (matchCheckpointShape && worldWidth > 0.1f && worldDepth > 0.1f)
            {
                float scaledWidth = worldWidth * footprintScale;
                float scaledDepth = worldDepth * footprintScale;
                float targetHeight = Mathf.Max(scaledWidth, scaledDepth) * heightToFootprintRatio;
                boxSize = new Vector3(scaledWidth, targetHeight, scaledDepth);
            }

            Vector3 worldCenter = transform.TransformPoint(localCubeCenter);
            centerWorld = worldCenter;

            if (padRenderer != null && padRenderer.enabled)
            {
                topY = padRenderer.bounds.max.y;
            }
            else if (boxCol != null && !boxCol.isTrigger)
            {
                topY = boxCol.bounds.max.y;
            }
            else
            {
                topY = worldCenter.y + worldHeight * 0.5f;
                if (Physics.Raycast(
                    new Vector3(worldCenter.x, topY + 2f, worldCenter.z),
                    Vector3.down,
                    out RaycastHit hit,
                    50f,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                {
                    topY = hit.point.y;
                }
            }
        }
        else if (padRenderer != null && padRenderer.enabled)
        {
            Bounds b = padRenderer.bounds;
            centerWorld = b.center;
            topY = b.max.y;
            if (matchCheckpointShape)
            {
                float scaledWidth = b.size.x * footprintScale;
                float scaledDepth = b.size.z * footprintScale;
                float targetHeight = Mathf.Max(scaledWidth, scaledDepth) * heightToFootprintRatio;
                boxSize = new Vector3(scaledWidth, targetHeight, scaledDepth);
            }
        }

        Vector3 worldOffset = transform.TransformDirection(positionOffset);
        worldOffset.y = 0f;

        Vector3 boxPosition = new Vector3(
            centerWorld.x + worldOffset.x,
            topY,
            centerWorld.z + worldOffset.z
        );

        Quaternion boxRotation = matchCheckpointShape
            ? Quaternion.Euler(0f, transform.eulerAngles.y, 0f)
            : GetFacingRotation(transform, boxPosition, lookTarget != null ? lookTarget.position : centerWorld);

        return new Pose(boxPosition, boxRotation);
    }

    private static Quaternion GetFacingRotation(Transform transform, Vector3 fromPos, Vector3 toPos)
    {
        Vector3 dir = toPos - fromPos;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(dir.normalized, Vector3.up)
            : Quaternion.Euler(0f, transform.eulerAngles.y + 180f, 0f);
    }

    private void OrientCloneTowardPlayer(Transform playerTransform)
    {
        if (cloneSlot == null || playerTransform == null)
            return;

        Vector3 toPlayer = playerTransform.position - displayRoot.transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > 0.001f)
            cloneSlot.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
    }

    private GameObject BuildVisualClone(GameObject playerObject)
    {
        Dictionary<Transform, Transform> transformMap = new();
        GameObject clone = CloneVisualNode(playerObject.transform, cloneSlot, transformMap, isRoot: true);
        if (clone == null)
            return null;

        clone.name = "TinyPinoCheckpointClone";

        // Reset limb rotations to Pino's neutral standing idle pose
        PlayerController playerController = playerObject.GetComponent<PlayerController>();
        if (playerController != null)
        {
            transformMap.TryGetValue(playerController.leftHand, out Transform cloneLeftHand);
            transformMap.TryGetValue(playerController.rightHand, out Transform cloneRightHand);
            transformMap.TryGetValue(playerController.leftLeg, out Transform cloneLeftLeg);
            transformMap.TryGetValue(playerController.rightLeg, out Transform cloneRightLeg);

            playerController.ApplyNeutralLimbPose(
                cloneLeftHand,
                cloneRightHand,
                cloneLeftLeg,
                cloneRightLeg
            );
        }

        // Start with the player's full world dimensions, including parent scale.
        clone.transform.localRotation = Quaternion.identity;
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localScale = playerObject.transform.lossyScale;

        // Measure along the glass walls after the slot turns toward the player.
        Bounds bounds = CalculateCloneBounds(clone.transform, cloneSpace);
        const float fill = 0.94f;
        float scaleX = interiorSize.x / Mathf.Max(0.001f, bounds.size.x);
        float scaleY = interiorSize.y / Mathf.Max(0.001f, bounds.size.y);
        float scaleZ = interiorSize.z / Mathf.Max(0.001f, bounds.size.z);
        float fitScale = fill * Mathf.Min(scaleY, Mathf.Min(scaleX, scaleZ));
        fittedSize = bounds.size * fitScale;
        clone.transform.localScale *= fitScale;

        // Center the boots on the pedestal, accounting for the slot's rotation.
        Vector3 bottom = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        Vector3 offset = (cloneSlot.localPosition - bottom) * fitScale;
        clone.transform.localPosition = Quaternion.Inverse(cloneSlot.localRotation) * offset;

        return clone;
    }

    private GameObject CloneVisualNode(
        Transform source,
        Transform parent,
        Dictionary<Transform, Transform> map,
        bool isRoot)
    {
        if (ShouldSkipNode(source))
            return null;

        GameObject node = new GameObject(source.name);
        node.layer = 0;

        Transform nodeTransform = node.transform;
        nodeTransform.SetParent(parent, false);

        if (!isRoot)
        {
            nodeTransform.localPosition = source.localPosition;
            nodeTransform.localRotation = source.localRotation;
            nodeTransform.localScale = source.localScale;
        }

        map[source] = nodeTransform;

        MeshFilter sourceFilter = source.GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
        if (sourceFilter != null && sourceRenderer != null && sourceRenderer.enabled)
        {
            MeshFilter cloneFilter = node.AddComponent<MeshFilter>();
            cloneFilter.sharedMesh = sourceFilter.sharedMesh;

            MeshRenderer cloneRenderer = node.AddComponent<MeshRenderer>();
            cloneRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
            cloneRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
            cloneRenderer.receiveShadows = sourceRenderer.receiveShadows;
            cloneRenderer.lightProbeUsage = sourceRenderer.lightProbeUsage;
            cloneRenderer.reflectionProbeUsage = sourceRenderer.reflectionProbeUsage;
        }

        SkinnedMeshRenderer sourceSkinned = source.GetComponent<SkinnedMeshRenderer>();
        if (sourceSkinned != null && sourceSkinned.enabled)
        {
            SkinnedMeshRenderer cloneSkinned = node.AddComponent<SkinnedMeshRenderer>();
            cloneSkinned.sharedMesh = sourceSkinned.sharedMesh;
            cloneSkinned.sharedMaterials = sourceSkinned.sharedMaterials;
            cloneSkinned.shadowCastingMode = sourceSkinned.shadowCastingMode;
            cloneSkinned.receiveShadows = sourceSkinned.receiveShadows;
        }

        for (int i = 0; i < source.childCount; i++)
            CloneVisualNode(source.GetChild(i), nodeTransform, map, isRoot: false);

        return node;
    }

    private static bool ShouldSkipNode(Transform node)
    {
        if (node == null || !node.gameObject.activeSelf)
            return true;

        if (node.name == "CameraPivot" || node.name == "HoldPoint")
            return true;

        return node.GetComponent<Camera>() != null || node.GetComponent<AudioListener>() != null;
    }

    private static Bounds CalculateCloneBounds(Transform clone, Transform display)
    {
        Bounds combined = default;
        bool hasBounds = false;
        Matrix4x4 rootWorldToLocal = display.worldToLocalMatrix;

        MeshFilter[] filters = clone.GetComponentsInChildren<MeshFilter>(true);
        foreach (MeshFilter filter in filters)
        {
            MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled || filter.sharedMesh == null)
                continue;

            Bounds meshBounds = filter.sharedMesh.bounds;
            Matrix4x4 toRoot = rootWorldToLocal * filter.transform.localToWorldMatrix;

            Vector3 min = meshBounds.min;
            Vector3 max = meshBounds.max;

            for (int x = 0; x <= 1; x++)
            {
                for (int y = 0; y <= 1; y++)
                {
                    for (int z = 0; z <= 1; z++)
                    {
                        Vector3 corner = new Vector3(
                            x == 0 ? min.x : max.x,
                            y == 0 ? min.y : max.y,
                            z == 0 ? min.z : max.z
                        );
                        Vector3 transformed = toRoot.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            combined = new Bounds(transformed, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            combined.Encapsulate(transformed);
                        }
                    }
                }
            }
        }

        if (!hasBounds)
            combined = new Bounds(Vector3.zero, Vector3.one);

        return combined;
    }

    private IEnumerator StoreClone(Transform storage)
    {
        Transform platform = storage.Find("InnerWoodPlatform");
        Transform roof = storage.Find("Glass_Top");
        Transform rail = storage.Find("Frame_Top_F");
        if (!platform || !roof || !rail)
            yield break;

        Vector3 floor = platform.TransformPoint(Vector3.up * 0.5f);
        Vector3 opening = roof.lossyScale;
        opening.y = Vector3.Dot(rail.TransformPoint(Vector3.down * 0.5f) - floor, storage.up);
        float finalScale = 0.94f * Mathf.Min(opening.x / fittedSize.x,
            opening.y / fittedSize.y, opening.z / fittedSize.z);

        yield return PlayTransfer(cloneSlot, StoreState);
        if (!cloneSlot || !storage) yield break;
        cloneSlot.SetParent(cloneSpace, true);
        cloneSlot.localScale = Vector3.one * finalScale;
        cloneSlot.position = floor;
        cloneSlot.SetParent(storage, true);
        if (statusLight) statusLight.transform.SetParent(storage, true);
        stored = true;
        storingClone = null;
    }

    public IEnumerator ReturnClone(Camera view)
    {
        if (!CanReturnClone) yield break;
        if (view) FrameMachine(view);

        // A fall immediately after saving can finish before the first trip does.
        if (storingClone != null) yield return storingClone;
        if (!this || !CanReturnClone || !stored) yield break;

        // Only the visual hierarchy travels. The stored copy stays on its pedestal.
        Transform replacement = Instantiate(cloneSlot, cloneSpace, true);
        replacement.name = "ReturningPino";
        Vector3 homeLight = statusLight ? statusLight.transform.position : Vector3.zero;
        try
        {
            yield return PlayTransfer(replacement, ReturnState);
        }
        finally
        {
            if (statusLight)
            {
                statusLight.transform.SetParent(storageCapsule, true);
                statusLight.transform.position = homeLight;
            }
            if (replacement)
            {
                replacement.gameObject.SetActive(false);
                Destroy(replacement.gameObject);
            }
        }
    }

    private void FrameMachine(Camera view)
    {
        // View across the two chambers so the full arch and both platforms stay visible.
        Vector3 across = Vector3.ProjectOnPlane(storageCapsule.position - capsule.position, Vector3.up);
        Vector3 front = Vector3.Cross(Vector3.up, across).normalized;
        if (front.sqrMagnitude < 0.01f) front = capsule.forward;
        Bounds bounds = new Bounds(capsule.position, Vector3.zero);
        bounds.Encapsulate(storageCapsule.position);
        for (int i = 0; i <= 24; i++)
            bounds.Encapsulate(transferPipe.Container.EvaluatePosition(i / 24f));
        float padding = Mathf.Max(interiorSize.x, interiorSize.z) * 0.65f;
        float halfHeight = Mathf.Max(bounds.extents.y + padding * 0.55f,
            (across.magnitude * 0.5f + padding) / view.aspect);
        float distance = padding + halfHeight / Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * 0.5f);
        Vector3 offset = (front + Vector3.up * 0.12f).normalized * distance;
        view.transform.SetPositionAndRotation(bounds.center + offset, Quaternion.LookRotation(-offset));
    }

    private IEnumerator PlayTransfer(Transform passenger, int state)
    {
        // The clips animate Carrier around the model's center. Pino's pivot is at his boots.
        float unit = 1f / cloneAnimator.transform.lossyScale.y;
        passenger.SetParent(carrier, true);
        passenger.localScale = Vector3.one * unit;
        passenger.localPosition = Vector3.down * (fittedSize.y * 0.5f * unit);
        if (statusLight)
        {
            statusLight.transform.SetParent(carrier, false);
            statusLight.transform.localPosition = Vector3.zero;
        }

        cloneAnimator.Play(state, 0, 0f);
        yield return null;
        while (cloneAnimator && cloneAnimator.isActiveAndEnabled)
        {
            AnimatorStateInfo current = cloneAnimator.GetCurrentAnimatorStateInfo(0);
            if (current.fullPathHash != state || current.normalizedTime >= 1f)
                break;
            yield return null;
        }
    }

    private static void CreateBoxPart(
        string partName,
        Transform parent,
        Vector3 localPosition,
        Vector3 localScale,
        Material material,
        bool castShadows)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localRotation = Quaternion.identity;
        part.transform.localScale = localScale;

        Collider col = part.GetComponent<Collider>();
        if (col != null)
            Destroy(col);

        MeshRenderer renderer = part.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            if (material != null)
                renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
    }

    private void EnsureMaterials()
    {
        Shader shader = FindLitShader();
        if (shader == null)
            return;

        if (outerWoodMaterial == null)
            outerWoodMaterial = CreateOpaqueMaterial(shader, new Color(0.35f, 0.21f, 0.12f, 1f), metallic: 0f, smoothness: 0.25f);

        if (innerWoodMaterial == null)
            innerWoodMaterial = CreateOpaqueMaterial(shader, new Color(0.56f, 0.37f, 0.21f, 1f), metallic: 0f, smoothness: 0.30f);

        if (brassMaterial == null)
            brassMaterial = CreateOpaqueMaterial(shader, new Color(0.60f, 0.48f, 0.26f, 1f), metallic: 0.85f, smoothness: 0.58f);

        if (glassMaterial == null)
            glassMaterial = CreateGlassMaterial(shader, new Color(0.86f, 0.94f, 0.98f, 0.16f));
    }

    private Material CreateOpaqueMaterial(Shader shader, Color color, float metallic, float smoothness)
    {
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Glossiness", smoothness);
        runtimeMaterials.Add(mat);
        return mat;
    }

    private Material CreateGlassMaterial(Shader shader, Color color)
    {
        Material mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_Mode", 3f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", (float)CullMode.Back);
        mat.SetFloat("_Metallic", 0.05f);
        mat.SetFloat("_Smoothness", 0.95f);
        mat.SetFloat("_Glossiness", 0.95f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        runtimeMaterials.Add(mat);
        return mat;
    }

    private static Shader FindLitShader()
    {
        if (GraphicsSettings.currentRenderPipeline != null &&
            GraphicsSettings.currentRenderPipeline.defaultMaterial != null)
        {
            return GraphicsSettings.currentRenderPipeline.defaultMaterial.shader;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        return urpLit != null ? urpLit : Shader.Find("Standard");
    }
}
