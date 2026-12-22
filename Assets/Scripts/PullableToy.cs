using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A heavy toy Pino can grab and tow, e.g. to pull it away from what it hides.
/// Press F near it to grab it (see PlayerPickup), press F again to let go.
/// It tows like a trailer: it only follows when Pino pulls away (never gets pushed),
/// swings round slowly when Pino turns, and physics stops it at walls and furniture.
/// Either tag an object "Pullable" (it gets this script with default settings when the scene loads),
/// or add this script yourself to change its settings.
/// </summary>
public class PullableToy : MonoBehaviour
{
    public const string Tag = "Pullable";

    private static readonly List<PullableToy> toys = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void WatchScenes()
    {
        SceneManager.sceneLoaded -= MakeTaggedObjectsPullable;
        SceneManager.sceneLoaded += MakeTaggedObjectsPullable;
    }

    private static void MakeTaggedObjectsPullable(Scene scene, LoadSceneMode mode)
    {
        GameObject[] tagged;
        try
        {
            tagged = GameObject.FindGameObjectsWithTag(Tag);
        }
        catch (UnityException)
        {
            return; // The tag isn't in this project's tag list.
        }

        foreach (GameObject toy in tagged)
        {
            if (toy.scene == scene && toy.GetComponent<PullableToy>() == null)
                toy.AddComponent<PullableToy>();
        }
    }

    [Tooltip("How fast Pino walks while towing, compared to normal.")]
    [SerializeField, Range(0.1f, 1f)] private float dragSpeedMultiplier = 0.4f;
    [Tooltip("How fast the toy can turn to follow Pino, in degrees per second. Lower = swings round more slowly.")]
    [SerializeField, Min(1f)] private float turnSpeed = 45f;
    [Tooltip("Let go on its own when the toy is stuck and Pino walks this much further away. 0 = half the toy's width.")]
    [SerializeField, Min(0f)] private float releaseDistance = 0f;
    [Tooltip("Mass while towed: higher pushes cardboard boxes aside more easily.")]
    [SerializeField, Min(0.1f)] private float mass = 50f;

    [Header("Objective")]
    [Tooltip("Tick on the toy that hides the way out (the teddy bear). Pulling it far enough crosses off 'Move the teddy bear'.")]
    [SerializeField] private bool countsForObjective = false;
    [Tooltip("How far the toy must be pulled from where it started to count as moved.")]
    [SerializeField, Min(0f)] private float objectiveMoveDistance = 1f;

    [Header("Audio SFX")]
    [Tooltip("Sound played when Pino grabs the toy (optional).")]
    public AudioClip grabSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    private Collider toyCollider;
    private Collider[] toyColliders;
    private Collider[] draggerColliders;
    private Rigidbody body;
    private PlayerController dragger;
    private CharacterController draggerController;
    private float towLength;
    private float headingOffset;
    // The toy's facing around the vertical axis, steered by this script (physics never rotates it).
    private float heading;
    // Any lean the model was placed with, kept as it turns.
    private Quaternion placedTilt;
    private float airTime;
    private Vector3 startPosition;
    private bool objectiveDone;

    public bool IsGrabbed => dragger != null;
    public bool CanGrab => !IsGrabbed && isActiveAndEnabled;

    void Awake()
    {
        toyCollider = GetComponentInChildren<Collider>();
        if (toyCollider == null)
            toyCollider = AddShapeCollider();

        // A moving Rigidbody can't use concave mesh colliders.
        foreach (MeshCollider meshCollider in GetComponentsInChildren<MeshCollider>())
            meshCollider.convex = true;

        toyColliders = GetComponentsInChildren<Collider>();
        SitOnFloor();

        body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        body.mass = mass;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        // Stays on the floor; physics never rotates it, so it can't tip over.
        // (Freezing only X/Z isn't enough: Unity locks those around the shape's tilted balance axes.)
        body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
        heading = transform.eulerAngles.y;
        placedTilt = Quaternion.Inverse(Quaternion.Euler(0f, heading, 0f)) * transform.rotation;
        // Solid but immovable until Pino grabs it.
        body.isKinematic = true;
        startPosition = body.position;
    }

    void OnEnable() => toys.Add(this);

    void OnDisable()
    {
        Release();
        toys.Remove(this);
    }

    /// <summary>Returns the closest toy that can be grabbed, or null.</summary>
    public static PullableToy FindNearest(Vector3 position, float maxDistance)
    {
        PullableToy nearest = null;
        float closest = maxDistance;

        foreach (PullableToy toy in toys)
        {
            if (!toy.CanGrab || toy.toyCollider == null)
                continue;

            float distance = toy.DistanceTo(position);
            if (distance <= closest)
            {
                closest = distance;
                nearest = toy;
            }
        }

        return nearest;
    }

    /// <summary>Distance from a point to the toy's actual shape (not its bounding box, which a tilted toy makes much bigger).</summary>
    public float DistanceTo(Vector3 position)
    {
        if (toyCollider == null)
            return float.PositiveInfinity;

        return Vector3.Distance(position, toyCollider.ClosestPoint(position));
    }

    public void Grab(PlayerController player)
    {
        if (!CanGrab || player == null)
            return;

        dragger = player;
        draggerController = player.GetComponent<CharacterController>();
        airTime = 0f;

        // The tow bar: the toy keeps this distance behind Pino while pulled.
        Vector3 toPlayer = Flat(player.transform.position - body.position);
        towLength = toPlayer.magnitude;
        // Remember which side of the toy faces Pino, so it keeps that side to Pino as it turns.
        headingOffset = Mathf.DeltaAngle(Yaw(toPlayer), heading);

        // Pino's character controller and a moving Rigidbody don't mix (Pino gets shoved on top of it),
        // so they ignore each other while towing; Pino is kept at tow distance instead.
        draggerColliders = player.GetComponentsInChildren<Collider>();
        SetIgnoreDragger(true);

        body.isKinematic = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;

        player.FaceTarget = transform;
        player.HoldDistance = towLength;
        player.SpeedMultiplier = dragSpeedMultiplier;

        if (grabSFX != null)
            AudioSource.PlayClipAtPoint(grabSFX, transform.position, sfxVolume);
    }

    public void Release()
    {
        if (dragger == null)
            return;

        if (dragger.FaceTarget == transform)
        {
            dragger.FaceTarget = null;
            dragger.HoldDistance = 0f;
        }
        dragger.SpeedMultiplier = 1f;

        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }

        SetIgnoreDragger(false);
        dragger = null;
        draggerController = null;
        draggerColliders = null;
    }

    private void SetIgnoreDragger(bool ignore)
    {
        if (draggerColliders == null || toyColliders == null)
            return;

        foreach (Collider playerCollider in draggerColliders)
        {
            foreach (Collider toyPart in toyColliders)
            {
                if (playerCollider != null && toyPart != null)
                    Physics.IgnoreCollision(playerCollider, toyPart, ignore);
            }
        }
    }

    void Update()
    {
        if (dragger == null)
            return;

        // The win/lose menus switch Pino's controls off: drop the toy then.
        if (!dragger.isActiveAndEnabled)
        {
            Release();
            return;
        }

        // Jumping or falling off something lets go.
        airTime = draggerController != null && !draggerController.isGrounded ? airTime + Time.deltaTime : 0f;
        if (airTime > 0.2f)
            Release();
    }

    void FixedUpdate()
    {
        if (dragger == null)
            return;

        Vector3 toPlayer = Flat(dragger.transform.position - body.position);
        float distance = toPlayer.magnitude;

        // Stuck on something while Pino kept walking.
        if (distance > towLength + ReleaseDistance())
        {
            Release();
            return;
        }

        // Pull only: when Pino walks back toward the toy, it stays put instead of being pushed.
        Vector3 velocity = Vector3.zero;
        if (distance > towLength)
            velocity = toPlayer / distance * ((distance - towLength) / Time.fixedDeltaTime);
        body.linearVelocity = velocity;

        if (countsForObjective && !objectiveDone &&
            Flat(body.position - startPosition).sqrMagnitude >= objectiveMoveDistance * objectiveMoveDistance)
        {
            objectiveDone = true;
            ObjectiveNote.Complete(ObjectiveStep.MoveTeddyBear);
        }

        // Swing round toward Pino at a limited turn speed, like a trailer behind a truck.
        if (distance > 0.0001f)
        {
            float turn = Mathf.DeltaAngle(heading, Yaw(toPlayer) + headingOffset);
            float maxTurn = turnSpeed * Time.fixedDeltaTime;
            heading += Mathf.Clamp(turn, -maxTurn, maxTurn);
            body.rotation = Quaternion.Euler(0f, heading, 0f) * placedTilt;
        }
    }

    private float ReleaseDistance()
    {
        if (releaseDistance > 0f)
            return releaseDistance;

        Vector3 size = toyCollider.bounds.size;
        return Mathf.Max(size.x, size.z) * 0.5f;
    }

    private static Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }

    private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

    // Imported models come without colliders. Use one that hugs the model's shape
    // (convex, so the Rigidbody can move it); fall back to a box if the mesh isn't readable.
    private Collider AddShapeCollider()
    {
        Collider first = null;
        foreach (MeshFilter meshFilter in GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter.sharedMesh == null || !meshFilter.sharedMesh.isReadable)
                continue;

            MeshCollider meshCollider = meshFilter.gameObject.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = meshFilter.sharedMesh;
            meshCollider.convex = true;
            if (first == null)
                first = meshCollider;
        }

        return first != null ? first : AddFittedBox();
    }

    private BoxCollider AddFittedBox()
    {
        BoxCollider box = gameObject.AddComponent<BoxCollider>();
        bool hasBounds = false;
        Bounds local = new Bounds();

        foreach (MeshFilter meshFilter in GetComponentsInChildren<MeshFilter>())
        {
            if (meshFilter.sharedMesh == null)
                continue;

            Bounds meshBounds = meshFilter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = meshBounds.center + Vector3.Scale(meshBounds.extents, new Vector3(
                    (i & 1) == 0 ? -1f : 1f,
                    (i & 2) == 0 ? -1f : 1f,
                    (i & 4) == 0 ? -1f : 1f));
                Vector3 point = transform.InverseTransformPoint(meshFilter.transform.TransformPoint(corner));

                if (!hasBounds)
                {
                    local = new Bounds(point, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    local.Encapsulate(point);
                }
            }
        }

        if (hasBounds)
        {
            box.center = local.center;
            box.size = local.size;
        }

        return box;
    }

    // The model sinks a little into the floor: raise it to rest on top, so physics doesn't
    // shove it sideways out of the floor when it's grabbed.
    private void SitOnFloor()
    {
        if (toyCollider == null)
            return;

        Bounds bounds = toyCollider.bounds;
        float floorY = float.NegativeInfinity;

        foreach (RaycastHit hit in Physics.RaycastAll(bounds.center, Vector3.down, bounds.extents.y * 1.5f,
                     Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.transform.IsChildOf(transform))
                floorY = Mathf.Max(floorY, hit.point.y);
        }

        float sunk = floorY - bounds.min.y;
        // Only small corrections: a hit high up is something else, not the floor.
        if (sunk > 0f && sunk < bounds.size.y * 0.25f)
            transform.position += Vector3.up * (sunk + bounds.size.y * 0.005f);
    }
}
