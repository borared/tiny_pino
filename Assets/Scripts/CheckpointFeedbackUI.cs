using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays a brief top-center screen banner ("CHECKPOINT SAVED!") when the player
/// activates a checkpoint. Builds its own overlay Canvas automatically.
/// </summary>
public class CheckpointFeedbackUI : MonoBehaviour
{
    private const float FadeInDuration = 0.18f;
    private const float HoldDuration = 1.6f;
    private const float FadeOutDuration = 0.45f;

    private static CheckpointFeedbackUI instance;

    private CanvasGroup bannerGroup;
    private TMP_Text bannerText;
    private Coroutine showCoroutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    public static void ShowMessage(string message)
    {
        CheckpointFeedbackUI ui = GetOrCreate();
        if (ui != null)
            ui.Show(message);
    }

    private static CheckpointFeedbackUI GetOrCreate()
    {
        if (instance != null)
            return instance;

        instance = FindFirstObjectByType<CheckpointFeedbackUI>();
        if (instance != null)
            return instance;

        GameObject host = new GameObject("CheckpointFeedbackUI");
        instance = host.AddComponent<CheckpointFeedbackUI>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        BuildUI();
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("CheckpointCanvas", typeof(RectTransform));
        canvasObj.transform.SetParent(transform, false);

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject bannerObj = new GameObject("CheckpointBanner", typeof(RectTransform));
        bannerObj.transform.SetParent(canvasObj.transform, false);

        RectTransform bannerRect = bannerObj.GetComponent<RectTransform>();
        bannerRect.anchorMin = new Vector2(0.5f, 1f);
        bannerRect.anchorMax = new Vector2(0.5f, 1f);
        bannerRect.pivot = new Vector2(0.5f, 1f);
        bannerRect.anchoredPosition = new Vector2(0f, -64f);
        bannerRect.sizeDelta = new Vector2(460f, 74f);

        Image bg = bannerObj.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.11f, 0.09f, 0.82f);
        bg.raycastTarget = false;

        Outline outline = bannerObj.AddComponent<Outline>();
        outline.effectColor = new Color(0.35f, 0.95f, 0.55f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        bannerGroup = bannerObj.AddComponent<CanvasGroup>();
        bannerGroup.alpha = 0f;
        bannerGroup.interactable = false;
        bannerGroup.blocksRaycasts = false;

        GameObject textObj = new GameObject("Label", typeof(RectTransform));
        textObj.transform.SetParent(bannerObj.transform, false);
        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(16f, 6f);
        textRect.offsetMax = new Vector2(-16f, -6f);

        bannerText = textObj.AddComponent<TextMeshProUGUI>();
        bannerText.alignment = TextAlignmentOptions.Center;
        bannerText.fontSize = 34f;
        bannerText.fontStyle = FontStyles.Bold;
        bannerText.color = new Color(0.75f, 1f, 0.82f, 1f);
        bannerText.raycastTarget = false;

        ObjectiveNoteStyle style = Resources.Load<ObjectiveNoteStyle>("UI/ObjectiveNoteStyle");
        if (style != null && style.font != null)
        {
            bannerText.font = style.font;
            bannerText.fontSize *= style.fontScale;
        }
    }

    private void Show(string message)
    {
        if (bannerText == null || bannerGroup == null)
            return;

        bannerText.text = message;

        if (showCoroutine != null)
            StopCoroutine(showCoroutine);

        showCoroutine = StartCoroutine(AnimateBanner());
    }

    private IEnumerator AnimateBanner()
    {
        float startAlpha = bannerGroup.alpha;
        float t = 0f;

        while (t < FadeInDuration)
        {
            t += Time.unscaledDeltaTime;
            bannerGroup.alpha = Mathf.Lerp(startAlpha, 1f, Mathf.Clamp01(t / FadeInDuration));
            yield return null;
        }
        bannerGroup.alpha = 1f;

        yield return new WaitForSecondsRealtime(HoldDuration);

        t = 0f;
        while (t < FadeOutDuration)
        {
            t += Time.unscaledDeltaTime;
            bannerGroup.alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01(t / FadeOutDuration));
            yield return null;
        }

        bannerGroup.alpha = 0f;
        showCoroutine = null;
    }
}
