using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/* Wanders a farm animal around its NavMesh, grazes grass patches, and walks
   it into and out of the barn and milking stall. */

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(AudioSource))]
public class AnimalWander : FarmAnimal
{
    /* MOVEMENT */
    [Header("Wander Settings")]
    [Tooltip("How far from the animal's start position it can wander")]
    public float wanderRadius = 10f;

    [Tooltip("Min and max time the animal walks before stopping")]
    public Vector2 walkDurationRange = new Vector2(3f, 8f);

    [Tooltip("Min and max time the animal idles before walking again")]
    public Vector2 idleDurationRange = new Vector2(2f, 6f);

    [Tooltip("Movement speed while wandering")]
    public float moveSpeed = 1.2f;

    [Tooltip("How fast the animal turns toward its destination")]
    public float angularSpeed = 120f;

    /* GRAZING */
    [Header("Grazing")]
    [Tooltip("Grass eaters (cows, sheep, goats, horses): wander over to GrassPatches and graze")]
    public bool eatsGrass = false;

    [Tooltip("Chance each wander cycle that the animal goes to graze instead of just strolling")]
    [Range(0f, 1f)]
    public float grazeChance = 0.5f;

    [Tooltip("How far from its start position the animal will go for grass (0 = Wander Radius)")]
    public float grazeRadius = 0f;

    [Tooltip("Min and max seconds spent on each bite")]
    public Vector2 biteDurationRange = new Vector2(3f, 5f);

    [Tooltip("Most bites taken from one patch before moving on")]
    public int maxBitesPerVisit = 2;

    [Tooltip("How far in front of the animal's pivot its mouth is (0 = worked out from its size)")]
    public float mouthReach = 0f;

    [Tooltip("Animator state played while eating (skipped if the controller doesn't have it)")]
    public string eatStateName = "Eat";

    [Tooltip("The normal idle/walk state to go back to afterwards")]
    public string idleStateName = "Blend Tree";

    /* BARN */
    [Header("Barn")]
    [Tooltip("Min and max running speed when called to the barn -- each animal picks its own, so the herd strings out instead of moving as one block")]
    public Vector2 herdSpeedRange = new Vector2(2.2f, 3f);

    [Tooltip("Max real seconds before an animal reacts to the bell")]
    public float reactionDelayMax = 1.5f;

    [Tooltip("How close to a target counts as arrived")]
    public float arriveRadius = 0.8f;

    [Tooltip("Real seconds before an animal stuck en route is simply moved on to the next step")]
    public float barnWalkTimeout = 25f;

    /* ANIMATION */
    [Header("Animation Parameters")]
    [Tooltip("Float parameter that drives idle/walk blend (0 = idle, >0 = walking)")]
    public string vertParameterName = "Vert";

    [Tooltip("Float or int parameter that drives walk/run (0 = walk, 1 = run)")]
    public string stateParameterName = "State";

    [Tooltip("How smoothly Vert transitions between 0 and 1")]
    public float animationDampTime = 0.1f;

    /* AUDIO */
    [Header("Audio")]
    [Tooltip("Array of animal sound clips to play randomly")]
    public AudioClip[] animalSounds;

    [Tooltip("Min and max seconds between random sound playback")]
    public Vector2 soundIntervalRange = new Vector2(5f, 15f);

    [Range(0f, 1f)]
    public float soundVolume = 1f;

    /* STATE */
    public enum State { Wandering, HeadingToBarn, WaitingAtBarn, Entering, InBarn, Leaving, InStall, LeavingStall }
    public State CurrentState { get; private set; } = State.Wandering;

    /* PRIVATE */
    private Animator animator;
    private AudioSource audioSource;
    private Vector3 startPosition;

    /* Actual type of the State parameter (float or int), so the matching setter
       is used instead of flooding the log with errors. */
    private AnimatorControllerParameterType? stateParameterType;

    private Renderer[] renderers;
    private Collider[] colliders;
    private Coroutine routine;

    /* Walk speed while led by hand through the doorway, off the NavMesh. */
    private float manualSpeed;

    /* UNITY LIFECYCLE */
    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        audioSource = GetComponent<AudioSource>();
        GameSfx.MakeAnimalVoice(audioSource);
        renderers = GetComponentsInChildren<Renderer>();
        colliders = GetComponentsInChildren<Collider>();
        startPosition = transform.position;

        foreach (AnimatorControllerParameter p in animator.parameters)
            if (p.name == stateParameterName) stateParameterType = p.type;

        agent.speed = moveSpeed;
        agent.angularSpeed = angularSpeed;

        audioSource.loop = false;
        audioSource.playOnAwake = false;
        audioSource.volume = soundVolume;

        routine = StartCoroutine(WanderRoutine());
        StartCoroutine(SoundRoutine());

        /* Stop moving while a menu pauses game time. */
        if (GameClock.Instance != null)
            GameClock.Instance.OnPauseChanged += HandlePauseChanged;
    }

    void OnDestroy()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.OnPauseChanged -= HandlePauseChanged;
    }

    /* PETTING */

    /* Pettable in the field or in its pen, not while heading to the barn. */
    public override AudioClip[] Sounds => animalSounds;
    public override bool CanBePetted => CurrentState == State.Wandering || (CurrentState == State.InBarn && penSpot != null);

    void Update()
    {
        /* Drive Vert from the agent's real speed so the walk blend matches. */
        float speed = agent.enabled ? agent.velocity.magnitude : manualSpeed;
        float normalizedSpeed = Mathf.Clamp01(speed / moveSpeed);

        animator.SetFloat(vertParameterName, normalizedSpeed, animationDampTime, Time.deltaTime);

        /* Animals walk while wandering, and run when called to the barn. */
        bool running = agent.enabled && agent.speed > moveSpeed + 0.01f && speed > 0.1f;
        if (stateParameterType == AnimatorControllerParameterType.Float)
            animator.SetFloat(stateParameterName, running ? 1f : 0f);
        else if (stateParameterType == AnimatorControllerParameterType.Int)
            animator.SetInteger(stateParameterName, running ? 1 : 0);
    }

    /* BARN */

    /* Stops wandering and heads into the barn for the night. */
    public void GoToBarn(Barn barn)
    {
        /* Still walking out of the milking stall -- heads for the barn once out. */
        if (CurrentState == State.LeavingStall)
        {
            barnAfterStall = barn;
            return;
        }

        if (CurrentState == State.InStall) ReturnFromStall();
        if (CurrentState != State.Wandering) return;

        if (routine != null) StopCoroutine(routine);
        StopGrazing();
        routine = StartCoroutine(WalkIntoBarn(barn));
    }

    /* Comes back out of the barn and resumes wandering around its usual spot. */
    public void LeaveBarn(Barn barn)
    {
        if (CurrentState != State.InBarn) return;

        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(WalkOutOfBarn(barn));
    }

    IEnumerator WalkIntoBarn(Barn barn)
    {
        CurrentState = State.HeadingToBarn;

        /* Not everyone hears the bell at the same instant. */
        if (agent.isOnNavMesh) agent.ResetPath();
        yield return WaitUnlessPaused(Random.Range(0f, reactionDelayMax));

        agent.speed = Random.Range(herdSpeedRange.x, herdSpeedRange.y);

        /* Doors shut: wait at our own spot out front until one opens. */
        if (!barn.AnyDoorOpen)
        {
            yield return RunTo(barn.PickGatherSpot());

            CurrentState = State.WaitingAtBarn;
            if (agent.isOnNavMesh) agent.ResetPath();
            while (!barn.AnyDoorOpen) yield return null;

            /* Don't all bolt for the door the same instant it opens. */
            yield return WaitUnlessPaused(Random.Range(0f, reactionDelayMax));
        }

        /* Use this animal's own lane so the herd walks in side by side. */
        CurrentState = State.HeadingToBarn;
        Barn.Lane lane = barn.PickLane();
        yield return RunTo(lane.approach);
        bool reachedDoor = lastRunArrived;

        CurrentState = State.Entering;
        if (agent.isOnNavMesh) agent.ResetPath();
        agent.speed = moveSpeed;
        agent.enabled = false;

        /* Walk the last steps through the doorway by hand, or pop a stuck animal inside. */
        if (reachedDoor)
            yield return StrollTo(lane.inside);

        SetVisible(false);
        CurrentState = State.InBarn;

        /* Turns up in its own pen in the barn interior for the night. */
        ShowInPen();
    }

    /* PEN (barn interior, overnight) */
    private Transform penSpot;
    private BarnPen pen;

    [Header("Barn Pen")]
    [Tooltip("Min and max seconds standing about in the pen between mouthfuls of hay")]
    public Vector2 penIdleRange = new Vector2(4f, 10f);

    [Tooltip("Min and max seconds eating hay at the trough")]
    public Vector2 penEatRange = new Vector2(4f, 8f);

    void ShowInPen()
    {
        penSpot = BarnPen.Claim(this, out pen);
        if (penSpot == null) return;

        transform.SetPositionAndRotation(penSpot.position, penSpot.rotation);
        SetVisible(true);

        /* Offset off-centre pivots so the body stands on the spot. */
        Vector3 bodyOffset = VectorExt.Flat(BodyCenter() - transform.position);
        transform.position -= bodyOffset;

        routine = StartCoroutine(PenRoutine());
    }

    void LeavePen()
    {
        if (penSpot == null) return;
        BarnPen.Release(this);
        penSpot = null;
        pen = null;
        PlayEat(false);
    }

    IEnumerator PenRoutine()
    {
        bool canEat = pen != null && pen.IsEatingSpot(penSpot) && HasState(eatStateName);

        /* Not everyone starts eating the moment they're in. */
        yield return WaitUnlessPaused(Random.Range(0f, penIdleRange.y));

        while (true)
        {
            if (canEat)
            {
                PlayEat(true);
                float t = 0f, eatFor = Random.Range(penEatRange.x, penEatRange.y);
                while (t < eatFor)
                {
                    if (!isPaused)
                    {
                        t += Time.deltaTime;
                        KeepEatAnimationGoing();
                    }
                    yield return null;
                }
                PlayEat(false);
            }

            yield return WaitUnlessPaused(Random.Range(penIdleRange.x, penIdleRange.y));
        }
    }

    Vector3 BodyCenter()
    {
        bool any = false;
        Bounds b = default;
        foreach (Renderer r in renderers)
        {
            if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
            if (any) b.Encapsulate(r.bounds);
            else { b = r.bounds; any = true; }
        }
        return any ? b.center : transform.position;
    }

    /* Set by RunTo: whether the last run actually arrived (vs. timed out). */
    private bool lastRunArrived;

    IEnumerator RunTo(Vector3 target)
    {
        lastRunArrived = false;
        if (!agent.isOnNavMesh) yield break;

        agent.SetDestination(target);

        float elapsed = 0f;
        while (elapsed < barnWalkTimeout)
        {
            if (!isPaused)
            {
                elapsed += Time.deltaTime;
                if (VectorExt.FlatDistance(transform.position, target) <= arriveRadius)
                {
                    lastRunArrived = true;
                    yield break;
                }
            }
            yield return null;
        }
    }

    IEnumerator WalkOutOfBarn(Barn barn)
    {
        CurrentState = State.Leaving;
        LeavePen();

        Barn.Lane lane = barn.PickLane();
        transform.position = lane.inside;
        transform.rotation = Quaternion.LookRotation(VectorExt.Flat(lane.approach - lane.inside));
        SetVisible(true);

        yield return StrollTo(lane.approach);

        agent.enabled = true;
        agent.Warp(lane.approach);
        agent.speed = moveSpeed;
        agent.isStopped = isPaused;

        CurrentState = State.Wandering;
        routine = StartCoroutine(WanderRoutine());
    }

    /* Walks straight to the target with the agent off, or steps back to it. */
    IEnumerator StrollTo(Vector3 target, bool backwards = false)
    {
        while ((target - transform.position).sqrMagnitude > 0.0025f)
        {
            if (isPaused)
            {
                manualSpeed = 0f;
                yield return null;
                continue;
            }

            Vector3 dir = VectorExt.Flat(target - transform.position);
            if (!backwards && dir.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), angularSpeed * Time.deltaTime);

            transform.position = Vector3.MoveTowards(transform.position, target, moveSpeed * Time.deltaTime);
            manualSpeed = moveSpeed;
            yield return null;
        }

        manualSpeed = 0f;
    }

    void SetVisible(bool visible)
    {
        foreach (Renderer r in renderers) r.enabled = visible;
        foreach (Collider c in colliders) c.enabled = visible;
    }

    /* MILKING STALL */
    private Vector3 returnPosition;
    private Quaternion returnRotation;

    /* The bell rang while she was walking out of the stall. */
    private Barn barnAfterStall;

    /* Exit path steps longer than this are a jump between areas, not a walk. */
    private const float stallExitJump = 15f;

    /* Moves her from the field into the stall, remembering where she was. */
    public bool PlaceInStall(Vector3 spot, Quaternion facing)
    {
        if (CurrentState != State.Wandering) return false;

        if (routine != null) StopCoroutine(routine);
        StopGrazing();
        returnPosition = transform.position;
        returnRotation = transform.rotation;

        if (agent.isOnNavMesh) agent.ResetPath();
        agent.enabled = false;
        manualSpeed = 0f;
        transform.SetPositionAndRotation(spot, facing);

        CurrentState = State.InStall;
        return true;
    }

    /* Back to exactly where she was taken from, and back to wandering. */
    public void ReturnFromStall()
    {
        if (CurrentState != State.InStall) return;

        transform.SetPositionAndRotation(returnPosition, returnRotation);
        agent.enabled = true;
        agent.Warp(returnPosition);
        agent.speed = moveSpeed;
        agent.isStopped = isPaused;

        CurrentState = State.Wandering;
        routine = StartCoroutine(WanderRoutine());
    }

    /* Backs her out of the stall, walks her through the barn doorway, then
       hands her back to the NavMesh in the yard. */
    public void WalkOutOfStall(Vector3[] path)
    {
        if (CurrentState != State.InStall) return;

        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(StepOutOfStall(path ?? new Vector3[0]));
    }

    IEnumerator StepOutOfStall(Vector3[] path)
    {
        CurrentState = State.LeavingStall;
        barnAfterStall = null;

        for (int i = 0; i < path.Length; i++)
        {
            /* A long step means a different area, so teleport through the door. */
            if ((path[i] - transform.position).sqrMagnitude > stallExitJump * stallExitJump)
            {
                Vector3 onward = i + 1 < path.Length ? VectorExt.Flat(path[i + 1] - path[i]) : transform.forward;
                transform.position = path[i];
                if (onward.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(onward);
                continue;
            }
            yield return StrollTo(path[i], backwards: i == 0);
        }

        Vector3 end = path.Length > 0 ? path[path.Length - 1] : transform.position;
        agent.enabled = true;
        agent.Warp(end);
        agent.speed = moveSpeed;
        agent.isStopped = isPaused;

        CurrentState = State.Wandering;
        if (barnAfterStall != null)
            routine = StartCoroutine(WalkIntoBarn(barnAfterStall));
        else
            routine = StartCoroutine(WanderRoutine());
    }

    /* WANDER */
    IEnumerator WanderRoutine()
    {
        while (true)
        {
            /* Wait out a pause before starting the next walk or idle. */
            while (isPaused) yield return null;

            if (eatsGrass && Random.value < grazeChance)
            {
                GrassPatch patch = GrassPatch.FindNearest(transform.position, startPosition,
                                                          grazeRadius > 0f ? grazeRadius : wanderRadius);
                if (patch != null && patch.TryClaim(this))
                {
                    yield return Graze(patch);
                    continue;
                }
            }

            Vector3 destination = GetRandomNavMeshPosition();
            agent.SetDestination(destination);

            yield return WaitUnlessPaused(Random.Range(walkDurationRange.x, walkDurationRange.y));

            agent.ResetPath();

            yield return WaitUnlessPaused(Random.Range(idleDurationRange.x, idleDurationRange.y));
        }
    }

    /* GRAZING */
    private GrassPatch grazingPatch;
    private bool playingEat;

    /* Walks up to a grass patch and eats it a bite at a time. */
    IEnumerator Graze(GrassPatch patch)
    {
        grazingPatch = patch;
        Vector3 grass = patch.transform.position;

        /* Stand a neck's length back from the grass. */
        Vector3 away = VectorExt.Flat(transform.position - grass);
        if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
        Vector3 standAt = grass + away.normalized * MouthReach;
        if (NavMesh.SamplePosition(standAt, out NavMeshHit hit, 1f, NavMesh.AllAreas))
            standAt = hit.position;

        agent.SetDestination(standAt);

        /* Give up if it can't get there within a normal walk. */
        float elapsed = 0f;
        float giveUp = walkDurationRange.y * 2f;
        while (VectorExt.FlatDistance(transform.position, standAt) > arriveRadius * 0.5f && elapsed < giveUp)
        {
            if (!isPaused) elapsed += Time.deltaTime;
            yield return null;
        }

        if (elapsed >= giveUp || !patch.IsEdible)
        {
            StopGrazing();
            yield break;
        }

        agent.ResetPath();

        /* Face the grass. */
        Quaternion facing = Quaternion.LookRotation(VectorExt.Flat(grass - transform.position).normalized + transform.forward * 0.0001f);
        while (Quaternion.Angle(transform.rotation, facing) > 3f)
        {
            if (!isPaused)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, angularSpeed * Time.deltaTime);
            yield return null;
        }

        PlayEat(true);

        for (int i = 0; i < Mathf.Max(1, maxBitesPerVisit); i++)
        {
            float biteTime = Random.Range(biteDurationRange.x, biteDurationRange.y);
            float t = 0f;
            while (t < biteTime)
            {
                if (!isPaused)
                {
                    t += Time.deltaTime;
                    KeepEatAnimationGoing();
                }
                yield return null;
            }

            if (!patch.TakeBite()) break;
        }

        StopGrazing();

        /* A short pause, chewing, before wandering on. */
        yield return WaitUnlessPaused(Random.Range(idleDurationRange.x, idleDurationRange.y) * 0.5f);
    }

    /* Stops grazing and lifts its head. */
    void StopGrazing()
    {
        if (grazingPatch != null) grazingPatch.Release(this);
        grazingPatch = null;
        PlayEat(false);
    }

    void PlayEat(bool eating)
    {
        if (eating == playingEat) return;
        playingEat = eating;

        string state = eating ? eatStateName : idleStateName;
        if (HasState(state)) animator.CrossFadeInFixedTime(state, 0.35f);
    }

    /* Puts its head back down and loops the eat clip. */
    void KeepEatAnimationGoing()
    {
        if (!HasState(eatStateName) || animator.IsInTransition(0)) return;

        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName(eatStateName))
            animator.CrossFadeInFixedTime(eatStateName, 0.35f);
        else if (!info.loop && info.normalizedTime >= 0.98f)
            animator.Play(eatStateName, 0, 0f);
    }

    bool HasState(string stateName)
    {
        return animator != null && !string.IsNullOrEmpty(stateName)
            && animator.HasState(0, Animator.StringToHash(stateName));
    }

    /* Distance from the pivot to the mouth, about half the body length. */
    private float autoMouthReach = -1f;
    float MouthReach
    {
        get
        {
            if (mouthReach > 0f) return mouthReach;
            if (autoMouthReach < 0f)
            {
                /* Only the body meshes, not particles or canvases. */
                autoMouthReach = 0.5f;
                bool any = false;
                Bounds b = default;
                foreach (Renderer r in renderers)
                {
                    if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                    if (any) b.Encapsulate(r.bounds);
                    else { b = r.bounds; any = true; }
                }
                if (any)
                    autoMouthReach = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * 0.9f, 0.3f, 2f);
            }
            return autoMouthReach;
        }
    }

    Vector3 GetRandomNavMeshPosition()
    {
        for (int i = 0; i < 10; i++)
        {
            Vector3 randomPoint = startPosition + Random.insideUnitSphere * wanderRadius;
            randomPoint.y = startPosition.y;

            if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
                return hit.position;
        }

        return startPosition;
    }

    /* SOUND */
    IEnumerator SoundRoutine()
    {
        yield return new WaitForSeconds(Random.Range(0f, soundIntervalRange.y));

        while (true)
        {
            PlayRandomSound();
            float interval = Random.Range(soundIntervalRange.x, soundIntervalRange.y);
            yield return new WaitForSeconds(interval);
        }
    }

    void PlayRandomSound()
    {
        if (animalSounds == null || animalSounds.Length == 0) return;
        if (audioSource.isPlaying) return;
        if (GameSfx.OutOfEarshot(audioSource)) return;

        /* Quiet while being milked. */
        if (CurrentState == State.InStall || CurrentState == State.LeavingStall) return;

        /* Quiet in the barn overnight unless the player is at its pen. */
        if (CurrentState == State.InBarn)
        {
            if (penSpot == null || audioSource.spatialBlend < 0.5f) return;
            if (Camera.main == null || Vector3.Distance(Camera.main.transform.position, transform.position) > 15f) return;
        }

        AudioClip clip = animalSounds[Random.Range(0, animalSounds.Length)];
        if (clip != null)
            audioSource.PlayOneShot(clip, soundVolume);
    }
}
