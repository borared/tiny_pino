using UnityEngine;

/// <summary>
/// Marks a pickupable as the screwdriver. While Pino carries it, pressing E next to a VentScrew
/// starts the unscrew minigame (see PlayerPickup and ScrewMinigame), which puts its tip into the screw.
/// Put it on the object with the Rigidbody, next to CarryUpright.
/// </summary>
public class Screwdriver : MonoBehaviour
{
    [Tooltip("The screwdriver's own axis that runs from the handle to the tip. For CHAHIN_SCREWDRIVER that is -X.")]
    [SerializeField] private Vector3 tipAxis = Vector3.left;

    private bool measured;
    private Vector3 localTip;

    /// <summary>Handle-to-tip direction, in the screwdriver's own space.</summary>
    public Vector3 LocalTipAxis => tipAxis.sqrMagnitude > 0.0001f ? tipAxis.normalized : Vector3.left;

    /// <summary>The very end of the tip, in the screwdriver's own space.</summary>
    public Vector3 LocalTip
    {
        get
        {
            Measure();
            return localTip;
        }
    }

    /// <summary>Length from the middle of the model to its tip, in world units.</summary>
    public float WorldHalfLength => transform.TransformVector(LocalTip - LocalCenter).magnitude;

    private Vector3 localCenter;
    private Vector3 LocalCenter
    {
        get
        {
            Measure();
            return localCenter;
        }
    }

    // The model's extent along the tip axis, from its meshes (the collider can be a rough box).
    private void Measure()
    {
        if (measured)
            return;
        measured = true;

        bool any = false;
        Bounds local = default;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null)
                continue;

            Bounds meshBounds = filter.sharedMesh.bounds;
            Vector3 min = meshBounds.min, max = meshBounds.max;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new(i % 2 == 0 ? min.x : max.x, (i / 2) % 2 == 0 ? min.y : max.y, i / 4 == 0 ? min.z : max.z);
                Vector3 p = transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (!any) { local = new Bounds(p, Vector3.zero); any = true; }
                else local.Encapsulate(p);
            }
        }

        if (!any)
        {
            local = new Bounds(Vector3.zero, Vector3.one);
            if (TryGetComponent(out BoxCollider box))
                local = new Bounds(box.center, box.size);
        }

        Vector3 axis = LocalTipAxis;
        float reach = Vector3.Dot(local.extents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
        localCenter = local.center;
        localTip = local.center + axis * reach;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(transform.TransformPoint(LocalTip), 0.2f);
    }
}
