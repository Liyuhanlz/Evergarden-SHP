using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.Events;

/* Shows a prompt when the player looks at this object, and fires
   onInteractPressed when A is pressed. Several objects can share one prompt. */
public class GazeInteractable : MonoBehaviour
{
    [Header("Gaze Detection")]
    [Tooltip("Max distance from the player's head at which this becomes interactable")]
    public float range = 4f;

    [Tooltip("Max angle (degrees) between the player's look direction and this object for the prompt to appear")]
    public float maxGazeAngle = 35f;

    [Tooltip("Extra angle (degrees) beyond Max Gaze Angle before the prompt disappears again -- gives forgiveness so small head movements don't instantly dismiss it")]
    public float gazeAngleHysteresis = 15f;

    [Tooltip("Drag the player's camera here -- defaults to Camera.main if left empty")]
    public Transform playerCamera;

    [Tooltip("Optional -- for big objects (e.g. a cow). Looking anywhere on this collider counts as " +
             "looking at it, and range/angle are measured to its center instead of this object's pivot")]
    public Collider gazeCollider;

    [Header("Prompt")]
    public Canvas promptCanvas;

    [Tooltip("World-space offset from this object's current position where the prompt floats. Tracked every frame -- keeps the prompt correctly placed even if this object moves (e.g. grabbed, or auto-socketed into a holder at scene start)")]
    public Vector3 promptOffset = new Vector3(0f, 0.4f, 0f);

    [Tooltip("Optional -- if set, the prompt floats exactly at this transform instead of at Prompt " +
             "Offset. Use a child of the object (e.g. an empty on top of a building) so the prompt " +
             "follows it when the object is moved, rotated or rescaled")]
    public Transform promptAnchor;

    [Tooltip("Keep the prompt facing the player. Recommended for anything that can be approached from more than one side (most grabbable props)")]
    public bool billboardPrompt = true;

    [Header("Events")]
    [Tooltip("Fires when the player presses the right-hand A button while this is being gazed at")]
    public UnityEvent onInteractPressed;

    [Tooltip("Fires every frame this instance owns the shared Prompt Canvas (including the frame " +
             "it first claims it). A listener can use this to refresh the canvas's contents (e.g. " +
             "retext a shared status display) right before it becomes visible to the player.")]
    public UnityEvent onCanvasClaimed;

    public bool IsGazedAt { get; private set; }
    float currentGazeAngle;

    /* Which GazeInteractable currently controls each shared canvas. */
    static readonly Dictionary<Canvas, GazeInteractable> promptOwners = new Dictionary<Canvas, GazeInteractable>();

    /* Every live instance, so the most directly gazed one wins a shared canvas. */
    static readonly List<GazeInteractable> allInstances = new List<GazeInteractable>();

    ButtonEdge aButton;

    /* Optional; hides the grab prompt while a hand holds it. */
    XRGrabInteractable grabInteractable;

    void Awake()
    {
        if (promptCanvas != null) promptCanvas.gameObject.SetActive(false);
        if (playerCamera == null && Camera.main != null) playerCamera = Camera.main.transform;
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    void OnEnable()
    {
        allInstances.Add(this);
    }

    void OnDisable()
    {
        allInstances.Remove(this);
        IsGazedAt = false;

        if (promptCanvas != null && promptOwners.TryGetValue(promptCanvas, out var owner) && owner == this)
        {
            promptOwners.Remove(promptCanvas);
            promptCanvas.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        UpdateGazeState();
        HandleInteractInput();
    }

    void LateUpdate()
    {
        ClaimOrReleaseSharedCanvas();
    }

    void UpdateGazeState()
    {
        if (playerCamera == null || IsHeldByHand())
        {
            IsGazedAt = false;
            return;
        }

        Vector3 target = gazeCollider != null ? gazeCollider.bounds.center : transform.position;
        Vector3 toTarget = target - playerCamera.position;
        float distance = toTarget.magnitude;
        currentGazeAngle = Vector3.Angle(playerCamera.forward, toTarget);

        /* Looking straight at any part of it is as direct as it gets. */
        if (gazeCollider != null &&
            gazeCollider.Raycast(new Ray(playerCamera.position, playerCamera.forward), out RaycastHit hit, range))
        {
            distance = hit.distance;
            currentGazeAngle = 0f;
        }

        /* Wider angle to hide than to show, to stop flicker. */
        float activeThreshold = IsGazedAt ? maxGazeAngle + gazeAngleHysteresis : maxGazeAngle;

        bool inRange = distance <= range;
        IsGazedAt = inRange && currentGazeAngle <= activeThreshold;
    }

    /* Runs after every instance's Update, so gaze values are final. */
    void ClaimOrReleaseSharedCanvas()
    {
        if (promptCanvas == null) return;

        bool amBestCandidate = IsGazedAt && IsMostDirectlyGazedAt();

        if (amBestCandidate)
        {
            promptOwners[promptCanvas] = this;
            promptCanvas.gameObject.SetActive(true);
            PositionPrompt();
            onCanvasClaimed?.Invoke();
        }
        else if (promptOwners.TryGetValue(promptCanvas, out var owner) && owner == this)
        {
            promptOwners.Remove(promptCanvas);
            promptCanvas.gameObject.SetActive(false);
        }
    }

    bool IsMostDirectlyGazedAt()
    {
        foreach (var other in allInstances)
        {
            if (other == this || other.promptCanvas != promptCanvas) continue;
            if (other.IsGazedAt && other.currentGazeAngle < currentGazeAngle)
                return false;
        }
        return true;
    }

    /* Follow the object's current position. */
    void PositionPrompt()
    {
        promptCanvas.transform.position = promptAnchor != null
            ? promptAnchor.position
            : transform.position + promptOffset;

        if (billboardPrompt && playerCamera != null)
        {
            /* Face the canvas front toward the player. */
            Vector3 dir = promptCanvas.transform.position - playerCamera.position;
            dir.y = 0f;
            if (dir != Vector3.zero)
                promptCanvas.transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    /* Read the button every frame so the press state never goes stale. */
    void HandleInteractInput()
    {
        if (aButton.Pressed(XRNode.RightHand, CommonUsages.primaryButton) && IsGazedAt)
            onInteractPressed?.Invoke();
    }

    /* True while a hand (not the rack socket) holds this. */
    bool IsHeldByHand()
    {
        if (grabInteractable == null) return false;

        foreach (var interactor in grabInteractable.interactorsSelecting)
            if (!(interactor is XRSocketInteractor)) return true;

        return false;
    }
}
