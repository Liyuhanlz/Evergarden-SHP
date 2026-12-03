using UnityEngine;

/* Applies the player's chosen turn style when the scene starts. */
public class TurnStyleApplier : MonoBehaviour
{
    void Start()
    {
        if (TutorialProgress.HasTurnStyle)
            TutorialProgress.ApplyTurnStyle(gameObject, TutorialProgress.UseSnapTurn);
    }
}
