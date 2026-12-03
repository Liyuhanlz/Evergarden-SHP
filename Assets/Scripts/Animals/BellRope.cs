using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

/* Bell rope handle: grab and pull or shake it to ring the FarmBell. */
[RequireComponent(typeof(XRSimpleInteractable))]
public class BellRope : MonoBehaviour
{
    public Transform ropeTop;

    [Tooltip("Cylinder stretched between Rope Top and this handle")]
    public Transform ropeVisual;

    [Tooltip("Rope thickness in meters")]
    public float ropeThickness = 0.025f;

    [Tooltip("How far (m) the handle can be pulled away from where it hangs")]
    public float maxStretch = 0.35f;

    [Tooltip("Pull the handle this far down (m) to ring")]
    public float pullDistance = 0.12f;

    [Tooltip("Or swing it this far sideways (m) to ring")]
    public float shakeDistance = 0.18f;

    [Tooltip("How quickly the handle drops back to hanging straight once let go")]
    public float returnSpeed = 8f;

    [Tooltip("Fires each time the rope is pulled or shaken hard enough to ring")]
    public UnityEvent onPulled;

    /* How far the handle is pulled from rest, used to lean the bell. */
    public Vector3 Displacement => holder != null ? transform.position - PullRestPosition : Vector3.zero;

    /* Rest position of the handle, under the rope top. */
    Vector3 HangPosition => ropeTop.position + Vector3.down * ropeLength;

    /* Measure pulls from the fixed post so the bell's swing doesn't re-ring it. */
    Vector3 PullRestPosition => transform.parent != null ? transform.parent.TransformPoint(restLocal) : restLocal;

    private XRSimpleInteractable interactable;
    private IXRSelectInteractor holder;
    private Vector3 grabOffset;
    private float ropeLength;
    private Vector3 restLocal;

    /* Must come back near rest between rings, so one long pull rings once. */
    private bool armed = true;

    void Awake()
    {
        ropeLength = Vector3.Distance(ropeTop.position, transform.position);
        restLocal = transform.parent != null ? transform.parent.InverseTransformPoint(transform.position) : transform.position;

        interactable = GetComponent<XRSimpleInteractable>();
        interactable.selectEntered.AddListener(OnGrab);
        interactable.selectExited.AddListener(OnRelease);
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        holder = args.interactorObject;
        armed = true;

        /* Follow the hand relative to where it grabbed. */
        grabOffset = transform.position - HandPosition();
    }

    void OnRelease(SelectExitEventArgs args)
    {
        if (args.interactorObject == holder) holder = null;
    }

    void Update()
    {
        if (holder == null)
        {
            transform.position = Vector3.Lerp(transform.position, HangPosition, 1f - Mathf.Exp(-returnSpeed * Time.deltaTime));
            return;
        }

        Vector3 rest = PullRestPosition;
        transform.position = rest + Vector3.ClampMagnitude(HandPosition() + grabOffset - rest, maxStretch);

        Vector3 d = transform.position - rest;
        float down = -d.y;
        float sideways = new Vector2(d.x, d.z).magnitude;

        if (armed && (down >= pullDistance || sideways >= shakeDistance))
        {
            armed = false;
            onPulled?.Invoke();
        }
        else if (!armed && d.magnitude < pullDistance * 0.4f)
        {
            armed = true;
        }
    }

    void LateUpdate()
    {
        if (ropeVisual == null) return;

        Vector3 top = ropeTop.position;
        Vector3 bottom = transform.position;
        Vector3 span = bottom - top;
        if (span.sqrMagnitude < 0.0001f) return;

        /* Unity's cylinder is 2 units tall, centered on its pivot. */
        ropeVisual.position = (top + bottom) * 0.5f;
        ropeVisual.rotation = Quaternion.FromToRotation(Vector3.up, span);
        ropeVisual.localScale = new Vector3(ropeThickness, span.magnitude * 0.5f, ropeThickness);
    }

    Vector3 HandPosition()
    {
        return holder.GetAttachTransform(interactable).position;
    }
}
