using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

/* Steps the tool rack one tool at a time with the right thumbstick and
   shows only the centred tool. */
public class ToolRackDrag : MonoBehaviour
{
    [Tooltip("The rack of sockets that moves to center the selected tool")]
    public Transform track;

    [Tooltip("The sockets on the track, left to right, in the same order they're placed. " +
             "The stick steps through them in this order.")]
    public XRSocketInteractor[] slots;

    [Tooltip("Stick deflection past this counts as a flick to the next/previous tool")]
    public float stickThreshold = 0.6f;

    [Tooltip("The stick must return below this before another flick registers, " +
             "so holding it over steps only once")]
    public float stickResetThreshold = 0.3f;

    private int selectedSlot = 0;
    private bool stickArmed = true;
    private int visibleSlot = -1;

    /* Refresh visibility when a socket gets a tool. */
    void OnEnable()
    {
        if (slots == null) return;
        foreach (var slot in slots)
            if (slot != null) slot.selectEntered.AddListener(OnSlotSeated);
    }

    void OnDisable()
    {
        if (slots == null) return;
        foreach (var slot in slots)
            if (slot != null) slot.selectEntered.RemoveListener(OnSlotSeated);
    }

    void OnSlotSeated(SelectEnterEventArgs args) => visibleSlot = -1;

    void Update()
    {
        if (track == null) return;

        if (slots == null || slots.Length == 0) return;

        bool isOpen = MenuManager.Instance != null && MenuManager.Instance.ToolInventoryOpen;
        float stickX = 0f;

        if (isOpen)
        {
            stickX = XRInput.Stick(XRNode.RightHand).x;
        }

        if (Mathf.Abs(stickX) < stickResetThreshold)
        {
            stickArmed = true;
        }
        else if (stickArmed && Mathf.Abs(stickX) >= stickThreshold)
        {
            stickArmed = false;
            /* Wraps around at either end, so the rack loops in both directions. */
            int step = stickX > 0f ? 1 : -1;
            selectedSlot = (selectedSlot + step + slots.Length) % slots.Length;
        }

        CenterSelectedSlot();
        UpdateVisibleSlot();
    }

    /* Centre the selected socket on the panel. */
    void CenterSelectedSlot()
    {
        if (slots[selectedSlot] == null) return;

        Vector3 pos = track.localPosition;
        pos.x = -slots[selectedSlot].transform.localPosition.x;
        track.localPosition = pos;
    }

    void UpdateVisibleSlot()
    {
        if (selectedSlot == visibleSlot) return;
        visibleSlot = selectedSlot;

        for (int i = 0; i < slots.Length; i++)
        {
            bool visible = i == selectedSlot;
            SetSeatedToolVisible(slots[i], visible);
            SetCueVisible(slots[i], visible);
        }
    }

    /* Shows or hides the seated tool's renderers and colliders. */
    static void SetSeatedToolVisible(XRSocketInteractor socket, bool visible)
    {
        if (socket == null || socket.interactablesSelected.Count == 0) return;

        Transform tool = (socket.interactablesSelected[0] as Component)?.transform;
        if (tool == null) return;

        foreach (var renderer in tool.GetComponentsInChildren<Renderer>(true))
            renderer.enabled = visible;

        foreach (var collider in tool.GetComponentsInChildren<Collider>(true))
            collider.enabled = visible;
    }

    /* The socket's name label canvas, under CueAnchor. */
    static void SetCueVisible(XRSocketInteractor socket, bool visible)
    {
        if (socket == null) return;

        Transform cue = socket.transform.Find("CueAnchor/Canvas");
        if (cue == null) cue = socket.transform.Find("Canvas");
        if (cue != null) cue.gameObject.SetActive(visible);
    }
}
