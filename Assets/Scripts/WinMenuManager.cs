using UnityEngine;

public class WinMenuManager : MonoBehaviour
{
    [Header("Menu Panel / Canvas")]
    [SerializeField] private GameObject menuPanel;

    [Header("Player & Camera Controls")]
    [SerializeField] private PlayerController playerController;
    [SerializeField] private MouseLook mouseLook;

    [Header("Win Condition")]
    [SerializeField] private Collider goalCollider;

    [Header("Win Menu")]
    [Tooltip("Seconds the screen takes to fade to black before the win menu (e.g. To Be Continued) shows. 0 shows it at once.")]
    [SerializeField, Min(0f)] private float menuFadeSeconds = 2f;

    [Header("Next Level")]
    [Tooltip("Scene to go to when the goal is reached, e.g. Bedroom. The screen fades to black first. Leave empty to show the win menu instead.")]
    [SerializeField] private string nextScene = "";
    [Tooltip("Seconds the screen takes to fade to black.")]
    [SerializeField, Min(0f)] private float fadeOutSeconds = 2.5f;
    [Tooltip("Seconds the next scene takes to fade in.")]
    [SerializeField, Min(0f)] private float fadeInSeconds = 1.5f;

    private bool goalReached;

    public void CheckGoalHit(Collider hitCollider)
    {
        if (hitCollider != goalCollider || goalReached)
            return;

        bool goToNextScene = !string.IsNullOrEmpty(nextScene);
        if (!goToNextScene && (menuPanel == null || menuPanel.activeSelf))
            return;

        goalReached = true;
        ObjectiveNote.Complete(ObjectiveStep.ReachVent);

        if (playerController != null)
            playerController.enabled = false;

        if (mouseLook != null)
            mouseLook.enabled = false;

        if (goToNextScene)
        {
            SceneFader.FadeToScene(nextScene, fadeOutSeconds, fadeInSeconds);
            return;
        }

        if (menuFadeSeconds > 0f)
            SceneFader.FadeToBlack(menuFadeSeconds, ShowMenu);
        else
            ShowMenu();
    }

    private void ShowMenu()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        PlayAgainButton.AttachTo(menuPanel);
        menuPanel.SetActive(true);

        // Above the black screen and every other menu.
        Canvas canvas = menuPanel.GetComponentInParent<Canvas>();
        if (canvas != null)
            canvas.rootCanvas.sortingOrder = short.MaxValue;
    }
}
