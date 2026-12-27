using UnityEngine;

/// <summary>
/// Makes Pino soft and springy: squash and stretch, a bob and waddle while walking, leaning into
/// movement, a wobbly head and tie, and breathing while standing still.
///
/// It only changes how Pino looks. The pose is put on after everything else has moved (LateUpdate)
/// and taken off again before the next physics step or Update, so collisions, the camera, held boxes,
/// checkpoint copies and the death flop all keep using Pino's normal pose.
///
/// PlayerController adds this by itself. Add it to PlayerPino by hand to change the numbers.
/// </summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public class PinoBounce : MonoBehaviour
{
    [Tooltip("Overall strength. 0 turns it off, 1 is normal, 2 is very silly.")]
    [Range(0f, 2f)] public float bounciness = 1f;

    [Header("Squash & Stretch")]
    [Tooltip("Bounces per second of the body.")]
    [SerializeField, Min(0.1f)] private float bodyFrequency = 3.2f;
    [Tooltip("How fast the wobble dies out. Lower keeps jiggling longer, 1 doesn't wobble at all.")]
    [SerializeField, Range(0.05f, 1f)] private float bodyDamping = 0.28f;
    [Tooltip("How hard landing squashes Pino.")]
    [SerializeField, Min(0f)] private float landingSquash = 7f;
    [Tooltip("How hard jumping off stretches Pino.")]
    [SerializeField, Min(0f)] private float jumpStretch = 3f;
    [Tooltip("How much taller Pino gets while moving fast through the air.")]
    [SerializeField, Range(0f, 0.4f)] private float airStretch = 0.12f;

    [Header("Walking")]
    [Tooltip("Height of the little hop in each step.")]
    [SerializeField, Min(0f)] private float stepHop = 0.09f;
    [SerializeField, Range(0f, 0.2f)] private float stepSquash = 0.05f;
    [Tooltip("Side to side tilt with each step, in degrees.")]
    [SerializeField] private float waddleAngle = 5f;
    [Tooltip("Hip twist with each step, in degrees.")]
    [SerializeField] private float stepTwist = 8f;
    [Tooltip("Lean into the walking direction, in degrees.")]
    [SerializeField] private float leanAngle = 9f;
    [Tooltip("How far the body turns toward a sideways walk, in degrees.")]
    [SerializeField] private float strafeTurn = 22f;

    [Header("Falling")]
    [Tooltip("How much each wing flap of the arms lifts the body.")]
    [SerializeField, Min(0f)] private float flapLift = 0.12f;

    [Header("Idle")]
    [SerializeField, Range(0f, 0.1f)] private float breathing = 0.018f;
    [Tooltip("How far Pino looks to the side when left standing, in degrees.")]
    [SerializeField] private float lookAroundAngle = 28f;

    private const float NeckHeight = 1f;
    private const float MinAirTime = 0.07f; // isGrounded can flicker off for a frame on flat ground

    private PlayerController player;
    private CharacterController capsule;

    // Extra pivots between Pino and his body parts. They have no offset of their own when the pose is off.
    private Transform hips;
    private Transform neck;
    private Transform tie;
    private Vector3 hipsRest;
    private Vector3 neckRest;
    private Transform[] legs;
    private Vector3[] legRestPositions;
    private Vector3[] legRestScales;
    private Quaternion[] legRestRotations;

    private bool posed;
    private Quaternion leftHandBefore;
    private Quaternion rightHandBefore;

    private Spring stretch;
    private Spring headStretch;
    private Spring leanForward;
    private Spring leanSide;
    private Spring bodyTurn;
    private Spring headPitch;
    private Spring headRoll;
    private Spring armFlare;
    private Spring tieSwing;

    private float airTime;
    private float airSpeed;
    private float walkWeight;
    private float handsBusy;
    private float flap;
    private float stridePhase;
    private float idleTime;
    private float headLook;
    private float previousHeading;
    private bool wasCarrying;
    private bool alive = true;

    /// <summary>A value that overshoots its target and settles, like a mass on a spring.</summary>
    private struct Spring
    {
        public float Value;
        public float Velocity;

        public void Step(float target, float frequency, float damping, float deltaTime)
        {
            float omega = 2f * Mathf.PI * frequency;
            // Small steps keep a slow frame from blowing the spring up.
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime * 120f));
            float step = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                Velocity += (omega * omega * (target - Value) - 2f * damping * omega * Velocity) * step;
                Value += Velocity * step;
            }
        }
    }

    /// <summary>Builds the pivots. PlayerController calls this once it has saved the resting limb poses.</summary>
    public void Setup(PlayerController owner)
    {
        player = owner;
        capsule = GetComponent<CharacterController>();
        previousHeading = transform.eulerAngles.y;

        hipsRest = new Vector3(0f, -0.9f, 0f);
        if (player.leftLeg != null && player.rightLeg != null)
            hipsRest.y = (player.leftLeg.localPosition.y + player.rightLeg.localPosition.y) * 0.5f;
        neckRest = new Vector3(0f, NeckHeight, 0f) - hipsRest;

        // Everything that isn't a leg or part of the camera/hold setup moves with the hips.
        Transform head = null;
        Transform necktie = null;
        var upperBody = new System.Collections.Generic.List<Transform>();
        foreach (Transform child in transform)
        {
            if (child == player.leftLeg || child == player.rightLeg)
                continue;

            if (child.name == "head")
                head = child;
            else if (child.name.StartsWith("Necktie"))
                necktie = child;
            else if (child == player.leftHand || child == player.rightHand)
                upperBody.Add(child);
        }

        hips = NewPivot("Hips", transform, hipsRest);
        neck = NewPivot("Neck", hips, neckRest);
        foreach (Transform part in upperBody)
            Adopt(part, hips, hipsRest);
        if (head != null)
            Adopt(head, neck, hipsRest + neckRest);
        if (necktie != null)
        {
            Vector3 knot = TieKnot(necktie);
            tie = NewPivot("Tie Knot", hips, knot - hipsRest);
            Adopt(necktie, tie, knot);
        }
        MoveBodyMeshTo(hips);

        legs = new[] { player.leftLeg, player.rightLeg };
        legRestPositions = new Vector3[legs.Length];
        legRestScales = new Vector3[legs.Length];
        legRestRotations = new Quaternion[legs.Length];
        for (int i = 0; i < legs.Length; i++)
        {
            if (legs[i] == null)
                continue;
            legRestPositions[i] = legs[i].localPosition;
            legRestScales[i] = legs[i].localScale;
            legRestRotations[i] = legs[i].localRotation;
        }

        gameObject.AddComponent<PinoBounceReset>().bounce = this;
    }

    private static Transform NewPivot(string pivotName, Transform parent, Vector3 localPosition)
    {
        Transform pivot = new GameObject(pivotName).transform;
        pivot.SetParent(parent, false);
        pivot.localPosition = localPosition;
        return pivot;
    }

    // Moves a child of Pino under a pivot without moving it on screen. SetParent can't do this by itself:
    // Pino's scale is uneven, so it would slightly change the rotations PlayerController has saved.
    private static void Adopt(Transform part, Transform pivot, Vector3 pivotPosition)
    {
        Vector3 position = part.localPosition;
        part.SetParent(pivot, false);
        part.localPosition = position - pivotPosition;
    }

    // The body capsule is drawn by Pino's root object, which also holds the camera and the collider.
    // Draw it from the hips instead, so it can squash without them.
    private void MoveBodyMeshTo(Transform parent)
    {
        if (!TryGetComponent(out MeshFilter rootFilter) || !TryGetComponent(out MeshRenderer rootRenderer) || !rootRenderer.enabled)
            return;

        GameObject body = new GameObject("Body") { layer = gameObject.layer };
        body.transform.SetParent(parent, false);
        body.transform.localPosition = -hipsRest;
        body.AddComponent<MeshFilter>().sharedMesh = rootFilter.sharedMesh;
        MeshRenderer bodyRenderer = body.AddComponent<MeshRenderer>();
        bodyRenderer.sharedMaterials = rootRenderer.sharedMaterials;
        bodyRenderer.shadowCastingMode = rootRenderer.shadowCastingMode;
        bodyRenderer.receiveShadows = rootRenderer.receiveShadows;
        bodyRenderer.renderingLayerMask = rootRenderer.renderingLayerMask;
        rootRenderer.enabled = false;
    }

    // The tie model's own pivot is far from the tie, so swing it from the top of what is drawn.
    private Vector3 TieKnot(Transform necktie)
    {
        bool found = false;
        Bounds bounds = default;
        foreach (MeshFilter filter in necktie.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null)
                continue;
            Bounds mesh = filter.sharedMesh.bounds;
            Matrix4x4 toPino = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents,
                    new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
                corner = toPino.MultiplyPoint3x4(corner);
                if (found)
                    bounds.Encapsulate(corner);
                else
                    bounds = new Bounds(corner, Vector3.zero);
                found = true;
            }
        }
        return found
            ? new Vector3(bounds.center.x, bounds.max.y, bounds.min.z)
            : transform.InverseTransformPoint(necktie.position);
    }

    /// <summary>Stops all wobbling at once, for a respawn.</summary>
    public void Settle()
    {
        RemovePose();
        stretch = headStretch = leanForward = leanSide = bodyTurn = default;
        headPitch = headRoll = armFlare = tieSwing = default;
        airTime = airSpeed = flap = walkWeight = handsBusy = stridePhase = idleTime = headLook = 0f;
        wasCarrying = false;
        previousHeading = transform.eulerAngles.y;
    }

    private void OnDisable()
    {
        RemovePose();
    }

    private void LateUpdate()
    {
        if (player == null || hips == null)
            return;

        RemovePose();
        if (Time.deltaTime > 0f)
            Simulate(Mathf.Min(Time.deltaTime, 0.1f));
        ApplyPose();
    }

    private void Simulate(float deltaTime)
    {
        alive = player.enabled && capsule != null && capsule.enabled;
        bool onRope = alive && player.IsHoldingRope;
        bool grounded = alive && capsule.isGrounded;
        bool carrying = alive && player.IsCarrying;
        bool walking = grounded && !onRope && player.IsWalking;

        // Jump and landing kicks, measured against a normal jump so they fit any jump height.
        float jumpSpeed = Mathf.Max(0.01f, player.JumpSpeed);
        float rise = 0f;
        if (!alive || onRope)
        {
            airTime = 0f;
        }
        else if (!grounded)
        {
            float speed = player.VerticalVelocity / jumpSpeed;
            if (airTime == 0f && speed > 0.3f)
                stretch.Velocity += jumpStretch;
            airTime += deltaTime;
            airSpeed = speed;
            if (airTime > MinAirTime)
                rise = Mathf.Clamp(speed, -1.5f, 1.5f);
        }
        else
        {
            if (airTime > MinAirTime)
            {
                float impact = Mathf.Clamp(-airSpeed, 0f, 1.5f);
                stretch.Velocity -= landingSquash * impact;
                headPitch.Velocity += 260f * impact;
                armFlare.Velocity += 420f * impact;
            }
            airTime = 0f;
        }

        // A small dip when something is picked up, and a pop when it is let go.
        if (alive && carrying != wasCarrying)
            stretch.Velocity += carrying ? -1.6f : 1.6f;
        wasCarrying = carrying;

        walkWeight = Mathf.MoveTowards(walkWeight, walking ? 1f : 0f, deltaTime * 7f);
        handsBusy = Mathf.MoveTowards(handsBusy, carrying || onRope ? 1f : 0f, deltaTime * 6f);
        flap = Mathf.Lerp(flap, alive ? player.FlapPush : 0f, 1f - Mathf.Exp(-25f * deltaTime));
        // Keep the last phase while the walk fades out: PlayerController restarts its own at 0.
        if (walking)
            stridePhase = player.StridePhase;

        // Body
        bool aiming = alive && player.playerPickup != null && player.playerPickup.IsAimingThrow;
        stretch.Step(Mathf.Abs(rise) * airStretch - (aiming ? 0.07f : 0f), bodyFrequency, bodyDamping, deltaTime);
        headStretch.Step(stretch.Value * 0.7f, bodyFrequency * 1.3f, 0.3f, deltaTime);

        Vector3 walk = walking || (alive && !grounded && !onRope) ? player.LocalWalk : Vector3.zero;
        // Hands stay on the box or rope, so the body leans less while they're busy.
        float loose = Mathf.Lerp(1f, 0.35f, handsBusy);
        float forwardTarget = walk.z * leanAngle * loose - rise * 5f * loose - (aiming ? 7f : 0f);
        leanForward.Step(forwardTarget, 2.4f, 0.38f, deltaTime);
        leanSide.Step(-walk.x * leanAngle * loose, 2.4f, 0.38f, deltaTime);

        // Turning drags the body a little behind the camera.
        float heading = transform.eulerAngles.y;
        float turned = Mathf.DeltaAngle(previousHeading, heading);
        previousHeading = heading;
        if (alive)
            bodyTurn.Value = Mathf.Clamp(bodyTurn.Value - turned * 0.35f * loose, -45f, 45f);
        // Walking backwards turns the hips the other way, like stepping back diagonally.
        float turnTarget = walk.x * strafeTurn * (walk.z < -0.01f ? -1f : 1f) * loose;
        bodyTurn.Step(turnTarget, 2.6f, 0.5f, deltaTime);

        // Head: tries to stay level, but late and with some overshoot.
        headPitch.Step(-leanForward.Value * 0.6f, 2.8f, 0.25f, deltaTime);
        headRoll.Step(-leanSide.Value * 0.6f, 2.5f, 0.25f, deltaTime);

        // Arms fly out when the body squashes; the tie floats up on the way down.
        armFlare.Step(-stretch.Value * 90f + walkWeight * 5f, 2.8f, 0.25f, deltaTime);
        tieSwing.Step(Mathf.Min(0f, rise) * 45f - walkWeight * 6f, 2.4f, 0.2f, deltaTime);
        if (tieSwing.Value > 0f) // the chest is in the way
        {
            tieSwing.Value = 0f;
            tieSwing.Velocity *= -0.4f;
        }

        // Left alone for a while, Pino looks around.
        bool idle = grounded && !walking && !carrying && !onRope && Mathf.Abs(turned) < 0.01f;
        idleTime = idle ? idleTime + deltaTime : 0f;
        float look = 0f;
        if (idleTime > 2.5f)
        {
            // Left, ahead, right, ahead, a bit over a second each.
            int beat = (int)((idleTime - 2.5f) / 1.3f) % 6;
            look = beat == 0 ? -1f : beat == 2 ? 1f : 0f;
        }
        headLook = Mathf.Lerp(headLook, look * lookAroundAngle, 1f - Mathf.Exp(-7f * deltaTime));
    }

    private void ApplyPose()
    {
        if (bounciness <= 0f)
            return;

        float strength = bounciness;
        float walk = walkWeight * Mathf.Lerp(1f, 0.6f, handsBusy);
        float sway = Mathf.Sin(stridePhase);
        // 1 when the legs pass each other (tallest), -1 when they're furthest apart.
        float step = Mathf.Cos(stridePhase * 2f);
        float still = alive ? (1f - walkWeight) * (1f - handsBusy) : 0f;
        float breath = Mathf.Sin(Time.time * 2.6f) * still;

        float tall = Height((stretch.Value + step * stepSquash * walk + breath * breathing) * strength);
        float headTall = Height((headStretch.Value + breath * breathing * 0.5f) * strength);

        // Measured from the soles, so squashing pushes the hips down and not the feet up.
        float soles = capsule != null ? capsule.center.y - capsule.height * 0.5f : hipsRest.y - 1f;
        float legLength = Mathf.Max(0f, hipsRest.y - soles);
        float hop = Mathf.Abs(Mathf.Cos(stridePhase)) * stepHop * walk;
        // Swung legs reach less far down, so the hips drop to keep the boots near the floor.
        float drop = legLength * (1f - Mathf.Cos(LegSpread())) * walkWeight * 0.8f;
        float rise = legLength * (tall - 1f) + (hop - drop + flap * flapLift) * strength;

        hips.localPosition = hipsRest + Vector3.up * rise;
        hips.localRotation = Quaternion.Euler(
            leanForward.Value * strength,
            (bodyTurn.Value + sway * stepTwist * walk) * strength,
            (leanSide.Value + sway * waddleAngle * walk + breath * 0.6f) * strength);
        hips.localScale = Volume(tall);

        // The neck sits inside the squashed hips; divide that out so the head only gets its own squash.
        Vector3 headScale = Volume(headTall);
        Vector3 hipsScale = hips.localScale;
        neck.localScale = new Vector3(
            headScale.x / hipsScale.x, headScale.y / hipsScale.y, headScale.z / hipsScale.z);
        neck.localRotation = Quaternion.Euler(
            Mathf.Clamp(headPitch.Value, -35f, 35f) * strength,
            -(bodyTurn.Value * 0.8f + sway * stepTwist * walk) * strength + headLook,
            (Mathf.Clamp(headRoll.Value, -30f, 30f) - sway * waddleAngle * 0.5f * walk + breath * 1.2f) * strength);

        if (tie != null)
            tie.localRotation = Quaternion.Euler(Mathf.Max(tieSwing.Value * strength, -80f), 0f, -sway * 7f * walk * strength);

        for (int i = 0; i < legs.Length; i++)
        {
            if (legs[i] == null)
                continue;
            // The top of each leg stays attached to the hips.
            Vector3 fromHips = legRestPositions[i] - hipsRest;
            legs[i].localPosition = hips.localPosition + hips.localRotation * Vector3.Scale(fromHips, hipsScale);
            legs[i].localScale = Vector3.Scale(legRestScales[i], new Vector3(1f, tall, 1f));
        }

        float flare = Mathf.Clamp(armFlare.Value, -12f, 60f) * strength * (1f - handsBusy);
        if (player.leftHand != null)
        {
            leftHandBefore = player.leftHand.localRotation;
            if (player.leftHand.parent == hips)
                player.leftHand.localRotation = Flare(leftHandBefore, -flare);
        }
        if (player.rightHand != null)
        {
            rightHandBefore = player.rightHand.localRotation;
            if (player.rightHand.parent == hips)
                player.rightHand.localRotation = Flare(rightHandBefore, flare);
        }

        posed = true;
    }

    /// <summary>Puts every part back in the pose the other scripts gave it.</summary>
    public void RemovePose()
    {
        if (!posed)
            return;
        posed = false;

        hips.localPosition = hipsRest;
        hips.localRotation = Quaternion.identity;
        hips.localScale = Vector3.one;
        neck.localRotation = Quaternion.identity;
        neck.localScale = Vector3.one;
        if (tie != null)
            tie.localRotation = Quaternion.identity;

        for (int i = 0; i < legs.Length; i++)
        {
            if (legs[i] == null)
                continue;
            legs[i].localPosition = legRestPositions[i];
            legs[i].localScale = legRestScales[i];
        }

        if (player.leftHand != null && player.leftHand.parent == hips)
            player.leftHand.localRotation = leftHandBefore;
        if (player.rightHand != null && player.rightHand.parent == hips)
            player.rightHand.localRotation = rightHandBefore;
    }

    private float LegSpread()
    {
        float widest = 0f;
        for (int i = 0; i < legs.Length; i++)
        {
            if (legs[i] != null)
                widest = Mathf.Max(widest, Quaternion.Angle(legs[i].localRotation, legRestRotations[i]));
        }
        return Mathf.Min(widest, 60f) * Mathf.Deg2Rad;
    }

    private static float Height(float stretched)
    {
        return Mathf.Clamp(1f + stretched, 0.6f, 1.4f);
    }

    // Shorter is wider and taller is thinner, like a water balloon.
    private static Vector3 Volume(float tall)
    {
        float wide = 1f / Mathf.Sqrt(tall);
        return new Vector3(wide, tall, wide);
    }

    // Swings a hanging arm outward. Arms held out level aren't affected.
    private static Quaternion Flare(Quaternion arm, float angle)
    {
        float hanging = Mathf.Clamp01(-(arm * Vector3.down).y);
        return Quaternion.AngleAxis(angle * hanging, Vector3.forward) * arm;
    }
}

/// <summary>Runs before every other script to take the pose off. Added by PinoBounce.</summary>
[DefaultExecutionOrder(-1000)]
public class PinoBounceReset : MonoBehaviour
{
    [HideInInspector] public PinoBounce bounce;

    private void FixedUpdate()
    {
        if (bounce != null)
            bounce.RemovePose();
    }

    private void Update()
    {
        if (bounce != null)
            bounce.RemovePose();
    }
}
