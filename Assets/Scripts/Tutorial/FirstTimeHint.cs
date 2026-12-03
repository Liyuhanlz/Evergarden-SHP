using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/* One-time hint shown the first time the player reaches (or picks up)
   this object. */
public class FirstTimeHint : MonoBehaviour
{
    public enum ShowWhen { PlayerNear, Held }

    [Tooltip("Unique name -- used to remember that this hint has been seen")]
    public string hintId = "hint";
    public ShowWhen showWhen = ShowWhen.PlayerNear;
    [Tooltip("PlayerNear: how close the player's head has to get")]
    public float radius = 2.5f;

    [Header("Hint")]
    public HintHand hand = HintHand.Right;
    public HintButton button = HintButton.Primary;
    public HintButton secondButton = HintButton.None;
    [TextArea(1, 3)] public string label = "Press A";
    public float showSeconds = 10f;

    [Tooltip("Only start offering the hint once the player has been away from it at least once " +
             "(the farmhouse: no 'go inside' hint the moment you've just stepped out)")]
    public bool armAfterLeaving = false;
    bool armed;

    /* one at a time, never stacked */
    static FirstTimeHint showing;

    XRBaseInteractable grab;
    Transform head;
    float shownFor;
    bool seen;

    void Start()
    {
        seen = TutorialProgress.HintSeen(hintId);
        grab = GetComponentInChildren<XRBaseInteractable>();
        if (Camera.main != null) head = Camera.main.transform;
    }

    void OnDisable()
    {
        if (showing == this) Close();
    }

    void Update()
    {
        if (showing == this)
        {
            shownFor += Time.unscaledDeltaTime;
            bool used = shownFor > 0.4f && (ControllerHint.IsPressed(hand, button) ||
                                            (secondButton != HintButton.None && ControllerHint.IsPressed(hand, secondButton)));
            if (used || shownFor >= showSeconds || !ConditionMet(1.6f)) Close();
            return;
        }

        if (seen || showing != null || ControllerHint.Instance == null) return;
        /* something else is using it */
        if (ControllerHint.Instance.IsShowing) return;
        /* the practice yard runs its own hints */
        if (TutorialManager.Instance != null) return;
        /* not while the start menu is up */
        if (StartMenu.InMenu) return;

        if (!armed)
        {
            if (!armAfterLeaving || !ConditionMet(2f)) armed = true;
            return;
        }

        if (!ConditionMet(1f)) return;

        /* Another object with the same id may have shown it. */
        if (TutorialProgress.HintSeen(hintId)) { seen = true; return; }
        Open();
    }

    bool ConditionMet(float radiusScale)
    {
        if (showWhen == ShowWhen.Held)
        {
            if (grab == null) return false;
            foreach (var interactor in grab.interactorsSelecting)
                if (!(interactor is XRSocketInteractor)) return true;
            return false;
        }

        if (head == null) return false;
        Vector3 d = head.position - transform.position;
        d.y = 0f;
        return d.magnitude <= radius * radiusScale;
    }

    void Open()
    {
        showing = this;
        shownFor = 0f;
        seen = true;
        TutorialProgress.MarkHintSeen(hintId);
        ControllerHint.Instance.Show(hand, button, label, secondButton);
        ControllerHint.Buzz(ControllerHint.Instance.HandTransform(hand), 0.25f, 0.1f);
    }

    void Close()
    {
        if (showing == this) showing = null;
        if (ControllerHint.Instance != null) ControllerHint.Instance.Hide();
    }
}
