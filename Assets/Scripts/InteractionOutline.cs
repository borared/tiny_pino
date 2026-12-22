using UnityEngine;

public class InteractionOutline : MonoBehaviour
{
    [SerializeField] private GameObject outlineVisual;

    /// <summary>The object shown as the outline (may be null).</summary>
    public GameObject Visual => outlineVisual;

    public void SetVisible(bool visible)
    {
        if (outlineVisual != null)
            outlineVisual.SetActive(visible);
    }
}