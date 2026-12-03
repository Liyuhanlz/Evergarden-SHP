using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class SeedBag : MonoBehaviour
{
    [Header("References")]
    public ParticleSystem seedParticles;

    [Header("Crop Data")]
    [Tooltip("Which crop this bag currently pours -- reconfigurable from the backpack's Seeds tab " +
             "(see SeedPickerUI), no need to be holding the bag.")]
    public CropData seedData;

    [Header("Tilt Settings")]
    [Tooltip("Minimum lean from upright (degrees, in ANY direction) to start pouring")]
    public float tiltMin = 50f;

    [Tooltip("Maximum lean from upright (degrees) to keep pouring -- 180 is fully upside down")]
    public float tiltMax = 180f;

    /* The single seed bag in the scene. */
    public static SeedBag Instance { get; private set; }

    private XRGrabInteractable grabInteractable;
    private bool isHeld = false;

    /* Mouth shape, so seeds pour from whichever edge is lowest. */
    private Vector3 mouthCenterLocal;
    private float mouthRadius;
    private float emitDownward;
    private float emitOutward;

    void Awake()
    {
        Instance = this;
        grabInteractable = GetComponent<XRGrabInteractable>();
        CacheMouthShape();
    }

    void CacheMouthShape()
    {
        if (seedParticles == null) return;

        Vector3 pos = transform.InverseTransformPoint(seedParticles.transform.position);
        Vector3 dir = transform.InverseTransformDirection(seedParticles.transform.forward);

        Vector3 outward = new Vector3(dir.x, 0f, dir.z).normalized;
        mouthRadius = Vector3.Dot(new Vector3(pos.x, 0f, pos.z), outward);
        mouthCenterLocal = pos - outward * mouthRadius;
        emitOutward = new Vector2(dir.x, dir.z).magnitude;
        emitDownward = dir.y;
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
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        /* Being held by the rack's socket doesn't count as held. */
        if (args.interactorObject is XRSocketInteractor) return;

        isHeld = true;
    }

    void OnRelease(SelectExitEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor) return;

        isHeld = false;
    }

    void Update()
    {
        /* Tilt from upright in any direction. */
        float tilt = Vector3.Angle(transform.up, Vector3.up);

        bool hasSeeds = seedData != null && SeedInventory.Instance != null && SeedInventory.Instance.GetCount(seedData) > 0;
        bool shouldPour = isHeld && hasSeeds && tilt > tiltMin && tilt <= tiltMax;

        if (shouldPour)
        {
            AimAtLowestEdge();

            if (!seedParticles.isPlaying)
            {
                seedParticles.Play();
            }
        }
        else
        {
            if (seedParticles.isPlaying)
            {
                seedParticles.Stop();
            }
        }
    }

    /* Moves the emitter to the lowest edge of the mouth. */
    void AimAtLowestEdge()
    {
        Vector3 downLocal = transform.InverseTransformDirection(Vector3.down);
        Vector3 downhill = new Vector3(downLocal.x, 0f, downLocal.z);
        /* upside down -- any edge will do */
        if (downhill.sqrMagnitude < 0.0001f) return;
        downhill.Normalize();

        Transform emitter = seedParticles.transform;
        emitter.position = transform.TransformPoint(mouthCenterLocal + downhill * mouthRadius);

        Vector3 dirLocal = downhill * emitOutward + Vector3.up * emitDownward;
        emitter.rotation = Quaternion.LookRotation(transform.TransformDirection(dirLocal), transform.up);
    }
}
