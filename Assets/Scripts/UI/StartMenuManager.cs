using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Manages starting the game, quitting, freezing/unfreezing player controls,
/// and hiding/showing the main menu panel.
/// </summary>
public class MainMenuManager : MonoBehaviour
{
    private static string startImmediatelyScenePath;

    // The lose menu uses this script too; only the start menu gets a Settings button.
    private const string StartMenuName = "StartMenu";

    [Header("Menu Panel / Canvas")]
    [Tooltip("The menu GameObject to hide when the game starts.")]
    public GameObject menuPanel;

    [Header("Player & Camera Controls")]
    [Tooltip("PlayerController to freeze during menu, then enable on start.")]
    public PlayerController playerController;

    [Tooltip("MouseLook to freeze during menu, then enable on start.")]
    public MouseLook mouseLook;

    private bool gameStarted = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStartImmediatelyScene()
    {
        startImmediatelyScenePath = null;
        SceneManager.sceneLoaded -= ForgetStartImmediately;
        SceneManager.sceneLoaded += ForgetStartImmediately;
    }

    // Menus that are active when a scene loads have read the flag by now (their Awake runs first).
    // Clear it, so a menu switched on later (like the lose menu after a death) doesn't
    // start the game behind it and re-enable a dead player.
    private static void ForgetStartImmediately(Scene scene, LoadSceneMode mode)
    {
        if (startImmediatelyScenePath == scene.path)
            startImmediatelyScenePath = null;
    }

    internal static void StartImmediatelyOnReload(string scenePath)
    {
        startImmediatelyScenePath = scenePath;
    }

    void Awake()
    {
        if (menuPanel == null)
            menuPanel = gameObject;

        if (playerController == null)
            playerController = FindFirstObjectByType<PlayerController>();

        if (mouseLook == null)
            mouseLook = FindFirstObjectByType<MouseLook>();

        if (startImmediatelyScenePath == gameObject.scene.path)
        {
            startImmediatelyScenePath = null;
            StartGame();
            return;
        }

        if (gameObject.name == StartMenuName)
            SettingsMenuButton.AttachTo(menuPanel);

        // Freeze player movement and camera look while in the menu
        if (playerController != null)
            playerController.enabled = false;

        if (mouseLook != null)
            mouseLook.enabled = false;

        // Unlock mouse cursor for UI interaction
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>
    /// Starts the game: hides the menu and unlocks player & camera controls.
    /// Can be called directly or linked to UI Button OnClick().
    /// </summary>
    public void StartGame()
    {
        if (gameStarted) return;
        gameStarted = true;

        // 1. Hide the menu panel
        if (menuPanel != null)
            menuPanel.SetActive(false);

        // 2. Enable player & camera
        if (playerController != null)
            playerController.enabled = true;

        if (mouseLook != null)
            mouseLook.enabled = true;

        // 3. Lock cursor for gameplay
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    /// <summary>
    /// Quits the game or exits playmode in the Unity editor.
    /// </summary>
    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

