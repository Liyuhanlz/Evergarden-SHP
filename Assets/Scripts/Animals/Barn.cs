using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;


public class Barn : MonoBehaviour
{
    /* A lane through one side of the doorway: Approach outside, Inside where it vanishes. */
    public struct Lane
    {
        public Vector3 approach;
        public Vector3 inside;
    }

    [Header("Doorway")]
    [Tooltip("Middle of the doorway's threshold, Z axis pointing out of the barn")]
    public Transform doorFront;

    public List<SwingDoor> doors = new List<SwingDoor>();

    [Tooltip("How far outside the threshold each lane starts (keep it on the NavMesh)")]
    public float approachDistance = 1.2f;

    [Tooltip("How far inside the barn animals walk before disappearing")]
    public float insideDepth = 2.5f;

    [Tooltip("Gap kept clear at the middle of the doorway and next to each door panel -- " +
             "about half an animal's width plus the panel's thickness")]
    public float laneMargin = 0.8f;

    [Tooltip("How far out in front of the doors animals wait while they're shut")]
    public Vector2 gatherDistanceRange = new Vector2(3f, 7f);

    [Header("Animals")]
    [Tooltip("Animals that sleep in this barn -- every AnimalWander in the scene if left empty")]
    public List<AnimalWander> animals = new List<AnimalWander>();

    [Tooltip("Once a door is opened in the morning, each animal heads out at a random time in this range (real seconds)")]
    public Vector2 releaseDelayRange = new Vector2(0.5f, 15f);

    [Header("Night")]
    [Tooltip("Shown on the loading screen while the night is skipped")]
    [TextArea(1, 3)]
    public string nightMessage = "All the animals are in for the night.\nSleeping until morning...";

    [Tooltip("Seconds the night loading screen stays up")]
    public float nightHold = 2.5f;

    [Header("Audio")]
    [Tooltip("Optional -- played when the new day starts")]
    public AudioSource wakeAudioSource;

    public enum State { Out, BringingIn, In, LettingOut }
    public State CurrentState { get; private set; } = State.Out;

    public bool AnyDoorOpen
    {
        get
        {
            foreach (SwingDoor d in doors)
                if (d != null && d.IsOpen) return true;
            return false;
        }
    }

    private bool warnedDoorsShut;

    void OnDisable()
    {
        LocomotionLock.Unlock(this);
    }

    void Start()
    {
        if (animals.Count == 0)
            animals.AddRange(FindObjectsByType<AnimalWander>(FindObjectsSortMode.None));
        animals.RemoveAll(a => a == null);
    }

    void Update()
    {
        /* Morning: the first open door lets the herd out. */
        if (CurrentState == State.In && AnyDoorOpen)
            StartCoroutine(LetAnimalsOut());
    }

    /* EVENING */

    /* Called by the FarmBell. */
    public void CallAnimals()
    {
        switch (CurrentState)
        {
            case State.Out:
                StartCoroutine(BringAnimalsIn());
                break;
            case State.BringingIn:
                HUD.Instance?.ShowAlert("The animals are on their way.");
                break;
            case State.In:
                HUD.Instance?.ShowAlert("The animals are already in -- open the barn doors to let them out.");
                break;
            case State.LettingOut:
                HUD.Instance?.ShowAlert("The animals are still heading out for the day.");
                break;
        }
    }

    IEnumerator BringAnimalsIn()
    {
        if (animals.Count == 0)
        {
            HUD.Instance?.ShowAlert("No animals to bring in.");
            yield break;
        }

        CurrentState = State.BringingIn;
        warnedDoorsShut = false;
        int dayWhenCalled = GameClock.Instance != null ? GameClock.Instance.CurrentDay : 0;

        foreach (AnimalWander a in animals)
            if (a != null) a.GoToBarn(this);

        HUD.Instance?.ShowAlert(AnyDoorOpen
            ? "Calling the animals in for the night..."
            : "Calling the animals in -- open the barn doors for them!");

        while (CountInState(AnimalWander.State.InBarn) < LiveAnimalCount())
        {
            /* Nudge the player once if the herd is stuck at a shut door. */
            if (!warnedDoorsShut && !AnyDoorOpen && CountInState(AnimalWander.State.WaitingAtBarn) > 0)
            {
                warnedDoorsShut = true;
                HUD.Instance?.ShowAlert("The animals are waiting -- open the barn doors!");
            }
            yield return null;
        }

        foreach (SwingDoor d in doors)
            if (d != null) d.SwingTo(false);

        /* Let the doors close before passing the night. */
        float t = 0f;
        while (t < 2f && AnyDoorOpen)
        {
            t += Time.deltaTime;
            yield return null;
        }

        CurrentState = State.In;

        if (GameClock.Instance == null) yield break;

        /* The clock already rolled over, so don't skip another day. */
        if (GameClock.Instance.CurrentDay != dayWhenCalled)
        {
            HUD.Instance?.ShowAlert("The animals are all in.");
            yield break;
        }

        /* Show a loading screen while the night passes. */
        LocomotionLock.Lock(this, ShopInteractionController.Instance != null
            ? ShopInteractionController.Instance.locomotionProvidersToDisable : null);
        yield return ScreenFader.Out(nightMessage);

        GameClock.Instance.SkipToNextMorning();
        yield return new WaitForSecondsRealtime(nightHold);

        yield return ScreenFader.In();
        LocomotionLock.Unlock(this);

        if (wakeAudioSource != null) wakeAudioSource.Play();
        HUD.Instance?.ShowAlert("Good morning! " + GameClock.Instance.GetDayString() +
                                " -- open the barn doors to let the animals out.");
    }

    /* MORNING */

    IEnumerator LetAnimalsOut()
    {
        CurrentState = State.LettingOut;

        /* Give each animal a random time to leave in the morning. */
        foreach (AnimalWander a in animals)
            if (a != null) StartCoroutine(ReleaseAfterDelay(a, Random.Range(releaseDelayRange.x, releaseDelayRange.y)));

        while (CountInState(AnimalWander.State.InBarn) + CountInState(AnimalWander.State.Leaving) > 0)
            yield return null;

        CurrentState = State.Out;
    }

    IEnumerator ReleaseAfterDelay(AnimalWander a, float delay)
    {
        /* Only count down while a door is open. */
        float elapsed = 0f;
        while (elapsed < delay || !AnyDoorOpen)
        {
            if (AnyDoorOpen) elapsed += Time.deltaTime;
            yield return null;
        }

        if (a != null) a.LeaveBarn(this);
    }

    /* LANES */

    /* A random lane through an open door, or any door if none are open. */
    public Lane PickLane()
    {
        List<SwingDoor> usable = new List<SwingDoor>();
        foreach (SwingDoor d in doors)
            if (d != null && d.IsOpen) usable.Add(d);
        if (usable.Count == 0)
            foreach (SwingDoor d in doors)
                if (d != null) usable.Add(d);

        Vector3 right = doorFront.right;
        Vector3 outward = doorFront.forward;
        float lateral = 0f;

        if (usable.Count > 0)
        {
            /* Keep lanes clear of partly open door panels. */
            SwingDoor door = usable[Random.Range(0, usable.Count)];
            float hingeOffset = Vector3.Dot(door.transform.position - doorFront.position, right);
            float halfWidth = Mathf.Abs(hingeOffset);
            float panelReach = halfWidth * Mathf.Max(0f, Mathf.Cos(door.OpenDegrees * Mathf.Deg2Rad));
            float width = Mathf.Max(0f, halfWidth - panelReach - laneMargin);
            lateral = Mathf.Sign(hingeOffset) * Random.Range(Mathf.Min(laneMargin, width), width);
        }

        Vector3 threshold = doorFront.position + right * lateral;
        Vector3 approach = threshold + outward * approachDistance;
        if (NavMesh.SamplePosition(approach, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            approach = hit.position;

        return new Lane { approach = approach, inside = threshold - outward * insideDepth };
    }

    /* A random spot in front of the doors to wait at while they're shut. */
    public Vector3 PickGatherSpot()
    {
        float halfWidth = 3f;
        foreach (SwingDoor d in doors)
            if (d != null)
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(d.transform.position - doorFront.position, doorFront.right)));

        for (int i = 0; i < 10; i++)
        {
            Vector3 p = doorFront.position
                        + doorFront.forward * Random.Range(gatherDistanceRange.x, gatherDistanceRange.y)
                        + doorFront.right * Random.Range(-halfWidth, halfWidth);
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                return hit.position;
        }

        return doorFront.position + doorFront.forward * gatherDistanceRange.x;
    }

    /* STATUS */

    public int LiveAnimalCount()
    {
        int n = 0;
        foreach (AnimalWander a in animals)
            if (a != null) n++;
        return n;
    }

    public int CountInState(AnimalWander.State s)
    {
        int n = 0;
        foreach (AnimalWander a in animals)
            if (a != null && a.CurrentState == s) n++;
        return n;
    }
}
