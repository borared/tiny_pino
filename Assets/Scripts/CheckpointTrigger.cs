using UnityEngine;
using UnityEngine.Splines;

public class CheckpointTrigger : MonoBehaviour
{
    [Header("Checkpoint Settings")]
    [SerializeField] private Transform spawnPoint;

    [Tooltip("Extra distance around the checkpoint collider that still counts as touching it.")]
    [SerializeField, Min(0f)] private float reach = 0.25f;

    [Tooltip("Detection radius used if this checkpoint has no Collider.")]
    [SerializeField, Min(0.1f)] private float fallbackRadius = 2f;

    [SerializeField] private bool oneTimeOnly = false;

    [Header("Glass Box Clone Display")]
    [SerializeField] private bool enableGlassBoxClone = true;
    [SerializeField] private bool showEmptyGlassBox = true;
    [SerializeField] private Transform capsule;
    [SerializeField] private Transform storageCapsule;
    [SerializeField] private SplineExtrude transferPipe;

    [SerializeField] private Animator cloneAnimator;

    [Header("Notification & Audio")]
    [SerializeField] private bool showSavedBanner = true;
    [SerializeField] private string savedBannerMessage = "CHECKPOINT SAVED!";
    [SerializeField] private AudioClip checkpointSFX;
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 1f;

    private Collider[] checkpointColliders;
    private FallDeath cachedPlayer;
    private CharacterController playerController;
    private CheckpointGlassDisplay glassDisplay;
    private AudioSource audioSource;
    private bool playerInside;
    private bool triggeredOnce;

    private void Awake()
    {
        if (capsule == null)
            capsule = transform.Find("Checkpoint Capsule");

        if (capsule != null)
            capsule.gameObject.SetActive(enableGlassBoxClone && showEmptyGlassBox);

        if (cloneAnimator)
        {
            Transform preview = cloneAnimator.transform.Find("Carrier/Preview Model");
            if (preview) preview.gameObject.SetActive(false);
        }

        checkpointColliders = GetComponentsInChildren<Collider>(true);
        if (enableGlassBoxClone)
        {
            if (!TryGetComponent(out glassDisplay))
                glassDisplay = gameObject.AddComponent<CheckpointGlassDisplay>();

            glassDisplay.Initialize(capsule, spawnPoint, showEmptyGlassBox);
        }

        if (checkpointSFX != null)
        {
            audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
    }

    private void Start()
    {
        FindPlayer();
    }

    // Check overlap in FixedUpdate instead of relying solely on OnTriggerEnter,
    // because PlayerController disables CharacterController.detectCollisions and has no Rigidbody.
    private void FixedUpdate()
    {
        if (oneTimeOnly && triggeredOnce)
            return;

        if (cachedPlayer == null || playerController == null)
        {
            FindPlayer();
            if (cachedPlayer == null || playerController == null)
                return;
        }

        if (!playerController.enabled)
        {
            playerInside = false;
            return;
        }

        bool isTouching = IsPlayerTouching();
        if (isTouching && !playerInside)
        {
            playerInside = true;
            ActivateCheckpoint(cachedPlayer);
        }
        else if (!isTouching)
        {
            playerInside = false;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (playerInside || (oneTimeOnly && triggeredOnce))
            return;

        FallDeath player = other.GetComponentInParent<FallDeath>();
        if (player == null)
            return;

        playerInside = true;
        ActivateCheckpoint(player);
    }

    // FixedUpdate clears playerInside only after leaving both the pad and the case.
    private void FindPlayer()
    {
        cachedPlayer = FindFirstObjectByType<FallDeath>();
        if (cachedPlayer != null)
            playerController = cachedPlayer.GetComponent<CharacterController>();
    }

    private bool IsPlayerTouching()
    {
        Bounds playerBounds = playerController.bounds;
        float reachSqr = reach * reach;
        bool hasEnabledCollider = false;

        if (checkpointColliders != null)
        {
            foreach (Collider col in checkpointColliders)
            {
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                    continue;

                hasEnabledCollider = true;

                Vector3 onCheckpoint = SupportsClosestPoint(col)
                    ? col.ClosestPoint(playerBounds.center)
                    : col.ClosestPointOnBounds(playerBounds.center);

                Vector3 onPlayer = playerBounds.ClosestPoint(onCheckpoint);
                if ((onCheckpoint - onPlayer).sqrMagnitude <= reachSqr)
                    return true;
            }
        }

        if (hasEnabledCollider)
            return false;

        Vector3 nearestOnPlayer = playerController.ClosestPointOnBounds(transform.position);
        return (transform.position - nearestOnPlayer).sqrMagnitude <= fallbackRadius * fallbackRadius;
    }

    private static bool SupportsClosestPoint(Collider col)
    {
        return col is BoxCollider
            || col is SphereCollider
            || col is CapsuleCollider
            || (col is MeshCollider mesh && mesh.convex);
    }

    private void ActivateCheckpoint(FallDeath player)
    {
        bool snapToGround = spawnPoint == null;
        Transform point = spawnPoint != null ? spawnPoint : transform;
        bool checkpointUpdated = player.TrySetCheckpoint(point, snapToGround, glassDisplay);
        triggeredOnce = true;

        if (enableGlassBoxClone && glassDisplay != null)
        {
            glassDisplay.ShowClone(player.gameObject, storageCapsule, transferPipe, cloneAnimator);
        }

        if (checkpointUpdated)
        {
            if (showSavedBanner)
                CheckpointFeedbackUI.ShowMessage(savedBannerMessage);

            if (checkpointSFX != null && audioSource != null)
                audioSource.PlayOneShot(checkpointSFX, sfxVolume);
        }

        Debug.Log("PLAYER REACHED CHECKPOINT!");
    }
}
