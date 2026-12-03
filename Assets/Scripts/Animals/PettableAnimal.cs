using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/* Lets the player pet an animal by stroking it; once petted enough it
   stops, shows hearts and plays a happy reaction. */
[RequireComponent(typeof(AudioSource))]
public class PettableAnimal : MonoBehaviour
{
    /* TOUCH */
    [Header("Touch")]
    [Tooltip("How far (m) outside the animal's body a hand still counts as touching it -- " +
             "a bit of slack so the player doesn't have to put their hand right through it")]
    public float touchPadding = 0.1f;

    [Tooltip("Hand speeds (m/s) that count as a stroke. Slower is just resting a hand on it; faster is a swipe, not a pet.")]
    public Vector2 strokeSpeedRange = new Vector2(0.05f, 1.5f);

    [Tooltip("How much stroking (m of hand travel) it takes before the animal settles in to be petted")]
    public float strokeToStart = 0.25f;

    [Tooltip("How fast built-up stroking fades away (m/s) if the player stops before the animal settles")]
    public float strokeDecay = 0.1f;

    [Tooltip("Seconds without a stroke before the animal decides petting is over")]
    public float releaseDelay = 1.5f;

    [Tooltip("Use Touch Area instead of the animal's whole rendered bounds. Skinned meshes' bounds " +
             "can be far bigger than the body, and on a cow they'd swallow the udder")]
    public bool useTouchArea = false;

    [Tooltip("The pettable part of the animal, in its own local space (shown as a green box when selected)")]
    public Bounds touchArea = new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(0.4f, 0.25f, 0.8f));

    /* REACTION */
    [Header("Reaction")]
    [Tooltip("Animator state played when petting starts (skipped if the controller doesn't have it)")]
    public string sitState = "stand_to_sit";

    [Tooltip("Animator state played when petting ends, before returning to Idle State")]
    public string standState = "sit_to_stand";

    [Tooltip("The normal idle/walk state to go back to afterwards")]
    public string idleState = "Blend Tree";

    [Tooltip("Seconds the Stand State takes before going back to Idle State")]
    public float standUpDuration = 2.2f;

    [Tooltip("For animals without a sit animation: how much they squash and stretch with joy")]
    public float bounceAmount = 0.06f;

    [Tooltip("Bounces per second")]
    public float bounceSpeed = 2.5f;

    /* HEARTS */
    [Header("Hearts")]
    public ParticleSystem heartsPrefab;

    [Tooltip("Hearts in the burst when the animal first settles in")]
    public int startBurst = 4;

    [Tooltip("Keep popping out hearts while the player strokes. Off = only the first burst, " +
             "so the hearts don't fill the player's view.")]
    public bool heartsWhileStroking = false;

    [Tooltip("With Hearts While Stroking on: a heart pops out for every this many meters of stroking. " +
             "Also paces the stroke haptic buzz either way.")]
    public float strokePerHeart = 0.12f;

    /* AUDIO */
    [Header("Audio")]
    [Tooltip("Played when petting starts and now and then during it. Empty = use the animal's own sounds.")]
    public AudioClip[] happySounds;

    [Tooltip("Min and max seconds between happy sounds while being petted")]
    public Vector2 happySoundInterval = new Vector2(2.5f, 5f);

    [Range(0f, 1f)]
    public float happyVolume = 1f;

    /* HAPTICS */
    [Header("Haptics")]
    [Range(0f, 1f)]
    public float hapticAmplitude = 0.15f;

    public float hapticDuration = 0.05f;

    [Range(0f, 1f)]
    [Tooltip("Steady rumble on the petting hand for as long as it's on the animal while being petted")]
    public float pettingRumble = 0.2f;

    private XRDirectInteractor rumbleHand;
    private float nextRumble;

    /* STATE */
    public bool IsBeingPetted { get; private set; }

    /* PRIVATE */
    private FarmAnimal animal;
    private Cat cat;
    private DairyCow dairyCow;
    private Animator animator;
    private AudioSource audioSource;
    private Renderer[] renderers;

    /* The animal's body bounds in local space. */
    private Bounds localBody;
    private bool hasBody;

    private ParticleSystem hearts;
    private float strokeAmount;
    private float strokeSinceHeart;
    private float lastStrokeTime;
    private float nextHappySound;
    private bool sat;
    private Vector3 baseScale;
    private float bounceTime;
    private Coroutine standRoutine;
    private bool trackingRelative;

    private static readonly List<XRDirectInteractor> hands = new List<XRDirectInteractor>();
    private readonly Dictionary<XRDirectInteractor, Vector3> lastHandPos = new Dictionary<XRDirectInteractor, Vector3>();

    /* UNITY LIFECYCLE */
    void Start()
    {
        animal = GetComponent<FarmAnimal>();
        cat = animal as Cat;
        dairyCow = GetComponent<DairyCow>();
        animator = GetComponent<Animator>();
        audioSource = GetComponent<AudioSource>();
        renderers = GetComponentsInChildren<Renderer>();
        baseScale = transform.localScale;
    }

    void OnDisable()
    {
        if (IsBeingPetted) StopPetting();
    }

    void Update()
    {
        if (!CanBePetted())
        {
            if (IsBeingPetted) StopPetting();
            strokeAmount = 0f;
            lastHandPos.Clear();
            return;
        }

        if (!hasBody && !TryMeasureBody()) return;

        XRDirectInteractor strokingHand = TrackHands();

        if (IsBeingPetted)
        {
            if (Time.time - lastStrokeTime > releaseDelay)
                StopPetting();
            else
                WhilePetted(strokingHand);
        }
        else
        {
            if (strokeAmount >= strokeToStart)
                StartPetting(strokingHand);
            else
                strokeAmount = Mathf.Max(0f, strokeAmount - strokeDecay * Time.deltaTime);
        }
    }

    bool CanBePetted()
    {
        if (animal != null && !animal.CanBePetted) return false;
        if (dairyCow != null && dairyCow.IsBeingMilked) return false;
        return true;
    }

    /* HANDS */

    /* Adds up stroking from every hand this frame and returns the stroking hand. */
    XRDirectInteractor TrackHands()
    {
        /* Refresh the static hand list after a scene change. */
        if (hands.Count == 0 || hands.Exists(h => h == null)) FindHands();

        XRDirectInteractor stroking = null;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        /* Measure strokes relative to a carried cat. */
        bool relative = cat != null && cat.IsHeld;
        if (relative != trackingRelative)
        {
            trackingRelative = relative;
            lastHandPos.Clear();
        }

        foreach (XRDirectInteractor hand in hands)
        {
            if (hand == null || !hand.isActiveAndEnabled) continue;

            Vector3 worldPos = hand.transform.position;
            Vector3 pos = relative ? transform.InverseTransformPoint(worldPos) : worldPos;
            if (!IsTouching(worldPos))
            {
                lastHandPos.Remove(hand);
                continue;
            }

            /* A hand holding a tool or squeezing grip isn't petting. */
            if (hand.hasSelection || hand.isSelectActive)
            {
                lastHandPos.Remove(hand);
                continue;
            }

            if (lastHandPos.TryGetValue(hand, out Vector3 last))
            {
                float moved = relative ? transform.TransformVector(pos - last).magnitude : (pos - last).magnitude;
                float speed = moved / dt;
                if (speed >= strokeSpeedRange.x && speed <= strokeSpeedRange.y)
                {
                    strokeAmount += moved;
                    strokeSinceHeart += moved;
                    lastStrokeTime = Time.time;
                    stroking = hand;
                }
            }
            lastHandPos[hand] = pos;
        }

        return stroking;
    }

    static void FindHands()
    {
        hands.Clear();
        hands.AddRange(FindObjectsByType<XRDirectInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None));
    }

    bool IsTouching(Vector3 worldPos)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos);
        Bounds padded = localBody;
        padded.Expand(touchPadding * 2f / Mathf.Max(transform.lossyScale.x, 0.0001f));
        return padded.Contains(local);
    }

    bool TryMeasureBody()
    {
        if (useTouchArea)
        {
            /* Still wait until she's visible (a hen may start hidden in the coop). */
            bool visible = false;
            foreach (Renderer r in renderers)
                if (r != null && r.enabled && !(r is ParticleSystemRenderer)) visible = true;
            if (!visible) return false;

            return SetBody(touchArea);
        }

        bool any = false;
        Bounds b = new Bounds();

        foreach (Renderer r in renderers)
        {
            if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;

            Bounds wb = r.bounds;
            Vector3 c = wb.center, e = wb.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 local = transform.InverseTransformPoint(corner);
                if (!any) { b = new Bounds(local, Vector3.zero); any = true; }
                else b.Encapsulate(local);
            }
        }

        if (!any) return false;

        return SetBody(b);
    }

    bool SetBody(Bounds b)
    {
        localBody = b;
        hasBody = true;

        if (heartsPrefab != null)
        {
            /* Moved to wherever the hand is stroking each time hearts pop out. */
            hearts = Instantiate(heartsPrefab, transform);
            hearts.transform.localPosition = new Vector3(b.center.x, b.max.y, b.center.z);
            hearts.transform.localRotation = Quaternion.identity;
        }
        return true;
    }

    void OnDrawGizmosSelected()
    {
        if (!useTouchArea) return;
        Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(touchArea.center, touchArea.size);
    }

    /* PETTING */
    void StartPetting(XRDirectInteractor hand)
    {
        rumbleHand = hand;
        IsBeingPetted = true;
        lastStrokeTime = Time.time;
        strokeSinceHeart = 0f;
        bounceTime = 0f;

        if (animal != null) animal.SetPetted(true);

        if (standRoutine != null)
        {
            StopCoroutine(standRoutine);
            standRoutine = null;
        }

        sat = HasState(sitState);
        if (sat) animator.CrossFadeInFixedTime(sitState, 0.25f);

        EmitHearts(startBurst, hand);
        XRInput.Buzz(hand, hapticAmplitude * 2f, hapticDuration * 3f);
        PlayHappySound();
    }

    void WhilePetted(XRDirectInteractor hand)
    {
        /* Gentle rumble while the hand stays on the animal. */
        if (hand != null) rumbleHand = hand;
        if (rumbleHand != null && pettingRumble > 0f && Time.time >= nextRumble &&
            IsTouching(rumbleHand.transform.position))
        {
            nextRumble = Time.time + 0.05f;
            XRInput.Buzz(rumbleHand, pettingRumble, 0.1f);
        }

        if (strokeSinceHeart >= strokePerHeart)
        {
            strokeSinceHeart = 0f;
            if (heartsWhileStroking) EmitHearts(1, hand);
            /* Per-stroke ticks only when the steady rumble is switched off. */
            if (pettingRumble <= 0f) XRInput.Buzz(hand, hapticAmplitude, hapticDuration);
        }

        if (Time.time >= nextHappySound)
            PlayHappySound();

        /* No sit animation: a gentle squash-and-stretch instead. */
        if (!sat && bounceAmount > 0f)
        {
            bounceTime += Time.deltaTime;
            float s = Mathf.Abs(Mathf.Sin(bounceTime * bounceSpeed * Mathf.PI)) * bounceAmount;
            transform.localScale = Vector3.Scale(baseScale, new Vector3(1f - s * 0.5f, 1f + s, 1f - s * 0.5f));
        }
    }

    void StopPetting()
    {
        rumbleHand = null;
        IsBeingPetted = false;
        strokeAmount = 0f;
        transform.localScale = baseScale;

        if (sat && isActiveAndEnabled)
        {
            /* Get up before wandering off again. */
            standRoutine = StartCoroutine(StandUp());
        }
        else
        {
            Release();
        }
    }

    IEnumerator StandUp()
    {
        animator.CrossFadeInFixedTime(standState, 0.25f);
        yield return new WaitForSeconds(standUpDuration);
        if (HasState(idleState)) animator.CrossFadeInFixedTime(idleState, 0.3f);
        sat = false;
        standRoutine = null;
        Release();
    }

    void Release()
    {
        if (animal != null) animal.SetPetted(false);
    }

    bool HasState(string stateName)
    {
        return animator != null && !string.IsNullOrEmpty(stateName)
            && animator.HasState(0, Animator.StringToHash(stateName));
    }

    /* FEEDBACK

       Hearts pop out under the stroking hand. */
    void EmitHearts(int count, XRDirectInteractor hand)
    {
        if (hearts == null || count <= 0) return;
        if (hand != null) hearts.transform.position = hand.transform.position;
        hearts.Emit(count);
    }


    void PlayHappySound()
    {
        nextHappySound = Time.time + Random.Range(happySoundInterval.x, happySoundInterval.y);

        /* A cat in someone's arms is purring -- no meows on top of it. */
        if (cat != null && cat.IsHeld) return;

        AudioClip[] pool = happySounds != null && happySounds.Length > 0 ? happySounds
            : animal != null ? animal.Sounds : null;
        if (pool == null || pool.Length == 0) return;

        AudioClip clip = pool[Random.Range(0, pool.Length)];
        if (clip == null) return;

        audioSource.PlayOneShot(clip, happyVolume);
    }
}
