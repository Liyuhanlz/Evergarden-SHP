using UnityEngine;

/* Shows a hand hint for whatever is left to end the day: ring the bell or
   open the barn doors. */
public class BarnHint : MonoBehaviour
{
    public Barn barn;

    [Tooltip("The open-door cue only shows while the player's head is this close to the barn doors")]
    public float nearBarnRange = 14f;

    [Tooltip("Seconds the ring-the-bell cue stays up at most (it also goes as soon as the bell is rung)")]
    public float bellCueSeconds = 20f;

    [TextArea(1, 3)]
    public string openDoorText = "The animals are waiting!\nHold Grip on a barn door and pull it open";

    [Tooltip("From this in-game hour on, the evening reminder shows once (until the next morning)")]
    public int eveningHour = 18;

    [Tooltip("Seconds the evening reminder stays by the player's hand")]
    public float eveningCueSeconds = 12f;

    [TextArea(1, 3)]
    public string eveningText = "It's getting dark!\nRing the bell by the barn to bring the animals in and end the day";

    [TextArea(1, 3)]
    public string ringBellText = "Doors are open!\nPull the bell rope to call the animals in";

    enum Cue { None, OpenDoor, RingBell, Evening }
    Cue showing = Cue.None;

    /* Set when the player opens a door during the day. */
    bool doorsOpenedByPlayer;
    float bellCueTimer;
    bool alertedRingBell;
    int eveningShownDay = -1;
    float eveningTimer;

    void Awake()
    {
        if (barn == null) barn = GetComponent<Barn>();
        if (barn == null) barn = FindFirstObjectByType<Barn>();
    }

    void Update()
    {
        if (barn == null) return;

        /* Watch for the player opening a door while the herd is out. */
        if (barn.CurrentState == Barn.State.Out)
        {
            foreach (SwingDoor d in barn.doors)
            {
                if (d != null && d.IsHeld && d.IsOpen && !doorsOpenedByPlayer)
                {
                    doorsOpenedByPlayer = true;
                    bellCueTimer = bellCueSeconds;
                    alertedRingBell = false;
                }
            }
            if (!barn.AnyDoorOpen) doorsOpenedByPlayer = false;
        }
        else
        {
            doorsOpenedByPlayer = false;
        }

        if (doorsOpenedByPlayer && showing == Cue.RingBell)
        {
            bellCueTimer -= Time.deltaTime;
            if (bellCueTimer <= 0f) doorsOpenedByPlayer = false;
        }

        UpdateEvening();

        Cue want = Cue.None;
        if (barn.CurrentState == Barn.State.BringingIn && !barn.AnyDoorOpen)
            want = Cue.OpenDoor;
        else if (doorsOpenedByPlayer && PlayerNearBarn())
            want = Cue.RingBell;
        else if (eveningTimer > 0f)
            want = Cue.Evening;

        if (want != showing) Show(want);
    }

    /* Once each evening, remind the player the bell ends the day. */
    void UpdateEvening()
    {
        GameClock clock = GameClock.Instance;
        if (clock == null) return;

        if (barn.CurrentState != Barn.State.Out) { eveningTimer = 0f; return; }
        if (eveningTimer > 0f && !clock.IsPaused) eveningTimer -= Time.deltaTime;

        /* Hours after midnight still count as the same night. */
        bool night = clock.CurrentHour >= eveningHour || clock.CurrentHour < clock.dayStartHour;
        if (!night || clock.IsPaused || eveningShownDay == clock.CurrentDay) return;

        eveningShownDay = clock.CurrentDay;
        eveningTimer = eveningCueSeconds;
        HUD.Instance?.ShowAlert("Evening! Ring the bell by the barn to call the animals in and end the day.");
    }

    bool PlayerNearBarn()
    {
        Camera cam = Camera.main;
        if (cam == null || barn.doorFront == null) return true;
        return Vector3.Distance(cam.transform.position, barn.doorFront.position) <= nearBarnRange;
    }

    void Show(Cue cue)
    {
        ControllerHint hint = ControllerHint.Instance;
        if (hint == null) { showing = cue; return; }

        /* Something else (tutorial, a first-time hint) is using it -- wait. */
        if (cue != Cue.None && showing == Cue.None && hint.IsShowing) return;

        if (cue == Cue.None)
        {
            if (showing != Cue.None) hint.Hide();
            showing = Cue.None;
            return;
        }

        string text = cue == Cue.OpenDoor ? openDoorText : cue == Cue.RingBell ? ringBellText : eveningText;
        hint.Show(HintHand.Right, HintButton.Grip, text);
        ControllerHint.Buzz(hint.HandTransform(HintHand.Right), 0.25f, 0.1f);
        showing = cue;

        if (cue == Cue.RingBell && !alertedRingBell)
        {
            alertedRingBell = true;
            HUD.Instance?.ShowAlert("Doors are open -- ring the bell to call the animals in for the night.");
        }
    }

    void OnDisable()
    {
        if (showing != Cue.None && ControllerHint.Instance != null) ControllerHint.Instance.Hide();
        showing = Cue.None;
    }
}
