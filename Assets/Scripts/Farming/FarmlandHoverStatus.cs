using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

/* Outlines a ready crop when the ray hovers its tile, and harvests it when
   A is pressed while aiming at it. Crop details live in the Magnifying Glass window. */
[RequireComponent(typeof(Farmland))]
[RequireComponent(typeof(XRSimpleInteractable))]
public class FarmlandHoverStatus : MonoBehaviour
{
    [Tooltip("A shared thin highlight that outlines whichever tile's crop is both hovered AND ready " +
             "to harvest")]
    public Transform harvestHighlight;

    [Tooltip("Height the harvest highlight sits above the tile's pivot -- tiles are a solid 0.5m " +
             "cube with the pivot at the base, so this needs to clear the whole cube")]
    public float harvestHighlightHeight = 0.51f;

    private Farmland farmland;
    private XRSimpleInteractable interactable;

    /* The tile currently hovered. */
    private static FarmlandHoverStatus currentOwner;

    /* Shared A-button state for harvesting. */
    private static ButtonEdge harvestButton;

    void Awake()
    {
        farmland = GetComponent<Farmland>();
        interactable = GetComponent<XRSimpleInteractable>();
    }

    void OnEnable()
    {
        interactable.hoverEntered.AddListener(OnHoverEntered);
        interactable.hoverExited.AddListener(OnHoverExited);

        /* Always hoverable so harvest aiming works. */
        interactable.enabled = true;
    }

    void OnDisable()
    {
        interactable.hoverEntered.RemoveListener(OnHoverEntered);
        interactable.hoverExited.RemoveListener(OnHoverExited);

        if (currentOwner == this)
        {
            currentOwner = null;
            if (harvestHighlight != null) harvestHighlight.gameObject.SetActive(false);
        }
    }

    void OnHoverEntered(HoverEnterEventArgs args)
    {
        currentOwner = this;
    }

    void OnHoverExited(HoverExitEventArgs args)
    {
        if (currentOwner != this) return;
        currentOwner = null;
        if (harvestHighlight != null) harvestHighlight.gameObject.SetActive(false);
    }

    /* Only the hovered tile does any work each frame. */
    void Update()
    {
        if (currentOwner != this) return;

        UpdateHarvestHighlight();
        HandleHarvestInput();
    }

    bool IsReadyToHarvestNow()
    {
        return farmland.cropData != null && farmland.cropData.IsReadyToHarvest(farmland.daysWatered);
    }

    void UpdateHarvestHighlight()
    {
        if (harvestHighlight == null) return;

        bool ready = IsReadyToHarvestNow();
        harvestHighlight.gameObject.SetActive(ready);

        if (ready)
            harvestHighlight.position = transform.position + Vector3.up * harvestHighlightHeight;
    }

    /* Harvest when this tile is hovered, ready and A is pressed. */
    void HandleHarvestInput()
    {
        if (harvestButton.Pressed(XRNode.RightHand, CommonUsages.primaryButton) &&
            IsReadyToHarvestNow() && FarmManager.Instance != null)
            FarmManager.Instance.HarvestTile(farmland);
    }
}
