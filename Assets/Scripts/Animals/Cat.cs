using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit;

/* The farm cat: roams, sometimes follows the player, can be picked up and petted. */
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(AudioSource))]
public class Cat : FarmAnimal
{
    public enum Mood { Roaming, Following, Bored, Held }

    /* ROAMING */
    [Header("Roaming")]
    [Tooltip("How far from its starting spot the cat roams on its own")]
    public float roamRadius = 8f;

    public Vector2 walkDurationRange = new Vector2(3f, 7f);

    [Tooltip("Cats sit around a lot -- seconds spent idle between walks")]
    public Vector2 idleDurationRange = new Vector2(4f, 12f);

    public float walkSpeed = 0.6f;
    public float angularSpeed = 200f;

    /* FOLLOWING THE PLAYER */
    [Header("Following the Player")]
    [Tooltip("The cat only takes an interest when the player is this close")]
    public float noticeRange = 6f;

    [Tooltip("Seconds between 'shall I go over?' rolls while the player is in range")]
    public float interestCheckInterval = 3f;

    [Range(0f, 1f)]
    [Tooltip("Chance each roll that the cat comes over")]
    public float followChance = 0.3f;

    [Tooltip("How long it tags along once it starts following (seconds)")]
    public Vector2 followDurationRange = new Vector2(8f, 20f);

    [Tooltip("How close behind the player it settles (meters)")]
    public float followDistance = 1f;

    [Tooltip("Speed when catching up to the player")]
    public float trotSpeed = 1.3f;

    [Tooltip("Gives up early if the player gets this far away")]
    public float giveUpDistance = 12f;

    [Tooltip("After following, ignores the player for this long (seconds)")]
    public Vector2 cooldownRange = new Vector2(30f, 90f);

    [Tooltip("How far it wanders off once bored (meters)")]
    public Vector2 walkAwayDistanceRange = new Vector2(4f, 8f);

    [Tooltip("The player to follow -- uses the main camera (the VR head) if empty")]
    public Transform player;

    /* PICKING UP */

    [Tooltip("Gives up waiting to land after this long (seconds) and snaps to the ground")]
    public float landingTimeout = 3f;

    /* ANIMATION */
    [Header("Animation")]
    public string vertParameterName = "Vert";
    public float animationDampTime = 0.1f;

    /* AUDIO */
    [Header("Audio")]
    public AudioClip[] meowSounds;

    [Range(0f, 1f)]
    [Tooltip("Chance of a meow every few seconds while following")]
    public float followMeowChance = 0.15f;

    [Range(0f, 1f)]
    public float soundVolume = 1f;

    [Tooltip("Looped for as long as the cat is being petted. Leave empty for a silent cat.")]
    public AudioClip purrSound;

    [Range(0f, 1f)]
    public float purrVolume = 0.7f;

    [Tooltip("Seconds to fade the purr in and out")]
    public float purrFadeTime = 0.6f;

    /* STATE */
    public Mood CurrentMood { get; private set; } = Mood.Roaming;

    /* In a hand, or still dropping to the ground after being let go. */
    public bool IsHeld => CurrentMood == Mood.Held;

    /* PRIVATE */
    private Animator animator;
    private AudioSource audioSource;
    /* its own source, so meows can still play over the purr */
    private AudioSource purrSource;
    private XRGrabInteractable grab;
    private Rigidbody body;
    private Vector3 home;
    private Coroutine routine;
    private float nextInterestTime;
    private float nextInterestCheck;

    /* UNITY LIFECYCLE */
    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        audioSource = GetComponent<AudioSource>();
        home = transform.position;
        OriginalHome = home;

        agent.speed = walkSpeed;
        agent.angularSpeed = angularSpeed;

        audioSource.loop = false;
        GameSfx.MakeAnimalVoice(audioSource);

        purrSource = gameObject.AddComponent<AudioSource>();
        purrSource.clip = purrSound;
        purrSource.loop = true;
        purrSource.playOnAwake = false;
        purrSource.volume = 0f;
        purrSource.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
        purrSource.spatialBlend = audioSource.spatialBlend;
        purrSource.rolloffMode = audioSource.rolloffMode;
        purrSource.minDistance = audioSource.minDistance;
        purrSource.maxDistance = audioSource.maxDistance;

        /* Don't come running the moment the game starts. */
        nextInterestTime = Time.time + Random.Range(5f, 15f);

        if (GameClock.Instance != null)
            GameClock.Instance.OnPauseChanged += HandlePauseChanged;

        grab = GetComponent<XRGrabInteractable>();
        body = GetComponent<Rigidbody>();
        if (grab != null)
        {
            grab.selectEntered.AddListener(OnPickedUp);
            grab.selectExited.AddListener(OnPutDown);
        }

        routine = StartCoroutine(RoamRoutine());
    }

    void OnDestroy()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.OnPauseChanged -= HandlePauseChanged;

        if (grab != null)
        {
            grab.selectEntered.RemoveListener(OnPickedUp);
            grab.selectExited.RemoveListener(OnPutDown);
        }
    }

    void Update()
    {
        float speed = agent.enabled ? agent.velocity.magnitude : 0f;
        animator.SetFloat(vertParameterName, Mathf.Clamp01(speed / walkSpeed), animationDampTime, Time.deltaTime);

        /* Speed up the walk cycle when trotting. */
        animator.speed = speed > walkSpeed ? speed / walkSpeed : 1f;

        UpdatePurr();

        if (CurrentMood == Mood.Roaming && !isPaused && Time.time >= nextInterestCheck)
        {
            nextInterestCheck = Time.time + interestCheckInterval;
            if (WantsToFollow()) StartMood(FollowRoutine());
        }
    }

    /* Where it was placed in the scene -- its normal outdoor patch. */
    public Vector3 OriginalHome { get; private set; }

    /* Moves the cat to a new home area, unless the player is holding it. */
    public void Relocate(Vector3 position, Vector3 newHome)
    {
        /* before Start */
        if (agent == null) return;
        if (grab != null && grab.isSelected) return;

        if (routine != null) StopCoroutine(routine);
        routine = null;

        if (body != null)
        {
            body.isKinematic = true;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.None;
        }

        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            position = hit.position;

        agent.enabled = false;
        transform.position = position;
        if (body != null) body.position = position;
        agent.enabled = true;
        if (agent.isOnNavMesh) agent.Warp(position);

        home = newHome;
        ApplyPause();
        routine = StartCoroutine(RoamRoutine());
    }

    /* A cat can be petted whenever it's out and about. */
    public override AudioClip[] Sounds => meowSounds;
    public override bool CanBePetted => true;

    /* Purr while being petted or held. */
    void UpdatePurr()
    {
        if (purrSource == null || purrSource.clip == null) return;

        bool purring = heldByPetting || IsHeld;
        float target = purring ? purrVolume : 0f;
        float step = purrFadeTime > 0f ? purrVolume / purrFadeTime * Time.unscaledDeltaTime : 1f;
        purrSource.volume = Mathf.MoveTowards(purrSource.volume, target, step);

        if (purring && !purrSource.isPlaying)
        {
            /* Start somewhere in the loop so it doesn't sound identical every time. */
            purrSource.time = Random.Range(0f, purrSource.clip.length);
            purrSource.Play();
        }
        else if (!purring && purrSource.isPlaying && purrSource.volume <= 0f)
        {
            purrSource.Stop();
        }
    }

    /* PICKING UP */
    void OnPickedUp(SelectEnterEventArgs args)
    {
        /* Off the NavMesh while in a hand -- the grab moves it now. */
        if (routine != null) StopCoroutine(routine);
        routine = null;
        if (agent.enabled)
        {
            if (agent.isOnNavMesh) agent.ResetPath();
            agent.enabled = false;
        }
        if (body != null) body.constraints = RigidbodyConstraints.None;

        CurrentMood = Mood.Held;
    }

    void OnPutDown(SelectExitEventArgs args)
    {
        /* Still in the other hand. */
        if (grab.isSelected) return;

        StartMood(LandRoutine());
    }

    /* Drops to the ground, then wanders off. */
    IEnumerator LandRoutine()
    {
        CurrentMood = Mood.Held;

        /* Turn upright, keeping the way it's facing. */
        Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (facing.sqrMagnitude < 0.01f) facing = Vector3.ProjectOnPlane(-transform.up, Vector3.up);
        if (facing.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(facing, Vector3.up);

        if (body != null)
        {
            /* Sync the rigidbody to the new position so it doesn't snap back. */
            body.position = transform.position;
            body.rotation = transform.rotation;
            Physics.SyncTransforms();

            body.isKinematic = false;
            body.useGravity = true;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.velocity = Vector3.zero;

            float elapsed = 0f;
            yield return new WaitForFixedUpdate();
            while (elapsed < landingTimeout)
            {
                elapsed += Time.fixedDeltaTime;
                if (elapsed > 0.2f && body.velocity.sqrMagnitude < 0.0025f) break;
                yield return new WaitForFixedUpdate();
            }

            body.isKinematic = true;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.None;
        }

        /* Get back onto the nearest NavMesh spot. */
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas) ||
            NavMesh.SamplePosition(home, out hit, roamRadius, NavMesh.AllAreas))
        {
            transform.position = hit.position;
            if (body != null) body.position = hit.position;
            agent.enabled = true;
            agent.Warp(hit.position);
            ApplyPause();
        }
        else
        {
            agent.enabled = true;
        }

        StartMood(WalkAwayRoutine());
    }

    /* ROAMING */
    IEnumerator RoamRoutine()
    {
        CurrentMood = Mood.Roaming;
        agent.speed = walkSpeed;

        while (true)
        {
            agent.SetDestination(RandomPointNear(home, roamRadius));
            float walkTime = Random.Range(walkDurationRange.x, walkDurationRange.y);
            yield return WaitUnlessPaused(walkTime, Arrived);

            if (agent.isOnNavMesh) agent.ResetPath();
            yield return WaitUnlessPaused(Random.Range(idleDurationRange.x, idleDurationRange.y), () => false);
        }
    }

    bool WantsToFollow()
    {
        if (Time.time < nextInterestTime) return false;

        Transform p = Player();
        if (p == null) return false;

        if (VectorExt.FlatDistance(p.position, transform.position) > noticeRange) return false;
        return Random.value < followChance;
    }

    /* FOLLOWING */
    IEnumerator FollowRoutine()
    {
        CurrentMood = Mood.Following;
        Meow();

        float duration = Random.Range(followDurationRange.x, followDurationRange.y);
        float elapsed = 0f;
        float nextRepath = 0f;
        float nextMeowRoll = Time.time + 3f;

        while (elapsed < duration)
        {
            Transform p = Player();
            if (p == null) break;

            if (isPaused) { yield return null; continue; }
            elapsed += Time.deltaTime;

            float dist = VectorExt.FlatDistance(p.position, transform.position);
            if (dist > giveUpDistance) break;

            if (Time.time >= nextRepath)
            {
                nextRepath = Time.time + 0.3f;

                if (dist > followDistance + 0.3f)
                {
                    /* Catch up quickly from a distance, amble when close. */
                    agent.speed = dist > 3f ? trotSpeed : walkSpeed;

                    Vector3 toCat = transform.position - p.position;
                    toCat.y = 0f;
                    Vector3 spot = p.position + (toCat.sqrMagnitude > 0.01f ? toCat.normalized : -p.forward) * followDistance;
                    if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                        agent.SetDestination(hit.position);
                }
                else if (agent.hasPath)
                {
                    agent.ResetPath();
                }
            }

            /* Sitting by the player: turn to look at them. */
            if (!agent.hasPath)
                FaceTowards(p.position);

            if (Time.time >= nextMeowRoll)
            {
                nextMeowRoll = Time.time + 3f;
                if (Random.value < followMeowChance) Meow();
            }

            yield return null;
        }

        StartMood(WalkAwayRoutine());
    }

    /* LOSING INTEREST */
    IEnumerator WalkAwayRoutine()
    {
        CurrentMood = Mood.Bored;
        nextInterestTime = Time.time + Random.Range(cooldownRange.x, cooldownRange.y);
        agent.speed = walkSpeed;

        /* Pick a spot away from the player but still in its area. */
        Vector3 target = transform.position;
        Transform p = Player();
        Vector3 away = p != null ? transform.position - p.position : Random.insideUnitSphere;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = transform.forward;
        away = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * away.normalized;

        Vector3 candidate = transform.position + away * Random.Range(walkAwayDistanceRange.x, walkAwayDistanceRange.y);
        if (VectorExt.FlatDistance(candidate, home) > roamRadius * 1.5f)
            candidate = RandomPointNear(home, roamRadius);
        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            target = hit.position;

        agent.SetDestination(target);
        yield return WaitUnlessPaused(15f, Arrived);

        StartMood(RoamRoutine());
    }

    /* HELPERS */
    void StartMood(IEnumerator next)
    {
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(next);
    }

    Transform Player()
    {
        if (player != null) return player;
        Camera cam = Camera.main;
        return cam != null ? cam.transform : null;
    }

    bool Arrived()
    {
        return agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= 0.3f;
    }

    void FaceTowards(Vector3 target)
    {
        Vector3 dir = target - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, angularSpeed * 0.5f * Time.deltaTime);
    }

    Vector3 RandomPointNear(Vector3 center, float radius)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector3 randomPoint = center + Random.insideUnitSphere * radius;
            randomPoint.y = center.y;

            if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, radius, NavMesh.AllAreas))
                return hit.position;
        }
        return transform.position;
    }

    void Meow()
    {
        if (meowSounds == null || meowSounds.Length == 0 || audioSource.isPlaying) return;
        /* in someone's arms it purrs instead */
        if (IsHeld) return;
        AudioClip clip = meowSounds[Random.Range(0, meowSounds.Length)];
        if (clip != null) audioSource.PlayOneShot(clip, soundVolume);
    }

}
