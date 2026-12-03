using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/* The barn's milking stall: moves the cow and player here for milking,
   then sends the cow back out to pasture. */
public class MilkingStall : MonoBehaviour
{
    [Header("Layout")]
    public Transform cowSpot;
    public Transform stoolView;
    public Transform standPoint;
    public Transform rhythmUIPoint;

    [Tooltip("Where she walks out after milking: aisle behind the stall, doorway, then out on the NavMesh")]
    public List<Transform> exitPath = new List<Transform>();

    [Tooltip("The barn this stall is in -- its doors swing open for her to walk out")]
    public Barn barn;

    [Tooltip("Doors of the barn interior she walks out through -- they swing open for her, then shut once she's gone")]
    public List<SwingDoor> interiorDoors = new List<SwingDoor>();

    [Tooltip("Seconds the interior doors stay open after she's gone through")]
    public float closeDoorsDelay = 1.5f;

    [Header("Milk Pail")]
    [Tooltip("The milk inside the pail -- hidden when empty, rises as the bucket fills")]
    public Transform milkSurface;

    [Tooltip("Milk Surface's local height when the bucket is just started / full")]
    public Vector2 milkHeightRange = new Vector2(0.05f, 0.3f);

    [Header("Player Rig (empty = copy from ShopInteractionController)")]
    public Transform xrOrigin;
    public Transform playerCamera;
    public CharacterController playerCharacterController;
    public Behaviour[] locomotionProvidersToDisable;

    [Header("Loading Screen")]
    [Tooltip("Seconds the loading screen stays up before fading in")]
    public float loadingHold = 0.8f;

    [Tooltip("Seconds to admire the full bucket before standing up")]
    public float finishDelay = 1.5f;

    [Tooltip("Seconds to glide from the stool up to Stand Point")]
    public float standUpDuration = 1f;

    [Header("References")]
    [Tooltip("Optional -- \"Press B to stand up\" cue shown while seated")]
    public GameObject exitCue;

    public DairyCow Occupant { get; private set; }

    /* Busy from pressing A until the player is back; seated once faded in. */
    public bool IsMilking { get; private set; }
    public bool IsSeated { get; private set; }

    public bool IsFree => !IsMilking;

    /* Someone's being milked at any stall (MenuManager keeps the backpack shut). */
    public static bool AnyBusy { get; private set; }

    private Vector3 savedOriginPos;
    private Quaternion savedOriginRot;

    private ButtonEdge bButton;

    void Awake()
    {
        if (exitCue != null) exitCue.SetActive(false);
        SetMilkLevel(0f);
    }

    void Start()
    {
        ShopInteractionController shop = ShopInteractionController.Instance;
        if (shop != null)
        {
            if (xrOrigin == null) xrOrigin = shop.xrOrigin;
            if (playerCamera == null) playerCamera = shop.playerCamera;
            if (playerCharacterController == null) playerCharacterController = shop.playerCharacterController;
            if (locomotionProvidersToDisable == null || locomotionProvidersToDisable.Length == 0)
                locomotionProvidersToDisable = shop.locomotionProvidersToDisable;
        }
        if (playerCamera == null && Camera.main != null) playerCamera = Camera.main.transform;
    }

    void OnDisable()
    {
        if (IsMilking) { LocomotionLock.Unlock(this); AnyBusy = false; }
    }

    /* Track B every frame so a stale press can't fire on sitting down. */
    void Update()
    {
        if (bButton.Pressed(XRNode.RightHand, CommonUsages.secondaryButton) && IsSeated)
            StandUp();
    }

    /* IN AND OUT */
    public void StartMilking(DairyCow cow)
    {
        if (IsMilking || cow == null || stoolView == null || xrOrigin == null || playerCamera == null) return;
        StartCoroutine(SitDownRoutine(cow));
    }

    /* B: back to the farm, bucket unfinished. */
    public void StandUp()
    {
        if (!IsSeated) return;
        StartCoroutine(GoBackRoutine());
    }

    /* Called by DairyCow when the bucket is full. */
    public void FinishMilking()
    {
        if (!IsSeated) return;
        StartCoroutine(FinishRoutine());
    }

    IEnumerator SitDownRoutine(DairyCow cow)
    {
        IsMilking = true;
        AnyBusy = true;
        Occupant = cow;
        if (MenuManager.Instance != null) MenuManager.Instance.CloseAllMenus();
        LocomotionLock.Lock(this, locomotionProvidersToDisable);

        yield return ScreenFader.Out("Bringing the cow in to the barn for milking...", true);

        Vector3 spot = cowSpot != null ? cowSpot.position : transform.position;
        Quaternion facing = cowSpot != null ? cowSpot.rotation : transform.rotation;
        if (!cow.Wander.PlaceInStall(spot, facing))
        {
            /* She wandered off to the barn in the meantime. */
            yield return ScreenFader.In();
            Release();
            yield break;
        }

        savedOriginPos = xrOrigin.position;
        savedOriginRot = xrOrigin.rotation;
        RigUtil.OriginTargetForCameraPose(xrOrigin, playerCamera, stoolView.position, stoolView.forward, true, out Vector3 pos, out Quaternion rot);
        MoveRig(pos, rot, controllerOn: false);
        SetMilkLevel(0f);

        yield return new WaitForSeconds(loadingHold);
        yield return ScreenFader.In();

        IsSeated = true;
        if (exitCue != null) exitCue.SetActive(true);
    }

    /* Full bucket: stand the player up and let the cow walk out. */
    IEnumerator FinishRoutine()
    {
        IsSeated = false;
        if (exitCue != null) exitCue.SetActive(false);

        yield return new WaitForSeconds(finishDelay);

        if (barn != null)
            foreach (SwingDoor door in barn.doors)
                if (door != null) door.SwingTo(true);
        foreach (SwingDoor door in interiorDoors)
            if (door != null) door.SwingTo(true);

        if (standPoint != null)
        {
            /* Back to normal height on the barn floor. */
            RigUtil.OriginTargetForCameraPose(xrOrigin, playerCamera, standPoint.position, standPoint.forward, true, out Vector3 pos, out Quaternion rot);
            pos.y = standPoint.position.y;

            /* Keep the rig's body inside the barn walls. */
            if (!Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                pos = new Vector3(standPoint.position.x, pos.y, standPoint.position.z);
            yield return RigUtil.Glide(xrOrigin, playerCharacterController, pos, rot, standUpDuration);
        }
        else
        {
            MoveRig(savedOriginPos, savedOriginRot, controllerOn: true);
        }

        List<Vector3> path = new List<Vector3>();
        foreach (Transform p in exitPath)
            if (p != null) path.Add(p.position);
        if (Occupant != null)
        {
            Occupant.Wander.WalkOutOfStall(path.ToArray());
            if (interiorDoors.Count > 0) StartCoroutine(CloseDoorsBehind(Occupant.Wander));
        }

        SetMilkLevel(0f);
        Release();
    }

    /* Shuts the interior doors once she's through. */
    IEnumerator CloseDoorsBehind(AnimalWander cow)
    {
        float waited = 0f;
        while (cow != null && cow.CurrentState == AnimalWander.State.LeavingStall &&
               (cow.transform.position - transform.position).sqrMagnitude < 30f * 30f && waited < 40f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        yield return new WaitForSeconds(closeDoorsDelay);
        foreach (SwingDoor door in interiorDoors)
            if (door != null) door.SwingTo(false);
    }

    IEnumerator GoBackRoutine()
    {
        IsSeated = false;
        if (exitCue != null) exitCue.SetActive(false);

        yield return ScreenFader.Out("Heading back out to the farm...", true);

        if (Occupant != null) Occupant.Wander.ReturnFromStall();
        MoveRig(savedOriginPos, savedOriginRot, controllerOn: true);
        SetMilkLevel(0f);

        yield return new WaitForSeconds(loadingHold * 0.5f);
        yield return ScreenFader.In();

        Release();
    }

    void Release()
    {
        LocomotionLock.Unlock(this);
        Occupant = null;
        IsMilking = false;
        AnyBusy = false;
    }

    /* PAIL */

    /* 0 = empty (hidden), 1 = full bucket. */
    public void SetMilkLevel(float fraction)
    {
        if (milkSurface == null) return;

        milkSurface.gameObject.SetActive(fraction > 0f);
        Vector3 p = milkSurface.localPosition;
        p.y = Mathf.Lerp(milkHeightRange.x, milkHeightRange.y, Mathf.Clamp01(fraction));
        milkSurface.localPosition = p;
    }

    /* PLAYER RIG */

    /* Instant move hidden by the loading screen; controller stays off while seated. */
    void MoveRig(Vector3 pos, Quaternion rot, bool controllerOn)
    {
        if (playerCharacterController != null) playerCharacterController.enabled = false;
        xrOrigin.SetPositionAndRotation(pos, rot);
        if (playerCharacterController != null && controllerOn) playerCharacterController.enabled = true;
    }
}
