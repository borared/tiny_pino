using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Fades the screen (and sound) to black, loads another scene, then fades back in.
/// The new scene starts straight into gameplay, skipping its start menu.
/// Call SceneFader.FadeToScene("Bedroom", 2f); nothing needs to be placed in the scene.
/// </summary>
public class SceneFader : MonoBehaviour
{
    private static SceneFader active;

    private Image overlay;
    private float startVolume = 1f;

    public static bool IsFading => active != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active = null;
    }

    /// <param name="scene">Scene name (e.g. "Bedroom") or its path.</param>
    /// <param name="fadeOutSeconds">How long the screen takes to go black.</param>
    /// <param name="fadeInSeconds">How long the new scene takes to appear.</param>
    public static void FadeToScene(string scene, float fadeOutSeconds, float fadeInSeconds = 1f)
    {
        if (active != null)
            return;

        string path = ResolveScenePath(scene);
        if (path == null)
        {
            Debug.LogError($"SceneFader: no scene called '{scene}'. Add it to File > Build Profiles (Scene List).");
            return;
        }

        GameObject faderObject = new GameObject("SceneFader");
        DontDestroyOnLoad(faderObject);
        active = faderObject.AddComponent<SceneFader>();
        active.BuildOverlay();
        active.StartCoroutine(active.Run(path, fadeOutSeconds, fadeInSeconds));
    }

    /// <summary>
    /// Fades the screen to black and keeps it black, without loading a scene, then runs onBlack.
    /// The black sits just under sorting order short.MaxValue, so a menu set to that order shows on top.
    /// The sound is left alone.
    /// </summary>
    public static void FadeToBlack(float seconds, System.Action onBlack)
    {
        GameObject faderObject = new GameObject("FadeToBlack");
        SceneFader fader = faderObject.AddComponent<SceneFader>();
        fader.BuildOverlay(short.MaxValue - 1);
        fader.StartCoroutine(fader.RunToBlack(seconds, onBlack));
    }

    private IEnumerator RunToBlack(float seconds, System.Action onBlack)
    {
        for (float time = 0f; time < seconds; time += Time.unscaledDeltaTime)
        {
            overlay.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, time / seconds));
            yield return null;
        }

        overlay.color = Color.black;
        onBlack?.Invoke();
    }

    private void BuildOverlay(int sortingOrder = short.MaxValue)
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder; // by default above every menu and the objective note

        GameObject black = new GameObject("Black", typeof(RectTransform));
        black.transform.SetParent(transform, false);
        RectTransform rect = (RectTransform)black.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        overlay = black.AddComponent<Image>();
        overlay.color = new Color(0f, 0f, 0f, 0f);
        overlay.raycastTarget = true; // no clicking menus mid-fade
    }

    private IEnumerator Run(string path, float fadeOutSeconds, float fadeInSeconds)
    {
        startVolume = AudioListener.volume;
        yield return Fade(0f, 1f, fadeOutSeconds);

        Time.timeScale = 1f;
        MainMenuManager.StartImmediatelyOnReload(path);
        yield return LoadScene(path);
        yield return null; // let the new scene set itself up under the black screen

        yield return Fade(1f, 0f, fadeInSeconds);
        AudioListener.volume = startVolume;
        active = null;
        Destroy(gameObject);
    }

    private IEnumerator Fade(float from, float to, float seconds)
    {
        for (float time = 0f; time < seconds; time += Time.unscaledDeltaTime)
        {
            SetDarkness(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, time / seconds)));
            yield return null;
        }

        SetDarkness(to);
    }

    private void SetDarkness(float darkness)
    {
        overlay.color = new Color(0f, 0f, 0f, darkness);
        AudioListener.volume = startVolume * (1f - darkness);
    }

    private static IEnumerator LoadScene(string path)
    {
#if UNITY_EDITOR
        // Scenes missing from the build list can still be played in the editor.
        if (SceneUtility.GetBuildIndexByScenePath(path) < 0)
        {
            AsyncOperation editorLoad = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                path, new LoadSceneParameters(LoadSceneMode.Single));
            while (editorLoad != null && !editorLoad.isDone)
                yield return null;
            yield break;
        }
#endif
        AsyncOperation load = SceneManager.LoadSceneAsync(path);
        while (load != null && !load.isDone)
            yield return null;
    }

    private static string ResolveScenePath(string scene)
    {
        if (string.IsNullOrEmpty(scene))
            return null;
        if (scene.EndsWith(".unity"))
            return scene;

        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (Path.GetFileNameWithoutExtension(path) == scene)
                return path;
        }

#if UNITY_EDITOR
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets(scene + " t:Scene"))
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == scene)
                return path;
        }
#endif
        return null;
    }
}
