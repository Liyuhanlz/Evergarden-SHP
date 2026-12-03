using UnityEngine;

/* Opens the shop from the booth's gaze prompt, once the merchant is at the booth. */
[RequireComponent(typeof(GazeInteractable))]
public class MerchantBooth : MonoBehaviour
{
    [Tooltip("Trading is only offered once this merchant has finished walking back and settled at the booth")]
    public MerchantNPC merchant;

    GazeInteractable gazeInteractable;

    void Awake()
    {
        gazeInteractable = GetComponent<GazeInteractable>();
        gazeInteractable.onInteractPressed.AddListener(TryEnterShop);
    }

    void Update()
    {
        bool merchantReady = merchant == null || merchant.IsAtBooth;
        bool notShopping = ShopInteractionController.Instance == null || !ShopInteractionController.Instance.IsInShopMode;
        bool shouldBeActive = merchantReady && notShopping;

        if (gazeInteractable.enabled != shouldBeActive)
            gazeInteractable.enabled = shouldBeActive;
    }

    void TryEnterShop()
    {
        if (ShopInteractionController.Instance == null) return;
        if (ShopInteractionController.Instance.IsInShopMode) return;

        ShopInteractionController.Instance.EnterShop();
    }
}
