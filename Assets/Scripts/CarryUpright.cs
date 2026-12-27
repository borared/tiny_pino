using UnityEngine;

/// <summary>
/// Put this on a pickupable (the object with the Rigidbody) to have Pino carry it standing upright,
/// e.g. a screwdriver held point-up, instead of keeping the side it was lying on.
/// Pickupables without it are carried as before.
/// </summary>
public class CarryUpright : MonoBehaviour
{
    [Tooltip("The object's own axis that points straight up while carried. " +
             "For the screwdriver, -X runs from the handle to the tip; use (1, 0, 0) for handle-up.")]
    [SerializeField] private Vector3 upAxis = Vector3.left;

    public Vector3 LocalUp => upAxis.sqrMagnitude > 0.0001f ? upAxis.normalized : Vector3.up;
}
