using System;
using UnityEngine;

/* The tutorial guide NPC: walks to each step and holds the practice
   conversation. spokenLines lets the bake voice the tutorial lines. */
public class TutorialGuideNPC : NPCBase
{
    [Header("Talk step")]
    [Tooltip("The conversation for the 'press A to talk' step, one bubble per entry")]
    public string[] talkLines =
    {
        "Hi, welcome to Evergarden! When you've read what someone says, press A to carry on."
    };

    [HideInInspector]
    [Tooltip("Filled automatically from TutorialManager's steps so the Read Aloud bake records them")]
    public string[] spokenLines = new string[0];

    Action onTalkDone;
    Vector3? destination;

    public bool IsTalking => isTalking;

    protected override void Update()
    {
        base.Update();

        if (destination.HasValue && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            if (HasArrived(destination.Value))
            {
                StopMoving();
                destination = null;
            }
        }
        else if (playerTransform != null && !destination.HasValue)
        {
            FaceTarget(playerTransform);
        }
    }

    public void WalkTo(Transform spot)
    {
        if (spot == null || agent == null || !agent.enabled || !agent.isOnNavMesh) return;
        destination = spot.position;
        MoveTo(spot.position);
    }

    public void Talk(Action done)
    {
        onTalkDone = done;
        StopMoving();
        destination = null;
        StartDialogue(talkLines);
    }

    protected override void OnDialogueComplete()
    {
        Action cb = onTalkDone;
        onTalkDone = null;
        cb?.Invoke();
    }
}
