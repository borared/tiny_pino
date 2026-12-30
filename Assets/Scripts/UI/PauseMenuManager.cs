using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(Animator), typeof(Canvas), typeof(CanvasGroup))]
public class PauseMenuManager : MonoBehaviour
{
    private static readonly int FadeOut = Animator.StringToHash("Base Layer.StartMenuFadeOut");
    // The main menu lives in the first scene of File > Build Profiles (Scene List).
    private const int MainMenuSceneIndex = 0;

    [SerializeField] private PlayerController playerController;
    [SerializeField] private MouseLook mouseLook;

    private Animator animator;
    private Canvas canvas;
    private CanvasGroup canvasGroup;
    private float previousTimeScale;
    private bool isPaused;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        animator.enabled = false;
        canvas = GetComponent<Canvas>();
        canvasGroup = GetComponent<CanvasGroup>();
        SettingsMenuButton.AttachTo(gameObject);
        SetMenuVisible(false);
    }

    private void Update()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame != true)
            return;

        // The settings panel closes itself, back to this menu.
        if (SettingsMenu.IsOpen)
            return;

        // Esc closes the unscrew pop-up instead of pausing.
        if (ScrewMinigame.IsOpen || InspectablePicture.IsOpen)
            return;

        if (isPaused)
            ContinueGame();
        else if (playerController.isActiveAndEnabled && mouseLook.isActiveAndEnabled)
            PauseGame();
    }

    private void PauseGame()
    {
        isPaused = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        playerController.enabled = false;
        mouseLook.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        canvasGroup.alpha = 1f;
        SetMenuVisible(true);
    }

    public void ContinueGame()
    {
        if (!isPaused || !canvasGroup.interactable)
            return;

        canvasGroup.interactable = false;
        animator.enabled = true;
        animator.Play(FadeOut, 0, 0f);
    }

    // The shared menu fade clip calls this at the end of the animation.
    private void StartGame()
    {
        if (!isPaused)
            return;

        isPaused = false;
        animator.enabled = false;
        SetMenuVisible(false);
        Time.timeScale = previousTimeScale;
        playerController.enabled = true;
        mouseLook.enabled = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // Quit button: back to the game's main menu, the start menu of the first scene in the build list,
    // from whichever level is paused.
    public void ReturnToStartMenu()
    {
        if (!isPaused || !canvasGroup.interactable)
            return;

        isPaused = false;
        canvasGroup.interactable = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(MainMenuSceneIndex);
    }

    private void SetMenuVisible(bool visible)
    {
        canvas.enabled = visible;
        canvasGroup.interactable = visible;
        canvasGroup.blocksRaycasts = visible;
    }

    private void OnDisable()
    {
        if (isPaused)
            Time.timeScale = previousTimeScale;
    }
}
