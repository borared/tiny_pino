using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The Settings button on the start and pause menus. The menus add it themselves when they wake up:
/// it is a copy of their Quit button, so it follows any restyling of that one.
/// </summary>
[RequireComponent(typeof(Button))]
public class SettingsMenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private const string QuitButtonName = "Quit Button";
    private const string NormalText = "Settings";
    private const string HoverText = "> Settings <";
    // Distance between the menu's buttons once there are three of them.
    private const float Spacing = 110f;

    private TMP_Text label;
    private Canvas menuCanvas;
    private Color normalColor = Color.white;
    private Color hoverColor = new(1f, 0.85f, 0.2f);
    private float hoverScale = 1.1f;
    private Vector3 normalScale;

    /// <summary>Puts a Settings button between the menu's first button and its Quit button.</summary>
    public static void AttachTo(GameObject menu)
    {
        if (menu == null || menu.GetComponentInChildren<SettingsMenuButton>(true) != null)
            return;

        RectTransform quit = null;
        foreach (Button button in menu.GetComponentsInChildren<Button>(true))
        {
            if (button.name == QuitButtonName)
                quit = (RectTransform)button.transform;
        }

        if (quit == null)
        {
            Debug.LogWarning($"Settings: no '{QuitButtonName}' under '{menu.name}' to copy, so it has no Settings button.", menu);
            return;
        }

        // The highest button next to Quit (Start or Continue) stays where it is; the others go below it.
        float top = quit.anchoredPosition.y;
        foreach (Transform sibling in quit.parent)
        {
            if (sibling.TryGetComponent(out Button _))
                top = Mathf.Max(top, ((RectTransform)sibling).anchoredPosition.y);
        }

        GameObject copy = Instantiate(quit.gameObject, quit.parent);
        copy.name = "Settings Button";
        copy.transform.SetSiblingIndex(quit.GetSiblingIndex());

        float x = quit.anchoredPosition.x;
        ((RectTransform)copy.transform).anchoredPosition = new Vector2(x, top - Spacing);
        quit.anchoredPosition = new Vector2(x, top - Spacing * 2f);

        copy.AddComponent<SettingsMenuButton>().SetUp(menu);
    }

    private void SetUp(GameObject menu)
    {
        menuCanvas = GetComponentInParent<Canvas>(true).rootCanvas;

        // Same hover look as the menu's other buttons.
        if (menu.TryGetComponent(out TextHoverEffect hover))
        {
            normalColor = hover.normalColor;
            hoverColor = hover.changeColor ? hover.hoverColor : hover.normalColor;
            hoverScale = hover.scaleOnHover ? hover.hoverScaleMultiplier : 1f;
        }

        label = GetComponentInChildren<TMP_Text>(true);
        label.raycastTarget = true;
        normalScale = label.transform.localScale;
        SetHovered(false);

        // A fresh event, without the Quit button's own click.
        Button button = GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(OpenSettings);
    }

    private void OpenSettings()
    {
        SetHovered(false);
        SettingsMenu.Open(menuCanvas);
    }

    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);
    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    private void SetHovered(bool hovered)
    {
        label.text = hovered ? HoverText : NormalText;
        label.color = hovered ? hoverColor : normalColor;
        label.transform.localScale = hovered ? normalScale * hoverScale : normalScale;
    }
}
