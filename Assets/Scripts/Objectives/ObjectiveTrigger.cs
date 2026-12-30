using UnityEngine;

/// <summary>
/// An invisible wall that ticks off an objective when the player walks through it.
/// It never blocks the player, boxes or the camera: its collider is a trigger.
/// Shown as a green box in the Scene view only.
/// Create one with GameObject > Tiny Pino > Objective Trigger Wall.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class ObjectiveTrigger : MonoBehaviour
{
    [SerializeField] private ObjectiveStep step = ObjectiveStep.StackBoxes;

    /// <summary>The objective this trigger ticks off.</summary>
    public ObjectiveStep Step => step;

    [Tooltip("Extra distance around the box that still counts as touching it.")]
    [SerializeField, Min(0f)] private float reach = 0.5f;

    private BoxCollider box;
    private Collider player;
    private bool done;

    private void Reset()
    {
        GetComponent<BoxCollider>().isTrigger = true;
    }

    private void Awake()
    {
        box = GetComponent<BoxCollider>();
        // Make sure it can never act as a real wall.
        box.isTrigger = true;
    }

    private void Start()
    {
        PlayerController controller = FindFirstObjectByType<PlayerController>();
        if (controller != null)
            player = controller.GetComponent<CharacterController>();

        if (player == null)
            Debug.LogWarning($"Objective trigger '{name}': couldn't find the player's CharacterController.", this);
        else
            Debug.Log($"Objective trigger '{name}' ready for {step}. World bounds: {box.bounds}", this);
    }

    // Checks the distance to the player every physics step instead of waiting for
    // OnTriggerEnter, so it works whatever layer the player is on and without a Rigidbody.
    private void FixedUpdate()
    {
        if (done || box == null || !box.enabled || player == null || !player.enabled)
            return;

        // Nearest point of the wall to the player, then nearest point of the player to that.
        Vector3 onWall = box.ClosestPoint(player.bounds.center);
        Vector3 onPlayer = player.ClosestPointOnBounds(onWall);

        if ((onWall - onPlayer).sqrMagnitude <= reach * reach)
            Hit();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!done && other.GetComponentInParent<PlayerController>() != null)
            Hit();
    }

    private void Hit()
    {
        done = true;
        Debug.Log($"Objective trigger '{name}' reached: {step}", this);
        ObjectiveNote.Complete(step);
    }

    private void OnDrawGizmos()
    {
        BoxCollider gizmoBox = GetComponent<BoxCollider>();
        if (gizmoBox == null)
            return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.25f);
        Gizmos.DrawCube(gizmoBox.center, gizmoBox.size);
        Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.9f);
        Gizmos.DrawWireCube(gizmoBox.center, gizmoBox.size);

#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.TransformPoint(gizmoBox.center), "Objective: " + step);
#endif
    }
}
