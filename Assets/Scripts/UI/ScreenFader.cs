using System.Collections;
using UnityEngine;
using TMPro;

/* Fades to a short loading screen and back to cover moving the player. */
public class ScreenFader : MonoBehaviour
{
    public static ScreenFader Instance { get; private set; }

    public CanvasGroup canvasGroup;
    public TMP_Text messageText;

    [Tooltip("Seconds to fade fully out or in")]
    public float fadeDuration = 0.4f;

    public bool IsFaded => canvasGroup != null && canvasGroup.alpha >= 0.999f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        FindIcon();
        /* only the milking stall asks for it */
        if (icon != null) icon.SetActive(false);
        SetAlpha(0f);
    }

    [Tooltip("Optional picture above the message (the milk icon). Only shown when FadeOut is asked " +
             "for it -- e.g. the milking stall -- so plain scene changes get a clean loading screen")]
    public GameObject icon;

    /* Null-safe shortcuts: yield return ScreenFader.Out("..."); / ScreenFader.In(); */
    public static IEnumerator Out(string message, bool showIcon = false)
    {
        if (Instance != null) yield return Instance.FadeOut(message, showIcon);
    }

    public static IEnumerator In()
    {
        if (Instance != null) yield return Instance.FadeIn();
    }

    public IEnumerator FadeOut(string message, bool showIcon = false)
    {
        if (messageText != null) messageText.text = message;
        FindIcon();
        if (icon != null) icon.SetActive(showIcon);
        yield return Fade(1f);
    }

    /* Black straight away, no fade. */
    public static void SnapOut(string message = "")
    {
        if (Instance == null) return;
        if (Instance.messageText != null) Instance.messageText.text = message;
        Instance.FindIcon();
        if (Instance.icon != null) Instance.icon.SetActive(false);
        Instance.SetAlpha(1f);
    }

    void FindIcon()
    {
        if (icon != null || canvasGroup == null) return;
        Transform t = canvasGroup.transform.Find("Icon");
        if (t != null) icon = t.gameObject;
    }

    public IEnumerator FadeIn()
    {
        yield return Fade(0f);
        if (messageText != null) messageText.text = "";
    }

    IEnumerator Fade(float target)
    {
        if (canvasGroup == null) yield break;

        canvasGroup.gameObject.SetActive(true);
        float start = canvasGroup.alpha;
        float t = 0f;

        while (t < fadeDuration)
        {
            t += Time.unscaledDeltaTime;
            SetAlpha(Mathf.Lerp(start, target, Mathf.Clamp01(t / fadeDuration)));
            yield return null;
        }

        SetAlpha(target);
    }

    void SetAlpha(float a)
    {
        if (canvasGroup == null) return;
        canvasGroup.alpha = a;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        /* Hidden entirely while clear, so it costs nothing during normal play. */
        canvasGroup.gameObject.SetActive(a > 0f);
    }
}
