using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

/* Room door: pull it open or walk through the doorway to fade out and step
   outside. Locked while the start menu is up. */
[RequireComponent(typeof(SwingDoor))]
public class RoomDoorExit : MonoBehaviour
{
    [Tooltip("Where the player ends up outside, facing this transform's blue Z axis")]
    public Transform destination;

    [Tooltip("How far open (0-1) the door must be pulled before the player goes through")]
    [Range(0.1f, 1f)]
    public float exitOpenness = 0.45f;

    [Tooltip("While locked the door can't be grabbed (start menu still up)")]
    public bool locked;

    [Header("Prompt")]
    public GameObject prompt;
    [Tooltip("Prompt shows when the player's head is this close")]
    public float promptRange = 2.8f;

    public string fadeMessage = "";

    [Tooltip("The cat comes out with the player (it's in the home room with them)")]
    public bool bringCat = true;

    [Tooltip("Only go through when the player pulled it open -- not when it swings open by itself " +
             "(the barn's doors open on their own to let a milked cow out)")]
    public bool onlyWhenPulled = false;

    [Tooltip("Fired once the player is outside (StartMenu uses it to start the day)")]
    public UnityEvent onExited;

    [Header("Walking Through")]
    [Tooltip("Walking out through the doorway also takes the player outside -- e.g. a door pulled only " +
             "part way open (pulling with the ray from across the room hardly turns it) and then walked through")]
    public bool exitWhenWalkedThrough = true;

    SwingDoor door;
    XRSimpleInteractable interactable;
    Transform head;
    bool busy;

    /* Doorway centre, outward normal, direction along the wall and half width. */
    Vector3 doorwayCenter;
    Vector3 outward;
    Vector3 along;
    float halfWidth;
    bool haveDoorway;

    void Awake()
    {
        door = GetComponent<SwingDoor>();
        interactable = GetComponent<XRSimpleInteractable>();
        MeasureDoorway();
    }

    /* Measure the doorway while the door is shut. */
    void MeasureDoorway()
    {
        Renderer[] rends = GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        foreach (Renderer r in rends) b.Encapsulate(r.bounds);

        Vector3 r1 = transform.right; r1.y = 0f; r1.Normalize();
        Vector3 f1 = transform.forward; f1.y = 0f; f1.Normalize();
        float alongRight = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(r1.x), 0f, Mathf.Abs(r1.z))));
        float alongFwd = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(f1.x), 0f, Mathf.Abs(f1.z))));
        outward = alongRight < alongFwd ? r1 : f1;
        along = Vector3.Cross(Vector3.up, outward);
        halfWidth = Mathf.Max(alongRight, alongFwd) * 0.5f;
        doorwayCenter = b.center;

        Bounds room = new Bounds(transform.root.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in transform.root.GetComponentsInChildren<Renderer>())
        {
            if (r.transform.IsChildOf(transform)) continue;
            if (!any) { room = r.bounds; any = true; }
            else room.Encapsulate(r.bounds);
        }
        if (Vector3.Dot(room.center - doorwayCenter, outward) > 0f) outward = -outward;
        haveDoorway = true;
    }

    /* The player's head went through the doorway or stepped off the floor. */
    bool WalkedOut()
    {
        if (!exitWhenWalkedThrough || head == null) return false;

        Vector3 h = head.position;
        if (haveDoorway)
        {
            Vector3 d = h - doorwayCenter;
            float outDist = Vector3.Dot(d, outward);
            float side = Mathf.Abs(Vector3.Dot(d, along));
            if (outDist > 0.15f && outDist < 2f && side < halfWidth + 0.4f && Mathf.Abs(d.y) < 2.5f)
                return true;
        }

        Vector3 flat = h - transform.position; flat.y = 0f;
        if (flat.magnitude < 3f && h.y < transform.position.y + 3f &&
            !Physics.Raycast(h, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
            return true;

        return false;
    }

    void Update()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;

        if (interactable != null && interactable.enabled == locked)
            interactable.enabled = !locked;

        if (prompt != null)
        {
            bool show = !locked && !busy && head != null && !door.IsHeld &&
                        Vector3.Distance(head.position, transform.position) <= promptRange;
            if (prompt.activeSelf != show) prompt.SetActive(show);
            if (show)
            {
                Vector3 away = prompt.transform.position - head.position;
                away.y = 0f;
                if (away.sqrMagnitude > 0.001f) prompt.transform.rotation = Quaternion.LookRotation(away);
            }
        }

        if (!locked && !busy && destination != null &&
            ((door.Openness >= exitOpenness && (!onlyWhenPulled || door.IsHeld)) || WalkedOut()))
            StartCoroutine(GoOutside());
    }

    IEnumerator GoOutside()
    {
        busy = true;
        if (MenuManager.Instance != null) MenuManager.Instance.CloseAllMenus();

        /* Hold the player still during the fade. */
        LocomotionLock.Lock(this, ShopInteractionController.Instance != null
            ? ShopInteractionController.Instance.locomotionProvidersToDisable : null);
        CharacterController cc = head != null ? head.GetComponentInParent<CharacterController>() : null;
        if (cc != null) cc.enabled = false;

        yield return ScreenFader.Out(fadeMessage);

        /* Release the handle first. */
        if (interactable != null && interactable.isSelected && interactable.interactionManager != null)
            interactable.interactionManager.CancelInteractableSelection((IXRSelectInteractable)interactable);

        HouseDoor.MovePlayer(destination);
        if (cc != null) cc.enabled = true;
        LocomotionLock.Unlock(this);
        if (bringCat) HouseDoor.BringCat(destination, false);
        yield return null;
        door.SwingTo(false);

        yield return ScreenFader.In();
        busy = false;
        onExited?.Invoke();
    }
}
