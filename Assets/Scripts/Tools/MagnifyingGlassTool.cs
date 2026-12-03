using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/* Tracks whether the player is holding the Magnifying Glass (not the rack socket). */
[RequireComponent(typeof(XRGrabInteractable))]
public class MagnifyingGlassTool : MonoBehaviour
{
    [Tooltip("True only while a real hand -- not the tool rack's socket -- is holding this")]
    public static bool IsEquipped { get; private set; }

    /* Where the look ray starts while held, or null. */
    public static Transform AimFrom { get; private set; }

    private XRGrabInteractable grabInteractable;

    void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    void OnEnable()
    {
        grabInteractable.selectEntered.AddListener(OnGrab);
        grabInteractable.selectExited.AddListener(OnRelease);
    }

    void OnDisable()
    {
        grabInteractable.selectEntered.RemoveListener(OnGrab);
        grabInteractable.selectExited.RemoveListener(OnRelease);

        /* Clear IsEquipped if disabled while held. */
        IsEquipped = false;
        AimFrom = null;
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor) return;
        IsEquipped = true;

        Transform holder = args.interactorObject.transform;
        XRBaseController controller = holder.GetComponentInParent<XRBaseController>();
        AimFrom = controller != null ? controller.transform : holder;
        if (controller != null)
            foreach (XRRayInteractor ray in controller.GetComponentsInChildren<XRRayInteractor>())
                if (ray.GetComponent<XRInteractorLineVisual>() != null) { AimFrom = ray.transform; break; }
    }

    void OnRelease(SelectExitEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor) return;
        IsEquipped = false;
        AimFrom = null;
    }
}
