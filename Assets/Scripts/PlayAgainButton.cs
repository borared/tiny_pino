using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The win menu's Play Again button. Hovering changes its text to "&gt; Play Again &lt;" in the same colour as
/// the menu's "To Be Continued..." title; clicking starts the game over from the first scene in the build list.
/// It replaces the button's click: any On Click () entries set in the Inspector no longer run.
/// WinMenuManager adds it to a button named "Play Again" by itself, so it doesn't need adding by hand.
/// </summary>
[RequireComponent(typeof(Button))]
public class PlayAgainButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    // The game starts in the first scene of File > Build Profiles (Scene List).
    private const int FirstSceneIndex = 0;

    [Tooltip("The button's text. Leave empty to use the text under the button.")]
    [SerializeField] private TMP_Text label;
    [SerializeField] private string hoverText = "> Play Again <";

    [Header("Hover Look")]
    [Tooltip("Tick to colour the hover text like the menu's \"To Be Continued...\" title. Untick to use Hover Color.")]
    [SerializeField] private bool useTitleColor = true;
    [SerializeField] private Color hoverColor = new(0.958429f, 1f, 0f); // the To Be Continued yellow
    [SerializeField, Min(0.1f)] private float hoverScale = 1.1f;

    [Tooltip("Tick to show the first scene's start menu instead of going straight into the game.")]
    [SerializeField] private bool showStartMenu;

    private string normalText;
    private Color normalColor;
    private Vector3 normalScale;
    private bool setUp;
    private bool loading;

    private void Awake() => SetUp();

    private void SetUp()
    {
        if (setUp)
            return;
        setUp = true;

        if (label == null)
            label = GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            normalText = label.text;
            normalColor = label.color;
            normalScale = label.transform.localScale;
        }

        if (useTitleColor && TryFindTitleColor(out Color titleColor))
            hoverColor = titleColor;

        // A fresh click event, so only this runs and not an old On Click () entry
        // (the one that reloaded the current scene). The text inside the button has a Button of its
        // own that catches the click first, so every Button under this one gets the same treatment.
        foreach (Button button in GetComponentsInChildren<Button>(true))
        {
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(PlayAgain);
        }
    }

    /// <summary>Makes the Play Again button under menu (found by name or text) one of these, if it isn't already.</summary>
    public static void AttachTo(GameObject menu)
    {
        if (menu == null)
            return;

        PlayAgainButton existing = menu.GetComponentInChildren<PlayAgainButton>(true);
        if (existing != null)
        {
            existing.SetUp();
            return;
        }

        foreach (Button button in menu.GetComponentsInChildren<Button>(true))
        {
            TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
            if (IsPlayAgain(button.name) || (text != null && IsPlayAgain(text.text)))
            {
                button.gameObject.AddComponent<PlayAgainButton>().SetUp();
                Debug.Log($"Play Again: set up on '{button.name}'.", button);
                return;
            }
        }

        Debug.LogWarning($"Play Again: no Play Again button found under '{menu.name}'.", menu);
    }

    private static bool IsPlayAgain(string text)
    {
        return text.Replace(" ", "").ToLowerInvariant().Contains("playagain");
    }

    // The colour of the "To Be Continued..." text in the same menu.
    private bool TryFindTitleColor(out Color color)
    {
        Canvas canvas = GetComponentInParent<Canvas>(true);
        Transform root = canvas != null ? canvas.transform : transform.root;
        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text != label && text.text.ToLowerInvariant().Contains("continued"))
            {
                color = text.color;
                return true;
            }
        }

        color = default;
        return false;
    }

    private void OnDisable() => SetHovered(false);

    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);
    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    // Also listens for the click itself, so it still works if the Button won't take it
    // (for example when it, or a Canvas Group above it, isn't interactable).
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            PlayAgain();
    }

    private void SetHovered(bool hovered)
    {
        if (label == null || normalText == null)
            return;

        label.text = hovered ? hoverText : normalText;
        label.color = hovered ? hoverColor : normalColor;
        label.transform.localScale = hovered ? normalScale * hoverScale : normalScale;
    }

    public void PlayAgain()
    {
        if (loading)
            return;
        loading = true;

        string firstScene = SceneUtility.GetScenePathByBuildIndex(FirstSceneIndex);
        Debug.Log($"Play Again: loading the first scene, '{firstScene}'.", this);

        Time.timeScale = 1f;
        if (!showStartMenu)
            MainMenuManager.StartImmediatelyOnReload(firstScene);
        SceneManager.LoadScene(FirstSceneIndex);
    }
}
