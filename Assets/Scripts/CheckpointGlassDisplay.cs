using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds a wooden-base, brass-framed glass display box on a checkpoint and spawns
/// a static visual clone of Tiny Pino inside it when the checkpoint is activated.
/// </summary>
public class CheckpointGlassDisplay : MonoBehaviour
{
    private const float PopInDuration = 0.25f;

    [Header("Display Box Layout")]
    [SerializeField] private Transform customAnchor;
    [SerializeField] private bool matchCheckpointShape = true;
    [SerializeField] private float footprintScale = 1.15f;
    [SerializeField] private float heightToFootprintRatio = 1.40f;
    [SerializeField] private Vector3 boxSize = new Vector3(9.2f, 12.88f, 9.2f);
    [SerializeField] private Vector3 positionOffset = Vector3.zero;
    [SerializeField] private bool showEmptyBoxBeforeActivation = true;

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

    private GameObject displayRoot;
    private Transform cloneSlot;
    private GameObject pinoClone;
    private TextMeshPro worldLabelText;
    private Light statusLight;
    private float baseLightIntensity;
    private bool isActivated;
    private Coroutine popInCoroutine;
    private float innerPedestalTopY;
    private Vector3 interiorSize;
    private bool initialized;

    public void Configure(
        Transform anchor,
        bool matchShape,
        float scaleMultiplier,
        float heightRatio,
        Vector3 size,
        Vector3 offset,
        bool showBeforeActivation)
    {
        customAnchor = anchor;
        matchCheckpointShape = matchShape;
        footprintScale = Mathf.Max(0.5f, scaleMultiplier);
        heightToFootprintRatio = Mathf.Max(0.5f, heightRatio);
        boxSize = new Vector3(
            Mathf.Max(0.5f, size.x),
            Mathf.Max(0.8f, size.y),
            Mathf.Max(0.5f, size.z)
        );
        positionOffset = offset;
        showEmptyBoxBeforeActivation = showBeforeActivation;
    }

    public void InitializeIfNeeded(Transform lookTarget)
    {
        if (initialized)
            return;

        initialized = true;
        EnsureMaterials();
        BuildDisplayBox(lookTarget);
        displayRoot.SetActive(showEmptyBoxBeforeActivation);
    }

    public void ShowClone(GameObject playerObject, Transform lookTarget)
    {
        InitializeIfNeeded(lookTarget);

        if (displayRoot != null && !displayRoot.activeSelf)
            displayRoot.SetActive(true);

        SetActivatedVisualState(true);

        if (pinoClone != null || playerObject == null || cloneSlot == null)
            return;

        OrientCloneTowardPlayer(playerObject.transform);
        pinoClone = BuildVisualClone(playerObject);
        if (pinoClone == null)
            return;

        if (popInCoroutine != null)
            StopCoroutine(popInCoroutine);

        popInCoroutine = StartCoroutine(AnimateClonePopIn(cloneSlot, Vector3.one));
    }

    private void LateUpdate()
    {
        if (worldLabelText != null && worldLabelText.gameObject.activeInHierarchy)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = worldLabelText.transform.position - cam.transform.position;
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
            worldLabelText.color = activated ? savedLightColor : idleLightColor;
        }

        if (statusLight != null)
        {
            statusLight.color = activated ? savedLightColor : idleLightColor;
            baseLightIntensity = activated ? Mathf.Max(8f, boxSize.y * 1.4f) : Mathf.Max(5f, boxSize.y * 0.9f);
        }
    }

    private void OnDestroy()
    {
        if (displayRoot != null)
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
        displayRoot = new GameObject($"{name}_GlassDisplayBox");
        PlaceAndSizeDisplayRoot(lookTarget);

        // When matching the checkpoint cube, boxSize.x/z are the outer wooden base footprint
        // so the wooden plinth aligns flush with the checkpoint cube edges.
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
            displayRoot.transform,
            new Vector3(0f, outerWoodHeight * 0.5f, 0f),
            new Vector3(width * outerLipFactor, outerWoodHeight, depth * outerLipFactor),
            outerWoodMaterial,
            castShadows: true
        );

        // Inner raised wood platform
        CreateBoxPart(
            "InnerWoodPlatform",
            displayRoot.transform,
            new Vector3(0f, outerWoodHeight + innerWoodHeight * 0.5f, 0f),
            new Vector3(width * 0.90f, innerWoodHeight, depth * 0.90f),
            innerWoodMaterial,
            castShadows: true
        );

        innerPedestalTopY = outerWoodHeight + innerWoodHeight;
        interiorSize = new Vector3(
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
        CreateBoxPart("Frame_Post_FL", displayRoot.transform, new Vector3(-halfW, postCenterY, -halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Post_FR", displayRoot.transform, new Vector3(halfW, postCenterY, -halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Post_BL", displayRoot.transform, new Vector3(-halfW, postCenterY, halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Post_BR", displayRoot.transform, new Vector3(halfW, postCenterY, halfD), new Vector3(frameThickness, chamberHeight, frameThickness), brassMaterial, true);

        // 4 bottom brass rails
        CreateBoxPart("Frame_Bottom_F", displayRoot.transform, new Vector3(0f, bottomRailY, -halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Bottom_B", displayRoot.transform, new Vector3(0f, bottomRailY, halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Bottom_L", displayRoot.transform, new Vector3(-halfW, bottomRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);
        CreateBoxPart("Frame_Bottom_R", displayRoot.transform, new Vector3(halfW, bottomRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);

        // 4 top brass rails
        CreateBoxPart("Frame_Top_F", displayRoot.transform, new Vector3(0f, topRailY, -halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Top_B", displayRoot.transform, new Vector3(0f, topRailY, halfD), new Vector3(width, frameThickness, frameThickness), brassMaterial, true);
        CreateBoxPart("Frame_Top_L", displayRoot.transform, new Vector3(-halfW, topRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);
        CreateBoxPart("Frame_Top_R", displayRoot.transform, new Vector3(halfW, topRailY, 0f), new Vector3(frameThickness, frameThickness, depth), brassMaterial, true);

        // Transparent glass panes (no shadows so Pino inside stays brightly lit)
        float glassHeight = Mathf.Max(0.1f, chamberHeight - frameThickness * 2f);
        float glassSpanX = Mathf.Max(0.1f, width - frameThickness * 2f);
        float glassSpanZ = Mathf.Max(0.1f, depth - frameThickness * 2f);

        CreateBoxPart("Glass_Front", displayRoot.transform, new Vector3(0f, postCenterY, -halfD), new Vector3(glassSpanX, glassHeight, glassThickness), glassMaterial, false);
        CreateBoxPart("Glass_Back", displayRoot.transform, new Vector3(0f, postCenterY, halfD), new Vector3(glassSpanX, glassHeight, glassThickness), glassMaterial, false);
        CreateBoxPart("Glass_Left", displayRoot.transform, new Vector3(-halfW, postCenterY, 0f), new Vector3(glassThickness, glassHeight, glassSpanZ), glassMaterial, false);
        CreateBoxPart("Glass_Right", displayRoot.transform, new Vector3(halfW, postCenterY, 0f), new Vector3(glassThickness, glassHeight, glassSpanZ), glassMaterial, false);
        CreateBoxPart("Glass_Top", displayRoot.transform, new Vector3(0f, topRailY, 0f), new Vector3(glassSpanX, glassThickness, glassSpanZ), glassMaterial, false);

        GameObject slotObject = new GameObject("PinoCloneSlot");
        slotObject.transform.SetParent(displayRoot.transform, false);
        slotObject.transform.localPosition = new Vector3(0f, innerPedestalTopY, 0f);
        cloneSlot = slotObject.transform;

        if (showStatusLight)
        {
            GameObject lightObj = new GameObject("CheckpointStatusLight");
            lightObj.transform.SetParent(displayRoot.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, outerWoodHeight + chamberHeight * 0.65f, 0f);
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
        }

        SetActivatedVisualState(false);
    }

    private void PlaceAndSizeDisplayRoot(Transform lookTarget)
    {
        if (customAnchor != null)
        {
            displayRoot.transform.SetPositionAndRotation(
                customAnchor.position,
                Quaternion.Euler(0f, customAnchor.eulerAngles.y, 0f)
            );
            return;
        }

        Vector3 centerWorld = transform.position;
        float topY = transform.position.y;
        Vector3 localCubeSize = Vector3.zero;
        Vector3 localCubeCenter = Vector3.zero;
        bool hasShapeReference = false;

        BoxCollider boxCol = GetComponent<BoxCollider>();
        MeshFilter meshFilter = GetComponent<MeshFilter>();
        Renderer padRenderer = GetComponent<Renderer>();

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
            : GetFacingRotation(boxPosition, lookTarget != null ? lookTarget.position : centerWorld);

        displayRoot.transform.SetPositionAndRotation(boxPosition, boxRotation);
    }

    private Quaternion GetFacingRotation(Vector3 fromPos, Vector3 toPos)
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

        // Preserve Pino's world proportions (Player parent * PlayerPino local scale)
        Vector3 sourceLossy = playerObject.transform.lossyScale;
        float normFactor = Mathf.Max(0.0001f, Mathf.Abs(sourceLossy.y));
        clone.transform.localRotation = Quaternion.identity;
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localScale = new Vector3(
            Mathf.Abs(sourceLossy.x) / normFactor,
            1f,
            Mathf.Abs(sourceLossy.z) / normFactor
        );

        Bounds slotBounds = CalculateMeshBoundsRelativeTo(cloneSlot);
        float targetHeight = interiorSize.y * 0.78f;
        float maxWidth = interiorSize.x * 0.76f;
        float maxDepth = interiorSize.z * 0.76f;

        float scaleY = targetHeight / Mathf.Max(0.001f, slotBounds.size.y);
        float scaleX = maxWidth / Mathf.Max(0.001f, slotBounds.size.x);
        float scaleZ = maxDepth / Mathf.Max(0.001f, slotBounds.size.z);
        float fitScale = Mathf.Min(scaleY, Mathf.Min(scaleX, scaleZ));

        clone.transform.localScale *= fitScale;

        // Recompute bounds in cloneSlot space and seat boots directly onto the inner wood pedestal
        Bounds fittedBounds = CalculateMeshBoundsRelativeTo(cloneSlot);
        clone.transform.localPosition = new Vector3(
            -fittedBounds.center.x,
            -fittedBounds.min.y,
            -fittedBounds.center.z
        );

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

    private static Bounds CalculateMeshBoundsRelativeTo(Transform root)
    {
        Bounds combined = default;
        bool hasBounds = false;
        Matrix4x4 rootWorldToLocal = root.worldToLocalMatrix;

        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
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

    private IEnumerator AnimateClonePopIn(Transform cloneTransform, Vector3 targetScale)
    {
        float elapsed = 0f;
        cloneTransform.localScale = Vector3.zero;

        while (elapsed < PopInDuration)
        {
            if (cloneTransform == null)
                yield break;

            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / PopInDuration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            cloneTransform.localScale = targetScale * ease;
            yield return null;
        }

        if (cloneTransform != null)
            cloneTransform.localScale = targetScale;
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
