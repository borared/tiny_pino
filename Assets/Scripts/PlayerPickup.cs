using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

public class PlayerPickup : MonoBehaviour
{
    //rope interact
    [SerializeField] private float ropeGrabDistance = 3f;
    private PlayerController ropePlayer;

    //box pick up
    private Rigidbody box;
    // How far the box found by FindNearestBox is from Pino.
    private float boxDistance;
    public Transform holdPoint;
    public TMP_Text prompt;
    public float pickupDistance = 3f;
    [SerializeField, Min(0f)] private float carryDistance = 1.5f;
    public float followStrength = 28f;
    public float maxCarrySpeed = 65f;

    private RigidbodyConstraints originalConstraints;
    private Quaternion heldFaceToBoxRotation;
    private readonly List<(Collider boxCollider, Collider playerCollider)> ignoredCarryCollisions = new();
    private readonly List<Collider> modifiedCarryColliders = new();
    private int carriedBoxId;
    private bool holdingBox;
    public bool IsHoldingBox => holdingBox;
    public Rigidbody HeldBox => holdingBox ? box : null;

    //box outline
    private InteractionOutline currentOutline;

    //fan
    [SerializeField] private FanSwitch fanSwitch;
    [SerializeField] private float switchDistance = 12f;

    //vent screws
    [Tooltip("How close Pino must be to a vent screw to start unscrewing it with the screwdriver, " +
             "measured from the edge of Pino's body so it works at any scale. " +
             "6 reaches the top screws from on top of a cardboard box.")]
    [SerializeField, Min(0f)] private float screwReach = 6f;
    [Tooltip("How far from the screw Pino can end up (falling off the box, getting pushed) before the minigame stops. " +
             "Keep it bigger than Screw Reach.")]
    [SerializeField, Min(0f)] private float screwCancelReach = 9f;
    private CharacterController pinoBody;

    //picture to look at
    [Tooltip("How close Pino must be to an InspectablePicture (like the hint photo on the bed) to look at it with F, " +
             "measured from the edge of Pino's body.")]
    [SerializeField, Min(0f)] private float inspectReach = 4f;
    private float lastStandingTime = float.NegativeInfinity;
    // Set while the unscrew minigame is open, so a click still held when it closes doesn't throw the screwdriver.
    private bool blockThrowUntilRelease;
    private bool HoldingScrewdriver => holdingBox && box != null && box.TryGetComponent(out Screwdriver _);

    //pullable toy
    private PullableToy draggedToy;
    public bool IsDraggingToy => draggedToy != null && draggedToy.IsGrabbed;

    [Header("Audio SFX")]
    [Tooltip("Sound played when picking up a box.")]
    public AudioClip pickupBoxSFX;
    [Tooltip("Sound played when dropping a box (optional).")]
    public AudioClip dropBoxSFX;
    [Tooltip("Sound played when a dropped ball touches the ground (optional).")]
    public AudioClip ballDropSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;
    private AudioSource audioSource;

    [Header("Throw item")]
    [SerializeField] private TrajectoryPreview trajectory;
    [Tooltip("The Main Camera. Leave empty to use Camera.main.")]
    [SerializeField] private Transform aimCamera;
    [SerializeField] private float minThrowSpeed = 4f;
    [SerializeField] private float maxThrowSpeed = 12f;
    [Tooltip("Tilts the throw above where the camera looks, so it makes an arc.")]
    [SerializeField] private float throwUpAngle = 15f;
    [SerializeField] private float maxThrowAngle = 50f;
    [SerializeField] private float minThrowAngle = -10f;
    [Tooltip("Seconds of holding to reach full power.")]
    [SerializeField] private float chargeTime = 1f;
    public AudioClip throwSFX;
    public bool IsAimingThrow => chargingThrow;
    private bool chargingThrow;
    private float throwCharge;

    void Start()
    {
        ropePlayer = GetComponent<PlayerController>();
        pinoBody = GetComponent<CharacterController>();
        if (prompt != null)
            prompt.gameObject.SetActive(false);

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 2D crisp sound effect
        
        if (aimCamera == null && Camera.main != null)
            aimCamera = Camera.main.transform;
    }

    void Update()
    {
        if (Time.timeScale == 0f)
            return;

        // The unscrew pop-up takes over the mouse and keyboard; the carried screwdriver keeps following (FixedUpdate).
        if (ScrewMinigame.IsOpen || InspectablePicture.IsOpen)
        {
            SetOutline(null);
            if (prompt != null)
                prompt.gameObject.SetActive(false);
            blockThrowUntilRelease = true;
            return;
        }

        // While dragging a toy, F only lets go of it.
        if (IsDraggingToy)
        {
            SetOutline(null);
            if (prompt != null)
            {
                prompt.gameObject.SetActive(true);
                prompt.text = "Walk to drag, press F to let go";
            }

            Keyboard dragKeyboard = Keyboard.current;
            if (dragKeyboard != null && dragKeyboard.fKey.wasPressedThisFrame)
                draggedToy.Release();
            return;
        }

        if (TryHandleRope())
            return;
        bool nearSwitch = !holdingBox && fanSwitch != null &&
            fanSwitch.IsInRange(transform.position, switchDistance);

        PullableToy nearToy = !holdingBox && !nearSwitch
            ? PullableToy.FindNearest(transform.position, pickupDistance)
            : null;

        if (!holdingBox)
            FindNearestBox();

        // A toy and an item both in reach: use whichever is closer.
        if (nearToy != null && !holdingBox && box != null)
        {
            if (boxDistance < nearToy.DistanceTo(transform.position))
                nearToy = null;
            else
                box = null;
        }

        VentScrew nearScrew = VentScrew.FindNearest(ClosestPointOnPino, screwReach);
        // Pino has to be standing on something (the floor, a box), not jumping up to the screw.
        // A short grace time covers isGrounded flickering for a frame while standing still.
        if (pinoBody == null || pinoBody.isGrounded)
            lastStandingTime = Time.time;
        bool standing = Time.time - lastStandingTime <= 0.15f;
        bool canUnscrew = nearScrew != null && HoldingScrewdriver && standing;

        // F looks at a nearby picture when F isn't busy: not while carrying something or at the switch,
        // and only if it's closer than any toy or item in reach.
        InspectablePicture nearPicture = !canUnscrew && !holdingBox && !nearSwitch
            ? InspectablePicture.FindNearest(ClosestPointOnPino, inspectReach)
            : null;
        if (nearPicture != null && (nearToy != null || box != null))
        {
            float pictureDistance = nearPicture.DistanceTo(ClosestPointOnPino(nearPicture.transform.position));
            float otherDistance = nearToy != null ? nearToy.DistanceTo(transform.position) : boxDistance;
            if (pictureDistance < otherDistance)
            {
                nearToy = null;
                box = null;
            }
            else
                nearPicture = null;
        }

        bool nearBox = box != null;
        // Near a screw with nothing else to do here: tell the player what they need.
        bool needScrewdriver = nearScrew != null && !holdingBox && !nearSwitch && nearToy == null && !nearBox;
        InteractionOutline nextOutline = null;

        if (canUnscrew)
            nextOutline = nearScrew.GetComponent<InteractionOutline>();
        else if (nearSwitch)
            nextOutline = fanSwitch.GetComponent<InteractionOutline>();
        else if (nearToy != null)
            nextOutline = nearToy.GetComponent<InteractionOutline>();
        else if (!holdingBox && nearBox)
            nextOutline = box.GetComponent<InteractionOutline>();
        else if (nearPicture != null)
            nextOutline = nearPicture.GetComponent<InteractionOutline>();

        SetOutline(nextOutline);

        if (prompt != null)
        {
            bool otherPrompt = holdingBox || nearSwitch || nearToy != null || nearBox || needScrewdriver;
            prompt.gameObject.SetActive(otherPrompt || nearPicture != null);

            if (canUnscrew)
                prompt.text = "Press E to unscrew, F to drop";
            else if (needScrewdriver)
                prompt.text = "You need a screwdriver to unscrew this";
            else if (holdingBox)
                prompt.text = "Press F to drop, hold Click or G to throw";
            else if (nearSwitch)
                prompt.text = fanSwitch.IsOn
                    ? "Press F to turn off switch"
                    : "Press F to turn on switch";
            else if (nearToy != null)
                prompt.text = "Press F to grab";
            else if (nearBox)
                prompt.text = "Press F to pick up";
            else if (nearPicture != null)
                prompt.text = "Press F to look at the picture";
        }

        if (nearPicture != null && !chargingThrow && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
        {
            SetOutline(null);
            if (prompt != null)
                prompt.gameObject.SetActive(false);
            nearPicture.Open();
            return;
        }

        if (canUnscrew && !chargingThrow && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            SetOutline(null);
            if (prompt != null)
                prompt.gameObject.SetActive(false);
            // First-person close-up: the minigame takes the camera and the screwdriver until it ends.
            // The game keeps running, so it stops if Pino falls or gets pushed out of range.
            float cancelReach = Mathf.Max(screwCancelReach, screwReach);
            VentScrew target = nearScrew;
            ScrewMinigame.Open(target, box, gameObject,
                () => target.DistanceTo(ClosestPointOnPino(target.transform.position)) <= cancelReach);
            return;
        }

        if (holdingBox)
        {
            HandleThrowInput();
            if (!holdingBox) // the box was just thrown
                return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.fKey.wasPressedThisFrame)
            return;

        if (holdingBox)
            DropBox();
        else if (nearSwitch)
            fanSwitch.Toggle();
        else if (nearToy != null)
        {
            draggedToy = nearToy;
            nearToy.Grab(ropePlayer);
        }
        else if (nearBox)
            PickUpBox();
    }

    void FixedUpdate()
    {
        // The unscrew minigame holds the screwdriver in the screw itself until it ends.
        if (!holdingBox || ScrewMinigame.IsOpen)
            return;

        if (box == null)
        {
            DropBox();
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(DirectionToPlayer(), Vector3.up)
                                    * heldFaceToBoxRotation;
        box.MoveRotation(targetRotation);

        // Use the new rotation when the collider is offset from the box's pivot.
        Vector3 rotatedCenterOfMass = box.position + targetRotation * box.centerOfMass;
        Vector3 localHoldPosition = transform.InverseTransformPoint(holdPoint.position);
        localHoldPosition.z = carryDistance;
        Vector3 difference = transform.TransformPoint(localHoldPosition) - rotatedCenterOfMass;

        // Keep the correction within the distance to the hold point in one physics step.
        float correctionRate = Mathf.Min(followStrength, 1f / Time.fixedDeltaTime);
        Vector3 desiredVelocity = difference * correctionRate;

        box.linearVelocity = Vector3.ClampMagnitude(
            desiredVelocity,
            maxCarrySpeed
        );
    }

    void PickUpBox()
    {
        holdingBox = true;
        if (box.TryGetComponent(out Screwdriver _))
            ObjectiveNote.Complete(ObjectiveStep.FindScrewdriver);
        SetOutline(null);
        originalConstraints = box.constraints;

        // Imported boxes can use a different local axis for their top face.
        Quaternion worldToBox = Quaternion.Inverse(box.rotation);
        Vector3 localFace, localUp;
        if (box.TryGetComponent(out CarryUpright upright))
        {
            // Stood up on its chosen axis, still turned the way it was lying.
            localUp = upright.LocalUp;
            localFace = Vector3.ProjectOnPlane(worldToBox * DirectionToPlayer(), localUp);
            if (localFace.sqrMagnitude < 0.0001f)
                localFace = Vector3.ProjectOnPlane(Mathf.Abs(localUp.z) < 0.9f ? Vector3.forward : Vector3.right, localUp);
        }
        else
        {
            localUp = ClosestBoxAxis(worldToBox * Vector3.up);
            Vector3 localSide = Vector3.ProjectOnPlane(worldToBox * DirectionToPlayer(), localUp);
            localFace = ClosestBoxAxis(localSide);
        }
        heldFaceToBoxRotation = Quaternion.Inverse(Quaternion.LookRotation(localFace, localUp));

        box.isKinematic = false;
        box.detectCollisions = true;
        box.useGravity = false;

        box.linearVelocity = Vector3.zero;
        box.angularVelocity = Vector3.zero;
        box.constraints = RigidbodyConstraints.FreezeRotation;

        carriedBoxId = box.GetInstanceID();
        BoxImpactPhysics.RegisterCarriedBox(box);

        if (pickupBoxSFX != null && audioSource != null)
        {
            audioSource.PlayOneShot(pickupBoxSFX, sfxVolume);
        }

        Collider[] playerColliders = GetComponentsInChildren<Collider>();
        foreach (Collider boxCollider in box.GetComponentsInChildren<Collider>())
        {
            if (boxCollider.attachedRigidbody != box || !boxCollider.enabled || boxCollider.isTrigger)
                continue;

            if (!boxCollider.hasModifiableContacts)
            {
                boxCollider.hasModifiableContacts = true;
                modifiedCarryColliders.Add(boxCollider);
            }

            foreach (Collider playerCollider in playerColliders)
            {
                if (!playerCollider.enabled || playerCollider.isTrigger ||
                    Physics.GetIgnoreCollision(boxCollider, playerCollider))
                    continue;

                Physics.IgnoreCollision(boxCollider, playerCollider, true);
                ignoredCarryCollisions.Add((boxCollider, playerCollider));
            }
        }
    }

    private Vector3 DirectionToPlayer()
    {
        Vector3 direction = transform.position - box.worldCenterOfMass;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            direction = Vector3.ProjectOnPlane(-transform.forward, Vector3.up);

        return direction;
    }

    private static Vector3 ClosestBoxAxis(Vector3 direction)
    {
        Vector3 absolute = new Vector3(Mathf.Abs(direction.x), Mathf.Abs(direction.y), Mathf.Abs(direction.z));
        if (absolute.x >= absolute.y && absolute.x >= absolute.z)
            return Vector3.right * Mathf.Sign(direction.x);
        if (absolute.y >= absolute.z)
            return Vector3.up * Mathf.Sign(direction.y);

        return Vector3.forward * Mathf.Sign(direction.z);
    }

    void DropBox(bool playSound = true)
    {
        chargingThrow = false;
        throwCharge = 0f;
        if (trajectory != null)
            trajectory.Hide();

        if (playSound && holdingBox && dropBoxSFX != null && audioSource != null)
        {
            audioSource.PlayOneShot(dropBoxSFX, sfxVolume);
        }

        holdingBox = false;
        BoxImpactPhysics.UnregisterCarriedBox(carriedBoxId);
        foreach (Collider collider in modifiedCarryColliders)
        {
            if (collider != null)
                collider.hasModifiableContacts = false;
        }
        modifiedCarryColliders.Clear();

        if (box != null)
        {
            box.useGravity = true;
            box.constraints = originalConstraints;
            box.linearVelocity = Vector3.zero;
            box.angularVelocity = Vector3.zero;

            if (box.TryGetComponent(out BallDropSFX ballDrop))
            {
                ballDrop.Arm(ballDropSFX, sfxVolume);
            }
            else if (ballDropSFX != null && box.gameObject.name.IndexOf("ball", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                box.gameObject.AddComponent<BallDropSFX>().Arm(ballDropSFX, sfxVolume);
            }
        }

        foreach (var (boxCollider, playerCollider) in ignoredCarryCollisions)
        {
            if (boxCollider != null && playerCollider != null)
                Physics.IgnoreCollision(boxCollider, playerCollider, false);
        }
        ignoredCarryCollisions.Clear();
    }

    /// <summary>The point on Pino's capsule nearest to a world point (Pino's position if there's no CharacterController).</summary>
    private Vector3 ClosestPointOnPino(Vector3 point)
    {
        if (pinoBody == null)
            return transform.position;

        Vector3 scale = transform.lossyScale;
        float radius = pinoBody.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfLine = Mathf.Max(0f, pinoBody.height * Mathf.Abs(scale.y) * 0.5f - radius);
        Vector3 center = transform.TransformPoint(pinoBody.center);
        Vector3 up = transform.up;

        // Nearest point on the capsule's middle line, then out to its surface.
        Vector3 onLine = center + up * Mathf.Clamp(Vector3.Dot(point - center, up), -halfLine, halfLine);
        Vector3 toPoint = point - onLine;
        return toPoint.magnitude <= radius ? point : onLine + toPoint.normalized * radius;
    }

    void FindNearestBox()
    {
        box = null;

        float closestDistance = pickupDistance;

        Collider[] nearbyColliders = Physics.OverlapSphere(
            transform.position,
            pickupDistance,
            Physics.AllLayers,
            QueryTriggerInteraction.Ignore
        );

        foreach (Collider candidate in nearbyColliders)
        {
            Rigidbody body = candidate.attachedRigidbody;

            if (body == null || !body.CompareTag("Pickupable"))
                continue;

            Vector3 nearestPoint =
                candidate.ClosestPoint(transform.position);

            float distance =
                Vector3.Distance(transform.position, nearestPoint);

            if (distance <= closestDistance)
            {
                closestDistance = distance;
                box = body;
            }
        }

        boxDistance = closestDistance;
    }

    private void SetOutline(InteractionOutline next)
    {
        if (currentOutline == next)
            return;

        if (currentOutline != null)
            currentOutline.SetVisible(false);

        currentOutline = next;

        if (currentOutline != null)
            currentOutline.SetVisible(true);
    }

    private void OnDisable()
    {
        if (IsDraggingToy)
        {
            draggedToy.Release();
            draggedToy = null;
        }

        if (holdingBox)
            DropBox(false);

        chargingThrow = false;
        throwCharge = 0f;
        if (trajectory != null)
            trajectory.Hide();
        if (prompt != null)
            prompt.gameObject.SetActive(false);

        SetOutline(null);
    }

    private bool TryHandleRope()
    {
        bool holdingRope = ropePlayer.IsHoldingRope;
        Collider handle = !holdingBox && ropePlayer.CanGrabRope
            ? FindNearestRopeHandle()
            : null;

        if (!holdingRope && handle == null)
            return false;

        SetOutline(null);
        prompt.gameObject.SetActive(true);
        prompt.text = holdingRope ? "E to climb up, Q to climb down, F to release" : "Press F to grab rope";

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.fKey.wasPressedThisFrame)
            ropePlayer.InteractWithRope(handle);

        return true;
    }

    private Collider FindNearestRopeHandle()
    {
        Collider nearest = null;
        float bestDistance = float.PositiveInfinity;

        foreach (Collider candidate in Physics.OverlapSphere(
            transform.position, ropeGrabDistance, Physics.AllLayers,
            QueryTriggerInteraction.Collide))
        {
            if (!candidate.TryGetComponent(out RopeSwingEnd rope) || !rope.isActiveAndEnabled || rope.RopePath == null || !rope.RopePath.IsEndpointsValid)
                continue;

            float distance = (candidate.ClosestPoint(transform.position)
                              - transform.position).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = candidate;
            }
        }

        return nearest;
    }

        private void HandleThrowInput()
    {
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;

        // Only while the cursor is locked, so the click that locks it doesn't start a throw
        bool throwHeld = Cursor.lockState == CursorLockMode.Locked &&
            ((mouse != null && mouse.leftButton.isPressed) ||
             (keyboard != null && keyboard.gKey.isPressed));

        // Ignore a click still held from the unscrew pop-up until it is let go.
        if (blockThrowUntilRelease)
        {
            if (throwHeld)
                return;
            blockThrowUntilRelease = false;
        }

        if (throwHeld)
        {
            chargingThrow = true;
            throwCharge = Mathf.Min(1f, throwCharge + Time.deltaTime / chargeTime);

            if (trajectory != null)
                trajectory.Show(box, ThrowVelocity());
        }
        else if (chargingThrow)
        {
            ThrowBox(); // button released
        }
    }

    private void ThrowBox()
    {
        Rigidbody thrown = box;
        Vector3 velocity = ThrowVelocity(); // read before DropBox resets the charge

        DropBox(false); // gives back gravity, rotation and collisions

        if (thrown == null)
            return;

        thrown.linearVelocity = velocity;

        if (throwSFX != null && audioSource != null)
            audioSource.PlayOneShot(throwSFX, sfxVolume);
    }

    private Vector3 ThrowVelocity()
    {
        Transform aim = aimCamera != null ? aimCamera : transform;

        // Split the camera direction into "which way" (flat) and "how high" (pitch)
        Vector3 flat = Vector3.ProjectOnPlane(aim.forward, Vector3.up).normalized;
        Vector3 flatRight = Vector3.Cross(Vector3.up, flat);
        float cameraPitch = Mathf.Asin(Mathf.Clamp(aim.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        // Add the upward tilt, then keep it within the allowed range
        float angle = Mathf.Clamp(cameraPitch + throwUpAngle, minThrowAngle, maxThrowAngle);

        Vector3 direction = Quaternion.AngleAxis(-angle, flatRight) * flat;
        return direction * Mathf.Lerp(minThrowSpeed, maxThrowSpeed, throwCharge);
    }


}
