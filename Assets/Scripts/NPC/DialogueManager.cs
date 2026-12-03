using System;
using UnityEngine;
using UnityEngine.XR;
using TMPro;

/* Runs NPC dialogue: shows each line in the dialogue box and speech bubble,
   reads it aloud, and advances on A. */
public class DialogueManager : MonoBehaviour
{
    public static DialogueManager Instance { get; private set; }

    [Header("Dialogue Box (in front of player)")]
    public Canvas dialogueBoxCanvas;
    public TMP_Text dialogueBoxText;

    [Header("Box size")]
    [Tooltip("Shrink/grow the box around each line, so a short line gets a small box")]
    public bool fitBoxToText = true;
    [Tooltip("Widest a line may get before wrapping, in the text's own units")]
    public float maxTextWidth = 240f;
    [Tooltip("Space around the text, in canvas units")]
    public float boxPadding = 6f;
    [Tooltip("The 'Press A to continue' line under the text (found by name if empty)")]
    public RectTransform hintText;

    [Tooltip("Speak each line aloud. The tutorial's mute button switches this off.")]
    public bool voiceEnabled = true;

    NPCBase activeSpeaker;
    string[] activeLines;
    int lineIndex;
    Action onComplete;
    bool dialogueActive = false;

    ButtonEdge aButton;

    /* Which spoken line is current, so stale end callbacks are ignored. */
    int voiceToken;
    bool voicePlaying;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (dialogueBoxCanvas != null) dialogueBoxCanvas.gameObject.SetActive(false);
    }

    void Start()
    {
    }

    void Update()
    {
        if (!dialogueActive) return;

        HandleAdvanceInput();
    }

    /* Starts a dialogue; onDialogueComplete fires after the last line. */
    public void StartDialogueLines(NPCBase speaker, string[] lines, Action onDialogueComplete)
    {
        if (lines == null || lines.Length == 0)
        {
            onDialogueComplete?.Invoke();
            return;
        }

        activeSpeaker = speaker;
        activeLines = lines;
        lineIndex = 0;
        onComplete = onDialogueComplete;
        dialogueActive = true;

        if (dialogueBoxCanvas != null) dialogueBoxCanvas.gameObject.SetActive(true);

        ShowLine();
    }

    void ShowLine()
    {
        string line = activeLines[lineIndex];

        if (dialogueBoxText != null) dialogueBoxText.text = line;
        FitBox(line);
        activeSpeaker?.ShowSpeechBubbleLine(line);

        if (voiceEnabled) SpeakLine(line);
    }

    /* Sizes the box to fit the line. */
    void FitBox(string line)
    {
        if (!fitBoxToText || dialogueBoxCanvas == null || dialogueBoxText == null) return;

        RectTransform box = dialogueBoxCanvas.GetComponent<RectTransform>();
        RectTransform text = dialogueBoxText.rectTransform;
        if (hintText == null)
        {
            Transform found = dialogueBoxCanvas.transform.Find("HintText");
            if (found != null) hintText = found as RectTransform;
        }

        Vector2 pref = dialogueBoxText.GetPreferredValues(line, maxTextWidth, 0f);
        pref.x = Mathf.Min(pref.x, maxTextWidth);
        text.sizeDelta = pref;

        float textScale = text.localScale.x;
        float hintH = 0f, hintW = 0f;
        if (hintText != null && hintText.gameObject.activeSelf)
        {
            TMP_Text ht = hintText.GetComponent<TMP_Text>();
            Vector2 hp = ht != null ? ht.GetPreferredValues(ht.text) : hintText.sizeDelta;
            hintText.sizeDelta = hp;
            hintH = hp.y * hintText.localScale.y + 2f;
            hintW = hp.x * hintText.localScale.x;
        }

        float w = Mathf.Max(pref.x * textScale, hintW) + boxPadding * 2f;
        float h = pref.y * textScale + hintH + boxPadding * 2f;
        box.sizeDelta = new Vector2(w, h);

        text.anchoredPosition = new Vector2(0f, hintH * 0.5f);
        if (hintText != null) hintText.anchoredPosition = new Vector2(0f, -h * 0.5f + boxPadding + hintH * 0.5f - 1f);
    }

    /* Reads the line aloud, cutting off the previous one. */
    void SpeakLine(string line)
    {
        int token = ++voiceToken;
        voicePlaying = true;
        TextToSpeech.Speak(line, null, () =>
        {
            if (token == voiceToken) voicePlaying = false;
        });
    }

    /* Only stop the voice if it's still reading this dialogue. */
    void StopVoice()
    {
        if (!voicePlaying) return;
        voicePlaying = false;
        voiceToken++;
        TextToSpeech.Stop();
    }

    void AdvanceLine()
    {
        lineIndex++;

        if (lineIndex >= activeLines.Length)
        {
            EndDialogue();
            return;
        }

        ShowLine();
    }

    void EndDialogue()
    {
        dialogueActive = false;
        StopVoice();

        if (dialogueBoxCanvas != null) dialogueBoxCanvas.gameObject.SetActive(false);
        activeSpeaker?.HideSpeechBubble();

        Action callback = onComplete;
        activeSpeaker = null;
        onComplete = null;
        callback?.Invoke();
    }

    void HandleAdvanceInput()
    {
        if (aButton.Pressed(XRNode.RightHand, CommonUsages.primaryButton)) AdvanceLine();
    }
}
