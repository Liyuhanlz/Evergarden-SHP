using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

/* Returns this tool to its rack socket whenever the Tool tab opens, unless it's held. */
[RequireComponent(typeof(XRGrabInteractable))]
public class ReturnToRackOnDrop : MonoBehaviour
{
    [Tooltip("This tool's own socket -- where it snaps back to")]
    public XRSocketInteractor homeSocket;

    private static readonly List<ReturnToRackOnDrop> AllInstances = new List<ReturnToRackOnDrop>();

    private XRGrabInteractable grabInteractable;
    private Rigidbody rb;

    void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
        rb = GetComponent<Rigidbody>();

        /* Only accept this tool in its socket. */
        if (homeSocket != null)
        {
            var onlyMe = new OnlyThisInteractable(grabInteractable);
            homeSocket.hoverFilters.Add(onlyMe);
            homeSocket.selectFilters.Add(onlyMe);
        }
    }

    class OnlyThisInteractable : IXRHoverFilter, IXRSelectFilter
    {
        readonly XRGrabInteractable owner;
        public OnlyThisInteractable(XRGrabInteractable owner) { this.owner = owner; }
        public bool canProcess => owner != null;
        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable) => (Object)interactable == owner;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => (Object)interactable == owner;
    }

    void OnEnable() => AllInstances.Add(this);
    void OnDisable() => AllInstances.Remove(this);

    /* Called by MenuManager.SetInventoryTab whenever the Tool tab is opened. */
    public static void ReturnAllNow()
    {
        foreach (ReturnToRackOnDrop t in AllInstances)
            t.ReturnIfNotHeld();
    }

    void ReturnIfNotHeld()
    {
        if (homeSocket == null) return;

        /* Already seated correctly, so leave it alone. */
        foreach (var interactor in grabInteractable.interactorsSelecting)
            if ((Object)interactor == homeSocket) return;

        /* Don't return a tool a hand is holding. */
        foreach (var interactor in grabInteractable.interactorsSelecting)
            if (!(interactor is XRSocketInteractor)) return;

        /* Not seated, or in the wrong socket. */
        if (grabInteractable.isSelected)
        {
            var manager = grabInteractable.interactionManager;
            if (manager != null)
            {
                try { manager.CancelInteractableSelection(grabInteractable); }
                catch { /* best-effort -- still proceed to force the position below */ }
            }
        }

        Transform target = homeSocket.attachTransform != null ? homeSocket.attachTransform : homeSocket.transform;
        transform.SetPositionAndRotation(target.position, target.rotation);

        if (rb != null)
        {
            /* Move the Rigidbody too so it doesn't snap back. */
            rb.position = target.position;
            rb.rotation = target.rotation;
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        /* Select it into the socket directly. */
        var interactionManager = grabInteractable.interactionManager;
        if (interactionManager != null && !grabInteractable.isSelected)
            interactionManager.SelectEnter((IXRSelectInteractor)homeSocket, (IXRSelectInteractable)grabInteractable);
    }
}
