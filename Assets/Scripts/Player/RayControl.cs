using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

/* Hides the ray and stops it grabbing while this hand holds something. */
[RequireComponent(typeof(XRRayInteractor))]
public class RayControl : MonoBehaviour
{
    [Tooltip("Assign the trigger action used for ray grabbing " +
             "(XRI RightHand Interaction/Select or whichever hand this ray is on)")]
    public InputActionProperty grabTriggerAction;

    [Tooltip("The same hand's direct (grip) interactor -- found on the controller if left empty")]
    public XRDirectInteractor handInteractor;

    private XRRayInteractor rayInteractor;
    private XRInteractorLineVisual lineVisual;
    private LineRenderer lineRenderer;

    void Awake()
    {
        rayInteractor = GetComponent<XRRayInteractor>();
        lineVisual = GetComponent<XRInteractorLineVisual>();
        lineRenderer = GetComponent<LineRenderer>();

        if (handInteractor == null)
        {
            XRBaseController controller = GetComponentInParent<XRBaseController>();
            if (controller != null) handInteractor = controller.GetComponentInChildren<XRDirectInteractor>(true);
        }
    }

    void Update()
    {
        bool triggerHeld = grabTriggerAction.action != null &&
                           grabTriggerAction.action.IsPressed();

        bool rayHolding = rayInteractor.interactablesSelected.Count > 0;
        bool handHolding = handInteractor != null && handInteractor.hasSelection;

        /* Block new selections while something is already held. */
        rayInteractor.allowSelect = !(triggerHeld && rayHolding) && !handHolding;
        rayInteractor.allowHover = !handHolding;

        /* Holding anything with this hand: no ray line. */
        bool showLine = !rayHolding && !handHolding;
        if (lineVisual != null && lineVisual.enabled != showLine) lineVisual.enabled = showLine;
        if (lineRenderer != null && !showLine && lineRenderer.enabled) lineRenderer.enabled = false;
    }
}
