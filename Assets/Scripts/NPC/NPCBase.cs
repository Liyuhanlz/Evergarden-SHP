using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using TMPro;

/* Base class for NPCs: movement, facing, animation, player range and speech
   bubble. Subclasses implement the OnXxx() hooks. */
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public abstract class NPCBase : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Drag the player's XR Origin (or root) Transform here")]
    public Transform playerTransform;

    [Header("Movement")]
    [Tooltip("How close the NPC gets to a destination before it's considered arrived")]
    public float arrivalDistance = 1.5f;

    [Tooltip("How fast the NPC turns to face a target")]
    public float turnSpeed = 5f;

    [Header("Player Detection")]
    [Tooltip("Distance at which the NPC considers the player 'in range'")]
    public float playerDetectionRadius = 3f;

    [Header("Speech Bubble (child of this NPC)")]
    [Tooltip("Drag this NPC's own speech bubble Canvas here -- it should be a child of this GameObject, positioned near its head")]
    public Canvas speechBubbleCanvas;
    public TMP_Text speechBubbleText;

    [Tooltip("How long the pop-in scale animation takes, in seconds")]
    public float bubblePopDuration = 0.2f;

    [Tooltip("Shrink/grow the bubble around each line, so a short line gets a small bubble")]
    public bool fitBubbleToText = true;
    [Tooltip("Widest a line may get before wrapping, in the text's own units")]
    public float bubbleMaxTextWidth = 220f;
    [Tooltip("Space around the text inside the bubble, in canvas units")]
    public float bubblePadding = 5f;

    protected NavMeshAgent agent;
    protected Animator animator;
    protected bool isTalking = false;

    bool playerInRange = false;
    Vector3 speechBubbleBaseScale;
    Coroutine bubblePopRoutine;

    protected virtual void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();

        if (speechBubbleCanvas != null)
        {
            speechBubbleBaseScale = speechBubbleCanvas.transform.localScale;
            speechBubbleCanvas.gameObject.SetActive(false);
        }
    }

    protected virtual void Update()
    {
        UpdateAnimator();
        CheckPlayerRange();
        BillboardSpeechBubble();
    }

    /* MOVEMENT HELPERS -- call these from subclasses */
    protected void MoveTo(Vector3 destination)
    {
        agent.SetDestination(destination);
    }

    protected bool HasArrived(Vector3 destination)
    {
        return Vector3.Distance(transform.position, destination) <= arrivalDistance;
    }

    protected void StopMoving()
    {
        agent.ResetPath();
    }

    protected void FaceTarget(Transform target)
    {
        if (target == null) return;

        Vector3 dir = target.position - transform.position;
        dir.y = 0f;
        if (dir == Vector3.zero) return;

        Quaternion lookRot = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * turnSpeed);
    }

    /* ANIMATION */
    void UpdateAnimator()
    {
        if (animator == null) return;

        animator.SetBool("IsMoving", agent.velocity.magnitude > 0.05f);
        animator.SetBool("IsTalking", isTalking);
    }

    /* DIALOGUE -- routes through the DialogueManager singleton */
    protected void StartDialogue(string[] lines)
    {
        isTalking = true;

        if (DialogueManager.Instance != null)
            DialogueManager.Instance.StartDialogueLines(this, lines, HandleDialogueComplete);
        else
        {
            Debug.LogWarning($"[{name}] No DialogueManager in scene -- skipping dialogue.");
            HandleDialogueComplete();
        }
    }

    void HandleDialogueComplete()
    {
        isTalking = false;
        OnDialogueComplete();
    }

    /* SPEECH BUBBLE -- this NPC's own child object, called by DialogueManager */
    public void ShowSpeechBubbleLine(string line)
    {
        if (speechBubbleCanvas == null) return;

        if (speechBubbleText != null) speechBubbleText.text = line;
        speechBubbleCanvas.gameObject.SetActive(true);
        FitBubble(line);

        if (bubblePopRoutine != null) StopCoroutine(bubblePopRoutine);
        bubblePopRoutine = StartCoroutine(BubblePopRoutine());
    }

    /* Sizes the bubble to fit the line. */
    void FitBubble(string line)
    {
        if (!fitBubbleToText || speechBubbleText == null) return;

        RectTransform bubble = speechBubbleCanvas.GetComponent<RectTransform>();
        RectTransform text = speechBubbleText.rectTransform;

        Vector2 pref = speechBubbleText.GetPreferredValues(line, bubbleMaxTextWidth, 0f);
        pref.x = Mathf.Min(pref.x, bubbleMaxTextWidth);
        text.sizeDelta = pref;
        text.anchoredPosition = Vector2.zero;

        float s = text.localScale.x;
        bubble.sizeDelta = new Vector2(pref.x * s + bubblePadding * 2f, pref.y * text.localScale.y + bubblePadding * 2f);
    }

    public void HideSpeechBubble()
    {
        if (speechBubbleCanvas != null)
            speechBubbleCanvas.gameObject.SetActive(false);
    }

    void BillboardSpeechBubble()
    {
        if (speechBubbleCanvas == null || !speechBubbleCanvas.gameObject.activeSelf) return;
        if (playerTransform == null) return;

        Vector3 dir = speechBubbleCanvas.transform.position - playerTransform.position;
        dir.y = 0f;
        /* Face the canvas front toward the player. */
        if (dir != Vector3.zero)
            speechBubbleCanvas.transform.rotation = Quaternion.LookRotation(dir);
    }

    /* Pop-in scale (easeOutBack). */
    IEnumerator BubblePopRoutine()
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;

        Transform bubble = speechBubbleCanvas.transform;
        float t = 0f;

        while (t < bubblePopDuration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / bubblePopDuration);
            float eased = 1f + c3 * Mathf.Pow(p - 1f, 3f) + c1 * Mathf.Pow(p - 1f, 2f);

            bubble.localScale = speechBubbleBaseScale * eased;
            yield return null;
        }

        bubble.localScale = speechBubbleBaseScale;
    }

    /* PLAYER RANGE DETECTION */
    void CheckPlayerRange()
    {
        if (playerTransform == null) return;

        float dist = Vector3.Distance(transform.position, playerTransform.position);
        bool nowInRange = dist <= playerDetectionRadius;

        if (nowInRange && !playerInRange)
        {
            playerInRange = true;
            OnPlayerEnterRange();
        }
        else if (!nowInRange && playerInRange)
        {
            playerInRange = false;
            OnPlayerExitRange();
        }
    }

    /* HOOKS -- override in subclasses, base does nothing */
    protected virtual void OnDialogueComplete() { }
    protected virtual void OnPlayerEnterRange() { }
    protected virtual void OnPlayerExitRange() { }

    /* Called by the calendar system (GameClock/FarmManager) when a new day starts. */
    public virtual void OnNewDay() { }
}
