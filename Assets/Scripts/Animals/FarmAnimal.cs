using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/* Shared base for NavMesh animals: freezes while paused or petted. */
public abstract class FarmAnimal : MonoBehaviour
{
    protected NavMeshAgent agent;
    protected bool isPaused;
    bool gamePaused;
    protected bool heldByPetting;

    public abstract bool CanBePetted { get; }

    /* Its everyday sounds (PettableAnimal falls back to these). */
    public abstract AudioClip[] Sounds { get; }

    /* PettableAnimal holds the animal still while it's being petted. */
    public void SetPetted(bool petted)
    {
        heldByPetting = petted;
        ApplyPause();
    }

    protected void HandlePauseChanged(bool paused)
    {
        gamePaused = paused;
        ApplyPause();
    }

    protected void ApplyPause()
    {
        isPaused = gamePaused || heldByPetting;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
            agent.isStopped = isPaused;
    }

    /* Like WaitForSeconds, but frozen while paused and can stop early. */
    protected IEnumerator WaitUnlessPaused(float seconds, Func<bool> stopEarly = null)
    {
        float elapsed = 0f;
        while (elapsed < seconds)
        {
            if (!isPaused)
            {
                elapsed += Time.deltaTime;
                if (stopEarly != null && stopEarly()) yield break;
            }
            yield return null;
        }
    }
}
