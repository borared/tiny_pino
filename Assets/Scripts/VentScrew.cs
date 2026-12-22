using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A screw holding a vent cover shut. Carry the screwdriver to it and press E to open the
/// click-to-unscrew minigame. As progress goes up the screw turns and backs out of the cover;
/// at 100% it drops out with physics and tells its VentCover.
/// </summary>
public class VentScrew : MonoBehaviour
{
    private static readonly List<VentScrew> screws = new();

    [Tooltip("The screw's own axis that points out of the cover, away from the wall.")]
    [SerializeField] private Vector3 outAxis = Vector3.forward;
    [Tooltip("How far the screw backs out of the cover at full progress, in its parent's units.")]
    [SerializeField, Min(0f)] private float backOutDistance = 0.05f;
    [Tooltip("How many full turns the screw makes from tight to loose.")]
    [SerializeField, Min(0f)] private float turns = 4f;
    [Tooltip("Speed of the little push the screw gets when it falls out.")]
    [SerializeField, Min(0f)] private float popOutSpeed = 1f;

    [Header("Audio SFX")]
    [Tooltip("Looping sound played while unscrewing this screw (optional).")]
    public AudioClip unscrewSFX;
    [Tooltip("Sound played when the screw comes out (optional).")]
    public AudioClip removedSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    private Collider screwCollider;
    private Vector3 startLocalPosition;
    private Quaternion startLocalRotation;
    private float progress;

    /// <summary>How far it is unscrewed, 0 to 1. Kept when the minigame is closed with Esc.</summary>
    public float Progress => progress;
    public bool IsRemoved { get; private set; }

    public event Action<VentScrew> Removed;

    private Vector3 LocalOut => outAxis.sqrMagnitude > 0.0001f ? outAxis.normalized : Vector3.forward;

    void Awake()
    {
        screwCollider = GetComponentInChildren<Collider>();
        startLocalPosition = transform.localPosition;
        startLocalRotation = transform.localRotation;
    }

    void OnEnable()
    {
        // A screw model can have a child with the same name; only the outermost VentScrew counts.
        if (transform.parent != null && transform.parent.GetComponentInParent<VentScrew>() != null)
        {
            enabled = false;
            return;
        }
        screws.Add(this);
    }
    void OnDisable() => screws.Remove(this);

    /// <summary>
    /// The closest screw still in, at most maxDistance from the reacher's surface
    /// (so it works however big Pino is scaled).
    /// closestPointOnReacher gives the point of the reacher's body nearest to a world point.
    /// </summary>
    public static VentScrew FindNearest(Func<Vector3, Vector3> closestPointOnReacher, float maxDistance)
    {
        VentScrew nearest = null;
        float closest = maxDistance;

        foreach (VentScrew screw in screws)
        {
            if (screw.IsRemoved)
                continue;

            float distance = screw.DistanceTo(closestPointOnReacher(screw.transform.position));
            if (distance <= closest)
            {
                closest = distance;
                nearest = screw;
            }
        }

        return nearest;
    }

    public float DistanceTo(Vector3 position)
    {
        Vector3 nearestPoint;
        if (screwCollider == null || !screwCollider.enabled)
            nearestPoint = transform.position;
        else if (screwCollider is MeshCollider { convex: false })
            nearestPoint = screwCollider.bounds.ClosestPoint(position); // ClosestPoint needs a convex shape
        else
            nearestPoint = screwCollider.ClosestPoint(position);
        return Vector3.Distance(position, nearestPoint);
    }

    /// <summary>Sets how far it is unscrewed (0 to 1) and moves the screw to match.</summary>
    public void SetProgress(float value)
    {
        if (IsRemoved)
            return;

        progress = Mathf.Clamp01(value);

        // Turn counter-clockwise (lefty-loosey) seen from the front, and back out along the axis.
        Vector3 axis = LocalOut;
        transform.localRotation = startLocalRotation * Quaternion.AngleAxis(SpinDegrees, axis);
        transform.localPosition = startLocalPosition + startLocalRotation * axis * (backOutDistance * progress);

        if (progress >= 1f)
            Remove();
    }

    private void Remove()
    {
        if (IsRemoved)
            return;

        IsRemoved = true;
        Vector3 outWorld = transform.TransformDirection(LocalOut);

        if (TryGetComponent(out InteractionOutline outline))
            outline.SetVisible(false);

        // Fall out of the cover on its own, so it doesn't swing with the cover when it opens.
        transform.SetParent(null, true);

        if (screwCollider == null)
            screwCollider = gameObject.AddComponent<BoxCollider>();
        screwCollider.isTrigger = false;
        if (screwCollider is MeshCollider meshCollider)
            meshCollider.convex = true; // a moving Rigidbody needs a convex mesh

        if (!TryGetComponent(out Rigidbody body))
        {
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 0.05f;
        }
        body.isKinematic = false;
        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.linearVelocity = outWorld * popOutSpeed;
        body.angularVelocity = UnityEngine.Random.insideUnitSphere * 10f;

        if (removedSFX != null)
            AudioSource.PlayClipAtPoint(removedSFX, transform.position, sfxVolume);

        Removed?.Invoke(this);
    }

    /// <summary>How far the screw has turned around its out axis, in degrees (negative = counter-clockwise seen from the front).</summary>
    public float SpinDegrees => -turns * 360f * progress;

    /// <summary>The direction the screw comes out, in world space (away from the cover, into the room).</summary>
    public Vector3 OutDirection => transform.TransformDirection(LocalOut);

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Vector3 outWorld = transform.TransformDirection(LocalOut);
        Gizmos.DrawLine(transform.position, transform.position + outWorld * 0.2f);
    }
}
