using TMPro;
using UnityEngine;
using UnityEngine.UI;

/* Listen button on the info window: reads its text aloud and highlights
   each word. Press again to stop. */
[RequireComponent(typeof(Button))]
public class ReadAloudButton : MonoBehaviour
{
    [Tooltip("The window's texts, in the order they should be read (title first)")]
    public TMP_Text[] texts;

    [Header("While reading")]
    [Tooltip("Button color while the text is being read")]
    public Color activeColor = new Color(1f, 0.82f, 0.35f, 1f);

    [Tooltip("Button label while the text is being read -- leave empty to keep the normal label")]
    public string stopLabel = "A  Stop";

    [Tooltip("Color of the word currently being spoken")]
    public Color wordHighlightColor = new Color(0.85f, 0.33f, 0.05f, 1f);

    private Image image;
    private TMP_Text label;
    private Color idleColor;
    private string idleLabel;

    /* Current line and where each text starts in it. */
    private string speaking;
    private int[] segmentStarts;

    /* Current highlighted word: which text and which characters in it. */
    private int highlightText = -1;
    private int highlightStart;
    private int highlightLength;
    private int dirtyText = -1;

    void Awake()
    {
        image = GetComponent<Image>();
        label = GetComponentInChildren<TMP_Text>(true);
        if (image != null) idleColor = image.color;
        if (label != null) idleLabel = label.text;

        GetComponent<Button>().onClick.AddListener(Toggle);
    }

    /* True from the press until the line finishes or is stopped. */
    public bool IsReading => speaking != null;

    public void Toggle()
    {
        if (speaking != null) StopReading();
        else ReadAloud();
    }

    public void ReadAloud()
    {
        string text = BuildSpokenText(out int[] starts);
        if (string.IsNullOrWhiteSpace(text)) return;

        speaking = text;
        segmentStarts = starts;
        SetActiveLook(true);

        /* Set state first; only clear it if this line ended. */
        string thisLine = text;
        TextToSpeech.Speak(text, OnWord, () =>
        {
            if (speaking == thisLine) Finish();
        });
    }

    void StopReading()
    {
        if (speaking == null) return;
        Finish();
        TextToSpeech.Stop();
    }

    void Finish()
    {
        speaking = null;
        segmentStarts = null;
        highlightText = -1;
        SetActiveLook(false);
    }

    void SetActiveLook(bool active)
    {
        if (image != null) image.color = active ? activeColor : idleColor;
        if (label != null) label.text = active && !string.IsNullOrEmpty(stopLabel) ? stopLabel : idleLabel;
    }

    void Update()
    {
        if (speaking != null && BuildSpokenText(out _) != speaking)
            StopReading();
    }

    void OnDisable()
    {
        StopReading();
    }

    /* Join texts the same way as the bake. */
    string BuildSpokenText(out int[] starts)
    {
        string[] parts = new string[texts.Length];
        for (int i = 0; i < texts.Length; i++)
        {
            TMP_Text t = texts[i];
            parts[i] = t != null && t.gameObject.activeInHierarchy ? t.text : null;
        }

        starts = new int[texts.Length];
        return TextToSpeech.Compose(parts, starts);
    }

    /* WORD HIGHLIGHT */
    void OnWord(int start, int length)
    {
        if (speaking == null || segmentStarts == null) return;

        /* Find which text this character range falls in. */
        for (int i = texts.Length - 1; i >= 0; i--)
        {
            if (segmentStarts[i] < 0 || start < segmentStarts[i]) continue;

            highlightText = i;
            highlightStart = start - segmentStarts[i];
            highlightLength = length;
            return;
        }
    }

    /* Highlights the spoken word by recoloring vertices, every frame. */
    void LateUpdate()
    {
        /* Restore normal colors on a text that lost its highlight. */
        if (dirtyText >= 0 && dirtyText != highlightText)
        {
            if (texts[dirtyText] != null) texts[dirtyText].ForceMeshUpdate();
            dirtyText = -1;
        }

        if (highlightText < 0) return;

        TMP_Text t = texts[highlightText];
        if (t == null || !t.isActiveAndEnabled) return;

        t.ForceMeshUpdate();
        TMP_TextInfo info = t.textInfo;
        Color32 color = wordHighlightColor;

        int end = Mathf.Min(highlightStart + highlightLength, info.characterCount);
        for (int c = Mathf.Max(highlightStart, 0); c < end; c++)
        {
            TMP_CharacterInfo ch = info.characterInfo[c];
            if (!ch.isVisible) continue;

            Color32[] colors = info.meshInfo[ch.materialReferenceIndex].colors32;
            int v = ch.vertexIndex;
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = color;
        }

        t.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        dirtyText = highlightText;
    }
}
