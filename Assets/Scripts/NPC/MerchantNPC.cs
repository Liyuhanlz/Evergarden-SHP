using UnityEngine;

/* Tutorial merchant: walks up to the player, gives the tutorial, then goes
   back to run the shop booth. */
public class MerchantNPC : NPCBase
{
    enum State { Idle, WalkToPlayer, Tutorial, WalkToBooth, Merchant }

    [Header("Merchant Setup")]
    [Tooltip("Drag the booth/counter Transform here -- where the NPC settles")]
    public Transform boothTransform;

    [Tooltip("If the booth sits somewhere the NavMesh can't quite reach (e.g. under a low canopy), the NPC snaps into place once it's stopped moving and gotten at least this close -- rather than never arriving")]
    public float boothSettleDistance = 3f;

    [TextArea(2, 4)]
    [Tooltip("Lines shown during the tutorial dialogue, one bubble per entry")]
    public string[] tutorialLines;

    State state = State.Idle;
    bool tutorialDone = false;

    protected override void Awake()
    {
        base.Awake();
        agent.speed = 1.4f;
    }

    protected override void Update()
    {
        base.Update();

        switch (state)
        {
            case State.WalkToPlayer: UpdateWalkToPlayer(); break;
            case State.WalkToBooth: UpdateWalkToBooth(); break;
        }
    }

    void BeginTutorialSequence()
    {
        state = State.WalkToPlayer;
        MoveTo(playerTransform.position);
    }

    void UpdateWalkToPlayer()
    {
        /* keep following in case player moves */
        MoveTo(playerTransform.position);

        if (HasArrived(playerTransform.position))
        {
            StopMoving();
            FaceTarget(playerTransform);
            state = State.Tutorial;
            StartDialogue(tutorialLines);
        }
    }

    protected override void OnDialogueComplete()
    {
        tutorialDone = true;

        if (boothTransform == null)
        {
            Debug.LogWarning($"[{name}] No booth transform assigned -- staying put.");
            state = State.Merchant;
            return;
        }

        state = State.WalkToBooth;
        MoveTo(boothTransform.position);
    }

    void UpdateWalkToBooth()
    {
        bool reachedExactly = HasArrived(boothTransform.position);

        /* Settle in if he's stuck close to the booth. */
        bool stoppedNearby = !agent.pathPending && !agent.hasPath
            && Vector3.Distance(transform.position, boothTransform.position) <= boothSettleDistance;

        if (reachedExactly || stoppedNearby)
        {
            StopMoving();

            /* Disable the agent so it doesn't override the snap to the booth. */
            agent.enabled = false;
            transform.position = boothTransform.position;
            transform.rotation = boothTransform.rotation;

            state = State.Merchant;
            Debug.Log($"[{name}] Arrived at booth -- now merchant.");
        }
    }

    protected override void OnPlayerEnterRange()
    {
        if (state == State.Idle)
        {
            BeginTutorialSequence();
            return;
        }

        if (state == State.Merchant)
            FaceTarget(playerTransform);
    }

    public bool TutorialDone => tutorialDone;

    /* True once he's settled at the booth; the shop opens only then. */
    public bool IsAtBooth => state == State.Merchant;
}
