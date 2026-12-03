using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

/* A single fruit on a crop: grabbing it picks it into the inventory.
   Only one fruit per hand at a time. */
[RequireComponent(typeof(XRGrabInteractable))]
public class PickableFruit : MonoBehaviour, IXRSelectFilter
{
    [Header("Haptics")]
    [Range(0f, 1f)] public float hapticAmplitude = 0.6f;
    public float hapticDuration = 0.12f;

    /* Set by Farmland when it spawns the stage this fruit belongs to */
    [HideInInspector] public Farmland owner;

    private XRGrabInteractable grab;
    private bool picked;
    private Object holdingHand;

    /* Which fruit each hand (controller) is currently holding */
    private static readonly Dictionary<Object, PickableFruit> heldByHand = new Dictionary<Object, PickableFruit>();

    /* Don't collide with the player's body. */
    private static CharacterController playerBody;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        grab.selectEntered.AddListener(OnGrabbed);
        grab.selectExited.AddListener(OnReleased);
        grab.selectFilters.Add(this);
    }

    void Start()
    {
        if (playerBody == null)
        {
            Unity.XR.CoreUtils.XROrigin origin = FindObjectOfType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null) playerBody = origin.GetComponent<CharacterController>();
        }

        if (playerBody != null)
            foreach (Collider c in GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(c, playerBody);
    }

    void OnDestroy()
    {
        ReleaseHand();
        if (grab == null) return;
        grab.selectEntered.RemoveListener(OnGrabbed);
        grab.selectExited.RemoveListener(OnReleased);
    }

    void OnGrabbed(SelectEnterEventArgs args)
    {
        /* Sockets never pick fruit -- only the player's own hand/ray */
        if (picked || args.interactorObject is XRSocketInteractor) return;
        picked = true;
        holdingHand = HandOf(args.interactorObject);
        heldByHand[holdingHand] = this;

        if (args.interactorObject is XRBaseControllerInteractor controllerInteractor)
            controllerInteractor.SendHapticImpulse(hapticAmplitude, hapticDuration);

        /* Detach from the plant. */
        transform.SetParent(null, true);

        /* No collisions while held. */
        foreach (Collider c in GetComponentsInChildren<Collider>())
            c.isTrigger = true;

        GameSfx.Play(GameSfx.Kind.Harvest, transform.position);
        if (owner != null) owner.PickFruit(this);
    }

    void OnReleased(SelectExitEventArgs args)
    {
        if (!picked) return;
        ReleaseHand();
        Destroy(gameObject);
    }

    void ReleaseHand()
    {
        if (holdingHand != null && heldByHand.TryGetValue(holdingHand, out PickableFruit f) && f == this)
            heldByHand.Remove(holdingHand);
        holdingHand = null;
    }

    /* The controller this interactor belongs to. */
    static Object HandOf(IXRInteractor interactor)
    {
        Transform t = interactor.transform;
        XRBaseController controller = t.GetComponentInParent<XRBaseController>();
        return controller != null ? controller : (Object)t;
    }

    /* Select filter: a hand can only hold one fruit. */
    public bool canProcess => isActiveAndEnabled;

    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
    {
        if (interactor is XRSocketInteractor) return false;

        Object hand = HandOf(interactor);
        if (heldByHand.TryGetValue(hand, out PickableFruit held) && held != null && held != this)
            return false;

        /* A ray shouldn't snatch a fruit while the same hand is touching one */
        if (!picked && !(interactor is XRDirectInteractor) && hand is Component handComponent)
        {
            foreach (XRDirectInteractor direct in handComponent.GetComponentsInChildren<XRDirectInteractor>())
                foreach (IXRHoverInteractable hovered in direct.interactablesHovered)
                    if (hovered is Component c && c.GetComponent<PickableFruit>() != null)
                        return false;
        }

        return true;
    }
}
