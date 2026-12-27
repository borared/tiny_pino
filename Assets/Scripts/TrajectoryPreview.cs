using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class TrajectoryPreview : MonoBehaviour
{
    [SerializeField] private int maxPoints = 60;
    [Tooltip("Untick the Player layer so the arc doesn't hit Pino")]
    [SerializeField] private LayerMask hitLayers = ~0;
    [SerializeField] private Transform landingMarker;

    private readonly RaycastHit[] sweepHits = new RaycastHit[16];
    private LineRenderer line;

    private void Awake()
    {
        line = GetComponent<LineRenderer>();
        line.useWorldSpace = true;
        Hide();
    }

    // Simulates the throw the same way the physics engine will: one fixed step
    // at a time, with the box's own gravity and damping. It sweeps the box's
    // collider (boxes keep their rotation in flight), so the landing spot is
    // where the box's edge touches down, not where its center would.
    public void Show(Rigidbody box, Vector3 velocity)
    {
        float step = Time.fixedDeltaTime;
        Vector3 gravity = box.TryGetComponent(out BoxImpactPhysics impact)
            ? Vector3.down * impact.Gravity
            : Physics.gravity;
        float damping = Mathf.Clamp01(1f - box.linearDamping * step);

        BoxCollider shape = box.GetComponent<BoxCollider>();
        Quaternion rotation = shape != null ? shape.transform.rotation : box.rotation;
        Vector3 halfExtents = shape != null
            ? Vector3.Scale(shape.size, Abs(shape.transform.lossyScale)) * 0.5f
            : Vector3.zero;
        Vector3 pos = shape != null ? shape.transform.TransformPoint(shape.center) : box.worldCenterOfMass;

        Vector3 vel = velocity;
        int count = 0;
        bool landed = false;
        RaycastHit landing = default;

        line.positionCount = maxPoints;
        line.SetPosition(count++, pos);

        while (count < maxPoints)
        {
            vel = (vel + gravity * step) * damping;
            Vector3 move = vel * step;
            float distance = move.magnitude;

            if (distance > 0f && Sweep(box, pos, halfExtents, rotation, move / distance, distance, out landing))
            {
                pos += move / distance * landing.distance;
                line.SetPosition(count++, pos);
                landed = true;
                break;
            }

            pos += move;
            line.SetPosition(count++, pos);
        }

        line.positionCount = count;
        line.enabled = true;

        if (landingMarker != null)
        {
            landingMarker.gameObject.SetActive(landed);
            if (landed)
            {
                // Box sweeps can report a zero normal on edges and corners;
                // setting transform.up to zero makes Unity assert and pause.
                Vector3 normal = landing.normal.sqrMagnitude > 1e-6f ? landing.normal.normalized : Vector3.up;
                landingMarker.position = landing.point + normal * 0.01f;
                landingMarker.up = normal;
            }
        }
    }

    // Nearest hit along the move, ignoring the thrown box itself.
    private bool Sweep(Rigidbody box, Vector3 from, Vector3 halfExtents, Quaternion rotation,
                       Vector3 direction, float distance, out RaycastHit nearest)
    {
        int hits = Physics.BoxCastNonAlloc(from, halfExtents, direction, sweepHits, rotation,
                                           distance, hitLayers, QueryTriggerInteraction.Ignore);
        nearest = default;
        bool found = false;
        for (int i = 0; i < hits; i++)
        {
            RaycastHit hit = sweepHits[i];
            // A distance of 0 means the box already overlapped it at the start of the step.
            if (hit.rigidbody == box || hit.distance <= 0f)
                continue;
            if (!found || hit.distance < nearest.distance)
            {
                nearest = hit;
                found = true;
            }
        }
        return found;
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    public void Hide()
    {
        line.enabled = false;
        if (landingMarker != null)
            landingMarker.gameObject.SetActive(false);
    }
}
