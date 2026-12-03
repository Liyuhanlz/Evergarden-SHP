using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using TMPro;

/* Hand-milking a cow: pull the teats in rhythm to fill the bucket.
   She can be milked again 8 in-game hours later. */
[RequireComponent(typeof(AnimalWander))]
[RequireComponent(typeof(GazeInteractable))]
[RequireComponent(typeof(AudioSource))]
public class DairyCow : MonoBehaviour
{
    /* MILK */
    [Header("Milk")]
    [Tooltip("The inventory item milk becomes (sold at the shop like eggs)")]
    public CropData milkItem;

    [Tooltip("Gallons from a full bucket -- a real dairy cow gives roughly 3-4 gallons per milking")]
    public int milkPerMilking = 3;

    [Tooltip("Extra gallons for great rhythm")]
    public int rhythmBonus = 1;

    [Tooltip("Share of the bucket's pulls that must be Perfect to earn the bonus")]
    [Range(0f, 1f)]
    public float bonusAccuracy = 0.7f;

    [Tooltip("In-game hours before she can be milked again -- real farms milk two to three times a day, every 8-12 hours")]
    public float hoursBetweenMilkings = 12f;

    /* UDDER */
    [Header("Udder")]
    public List<Transform> teats = new List<Transform>();

    [Tooltip("How close (m) a hand must be to a teat when Grip is pressed -- generous, since the " +
             "controller's tracked point isn't exactly where the player's fingers close")]
    public float teatReach = 0.18f;

    [Tooltip("How far the Grip trigger must be squeezed to count (0-1)")]
    [Range(0.1f, 1f)]
    public float gripThreshold = 0.55f;

    [Tooltip("How far (m) the hand must pull down for a squeeze to count")]
    public float pullDistance = 0.05f;

    [Tooltip("Seconds after squeezing to finish the pull before it's ignored")]
    public float pullWindow = 0.6f;

    /* RHYTHM */
    [Header("Rhythm")]
    [Tooltip("Squeezes per minute -- a calm hand-milking pace")]
    public float beatsPerMinute = 70f;

    [Tooltip("Seconds either side of the beat that count as Perfect")]
    public float perfectWindow = 0.1f;

    [Tooltip("Seconds either side of the beat that count as Good")]
    public float goodWindow = 0.22f;

    [Tooltip("On-beat pulls needed to fill the bucket")]
    public int pullsToFill = 10;

    [Tooltip("Misses before she shifts and knocks the bucket over")]
    public int maxMisses = 4;

    [Tooltip("Seconds without a pull before the beat stops (the bucket keeps its milk)")]
    public float idleTimeout = 3f;

    /* FEEDBACK */
    [Header("Rhythm UI")]
    public Canvas rhythmCanvas;
    public RectTransform beatRing;
    public RectTransform targetRing;
    public Image bucketFill;
    public TMP_Text judgeText;
    public TMP_Text hintText;

    [Tooltip("How big the beat ring starts, as a multiple of the target ring")]
    public float beatRingStartScale = 2.5f;

    public Color perfectColor = new Color(1f, 0.85f, 0.2f);
    public Color goodColor = new Color(0.5f, 0.85f, 0.4f);
    public Color missColor = new Color(0.9f, 0.35f, 0.3f);

    [Header("Effects")]
    [Tooltip("Short downward spray, moved to whichever teat was pulled")]
    public ParticleSystem milkSquirt;

    public int squirtParticles = 12;

    [Header("Prompt")]
    [Tooltip("Text on the GazeInteractable's prompt canvas -- retexted with what A does right now")]
    public TMP_Text promptText;

    [Header("Audio")]
    [Tooltip("Optional -- played on every good pull")]
    public AudioClip squirtSound;

    [Tooltip("Optional -- played when the bucket is full")]
    public AudioClip bucketFullSound;

    [Tooltip("Optional -- played when she knocks the bucket. Empty = use her own sounds")]
    public AudioClip restlessSound;

    [Range(0f, 1f)]
    public float volume = 1f;

    [Header("Haptics")]
    [Range(0f, 1f)]
    public float hapticAmplitude = 0.3f;

    public float hapticDuration = 0.06f;

    /* STATE */
    public AnimalWander Wander { get; private set; }

    /* The stall she's standing in (or walking into), if any. */
    public MilkingStall Stall { get; private set; }

    public bool IsBeingMilked => Stall != null && Stall.IsMilking && Stall.Occupant == this;

    public bool HasMilk => HoursUntilReady <= 0f;

    /* In-game hours until she can be milked again (0 or less = ready now). */
    public float HoursUntilReady => lastMilkedAt + hoursBetweenMilkings - GameHoursNow();

    /* PRIVATE */
    private enum Judgement { Perfect, Good, Miss }

    private class HandState
    {
        public bool gripping;
        public bool pulling;
        public int teat;
        public float squeezeTime;
        public float startY;
    }

    /* Time of last milking, in total in-game hours. */
    private float lastMilkedAt = float.NegativeInfinity;

    private AudioSource audioSource;
    private GazeInteractable gaze;

    /* Rhythm and bucket state. */
    private bool beatRunning;
    private float beatOrigin;
    private float BeatInterval => 60f / Mathf.Max(1f, beatsPerMinute);
    private int lastJudgedBeat;
    private float lastPullTime;
    private int filled;
    private int perfects;
    private int misses;
    private float nextNotReadyAlert;

    private Image beatRingImage;
    private float judgeFadeTime;

    private static readonly List<XRDirectInteractor> hands = new List<XRDirectInteractor>();
    private readonly Dictionary<XRDirectInteractor, HandState> handStates = new Dictionary<XRDirectInteractor, HandState>();

    /* UNITY LIFECYCLE */
    void Awake()
    {
        Wander = GetComponent<AnimalWander>();
        audioSource = GetComponent<AudioSource>();

        gaze = GetComponent<GazeInteractable>();
        gaze.onInteractPressed.AddListener(Interact);
        gaze.onCanvasClaimed.AddListener(RefreshPrompt);

        if (beatRing != null) beatRingImage = beatRing.GetComponent<Image>();
        if (rhythmCanvas != null) rhythmCanvas.gameObject.SetActive(false);
    }

    void Update()
    {
        /* Show the prompt only while she's out in the field. */
        bool canMilk = Wander.CurrentState == AnimalWander.State.Wandering;
        if (gaze.enabled != canMilk) gaze.enabled = canMilk;

        /* The stall sent her back out (or the bell called her away). */
        if (Stall != null && Stall.Occupant != this)
        {
            Stall = null;
            ResetBucket();
        }

        bool seated = Stall != null && Stall.IsSeated && Stall.Occupant == this;
        if (rhythmCanvas != null && rhythmCanvas.gameObject.activeSelf != seated)
            rhythmCanvas.gameObject.SetActive(seated);

        if (!seated)
        {
            handStates.Clear();
            beatRunning = false;
            return;
        }

        TrackHands();

        if (beatRunning && Time.time - lastPullTime > idleTimeout)
            beatRunning = false;

        UpdateRhythmUI();
    }

    /* GOING TO MILK */
    void Interact()
    {
        if (Wander.CurrentState != AnimalWander.State.Wandering) return;

        if (!HasMilk)
        {
            HUD.Instance?.ShowAlert(NotReadyMessage());
            return;
        }

        MilkingStall stall = FindFreeStall();
        if (stall == null)
        {
            HUD.Instance?.ShowAlert("Someone's already being milked -- finish with them first.");
            return;
        }

        Stall = stall;
        ResetBucket();
        stall.StartMilking(this);
    }

    static MilkingStall FindFreeStall()
    {
        foreach (MilkingStall s in FindObjectsByType<MilkingStall>(FindObjectsSortMode.None))
            if (s.IsFree) return s;
        return null;
    }

    /* HANDS */

    /* Detects a pull: grip at a teat, then move the hand down. */
    void TrackHands()
    {
        if (hands.Count == 0) FindHands();

        foreach (XRDirectInteractor hand in hands)
        {
            if (hand == null || !hand.isActiveAndEnabled) continue;

            if (!handStates.TryGetValue(hand, out HandState s))
            {
                s = new HandState();
                handStates[hand] = s;
            }

            /* A hand holding a tool (watering can, seed bag...) isn't milking. */
            bool grip = !hand.hasSelection && GripHeld(hand, s.gripping);
            Vector3 pos = hand.transform.position;

            if (grip && !s.gripping)
            {
                int teat = NearestTeat(pos);
                if (teat >= 0)
                {
                    s.pulling = true;
                    s.teat = teat;
                    s.squeezeTime = Time.time;
                    s.startY = pos.y;
                }
            }

            if (!grip)
            {
                s.pulling = false;
            }
            else if (s.pulling)
            {
                if (s.startY - pos.y >= pullDistance)
                {
                    s.pulling = false;
                    RegisterPull(hand, s.teat, s.squeezeTime);
                }
                else if (Time.time - s.squeezeTime > pullWindow)
                {
                    s.pulling = false;
                }
            }

            s.gripping = grip;
        }
    }

    static void FindHands()
    {
        hands.Clear();
        hands.AddRange(FindObjectsByType<XRDirectInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None));
    }

    /* Reads grip straight from the controller, with hysteresis. */
    bool GripHeld(XRDirectInteractor hand, bool wasHeld)
    {
        XRNode node = hand.name.Contains("Left") ? XRNode.LeftHand : XRNode.RightHand;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.grip, out float amount))
            return false;

        return amount >= (wasHeld ? gripThreshold * 0.6f : gripThreshold);
    }

    int NearestTeat(Vector3 pos)
    {
        int best = -1;
        float bestDist = teatReach;
        for (int i = 0; i < teats.Count; i++)
        {
            if (teats[i] == null) continue;
            float d = Vector3.Distance(pos, teats[i].position);
            if (d <= bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    /* RHYTHM */
    void RegisterPull(XRDirectInteractor hand, int teat, float squeezeTime)
    {
        /* The clock ran on into the night while sitting here. */
        if (!HasMilk)
        {
            if (Time.time >= nextNotReadyAlert)
            {
                nextNotReadyAlert = Time.time + 3f;
                HUD.Instance?.ShowAlert(NotReadyMessage() + " (B to go back)");
            }
            return;
        }
        lastPullTime = Time.time;

        /* The first pull starts the beat. */
        if (!beatRunning)
        {
            beatRunning = true;
            beatOrigin = squeezeTime;
            lastJudgedBeat = 0;
            Succeed(hand, teat, Judgement.Perfect);
            return;
        }

        float beats = (squeezeTime - beatOrigin) / BeatInterval;
        int nearest = Mathf.RoundToInt(beats);
        float offset = Mathf.Abs(beats - nearest) * BeatInterval;

        /* Two pulls on one beat: the second is a miss, or mashing would win. */
        if (nearest == lastJudgedBeat || offset > goodWindow)
        {
            Miss(hand);
            return;
        }

        lastJudgedBeat = nearest;
        Succeed(hand, teat, offset <= perfectWindow ? Judgement.Perfect : Judgement.Good);
    }

    void Succeed(XRDirectInteractor hand, int teat, Judgement judgement)
    {
        filled++;
        if (judgement == Judgement.Perfect) perfects++;

        Squirt(teat);
        XRInput.Buzz(hand, judgement == Judgement.Perfect ? hapticAmplitude : hapticAmplitude * 0.6f, hapticDuration);
        if (squirtSound != null) audioSource.PlayOneShot(squirtSound, volume);
        GameSfx.Play(judgement == Judgement.Perfect ? GameSfx.Kind.BeatPerfect : GameSfx.Kind.BeatGood);

        ShowJudgement(judgement == Judgement.Perfect ? "Perfect!" : "Good",
                      judgement == Judgement.Perfect ? perfectColor : goodColor);

        if (Stall != null) Stall.SetMilkLevel(filled / (float)Mathf.Max(1, pullsToFill));

        if (filled >= pullsToFill)
            FillBucket();
    }

    void Miss(XRDirectInteractor hand)
    {
        misses++;
        XRInput.Buzz(hand, hapticAmplitude * 0.25f, hapticDuration);
        GameSfx.Play(GameSfx.Kind.BeatMiss);
        ShowJudgement("Off beat", missColor);

        if (misses >= maxMisses)
        {
            PlayRestlessSound();
            HUD.Instance?.ShowAlert("The cow shifted and knocked the bucket over! Start again -- nice and steady, on the beat.");
            ResetBucket();
        }
    }

    void FillBucket()
    {
        lastMilkedAt = GameHoursNow();

        bool great = perfects >= Mathf.CeilToInt(pullsToFill * bonusAccuracy);
        int gallons = milkPerMilking + (great ? rhythmBonus : 0);

        if (milkItem != null && InventoryManager.Instance != null)
            InventoryManager.Instance.AddCrop(milkItem, gallons);

        if (bucketFullSound != null) audioSource.PlayOneShot(bucketFullSound, volume);

        HUD.Instance?.ShowAlert("Milked the cow! +" + gallons + " gallons of milk" + (great ? " -- great rhythm!" : ""));

        /* Leave the full pail showing while the stall waits to fade out. */
        beatRunning = false;
        if (Stall != null) Stall.FinishMilking();
    }

    void ResetBucket()
    {
        beatRunning = false;
        filled = 0;
        perfects = 0;
        misses = 0;
        foreach (HandState s in handStates.Values) s.pulling = false;
        if (Stall != null) Stall.SetMilkLevel(0f);
    }

    /* FEEDBACK */
    void UpdateRhythmUI()
    {
        if (rhythmCanvas == null) return;

        PositionCanvas();

        /* Shrink the beat ring onto the target on each beat. */
        float phase = beatRunning ? Mathf.Repeat((Time.time - beatOrigin) / BeatInterval, 1f) : 0f;
        if (beatRing != null)
            beatRing.localScale = Vector3.one * Mathf.Lerp(beatRingStartScale, 1f, phase);
        if (beatRingImage != null)
        {
            Color c = beatRingImage.color;
            c.a = beatRunning ? Mathf.Lerp(0.25f, 0.8f, phase) : 0.15f;
            beatRingImage.color = c;
        }

        if (bucketFill != null)
            bucketFill.fillAmount = Mathf.Clamp01(filled / (float)Mathf.Max(1, pullsToFill));

        if (hintText != null)
            hintText.text = beatRunning ? "Squeeze on the beat!"
                                        : "Grip a teat and pull down to start\n(B to go back)";

        if (judgeText != null && Time.time > judgeFadeTime)
            judgeText.text = "";
    }

    /* Floats at the stall's Rhythm UI Point, facing the player. */
    void PositionCanvas()
    {
        Camera cam = Camera.main;
        if (cam == null || Stall == null || Stall.rhythmUIPoint == null) return;

        Transform ct = rhythmCanvas.transform;
        ct.position = Stall.rhythmUIPoint.position;

        /* Front faces local -Z, as with GazeInteractable's prompts. */
        Vector3 dir = ct.position - cam.transform.position;
        if (dir.sqrMagnitude > 0.0001f) ct.rotation = Quaternion.LookRotation(dir);
    }

    void ShowJudgement(string text, Color color)
    {
        if (judgeText == null) return;
        judgeText.text = text;
        judgeText.color = color;
        judgeFadeTime = Time.time + BeatInterval * 0.8f;
    }

    void Squirt(int teat)
    {
        if (milkSquirt == null || teat < 0 || teat >= teats.Count || teats[teat] == null) return;
        milkSquirt.transform.position = teats[teat].position;
        milkSquirt.Emit(squirtParticles);
    }


    void PlayRestlessSound()
    {
        AudioClip clip = restlessSound;
        if (clip == null && Wander.animalSounds != null && Wander.animalSounds.Length > 0)
            clip = Wander.animalSounds[Random.Range(0, Wander.animalSounds.Length)];
        if (clip != null) audioSource.PlayOneShot(clip, volume);
    }

    /* PROMPT */
    void RefreshPrompt()
    {
        if (promptText == null) return;

        /* Refreshed every frame she's looked at, so the countdown ticks live. */
        if (HasMilk)
            promptText.text = "Ready to milk!\nPress A to milk her";
        else
            promptText.text = "Milked recently\nReady again in " + FormatHours(HoursUntilReady);
    }

    string NotReadyMessage()
    {
        return "This cow was milked not long ago -- ready again in " + FormatHours(HoursUntilReady) + ".";
    }

    /* "8 hours", "1 hour" -- in-game time, rounded up to whole hours. */
    static string FormatHours(float hours)
    {
        int h = Mathf.Max(1, Mathf.CeilToInt(hours));
        return h == 1 ? "1 hour" : h + " hours";
    }

    /* Total in-game hours since day 1 began. */
    static float GameHoursNow()
    {
        return GameClock.Instance != null ? GameClock.Instance.TotalHours : 0f;
    }
}
