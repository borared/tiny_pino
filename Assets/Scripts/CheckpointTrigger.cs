using UnityEngine;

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
    [SerializeField] private bool matchCheckpointShape = true;
    [SerializeField] private float glassBoxScaleMultiplier = 1.15f;
    [SerializeField] private float glassBoxHeightRatio = 1.40f;
    [SerializeField] private Transform glassBoxPoint;
    [SerializeField] private Vector3 glassBoxSize = new Vector3(9.2f, 12.88f, 9.2f);
    [SerializeField] private Vector3 glassBoxPositionOffset = Vector3.zero;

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
        checkpointColliders = GetComponentsInChildren<Collider>();
        if (enableGlassBoxClone)
            glassDisplay = GetComponent<CheckpointGlassDisplay>() ?? gameObject.AddComponent<CheckpointGlassDisplay>();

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
        if (enableGlassBoxClone && glassDisplay != null)
        {
            glassDisplay.Configure(
                glassBoxPoint,
                matchCheckpointShape,
                glassBoxScaleMultiplier,
                glassBoxHeightRatio,
                glassBoxSize,
                glassBoxPositionOffset,
                showEmptyGlassBox
            );
            glassDisplay.InitializeIfNeeded(spawnPoint);
        }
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
        if (oneTimeOnly && triggeredOnce)
            return;

        FallDeath player = other.GetComponentInParent<FallDeath>();
        if (player == null)
            return;

        playerInside = true;
        ActivateCheckpoint(player);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<FallDeath>() != null)
            playerInside = false;
    }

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
                if (col == null || !col.enabled)
                    continue;

                hasEnabledCollider = true;

                Vector3 onCheckpoint = SupportsClosestPoint(col)
                    ? col.ClosestPoint(playerBounds.center)
                    : col.ClosestPointOnBounds(playerBounds.center);

                Vector3 onPlayer = playerController.ClosestPointOnBounds(onCheckpoint);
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
        bool checkpointUpdated = player.TrySetCheckpoint(point, snapToGround);
        triggeredOnce = true;

        if (enableGlassBoxClone && glassDisplay != null)
        {
            glassDisplay.Configure(
                glassBoxPoint,
                matchCheckpointShape,
                glassBoxScaleMultiplier,
                glassBoxHeightRatio,
                glassBoxSize,
                glassBoxPositionOffset,
                showEmptyGlassBox
            );
            glassDisplay.ShowClone(player.gameObject, spawnPoint);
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

    private void OnDrawGizmos()
    {
        Color fillColor = new Color(0.1f, 0.75f, 1f, 0.25f);
        Color wireColor = new Color(0.1f, 0.75f, 1f, 0.9f);

        BoxCollider box = GetComponent<BoxCollider>();
        SphereCollider sphere = GetComponent<SphereCollider>();

        if (box != null)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = fillColor;
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = wireColor;
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = Matrix4x4.identity;
        }
        else if (sphere != null)
        {
            Vector3 worldCenter = transform.TransformPoint(sphere.center);
            Vector3 scale = transform.lossyScale;
            float worldRadius = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            Gizmos.color = fillColor;
            Gizmos.DrawSphere(worldCenter, worldRadius);
            Gizmos.color = wireColor;
            Gizmos.DrawWireSphere(worldCenter, worldRadius);
        }
        else if (GetComponentInChildren<Collider>() == null)
        {
            Gizmos.color = fillColor;
            Gizmos.DrawSphere(transform.position, fallbackRadius);
            Gizmos.color = wireColor;
            Gizmos.DrawWireSphere(transform.position, fallbackRadius);
        }

        if (spawnPoint != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(spawnPoint.position, 0.4f);
            Gizmos.DrawLine(spawnPoint.position, spawnPoint.position + spawnPoint.forward * 1.2f);
        }

#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position, "Checkpoint");
#endif
    }
}
