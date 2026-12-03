using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/* Grab handle around a ripe crop without fruit; grabbing it harvests the tile. */
[RequireComponent(typeof(BoxCollider))]
public class CropHarvestHandle : MonoBehaviour
{
    /* Layer the ray hits but the player's body ignores. */
    public const int HandleLayer = 31;

    /* Smallest grab box, in meters (a farm tile is 0.5 m across). */
    const float MinWidth = 0.5f;
    const float MinHeight = 0.6f;

    Farmland tile;
    XRSimpleInteractable interactable;

    static bool layerSetUp;

    /* Wraps the crop model in a grab handle for its tile. */
    public static void AddTo(GameObject cropModel, Farmland tile)
    {
        Renderer[] renderers = cropModel.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);

        SetUpLayer();

        /* Cover the whole tile so short crops are easy to grab. */
        Vector3 size = new Vector3(Mathf.Max(bounds.size.x, MinWidth),
                                   Mathf.Max(bounds.size.y, MinHeight),
                                   Mathf.Max(bounds.size.z, MinWidth));
        Vector3 center = new Vector3(bounds.center.x, bounds.min.y + size.y * 0.5f, bounds.center.z);

        GameObject go = new GameObject("HarvestHandle");
        go.layer = HandleLayer;
        go.transform.SetParent(cropModel.transform, false);
        go.transform.position = center;

        /* Collider first: the interactable collects its colliders on Awake. */
        BoxCollider box = go.AddComponent<BoxCollider>();
        Vector3 scale = go.transform.lossyScale;
        box.size = new Vector3(size.x / scale.x, size.y / scale.y, size.z / scale.z);

        CropHarvestHandle handle = go.AddComponent<CropHarvestHandle>();
        handle.tile = tile;
    }

    static void SetUpLayer()
    {
        /* Add the handle layer to each hand's mask. */
        foreach (XRDirectInteractor hand in FindObjectsByType<XRDirectInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            hand.physicsLayerMask |= 1 << HandleLayer;

        if (layerSetUp) return;
        layerSetUp = true;
        /* the player's body */
        Physics.IgnoreLayerCollision(HandleLayer, 2, true);
        Physics.IgnoreLayerCollision(HandleLayer, HandleLayer, true);
    }

    void Awake()
    {
        interactable = gameObject.AddComponent<XRSimpleInteractable>();
        interactable.selectEntered.AddListener(OnGrabbed);
    }

    void OnGrabbed(SelectEnterEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor) return;

        /* Let go straight away -- the plant is harvested, nothing stays in hand. */
        if (interactable.interactionManager != null)
            interactable.interactionManager.CancelInteractableSelection((IXRSelectInteractable)interactable);

        if (args.interactorObject is XRBaseControllerInteractor hand)
            hand.SendHapticImpulse(0.4f, 0.1f);

        if (tile != null && FarmManager.Instance != null)
            FarmManager.Instance.HarvestTile(tile);
    }
}
