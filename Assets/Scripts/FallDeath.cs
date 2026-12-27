
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class FallDeath : MonoBehaviour
{
    private const float FlopDuration = 0.35f;
    private const float DeathPoseHold = 0.75f;

    // The pancake starts just before the flop ends, then wobbles for a moment.
    private const float SplatStart = FlopDuration * 0.75f;
    private const float SplatDuration = 0.55f;

    [Header("Fall Settings")]
    [SerializeField, Min(0.1f)]
    private float lethalFallDistance = 4f;

    [SerializeField]
    private float voidDeathHeight = -10f;

    [SerializeField]
    private GameObject loseMenu;

    [Header("Pancake Death")]
    [Tooltip("How thick Pino is once flattened. 1 is his normal thickness.")]
    [SerializeField, Range(0.03f, 1f)]
    private float pancakeThickness = 0.08f;

    [Tooltip("How much wider Pino spreads out when flattened.")]
    [SerializeField, Range(1f, 2f)]
    private float pancakeSpread = 1.25f;

    private Vector3 normalScale;

    [Header("Checkpoint Settings")]
    [SerializeField]
    private float checkpointSpawnOffset = 0.1f;

    private Vector3 checkpointPosition;
    private Quaternion checkpointRotation;
    private Transform currentCheckpointPoint;
    private CheckpointGlassDisplay checkpointDisplay;

    [Header("Audio SFX")]
    public AudioClip deathSFX;

    [Range(0f, 2f)]
    public float sfxVolume = 1f;

    private AudioSource audioSource;

    private CharacterController characterController;
    private PlayerController playerController;
    private PlayerPickup playerPickup;
    private MouseLook mouseLook;

    private Transform deathCamera;

    private Transform[] limbPivots;
    private Quaternion[] deathLimbRotations;
    private Quaternion[] originalLimbRotations;

    private Vector3 cameraStartLocalPosition;
    private Quaternion cameraStartLocalRotation;

    private bool isDead = false;

    private float? lastSupportedHeight;

    // =====================================
    // INITIALIZATION
    // =====================================

    private void Awake()
    {
        normalScale = transform.localScale;
        characterController = GetComponent<CharacterController>();
        playerController = GetComponent<PlayerController>();
        playerPickup = GetComponent<PlayerPickup>();
        mouseLook = GetComponentInChildren<MouseLook>();
    }

    private void Start()
    {
        // Save original player spawn
        checkpointPosition = transform.position;
        checkpointRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        lastSupportedHeight = transform.position.y;

        // Get player components
        if (characterController == null)
            characterController = GetComponent<CharacterController>();
        if (playerController == null)
            playerController = GetComponent<PlayerController>();
        if (playerPickup == null)
            playerPickup = GetComponent<PlayerPickup>();
        if (mouseLook == null)
            mouseLook = GetComponentInChildren<MouseLook>();

        Camera playerCamera = GetComponentInChildren<Camera>();

        if (playerCamera != null)
        {
            deathCamera = playerCamera.transform;

            cameraStartLocalPosition = deathCamera.localPosition;
            cameraStartLocalRotation = deathCamera.localRotation;
        }

        // Audio setup
        audioSource = GetComponent<AudioSource>();

        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        if (playerController == null)
            return;

        // Save limb rotations
        limbPivots = new[]
        {
            playerController.leftHand,
            playerController.rightHand,
            playerController.leftLeg,
            playerController.rightLeg
        };

        float[] spreadAngles = { -120f, 120f, -40f, 40f };

        deathLimbRotations = new Quaternion[limbPivots.Length];
        originalLimbRotations = new Quaternion[limbPivots.Length];

        for (int i = 0; i < limbPivots.Length; i++)
        {
            if (limbPivots[i] != null)
            {
                originalLimbRotations[i] =
                    limbPivots[i].localRotation;

                deathLimbRotations[i] =
                    Quaternion.AngleAxis(
                        spreadAngles[i],
                        Vector3.forward
                    ) * limbPivots[i].localRotation;
            }
        }
    }

    // =====================================
    // FALL DETECTION
    // =====================================

    private void LateUpdate()
    {
        if (Time.timeScale == 0f ||
            isDead ||
            characterController == null ||
            !characterController.enabled ||
            (playerController != null && !playerController.enabled))
            return;

        float currentHeight = transform.position.y;

        // Detect falling below the world
        if (currentHeight <= voidDeathHeight)
        {
            TriggerDeath();
            return;
        }

        // Check if player is holding rope
        if (playerController != null &&
            playerController.IsHoldingRope)
        {
            lastSupportedHeight = currentHeight;
            return;
        }

        if (!characterController.isGrounded)
            return;

        float fallDistance =
            lastSupportedHeight.GetValueOrDefault(currentHeight)
            - currentHeight;

        lastSupportedHeight = currentHeight;

        if (fallDistance >= lethalFallDistance)
        {
            TriggerDeath();
        }
    }

    // =====================================
    // CHECKPOINT SYSTEM
    // =====================================

    public void SetCheckpoint(Transform point)
    {
        TrySetCheckpoint(point, snapToGround: false);
    }

    public bool TrySetCheckpoint(Transform point, bool snapToGround, CheckpointGlassDisplay display = null)
    {
        if (point == null)
        {
            Debug.LogError("CHECKPOINT ERROR: SpawnPoint is missing!");
            return false;
        }

        if (isDead)
            return false;

        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        Vector3 newPosition = CalculateSafeSpawnPosition(point, snapToGround);
        Quaternion newRotation = Quaternion.Euler(0f, point.eulerAngles.y, 0f);

        if (currentCheckpointPoint == point &&
            (checkpointPosition - newPosition).sqrMagnitude < 0.0001f)
            return false;

        currentCheckpointPoint = point;
        checkpointDisplay = display;
        checkpointPosition = newPosition;
        checkpointRotation = newRotation;

        Debug.Log("CHECKPOINT SAVED AT: " + checkpointPosition);
        return true;
    }

    private Vector3 CalculateSafeSpawnPosition(Transform point, bool snapToGround)
    {
        float bottomOffset = GetCharacterBottomOffset();

        Collider pointCollider = point.GetComponent<Collider>();
        float baseY = (pointCollider != null && !pointCollider.isTrigger)
            ? pointCollider.bounds.max.y
            : point.position.y;

        Vector3 spawnPos = new Vector3(
            point.position.x,
            baseY + checkpointSpawnOffset,
            point.position.z
        );

        if (snapToGround)
            spawnPos.y = baseY + bottomOffset + checkpointSpawnOffset;

        // Raycast downward from above the point to avoid spawning with feet embedded in the floor.
        float rayOriginOffset = bottomOffset + 0.5f;
        float rayDistance = bottomOffset + 2f;
        if (pointCollider != null)
            rayDistance = Mathf.Max(rayDistance, pointCollider.bounds.size.y + bottomOffset + 1f);

        Vector3 rayOrigin = new Vector3(point.position.x, baseY + rayOriginOffset, point.position.z);
        RaycastHit[] hits = Physics.RaycastAll(
            rayOrigin,
            Vector3.down,
            rayDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        float nearest = float.PositiveInfinity;
        float floorY = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform.IsChildOf(transform))
                continue;

            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                floorY = hit.point.y;
            }
        }

        if (!float.IsNegativeInfinity(floorY))
        {
            float safeFloorY = floorY + bottomOffset + checkpointSpawnOffset;
            spawnPos.y = snapToGround
                ? safeFloorY
                : Mathf.Max(spawnPos.y, safeFloorY);
        }

        return spawnPos;
    }

    private float GetCharacterBottomOffset()
    {
        if (characterController == null)
            return 0f;

        return (characterController.height * 0.5f - characterController.center.y + characterController.skinWidth)
            * Mathf.Abs(transform.lossyScale.y);
    }

    private void RespawnAtCheckpoint()
    {
        // Hide lose menu
        if (loseMenu != null)
            loseMenu.SetActive(false);

        // Move player to checkpoint while CharacterController is disabled
        transform.SetPositionAndRotation(
            checkpointPosition,
            checkpointRotation
        );
        transform.localScale = normalScale;

        // Restore original limb rotations
        if (limbPivots != null &&
            originalLimbRotations != null)
        {
            for (int i = 0; i < limbPivots.Length; i++)
            {
                if (limbPivots[i] != null)
                {
                    limbPivots[i].localRotation =
                        originalLimbRotations[i];
                }
            }
        }

        // Reset movement & camera state before re-enabling controllers
        if (playerController != null)
            playerController.ResetMovementState();

        if (mouseLook != null)
            mouseLook.ResetLook();

        // Restore camera
        if (deathCamera != null)
        {
            deathCamera.localPosition =
                cameraStartLocalPosition;

            deathCamera.localRotation =
                cameraStartLocalRotation;
        }

        Physics.SyncTransforms();

        // Reset CharacterController
        if (characterController != null)
            characterController.enabled = true;

        // Re-enable player scripts
        if (playerController != null)
            playerController.enabled = true;

        if (playerPickup != null)
            playerPickup.enabled = true;

        if (mouseLook != null)
            mouseLook.enabled = true;

        // Reset death state
        isDead = false;

        lastSupportedHeight = transform.position.y;

        // Lock cursor
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Debug.Log("RESPAWNED AT CHECKPOINT!");
    }

    // =====================================
    // DEATH SYSTEM
    // =====================================

    private void TriggerDeath()
    {
        if (isDead)
            return;

        isDead = true;
        GameTimer.CountDeath();

        Bounds capsuleBounds = characterController != null
            ? characterController.bounds
            : new Bounds(transform.position, Vector3.one);

        // Play death sound
        if (deathSFX != null && audioSource != null)
        {
            audioSource.PlayOneShot(deathSFX, sfxVolume);
        }

        // Disable player controls
        if (playerController != null)
            playerController.enabled = false;

        if (playerPickup != null)
            playerPickup.enabled = false;

        if (characterController != null)
            characterController.enabled = false;

        if (mouseLook != null)
            mouseLook.enabled = false;

        StartCoroutine(PlayDeathPose(capsuleBounds));
    }

    // =====================================
    // DEATH ANIMATION
    // =====================================

    private IEnumerator PlayDeathPose(Bounds capsuleBounds)
    {
        FindLandingSurface(
            capsuleBounds,
            out Vector3 floorPoint,
            out Vector3 floorNormal
        );

        Vector3 startPosition = transform.position;
        Quaternion startRotation = transform.rotation;

        Vector3 forwardOnFloor =
            Vector3.ProjectOnPlane(
                transform.forward,
                floorNormal
            ).normalized;

        if (forwardOnFloor.sqrMagnitude < 0.001f)
            forwardOnFloor = Vector3.forward;

        Quaternion faceDown =
            Quaternion.LookRotation(
                -floorNormal,
                forwardOnFloor
            );

        Renderer[] bodyParts =
            GetComponentsInChildren<Renderer>();

        Quaternion[] startLimbRotations =
            new Quaternion[limbPivots?.Length ?? 0];

        for (int i = 0; i < startLimbRotations.Length; i++)
        {
            if (limbPivots[i] != null)
            {
                startLimbRotations[i] =
                    limbPivots[i].localRotation;
            }
        }

        Vector3 cameraStartPosition =
            deathCamera != null
                ? deathCamera.position
                : Vector3.zero;

        Quaternion cameraStartRotation =
            deathCamera != null
                ? deathCamera.rotation
                : Quaternion.identity;

        Vector3 cameraOffset =
            (floorNormal * 1.1f -
            forwardOnFloor * 0.55f) * capsuleBounds.size.y;

        float elapsed = 0f;

        while (true)
        {
            float blend = Mathf.SmoothStep(
                0f,
                1f,
                elapsed / FlopDuration
            );

            transform.SetPositionAndRotation(
                startPosition,
                Quaternion.Slerp(
                    startRotation,
                    faceDown,
                    blend
                )
            );

            // Animate limbs
            for (int i = 0; i < startLimbRotations.Length; i++)
            {
                if (limbPivots[i] != null)
                {
                    limbPivots[i].localRotation =
                        Quaternion.Slerp(
                            startLimbRotations[i],
                            deathLimbRotations[i],
                            blend
                        );
                }
            }

            // Lying face down, Pino's forward axis points into the floor, so that's the one to flatten.
            float splat = Splat(elapsed - SplatStart);
            float spread = Mathf.LerpUnclamped(1f, pancakeSpread, splat);
            float thickness = Mathf.Max(0.03f, Mathf.LerpUnclamped(1f, pancakeThickness, splat));
            transform.localScale = Vector3.Scale(normalScale, new Vector3(spread, spread, thickness));

            // Rest body on floor
            RestOnFloor(
                bodyParts,
                floorPoint,
                floorNormal,
                blend
            );

            // Animate camera
            if (deathCamera != null)
            {
                Quaternion cameraRotation =
                    Quaternion.LookRotation(
                        -cameraOffset,
                        floorNormal
                    );

                deathCamera.SetPositionAndRotation(
                    Vector3.Lerp(
                        cameraStartPosition,
                        transform.position + cameraOffset,
                        blend
                    ),
                    Quaternion.Slerp(
                        cameraStartRotation,
                        cameraRotation,
                        blend
                    )
                );
            }

            if (elapsed >= SplatStart + SplatDuration)
                break;

            yield return null;

            elapsed += Time.unscaledDeltaTime;
        }

        // Wait before respawning
        yield return new WaitForSecondsRealtime(DeathPoseHold);

        // Keep controls and collision disabled until the replacement arrives.
        if (checkpointDisplay != null && checkpointDisplay.CanReturnClone)
        {
            var hidden = new System.Collections.Generic.List<Renderer>();
            foreach (Renderer part in bodyParts)
            {
                if (!part || part.forceRenderingOff || part is not MeshRenderer && part is not SkinnedMeshRenderer)
                    continue;
                hidden.Add(part);
                part.forceRenderingOff = true;
            }

            try
            {
                Camera view = deathCamera ? deathCamera.GetComponent<Camera>() : null;
                yield return checkpointDisplay.ReturnClone(view);
            }
            finally
            {
                foreach (Renderer part in hidden)
                    if (part) part.forceRenderingOff = false;
            }
        }

        RespawnAtCheckpoint();
    }

    // 0 is Pino's normal shape and 1 is a pancake. Goes a little past 1 and wobbles back.
    private static float Splat(float time)
    {
        if (time <= 0f)
            return 0f;
        return 1f - Mathf.Exp(-9f * time) * Mathf.Cos(22f * time);
    }

    // =====================================
    // FIND LANDING SURFACE
    // =====================================

    private void FindLandingSurface(
        Bounds capsuleBounds,
        out Vector3 floorPoint,
        out Vector3 floorNormal)
    {
        floorPoint = new Vector3(
            capsuleBounds.center.x,
            capsuleBounds.min.y,
            capsuleBounds.center.z
        );

        floorNormal = Vector3.up;

        float nearest = capsuleBounds.extents.y + 1f;

        RaycastHit[] hits = Physics.RaycastAll(
            capsuleBounds.center,
            Vector3.down,
            nearest,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        foreach (RaycastHit hit in hits)
        {
            if (!hit.transform.IsChildOf(transform) &&
                hit.distance < nearest)
            {
                nearest = hit.distance;
                floorPoint = hit.point;
                floorNormal = hit.normal;
            }
        }
    }

    // =====================================
    // REST BODY ON FLOOR
    // =====================================

    private void RestOnFloor(
        Renderer[] bodyParts,
        Vector3 floorPoint,
        Vector3 floorNormal,
        float blend)
    {
        float lowest = float.PositiveInfinity;

        foreach (Renderer part in bodyParts)
        {
            Bounds bounds = part.localBounds;

            Matrix4x4 toWorld = part.localToWorldMatrix;

            Vector3 center =
                toWorld.MultiplyPoint3x4(bounds.center);

            float extent =
                Mathf.Abs(Vector3.Dot(
                    floorNormal,
                    toWorld.MultiplyVector(
                        Vector3.right * bounds.extents.x
                    )
                ))
                +
                Mathf.Abs(Vector3.Dot(
                    floorNormal,
                    toWorld.MultiplyVector(
                        Vector3.up * bounds.extents.y
                    )
                ))
                +
                Mathf.Abs(Vector3.Dot(
                    floorNormal,
                    toWorld.MultiplyVector(
                        Vector3.forward * bounds.extents.z
                    )
                ));

            lowest = Mathf.Min(
                lowest,
                Vector3.Dot(center - floorPoint, floorNormal)
                - extent
            );
        }

        if (bodyParts.Length > 0)
        {
            transform.position -= floorNormal *
                Mathf.Lerp(
                    Mathf.Min(0f, lowest),
                    lowest,
                    blend
                );
        }
    }

    // =====================================
    // RESTART SYSTEM
    // =====================================

    public void RestartGame()
    {
        ReloadScene(skipStartMenu: true);
    }

    public void ReturnToStartMenu()
    {
        ReloadScene(skipStartMenu: false);
    }

    private void ReloadScene(bool skipStartMenu)
    {
        Time.timeScale = 1f;

        Scene scene = SceneManager.GetActiveScene();

        if (skipStartMenu)
            MainMenuManager.StartImmediatelyOnReload(scene.path);

#if UNITY_EDITOR
        if (SceneUtility.GetBuildIndexByScenePath(scene.path) < 0)
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                scene.path,
                new LoadSceneParameters(LoadSceneMode.Single)
            );

            return;
        }
#endif

        SceneManager.LoadScene(scene.buildIndex);
    }
}
