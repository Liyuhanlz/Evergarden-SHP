using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

public enum TutorialStepType
{
    /* "meet your controllers": find and press this one button */
    PressButton,
    /* pick smooth/snap turning on the welcome panel (trigger + ray) */
    ChooseComfort,
    /* right stick */
    Turn,
    /* left stick, walk into the glowing marker */
    MoveToMarker,
    /* A to talk, A for each next line */
    TalkToGuide,
    /* grip on Target */
    GrabObject,
    /* swing the hoe at a practice tile */
    TillSoil,
    /* tip the seed bag over tilled soil */
    PlantSeed,
    /* pour the watering can over the seeded tile */
    WaterSoil,
    /* left Y */
    OpenInventory,
    /* trigger on the Tools tab, then flick the right stick */
    BrowseTools,
    /* left Y again */
    CloseInventory,
    /* stroke any PettableAnimal with an empty hand */
    PetAnimal,
    /* grab the bell rope and pull it */
    RingBell,
    /* left Menu */
    OpenPause,
    /* Resume -- the last step, then off to the farm */
    ClosePause
}

[Serializable]
public class TutorialStep
{
    [Tooltip("Steps with the same section share one counter, e.g. 'Meet your controllers 3/11'")]
    public string section = "Learn by doing";
    public string title = "Step";
    public TutorialStepType type;

    [TextArea(2, 4)] public string instruction;
    [Tooltip("Said and shown if the player hasn't managed the step after the nudge delay")]
    [TextArea(2, 4)] public string nudge;

    [Header("Controller hint")]
    public HintHand hand = HintHand.Right;
    public HintButton button = HintButton.None;
    public HintButton secondButton = HintButton.None;
    public string hintLabel;

    [Header("Scene references")]
    [Tooltip("MoveToMarker: the marker to walk to. GrabObject: the thing to pick up.")]
    public Transform target;
    [Tooltip("Optional: where the guide walks to for this step")]
    public Transform guideSpot;
    [Tooltip("Optional: switched on for this step only (e.g. a glowing spot under the bell)")]
    public GameObject highlight;
}

/* Runs the tutorial one step at a time; each step waits for the player to
   do it, with an instruction, voice line, button hint and nudges. */
public class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }

    public List<TutorialStep> steps = new List<TutorialStep>();

    [Header("Player")]
    [Tooltip("The XR Origin -- its yaw is what the turn providers rotate")]
    public Transform xrOrigin;
    public Transform head;
    public Transform rightController;

    [Header("Guide")]
    public TutorialGuideNPC guide;
    [Tooltip("How close the player has to be to the guide for A to start talking")]
    public float talkRange = 3f;
    [Tooltip("Where the dialogue box floats during the conversation: beside the guide's head " +
             "(metres to the side as seen by the player, and up from the guide's feet), so it never covers them")]
    public float dialogueSideOffset = 0.75f;
    public float dialogueHeight = 1.75f;

    [Header("Panels")]
    [Tooltip("Shown first: turn-style choice + Skip")]
    public GameObject welcomePanel;
    public float welcomeDistance = 1.5f;
    [Tooltip("World Space canvas that floats in front of the player with the current step")]
    public Transform instructionPanel;
    public TMP_Text stepCounterText;
    public TMP_Text titleText;
    public TMP_Text instructionText;
    public float panelDistance = 1.6f;
    public float panelHeight = -0.25f;
    [Tooltip("How far up/down (degrees) the panel follows the player's gaze")]
    public float panelMaxPitchUp = 40f;
    public float panelMaxPitchDown = 30f;
    [Tooltip("While the backpack or pause menu is open the panel moves off to the left by this many degrees, so it never covers them (or the tool rack)")]
    public float panelSideAngleWithMenu = 48f;

    [Header("Turn progress")]
    [Tooltip("Shown under the instruction while turning: how far round the player has got")]
    public GameObject progressBar;
    public UnityEngine.UI.Image progressFill;
    public TMP_Text progressLabel;

    [Header("Voice")]
    [Tooltip("The mute button's label on the instruction panel")]
    public TMP_Text muteLabel;
    const string MuteKey = "Tutorial_VoiceMuted";
    public static bool VoiceMuted => PlayerPrefs.GetInt(MuteKey, 0) == 1;
    [Tooltip("Panel re-centres once the player looks this far away from it")]
    public float panelFollowAngle = 35f;
    public float panelFollowSpeed = 3f;

    [Header("Practice farm")]
    [Tooltip("The tiles the farming steps check -- leave empty to use every Farmland in the scene")]
    public Farmland[] practiceTiles;
    public SeedBag seedBag;
    public Transform wateringCan;
    [Tooltip("Seeds put in the bag for practice if it has none set")]
    public CropData practiceSeed;
    public int practiceSeedCount = 10;
    public BellRope bellRope;

    [Header("Tuning")]
    public float turnDegrees = 90f;
    public float markerRadius = 1.2f;
    public float nudgeDelay = 20f;
    public float nudgeRepeat = 20f;
    [Tooltip("Pause between finishing one step and starting the next")]
    public float stepGap = 1.6f;
    [Tooltip("Shorter pause between the quick 'meet your controllers' presses")]
    public float introStepGap = 0.8f;
    public string[] praiseLines = { "Nice!", "Great job!", "Perfect!", "You got it!" };

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip successClip;

    [Header("Finish")]
    [Tooltip("Where the player goes when the tutorial ends or is skipped -- the home room")]
    public string finishScene = TutorialProgress.MenuScene;
    public string finishMessage = "Heading home...";

    int index = -1;
    bool transitioning;
    float stepTime, nextNudge;

    /* per-step state */
    bool comfortChosen, talkStarted, talkDone, bellRung, aWasDown, aArmed;
    bool sawToolTab, flicked, reopenHintShown;
    string hintKey;
    float turned, lastYaw;
    bool panelCentred, lastMenuOpen;

    public int CurrentIndex => index;
    TutorialStep Current => index >= 0 && index < steps.Count ? steps[index] : null;

    [Tooltip("Editor only: run the tutorial on Play even if it's already been finished")]
    public bool alwaysRunInEditor = true;

    void Awake()
    {
        Instance = this;
        if (steps == null || steps.Count == 0) steps = DefaultSteps();

        /* Already finished, so go straight to the farm. */
        bool runAnyway = TutorialProgress.Requested || (Application.isEditor && alwaysRunInEditor);
        TutorialProgress.Requested = false;
        if (TutorialProgress.IsDone && !runAnyway)
        {
            enabled = false;
            SceneManager.LoadScene(finishScene);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (!enabled) return;
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (practiceTiles == null || practiceTiles.Length == 0)
            practiceTiles = FindObjectsByType<Farmland>(FindObjectsSortMode.None);
        if (bellRope != null) bellRope.onPulled.AddListener(() => bellRung = true);

        StockSeedBag();
        TextToSpeech.Prewarm();
        ApplyMute();

        if (welcomePanel != null) welcomePanel.SetActive(false);
        StartCoroutine(BeginAfterFade());
    }

    IEnumerator BeginAfterFade()
    {
        yield return ScreenFader.In();
        yield return new WaitForSecondsRealtime(0.5f);
        EnterStep(0);
    }

    void StockSeedBag()
    {
        if (seedBag == null) seedBag = FindFirstObjectByType<SeedBag>();
        if (wateringCan == null)
        {
            Watering can = FindFirstObjectByType<Watering>();
            if (can != null) wateringCan = can.transform;
        }
        if (seedBag == null) return;
        if (seedBag.seedData == null) seedBag.seedData = practiceSeed;
        if (seedBag.seedData != null && SeedInventory.Instance != null &&
            SeedInventory.Instance.GetCount(seedBag.seedData) < practiceSeedCount)
            SeedInventory.Instance.AddSeed(seedBag.seedData, practiceSeedCount);
    }

    /* Step flow */
    void EnterStep(int i)
    {
        index = i;
        TutorialStep s = Current;
        if (s == null) { Finish(); return; }

        stepTime = 0f;
        nextNudge = nudgeDelay;
        talkStarted = talkDone = bellRung = sawToolTab = flicked = reopenHintShown = false;
        aWasDown = aArmed = false;
        turned = 0f;
        hintKey = "open";
        if (xrOrigin != null) lastYaw = xrOrigin.eulerAngles.y;

        /* Hide the step panel during the welcome panel. */
        bool welcome = s.type == TutorialStepType.ChooseComfort && welcomePanel != null;
        if (welcomePanel != null) welcomePanel.SetActive(welcome);
        if (welcome) PlaceInFront(welcomePanel.transform, welcomeDistance, 0f);
        if (instructionPanel != null) instructionPanel.gameObject.SetActive(!welcome);
        if (s.type == TutorialStepType.ChooseComfort) comfortChosen = false;

        if (s.type == TutorialStepType.MoveToMarker && s.target != null)
            s.target.gameObject.SetActive(true);
        if (s.highlight != null) s.highlight.SetActive(true);
        SetProgress(s.type == TutorialStepType.Turn, 0f);

        if (stepCounterText != null) stepCounterText.text = SectionCounter(i);
        if (titleText != null) titleText.text = s.title;
        if (instructionText != null) instructionText.text = s.instruction;
        panelCentred = false;

        ShowHint(s, s.button, s.hintLabel);
        if (guide != null && s.guideSpot != null) guide.WalkTo(s.guideSpot);
        Say(s.instruction);
    }

    string SectionCounter(int i)
    {
        string section = steps[i].section;
        int first = i, total = 0;
        while (first > 0 && steps[first - 1].section == section) first--;
        for (int k = first; k < steps.Count && steps[k].section == section; k++) total++;
        return section + "  " + (i - first + 1) + "/" + total;
    }

    void ShowHint(TutorialStep s, HintButton button, string label, HintButton second = HintButton.None)
    {
        if (ControllerHint.Instance == null) return;
        if (second == HintButton.None) second = s.secondButton;
        ControllerHint.Instance.Show(s.hand, button, label, second);
    }

    void Update()
    {
        /* The day never moves on in the practice yard */
        if (GameClock.Instance != null && !GameClock.Instance.IsPaused) GameClock.Instance.IsPaused = true;

        FollowPanel();

        TutorialStep s = Current;
        if (s == null || transitioning) return;

        stepTime += Time.unscaledDeltaTime;
        if (stepTime >= nextNudge)
        {
            nextNudge += nudgeRepeat;
            Nudge(s);
        }

        if (IsComplete(s)) StartCoroutine(CompleteStep());
    }

    void Nudge(TutorialStep s)
    {
        string line = string.IsNullOrEmpty(s.nudge) ? s.instruction : s.nudge;
        if (instructionText != null) instructionText.text = s.instruction + "\n\n<color=#FFD34D>" + line + "</color>";
        if (ControllerHint.Instance != null) ControllerHint.Instance.SetUrgent(true);
        /* Shown, not said again -- repeating the voice got naggy */
    }

    IEnumerator CompleteStep()
    {
        transitioning = true;
        TutorialStep s = Current;

        if (ControllerHint.Instance != null) ControllerHint.Instance.Hide();
        ControllerHint.Buzz(rightController, 0.3f, 0.1f);
        if (audioSource != null && successClip != null) audioSource.PlayOneShot(successClip);
        if (s != null && s.type == TutorialStepType.MoveToMarker && s.target != null)
            s.target.gameObject.SetActive(false);
        if (s != null && s.highlight != null) s.highlight.SetActive(false);
        if (s != null && s.type == TutorialStepType.Turn) SetProgress(true, 1f);
        if (welcomePanel != null) welcomePanel.SetActive(false);
        if (instructionPanel != null && !instructionPanel.gameObject.activeSelf)
        {
            instructionPanel.gameObject.SetActive(true);
            panelCentred = false;
            PlaceInFront(instructionPanel, panelDistance, panelHeight);
        }

        bool last = index >= steps.Count - 1;
        if (!last && praiseLines != null && praiseLines.Length > 0)
        {
            string praise = praiseLines[UnityEngine.Random.Range(0, praiseLines.Length)];
            if (instructionText != null) instructionText.text = "<size=140%>" + praise + "</size>";
            if (s != null && s.type == TutorialStepType.Turn) { yield return new WaitForSecondsRealtime(0.4f); SetProgress(false, 0f); }
            yield return new WaitForSecondsRealtime(s != null && s.type == TutorialStepType.PressButton ? introStepGap : stepGap);
            /* the button may still be held -- wait for it to come up before the next one is checked */
            while (s != null && s.type == TutorialStepType.PressButton && ControllerHint.IsPressed(s.hand, s.button))
                yield return null;
            if (MenuManager.Instance != null && s != null && s.type == TutorialStepType.PressButton)
                MenuManager.Instance.CloseAllMenus();
        }

        transitioning = false;
        if (last) Finish();
        else EnterStep(index + 1);
    }

    bool IsComplete(TutorialStep s)
    {
        MenuManager menu = MenuManager.Instance;

        switch (s.type)
        {
            case TutorialStepType.PressButton:
                /* Don't let Y/Menu actually open menus here. */
                if (menu != null && (menu.InventoryOpen || Time.timeScale < 0.5f)) menu.CloseAllMenus();
                return ControllerHint.IsPressed(s.hand, s.button);

            case TutorialStepType.ChooseComfort:
                return comfortChosen;

            case TutorialStepType.Turn:
                if (xrOrigin == null) return true;
                float yaw = xrOrigin.eulerAngles.y;
                turned += Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
                lastYaw = yaw;
                SetProgress(true, turned / turnDegrees);
                return turned >= turnDegrees;

            case TutorialStepType.MoveToMarker:
                if (s.target == null || head == null) return true;
                Vector3 d = head.position - s.target.position;
                d.y = 0f;
                return d.magnitude <= markerRadius;

            case TutorialStepType.TalkToGuide:
                UpdateTalk();
                return talkDone;

            case TutorialStepType.GrabObject:
                return s.target == null || HeldByHand(s.target);

            case TutorialStepType.TillSoil:
                return AnyTile(t => t.state != Farmland.TileState.Grass);

            case TutorialStepType.PlantSeed:
                FetchToolHints(s, seedBag != null ? seedBag.transform : null, "Tip it over the soil");
                return AnyTile(t => t.state == Farmland.TileState.Planted || t.state == Farmland.TileState.Watered);

            case TutorialStepType.WaterSoil:
                FetchToolHints(s, wateringCan, "Tilt it over your seeds");
                return AnyTile(t => t.state == Farmland.TileState.Watered);

            case TutorialStepType.OpenInventory:
                return menu == null || menu.InventoryOpen;

            case TutorialStepType.BrowseTools:
                return UpdateBrowseTools(s, menu);

            case TutorialStepType.CloseInventory:
                return menu == null || !menu.InventoryOpen;

            case TutorialStepType.PetAnimal:
                PetHints(s);
                foreach (PettableAnimal a in FindObjectsByType<PettableAnimal>(FindObjectsSortMode.None))
                    if (a.IsBeingPetted) return true;
                return false;

            case TutorialStepType.RingBell:
                return bellRung || bellRope == null;

            case TutorialStepType.OpenPause:
                return menu == null || (menu.pausePanel != null && menu.pausePanel.activeInHierarchy);

            case TutorialStepType.ClosePause:
                ResumeHints(s, menu);
                return menu == null || Time.timeScale > 0.5f;
        }
        return false;
    }

    /* True only while a hand or ray holds it. */
    static bool HeldByHand(Transform t)
    {
        var grab = t.GetComponentInChildren<XRBaseInteractable>();
        if (grab == null) return true;
        foreach (var interactor in grab.interactorsSelecting)
            if (!(interactor is XRSocketInteractor)) return true;
        return false;
    }

    /* Steps for taking a tool out of the backpack. */
    void FetchToolHints(TutorialStep s, Transform tool, string useLabel)
    {
        MenuManager menu = MenuManager.Instance;
        string key;
        if (tool != null && HeldByHand(tool)) key = "use";
        else if (menu != null && menu.InventoryOpen) key = "grab";
        else key = "open";
        if (key == hintKey) return;
        hintKey = key;

        if (ControllerHint.Instance == null) return;
        if (key == "open") ControllerHint.Instance.Show(s.hand, s.button, s.hintLabel);
        else if (key == "grab") ControllerHint.Instance.Show(HintHand.Right, HintButton.Grip, "Flick to it, then hold Grip");
        else ControllerHint.Instance.Show(HintHand.Right, HintButton.None, useLabel);
    }

    /* Petting needs an empty hand. */
    void PetHints(TutorialStep s)
    {
        bool holding = false;
        foreach (XRDirectInteractor hand in FindObjectsByType<XRDirectInteractor>(FindObjectsSortMode.None))
            if (hand.hasSelection) holding = true;

        string key = holding ? "drop" : "pet";
        if (key == hintKey || ControllerHint.Instance == null) return;
        hintKey = key;

        if (holding) ControllerHint.Instance.Show(HintHand.Right, HintButton.Grip, "Let go of Grip to put it down first");
        else ControllerHint.Instance.Show(s.hand, s.button, s.hintLabel);
    }

    /* Point to Back first if not on the pause panel. */
    void ResumeHints(TutorialStep s, MenuManager menu)
    {
        bool inSubPanel = false;
        ControlsSheet sheet = FindFirstObjectByType<ControlsSheet>();
        if (sheet != null && sheet.gameObject.activeInHierarchy) inSubPanel = true;
        TurnSettingsPanel turnPanel = FindFirstObjectByType<TurnSettingsPanel>();
        if (turnPanel != null && turnPanel.gameObject.activeInHierarchy) inSubPanel = true;
        if (menu != null && menu.settingsPanel != null && menu.settingsPanel.activeInHierarchy) inSubPanel = true;

        string key = inSubPanel ? "back" : "resume";
        if (key == hintKey) return;
        hintKey = key;

        if (instructionText != null)
            instructionText.text = inSubPanel
                ? "Point at the Back button and pull the trigger to return to the pause menu."
                : s.instruction;
        if (ControllerHint.Instance != null)
            ControllerHint.Instance.Show(HintHand.Right, HintButton.Trigger, inSubPanel ? "Point at Back, pull Trigger" : s.hintLabel);
    }

    bool AnyTile(Func<Farmland, bool> test)
    {
        if (practiceTiles == null) return false;
        foreach (Farmland t in practiceTiles)
            if (t != null && test(t)) return true;
        return false;
    }

    /* Start talking when A is released, so the first line isn't skipped. */
    void UpdateTalk()
    {
        if (talkStarted || guide == null) return;

        bool near = head != null && Vector3.Distance(VectorExt.Flat(head.position), VectorExt.Flat(guide.transform.position)) <= talkRange;
        bool aDown = XRInput.Button(XRNode.RightHand, CommonUsages.primaryButton);

        if (near && aDown && !aWasDown) aArmed = true;
        if (aArmed && !aDown)
        {
            talkStarted = true;
            if (ControllerHint.Instance != null)
                ControllerHint.Instance.Show(HintHand.Right, HintButton.Primary, "Read it, then press A");

            /* Bring the dialogue box in front of the player. */
            Canvas box = DialogueManager.Instance != null ? DialogueManager.Instance.dialogueBoxCanvas : null;
            if (box != null) PlaceBesideGuide(box.transform);
            if (instructionPanel != null) instructionPanel.gameObject.SetActive(false);

            guide.Talk(() =>
            {
                talkDone = true;
                if (instructionPanel != null) instructionPanel.gameObject.SetActive(true);
            });
        }
        aWasDown = aDown;
    }

    bool UpdateBrowseTools(TutorialStep s, MenuManager menu)
    {
        if (menu == null) return true;

        if (!menu.InventoryOpen)
        {
            /* Closed the backpack before browsing -- point them back at Y */
            if (!reopenHintShown && ControllerHint.Instance != null)
            {
                reopenHintShown = true;
                sawToolTab = false;
                ControllerHint.Instance.Show(HintHand.Left, HintButton.Secondary, "Press Y to open your backpack");
            }
            return false;
        }

        if (reopenHintShown)
        {
            reopenHintShown = false;
            ShowHint(s, s.button, s.hintLabel);
        }

        if (menu.ToolInventoryOpen && !sawToolTab)
        {
            sawToolTab = true;
            if (ControllerHint.Instance != null)
                ControllerHint.Instance.Show(HintHand.Right, HintButton.Thumbstick, "Flick the right stick left or right");
        }

        if (sawToolTab && menu.ToolInventoryOpen)
        {
            Vector2 axis = XRInput.Stick(XRNode.RightHand);
            if (Mathf.Abs(axis.x) > 0.6f) flicked = true;
        }
        return flicked;
    }


    void Say(string line)
    {
        if (string.IsNullOrEmpty(line) || VoiceMuted) return;
        TextToSpeech.Speak(StripTags(line));
    }

    /* Mute button (instruction panel) */
    public void ToggleMute()
    {
        PlayerPrefs.SetInt(MuteKey, VoiceMuted ? 0 : 1);
        PlayerPrefs.Save();
        ApplyMute();
        if (VoiceMuted) TextToSpeech.Stop();
        else if (Current != null && !transitioning) Say(Current.instruction);
    }

    void ApplyMute()
    {
        if (muteLabel != null) muteLabel.text = VoiceMuted ? "Voice: Off" : "Voice: On";
        if (DialogueManager.Instance != null) DialogueManager.Instance.voiceEnabled = !VoiceMuted;
    }

    /* Turn progress bar */
    void SetProgress(bool show, float amount)
    {
        if (progressBar != null && progressBar.activeSelf != show) progressBar.SetActive(show);
        if (!show) return;
        amount = Mathf.Clamp01(amount);
        if (progressFill != null) progressFill.fillAmount = amount;
        if (progressLabel != null)
            progressLabel.text = amount >= 1f ? "All the way round!"
                : "Turned " + Mathf.RoundToInt(amount * turnDegrees) + "\u00B0 of " + Mathf.RoundToInt(turnDegrees) + "\u00B0";
    }

    static string StripTags(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", "");

    /* Instruction panel: lazy-follow */
    void FollowPanel()
    {
        if (instructionPanel == null || head == null) return;

        Vector3 flat = VectorExt.Flat(head.forward);
        if (flat.sqrMagnitude < 0.001f) return;
        flat.Normalize();

        bool menuOpen = MenuManager.Instance != null &&
                        (MenuManager.Instance.InventoryOpen || Time.timeScale < 0.5f);
        if (menuOpen != lastMenuOpen) { lastMenuOpen = menuOpen; panelCentred = false; }

        Vector3 goal;
        if (menuOpen)
        {
            /* Off to the left at eye height. */
            Vector3 side = Quaternion.AngleAxis(-panelSideAngleWithMenu, Vector3.up) * flat;
            goal = head.position + side * panelDistance;
        }
        else
        {
            /* Follow where the player looks. */
            float pitch = Mathf.Asin(Mathf.Clamp(head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -panelMaxPitchDown, panelMaxPitchUp);
            Vector3 dir = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, flat)) * flat;
            goal = head.position + dir * panelDistance + Vector3.up * panelHeight * Mathf.Cos(pitch * Mathf.Deg2Rad);
        }

        Vector3 toPanel = instructionPanel.position - head.position;
        float off = Vector3.Angle(goal - head.position, toPanel);
        float dist = toPanel.magnitude;

        if (!panelCentred || off > panelFollowAngle || Mathf.Abs(dist - panelDistance) > 0.6f)
            panelCentred = false;

        if (!panelCentred)
        {
            float k = 1f - Mathf.Exp(-panelFollowSpeed * Time.unscaledDeltaTime);
            instructionPanel.position = Vector3.Lerp(instructionPanel.position, goal, k);
            if ((instructionPanel.position - goal).sqrMagnitude < 0.0025f) panelCentred = true;
        }

        Vector3 away = instructionPanel.position - head.position;
        /* tilt to face the eyes, so it still reads when it sits low */
        if (away.sqrMagnitude > 0.001f) instructionPanel.rotation = Quaternion.LookRotation(away);
    }

    /* Beside the guide's head, facing the player. */
    void PlaceBesideGuide(Transform box)
    {
        if (guide == null || head == null) { PlaceInFront(box, 1.3f, -0.15f); return; }
        Vector3 toGuide = VectorExt.Flat(guide.transform.position - head.position);
        if (toGuide.sqrMagnitude < 0.001f) toGuide = VectorExt.Flat(head.forward);
        toGuide.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, toGuide);
        box.position = guide.transform.position + right * dialogueSideOffset + Vector3.up * dialogueHeight;
        Vector3 away = box.position - head.position;
        away.y = 0f;
        if (away.sqrMagnitude > 0.001f) box.rotation = Quaternion.LookRotation(away);
    }

    void PlaceInFront(Transform t, float distance, float height)
    {
        if (t == null || head == null) return;
        Vector3 fwd = VectorExt.Flat(head.forward);
        if (fwd.sqrMagnitude < 0.001f) fwd = VectorExt.Flat(xrOrigin != null ? xrOrigin.forward : Vector3.forward);
        fwd.Normalize();
        t.position = head.position + fwd * distance + Vector3.up * height;
        t.rotation = Quaternion.LookRotation(fwd);
    }

    /* Buttons (welcome panel) */
    public void ChooseSmoothTurn() => ChooseTurnStyle(false);
    public void ChooseSnapTurn() => ChooseTurnStyle(true);

    public void ChooseTurnStyle(bool snap)
    {
        TutorialProgress.ChooseTurnStyle(snap, xrOrigin != null ? xrOrigin.gameObject : null);
        comfortChosen = true;
    }

    public void SkipTutorial() => Finish();

    /* Finish */
    bool finishing;

    void Finish()
    {
        if (finishing) return;
        finishing = true;
        StartCoroutine(FinishRoutine());
    }

    IEnumerator FinishRoutine()
    {
        TutorialProgress.MarkDone();
        /* wake up back in the home room */
        TutorialProgress.ShowStartMenu = true;
        if (ControllerHint.Instance != null) ControllerHint.Instance.Hide();
        if (MenuManager.Instance != null) MenuManager.Instance.CloseAllMenus();
        Time.timeScale = 1f;

        if (ScreenFader.Instance != null) yield return ScreenFader.Instance.FadeOut(finishMessage);
        else yield return new WaitForSecondsRealtime(0.5f);

        SceneManager.LoadScene(finishScene);
    }

    /* Defaults / editor */
    [ContextMenu("Reset To Default Steps")]
    void ResetSteps()
    {
        steps = DefaultSteps();
        OnValidate();
    }

    void Reset() => steps = DefaultSteps();

    public static List<TutorialStep> DefaultSteps()
    {
        TutorialStep S(string title, TutorialStepType type, string instruction, string nudge,
                       HintHand hand, HintButton button, string label)
        {
            return new TutorialStep
            {
                title = title, type = type, instruction = instruction, nudge = nudge,
                hand = hand, button = button, hintLabel = label
            };
        }

        TutorialStep B(string title, HintHand hand, HintButton button, string instruction, string nudge, string label)
        {
            var st = S(title, TutorialStepType.PressButton, instruction, nudge, hand, button, label);
            st.section = "Meet your controllers";
            return st;
        }

        return new List<TutorialStep>
        {
            B("Left thumbstick", HintHand.Left, HintButton.Thumbstick,
              "Let's meet your controllers! This is the left thumbstick, under your left thumb. Push it in any direction.",
              "Rest your left thumb on the little stick on top of the left controller and push it.",
              "Left thumbstick: push it"),
            B("Left trigger", HintHand.Left, HintButton.Trigger,
              "This is the left trigger, under your left pointer finger. Squeeze it.",
              "It's the curved button on the front of the left controller, where your pointer finger rests.",
              "Left trigger: squeeze"),
            B("Left grip", HintHand.Left, HintButton.Grip,
              "This is the left grip, on the side under your middle finger. Squeeze it.",
              "Squeeze your left hand closed. The grip is on the inside of the handle.",
              "Left grip: squeeze"),
            B("X button", HintHand.Left, HintButton.Primary,
              "This is the X button, the lower button on top of the left controller. Press it.",
              "Move your left thumb to the round button closest to you and press it.",
              "X: press it"),
            B("Y button", HintHand.Left, HintButton.Secondary,
              "This is the Y button, just above X. Press it.",
              "It's the round button further from you, next to X.",
              "Y: press it"),
            B("Menu button", HintHand.Left, HintButton.Menu,
              "This is the Menu button, the small flat button on the left controller's face. Press it.",
              "It's the small button below X and Y. Press it with your left thumb.",
              "Menu: press it"),
            B("Right thumbstick", HintHand.Right, HintButton.Thumbstick,
              "Now the right controller. This is the right thumbstick. Push it in any direction.",
              "Rest your right thumb on the stick on top of the right controller and push it.",
              "Right thumbstick: push it"),
            B("Right trigger", HintHand.Right, HintButton.Trigger,
              "This is the right trigger, under your right pointer finger. Squeeze it.",
              "It's the curved button on the front of the right controller.",
              "Right trigger: squeeze"),
            B("Right grip", HintHand.Right, HintButton.Grip,
              "This is the right grip, under your right middle finger. Squeeze it.",
              "Squeeze your right hand closed around the handle.",
              "Right grip: squeeze"),
            B("A button", HintHand.Right, HintButton.Primary,
              "This is the A button, the lower button on top of the right controller. Press it.",
              "Move your right thumb to the round button closest to you and press it.",
              "A: press it"),
            B("B button", HintHand.Right, HintButton.Secondary,
              "And this is the B button, just above A. Press it. That's every button!",
              "It's the round button further from you, next to A.",
              "B: press it"),

            S("Comfort", TutorialStepType.ChooseComfort,
              "Now let's learn what they do! First, choose how turning should feel. Point your right hand at a button and pull the trigger.",
              "Aim the laser from your right hand at a button, then squeeze the trigger under your pointer finger.",
              HintHand.Right, HintButton.Trigger, "Point, then pull Trigger"),

            S("Turning", TutorialStepType.Turn,
              "Push the right thumbstick left or right to turn around.",
              "The right thumbstick is under your right thumb. Push it sideways.",
              HintHand.Right, HintButton.Thumbstick, "Right stick: turn"),

            S("Walking", TutorialStepType.MoveToMarker,
              "Push the left thumbstick to walk. Head over to the glowing circle.",
              "Use your left thumb on the left stick. Push it toward the glowing circle.",
              HintHand.Left, HintButton.Thumbstick, "Left stick: walk"),

            S("Talking", TutorialStepType.TalkToGuide,
              "Walk up to the farmer and press A to say hello.",
              "Get close to the farmer, then press the A button on your right controller.",
              HintHand.Right, HintButton.Primary, "Press A to talk"),

            S("Backpack", TutorialStepType.OpenInventory,
              "Your tools live in your backpack. Press Y on your left controller to open it.",
              "Y is the top button on your left controller.",
              HintHand.Left, HintButton.Secondary, "Press Y: backpack"),

            S("Tool rack", TutorialStepType.BrowseTools,
              "Point at the Tool tab and pull the trigger. Then flick the right stick to look through your tools.",
              "Aim your right hand's laser at the Tool tab and squeeze the trigger.",
              HintHand.Right, HintButton.Trigger, "Point at Tool tab, pull Trigger"),

            S("Grabbing", TutorialStepType.GrabObject,
              "Flick until you see the hoe, then reach out and hold the grip button to take it.",
              "The grip is on the side of your right controller, under your middle finger. Hold it while your hand touches the hoe.",
              HintHand.Right, HintButton.Grip, "Hold Grip to grab"),

            S("Close backpack", TutorialStepType.CloseInventory,
              "Keep holding the hoe, and press Y again to close your backpack.",
              "Same button as before, the top button on your left controller.",
              HintHand.Left, HintButton.Secondary, "Press Y to close"),

            S("Tilling", TutorialStepType.TillSoil,
              "Swing the hoe down onto a patch of grass to dig it up.",
              "Keep holding grip and tap the hoe's blade onto one of the grass tiles.",
              HintHand.Right, HintButton.Grip, "Keep holding Grip"),

            S("Planting", TutorialStepType.PlantSeed,
              "Just let go of the hoe. Dropped tools go back into your backpack by themselves, so there's no need to put them away. Now open your backpack again, take the seed bag, and tip it over the dug-up soil.",
              "Press Y, find the seed bag on the Tool tab, hold grip on it, then turn it upside down above the brown soil.",
              HintHand.Left, HintButton.Secondary, "Y, then grab the seed bag"),

            S("Watering", TutorialStepType.WaterSoil,
              "Last one! Get the watering can from your backpack and pour water on your seeds.",
              "Press Y, find the watering can, hold grip on it and tilt it over the tile you just planted.",
              HintHand.Left, HintButton.Secondary, "Y, then grab the watering can"),

            S("Petting", TutorialStepType.PetAnimal,
              "Let's say hi to the animals! Put down anything you're holding, then gently stroke the cat or the sheep with your open hand. No buttons needed.",
              "Hands empty, then slowly move your hand back and forth along the animal's back.",
              HintHand.Right, HintButton.None, "Stroke slowly"),

            S("The bell", TutorialStepType.RingBell,
              "On the farm, ringing the bell calls your animals home for the night. Walk over to the bell, grab its rope and pull it down.",
              "Hold grip on the rope's handle and yank it down.",
              HintHand.Right, HintButton.Grip, "Grab the rope, pull down"),

            S("Pause menu", TutorialStepType.OpenPause,
              "Press the Menu button on your left controller. That opens pause, where you can always find the controls sheet.",
              "It's the small button on the front of your left controller.",
              HintHand.Left, HintButton.Menu, "Press Menu: pause"),

            S("Ready!", TutorialStepType.ClosePause,
              "That's everything! Point at Resume and pull the trigger, and we'll head back to your room.",
              "Point at the Resume button and squeeze the trigger.",
              HintHand.Right, HintButton.Trigger, "Point at Resume, pull Trigger"),
        };
    }

    /* Copies the tutorial lines to the guide so the bake voices them. */
    void OnValidate()
    {
        if (guide == null || steps == null) return;
        var lines = new List<string>();
        foreach (TutorialStep s in steps)
        {
            if (!string.IsNullOrEmpty(s.instruction)) lines.Add(StripTags(s.instruction));
            if (!string.IsNullOrEmpty(s.nudge)) lines.Add(StripTags(s.nudge));
        }
        guide.spokenLines = lines.ToArray();
    }
}
