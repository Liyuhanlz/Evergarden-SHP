using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;

/* Lets A click this button while the ray hovers it. */
[RequireComponent(typeof(Button))]
public class UIButtonAConfirm : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    static UIButtonAConfirm currentHovered;
    static bool prevAPressed;

    private Button button;

    void Awake()
    {
        button = GetComponent<Button>();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button != null && button.interactable)
            currentHovered = this;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (currentHovered == this)
            currentHovered = null;
    }

    void OnDisable()
    {
        if (currentHovered == this)
            currentHovered = null;
    }

    void Update()
    {
        /* Only the currently-hovered instance needs to actually poll/dispatch. */
        if (currentHovered != this) return;

        bool aPressed = XRInput.Button(XRNode.LeftHand, CommonUsages.primaryButton) ||
                        XRInput.Button(XRNode.RightHand, CommonUsages.primaryButton);

        if (aPressed && !prevAPressed && button != null && button.interactable)
            button.onClick.Invoke();

        prevAPressed = aPressed;
    }
}
