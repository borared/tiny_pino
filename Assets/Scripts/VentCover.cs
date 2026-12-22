using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A vent cover held shut by VentScrews. When the last screw comes out it tips forward on its bottom edge
/// and falls flat into the room (or drops off with physics, if Fall Off is ticked),
/// and turns off the colliders that block the vent.
/// "Forward" is the way the screws come out, so nothing needs lining up by hand.
/// </summary>
public class VentCover : MonoBehaviour
{
    [Tooltip("The screws holding this cover. Leave empty to use every VentScrew under this object.")]
    [SerializeField] private VentScrew[] screws;

    [Header("Opening")]
    [Tooltip("Tick to let the cover drop off with physics instead of tipping open.")]
    [SerializeField] private bool fallOff;
    [Tooltip("How far it tips forward. 90 = flat on the floor.")]
    [SerializeField] private float openAngle = 90f;
    [SerializeField, Min(0.01f)] private float openDuration = 0.6f;

    [Tooltip("Colliders that block the vent while it is shut, turned off once it opens.")]
    [SerializeField] private Collider[] blockers;

    [Header("Audio SFX")]
    [Tooltip("Sound played when the cover opens (optional).")]
    public AudioClip openSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    [Tooltip("Runs once the cover opens, e.g. to mark an objective done.")]
    public UnityEvent onOpened;

    // Which way is out of the wall, worked out from the screws before any of them move.
    private Vector3 outDirection;

    public bool IsOpen { get; private set; }
    public int ScrewCount => screws.Length;
    public int RemovedCount
    {
        get
        {
            int count = 0;
            foreach (VentScrew screw in screws)
                if (screw == null || screw.IsRemoved)
                    count++;
            return count;
        }
    }

    void Awake()
    {
        if (screws == null || screws.Length == 0)
            screws = GetComponentsInChildren<VentScrew>(true);

        outDirection = Vector3.zero;
        foreach (VentScrew screw in screws)
        {
            if (screw == null)
                continue;
            screw.Removed += OnScrewRemoved;
            outDirection += screw.OutDirection;
        }

        outDirection = Vector3.ProjectOnPlane(outDirection, Vector3.up);
        if (outDirection.sqrMagnitude < 0.0001f)
            outDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        outDirection.Normalize();
    }

    void OnDestroy()
    {
        foreach (VentScrew screw in screws)
        {
            if (screw != null)
                screw.Removed -= OnScrewRemoved;
        }
    }

    /// <summary>The cover a screw belongs to, if any.</summary>
    public static VentCover For(VentScrew screw)
    {
        foreach (VentCover cover in FindObjectsByType<VentCover>(FindObjectsSortMode.None))
        {
            if (System.Array.IndexOf(cover.screws, screw) >= 0)
                return cover;
        }
        return null;
    }

    private void OnScrewRemoved(VentScrew screw)
    {
        if (!IsOpen && RemovedCount >= screws.Length)
            Open();
    }

    public void Open()
    {
        if (IsOpen)
            return;

        IsOpen = true;
        ObjectiveNote.Complete(ObjectiveStep.UnscrewVent);

        foreach (Collider blocker in blockers)
        {
            if (blocker != null)
                blocker.enabled = false;
        }

        if (openSFX != null)
            AudioSource.PlayClipAtPoint(openSFX, transform.position, sfxVolume);

        if (fallOff)
            DropOff();
        else
            StartCoroutine(TipOpen());

        onOpened?.Invoke();
    }

    private void DropOff()
    {
        transform.SetParent(null, true);
        // A moving Rigidbody can't use concave mesh colliders.
        foreach (MeshCollider meshCollider in GetComponentsInChildren<MeshCollider>())
            meshCollider.convex = true;

        if (!TryGetComponent(out Rigidbody body))
            body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = false;
        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        // A small nudge into the room so it tips out rather than sliding down the wall.
        body.linearVelocity = outDirection * 1.5f;
    }

    private IEnumerator TipOpen()
    {
        // Hinge on the front bottom edge of what you can see (the model can sit away from this object's pivot).
        Bounds bounds = VisibleBounds();
        Vector3 hingePoint = bounds.center;
        hingePoint.y = bounds.min.y;
        hingePoint += outDirection * Vector3.Dot(bounds.extents, new Vector3(
            Mathf.Abs(outDirection.x), Mathf.Abs(outDirection.y), Mathf.Abs(outDirection.z)));

        // Turn so the top moves toward the room.
        Vector3 axis = Vector3.Cross(Vector3.up, outDirection).normalized;
        if (Vector3.Dot(Quaternion.AngleAxis(90f, axis) * Vector3.up, outDirection) < 0f)
            axis = -axis;

        float turned = 0f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / openDuration)
        {
            // Ease in, like it falls under its own weight.
            float target = openAngle * t * t;
            transform.RotateAround(hingePoint, axis, target - turned);
            turned = target;
            yield return null;
        }
        transform.RotateAround(hingePoint, axis, openAngle - turned);
    }

    private Bounds VisibleBounds()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(transform.position, Vector3.zero);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }
}
