using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/* Grab interactable that holds the cat on its belly in either hand. */
public class CatGrabInteractable : XRGrabInteractable
{
    [Header("Belly Hold")]
    public Transform leftHandHoldPoint;
    public Transform rightHandHoldPoint;

    protected override void OnSelectEntering(SelectEnterEventArgs args)
    {
        /* Picked before the grab works out where to put the cat. */
        Transform hold = IsLeftHand(args.interactorObject) ? leftHandHoldPoint : rightHandHoldPoint;
        if (hold != null) attachTransform = hold;

        base.OnSelectEntering(args);
    }

    static bool IsLeftHand(IXRSelectInteractor interactor)
    {
        /* The XR Origin names its controllers "Left Controller"/"Right Controller". */
        for (Transform t = interactor.transform; t != null; t = t.parent)
        {
            string n = t.name;
            if (n.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
        }
        return false;
    }
}
