using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using TMPro;

/* Shop panel with Buy (seeds) and Sell (produce) tabs. Picking a row opens a
   detail panel with quantity, total and balance after the trade. */
public class ShopUI : MonoBehaviour
{
    public enum ShopTab { Buy, Sell }

    [Header("Canvas")]
    [Tooltip("The Canvas GameObject to show/hide when the shop opens/closes")]
    public GameObject shopCanvas;

    [Header("Tradeable Crops")]
    [Tooltip("Every crop the shop trades -- same list drives both the Buy and Sell tab")]
    public List<CropData> tradeableCrops = new List<CropData>();

    [Tooltip("Produce the shop buys but doesn't sell back (e.g. eggs) -- shown on the Sell tab only")]
    public List<CropData> sellOnlyItems = new List<CropData>();

    /* Sell tab lists everything the shop will buy from the player. */
    List<CropData> SellableItems()
    {
        List<CropData> items = new List<CropData>(tradeableCrops);
        items.AddRange(sellOnlyItems);
        return items;
    }

    [Header("Tabs")]
    public Button buyTabButton;
    public Button sellTabButton;

    [Header("Buy Tab - Row List")]
    [Tooltip("Prefab with child objects named: NameText, PriceText -- Button lives on the row root")]
    public GameObject buyRowPrefab;
    public Transform buyRowContainer;

    [Header("Buy Tab - Detail Panel")]
    [Tooltip("Shown once a crop is selected from the row list")]
    public GameObject buyDetailPanel;
    public TMP_Text buyCropNameText;
    public TMP_Text buyQtyText;
    public Button buyQtyMinusButton;
    public Button buyQtyPlusButton;
    [Tooltip("Current gold, shown above the cost -- so it reads balance, then cost")]
    public TMP_Text buyWalletText;
    [Tooltip("Total cost, red with a leading minus, e.g. \"-$30\"")]
    public TMP_Text buyCostText;
    [Tooltip("Balance after this purchase, shown right under the cost, e.g. \"$70 left\"")]
    public TMP_Text buyRemainingText;
    public Button buyConfirmButton;

    [Header("Sell Tab - Row List")]
    [Tooltip("Prefab with child objects named: NameText, CountText, PriceText -- Button on the row root")]
    public GameObject sellRowPrefab;
    public Transform sellRowContainer;

    [Header("Sell Tab - Detail Panel")]
    public GameObject sellDetailPanel;
    public TMP_Text sellCropNameText;
    public TMP_Text sellQtyText;
    public Button sellQtyMinusButton;
    public Button sellQtyPlusButton;
    public TMP_Text sellWalletText;
    [Tooltip("Total earnings, green with a leading plus, e.g. \"+$30\"")]
    public TMP_Text sellEarningsText;
    [Tooltip("Balance after this sale, shown right under the earnings, e.g. \"$130 total\"")]
    public TMP_Text sellRemainingText;
    public Button sellConfirmButton;

    [Tooltip("Sells everything the player has that the shop buys, in one go")]
    public Button sellAllButton;
    [Tooltip("Optional -- the Sell All button's label, e.g. \"Sell All (+$120)\"")]
    public TMP_Text sellAllText;

    [Header("Tab Layout (list beside detail)")]
    [Tooltip("Everything belonging to the Buy tab -- its scrollable item list on one side and its " +
             "detail area on the other. Shown only while the Buy tab is selected")]
    public GameObject buyTabContent;
    public GameObject sellTabContent;

    [Tooltip("\"Select an item\" placeholder shown in the Buy detail area until a row is picked")]
    public GameObject buyDetailHint;
    public GameObject sellDetailHint;

    [Header("Thumbstick Scrolling")]
    [Tooltip("Scroll view around each tab's item list -- the right thumbstick scrolls whichever one is showing")]
    public ScrollRect buyListScroll;
    public ScrollRect sellListScroll;

    [Tooltip("List scroll speed at full stick deflection, in the canvas's UI units per second (a row is ~16)")]
    public float thumbstickScrollSpeed = 80f;

    [Tooltip("Stick deflection below this is ignored, so a resting thumb doesn't drift the list")]
    public float thumbstickDeadzone = 0.2f;

    [Header("Wallet Display (header)")]
    [Tooltip("Optional -- shows the running gold balance at the top of the shop, regardless of tab")]
    public TMP_Text goldText;

    [Header("Audio")]
    [Tooltip("Plays on both Purchase and Sell confirms -- assign a clip to this AudioSource in the " +
             "Inspector whenever you have one; left with no clip, Play() is a harmless no-op")]
    public AudioSource tradeAudioSource;

    static readonly Color CostColor = new Color(0.75f, 0.1f, 0.1f);
    static readonly Color EarningsColor = new Color(0.1f, 0.5f, 0.1f);

    private ShopTab currentTab = ShopTab.Buy;

    public ShopTab CurrentTab => currentTab;

    private readonly List<GameObject> buyRows = new List<GameObject>();
    private readonly List<GameObject> sellRows = new List<GameObject>();

    private CropData selectedBuyCrop;
    private int buyQty = 1;
    private CropData selectedSellCrop;
    private int sellQty = 1;

    /* Hide by moving the canvas away instead of disabling it. */
    private Vector3 openPosition;
    private Quaternion openRotation;
    private bool isOpen;

    /* Any shop open right now (MenuManager keeps the backpack shut meanwhile). */
    public static bool AnyOpen { get; private set; }
    private static readonly Vector3 HiddenOffset = new Vector3(0f, -500f, 0f);

    void Awake()
    {
        if (shopCanvas != null)
        {
            openPosition = shopCanvas.transform.position;
            openRotation = shopCanvas.transform.rotation;
            shopCanvas.transform.position = openPosition + HiddenOffset;
        }

        if (buyTabButton != null) buyTabButton.onClick.AddListener(() => SelectTab(ShopTab.Buy));
        if (sellTabButton != null) sellTabButton.onClick.AddListener(() => SelectTab(ShopTab.Sell));

        if (buyQtyMinusButton != null) buyQtyMinusButton.onClick.AddListener(() => ChangeBuyQty(-1));
        if (buyQtyPlusButton != null) buyQtyPlusButton.onClick.AddListener(() => ChangeBuyQty(1));
        if (buyConfirmButton != null) buyConfirmButton.onClick.AddListener(ConfirmPurchase);

        if (sellQtyMinusButton != null) sellQtyMinusButton.onClick.AddListener(() => ChangeSellQty(-1));
        if (sellQtyPlusButton != null) sellQtyPlusButton.onClick.AddListener(() => ChangeSellQty(1));
        if (sellConfirmButton != null) sellConfirmButton.onClick.AddListener(ConfirmSell);
        if (sellAllButton != null) sellAllButton.onClick.AddListener(SellAll);

        RefreshDetailVisibility();

        if (buyCostText != null) buyCostText.color = CostColor;
        if (sellEarningsText != null) sellEarningsText.color = EarningsColor;
    }

    void OnEnable()
    {
        if (InventoryManager.Instance != null) InventoryManager.Instance.OnInventoryChanged += HandleInventoryChanged;
        if (PlayerWallet.Instance != null) PlayerWallet.Instance.OnGoldChanged += HandleGoldChanged;
    }

    void OnDisable()
    {
        if (InventoryManager.Instance != null) InventoryManager.Instance.OnInventoryChanged -= HandleInventoryChanged;
        if (PlayerWallet.Instance != null) PlayerWallet.Instance.OnGoldChanged -= HandleGoldChanged;
    }

    void HandleInventoryChanged()
    {
        RefreshSellTab();
        RefreshSellAll();
        if (selectedSellCrop != null) RefreshSellDetail();
    }

    void HandleGoldChanged(int newGold)
    {
        RefreshGoldText();
        if (selectedBuyCrop != null) RefreshBuyDetail();
        if (selectedSellCrop != null) RefreshSellDetail();
    }

    public Color selectedTabColor = new Color(1f, 0.85f, 0.3f, 1f);
    private Color buyTabDefaultColor, sellTabDefaultColor;
    private bool tabDefaultColorsCaptured;

    void UpdateTabHighlight(ShopTab tab)
    {
        if (!tabDefaultColorsCaptured)
        {
            if (buyTabButton != null) buyTabDefaultColor = buyTabButton.image.color;
            if (sellTabButton != null) sellTabDefaultColor = sellTabButton.image.color;
            tabDefaultColorsCaptured = true;
        }

        if (buyTabButton != null) buyTabButton.image.color = tab == ShopTab.Buy ? selectedTabColor : buyTabDefaultColor;
        if (sellTabButton != null) sellTabButton.image.color = tab == ShopTab.Sell ? selectedTabColor : sellTabDefaultColor;
    }

    public void SelectTab(ShopTab tab)
    {
        currentTab = tab;
        UpdateTabHighlight(tab);

        if (buyTabContent != null) buyTabContent.SetActive(tab == ShopTab.Buy);
        if (sellTabContent != null) sellTabContent.SetActive(tab == ShopTab.Sell);
        if (buyRowContainer != null) SetContainerActive(buyRowContainer, tab == ShopTab.Buy);
        if (sellRowContainer != null) SetContainerActive(sellRowContainer, tab == ShopTab.Sell);
        RefreshDetailVisibility();

        if (tab == ShopTab.Buy) RefreshBuyTab();
        else { RefreshSellTab(); RefreshSellAll(); }

        /* Refresh the raycaster so new rows are clickable right away. */
        Canvas.ForceUpdateCanvases();
    }

    void Update()
    {
        if (isOpen) ScrollListWithThumbstick();
    }

    /* Right stick scrolls the current list. */
    void ScrollListWithThumbstick()
    {
        ScrollRect list = currentTab == ShopTab.Buy ? buyListScroll : sellListScroll;
        if (list == null || list.content == null || list.viewport == null) return;

        Vector2 axis = XRInput.Stick(XRNode.RightHand);
        if (Mathf.Abs(axis.y) < thumbstickDeadzone) return;

        /* Same rows per second whatever the list length. */
        float overflow = list.content.rect.height - list.viewport.rect.height;
        if (overflow <= 0f) return;

        list.verticalNormalizedPosition = Mathf.Clamp01(
            list.verticalNormalizedPosition + axis.y * thumbstickScrollSpeed * Time.unscaledDeltaTime / overflow);
    }

    /* Show the selected row's controls, or a hint. */
    void RefreshDetailVisibility()
    {
        bool buyTab = currentTab == ShopTab.Buy;
        bool sellTab = currentTab == ShopTab.Sell;

        if (buyDetailPanel != null) buyDetailPanel.SetActive(buyTab && selectedBuyCrop != null);
        if (sellDetailPanel != null) sellDetailPanel.SetActive(sellTab && selectedSellCrop != null);
        if (buyDetailHint != null) buyDetailHint.SetActive(buyTab && selectedBuyCrop == null);
        if (sellDetailHint != null) sellDetailHint.SetActive(sellTab && selectedSellCrop == null);
    }

    static void SetContainerActive(Transform container, bool active)
    {
        /* Toggle the row container. */
        container.gameObject.SetActive(active);
    }

    /* BUY TAB */
    void RefreshBuyTab()
    {
        if (buyRowPrefab == null || buyRowContainer == null) return;

        while (buyRows.Count < tradeableCrops.Count)
            buyRows.Add(Instantiate(buyRowPrefab, buyRowContainer));

        for (int i = 0; i < buyRows.Count; i++)
            buyRows[i].SetActive(i < tradeableCrops.Count);

        for (int i = 0; i < tradeableCrops.Count; i++)
        {
            CropData crop = tradeableCrops[i];
            GameObject row = buyRows[i];
            if (crop == null) { row.SetActive(false); continue; }

            TMP_Text nameText = row.transform.Find("NameText")?.GetComponent<TMP_Text>();
            TMP_Text priceText = row.transform.Find("PriceText")?.GetComponent<TMP_Text>();
            Button rowButton = row.GetComponent<Button>();

            if (nameText != null) nameText.text = crop.cropName;
            if (priceText != null) priceText.text = "$" + crop.sellPrice;

            if (rowButton != null)
            {
                rowButton.onClick.RemoveAllListeners();
                CropData captured = crop;
                rowButton.onClick.AddListener(() => SelectBuyCrop(captured));
            }
        }
    }

    void SelectBuyCrop(CropData crop)
    {
        selectedBuyCrop = crop;
        buyQty = 1;

        RefreshDetailVisibility();

        RefreshBuyDetail();
    }

    void ChangeBuyQty(int delta)
    {
        if (selectedBuyCrop == null) return;
        buyQty = Mathf.Max(1, buyQty + delta);
        RefreshBuyDetail();
    }

    void RefreshBuyDetail()
    {
        if (selectedBuyCrop == null) return;

        int cost = selectedBuyCrop.sellPrice * buyQty;
        int gold = PlayerWallet.Instance != null ? PlayerWallet.Instance.Gold : 0;

        if (buyCropNameText != null) buyCropNameText.text = selectedBuyCrop.cropName;
        if (buyQtyText != null) buyQtyText.text = buyQty.ToString();
        if (buyWalletText != null) buyWalletText.text = "You have $" + gold;
        if (buyCostText != null) buyCostText.text = "-$" + cost;
        if (buyRemainingText != null) buyRemainingText.text = "$" + (gold - cost) + " left";
        if (buyConfirmButton != null) buyConfirmButton.interactable = gold >= cost;
    }

    /* Play the trade sound. */
    void PlayTradeSound()
    {
        if (tradeAudioSource != null && tradeAudioSource.clip != null) tradeAudioSource.Play();
        else GameSfx.Play(GameSfx.Kind.Purchase);
    }

    public void ConfirmPurchase()
    {
        if (selectedBuyCrop == null || PlayerWallet.Instance == null) return;

        int cost = selectedBuyCrop.sellPrice * buyQty;

        if (PlayerWallet.Instance.SpendGold(cost))
        {
            SeedInventory.Instance?.AddSeed(selectedBuyCrop, buyQty);
            PlayTradeSound();
            Debug.Log($"[ShopUI] Bought {buyQty}x {selectedBuyCrop.cropName} for ${cost}.");

            buyQty = 1;
            RefreshBuyDetail();
        }
        else
        {
            Debug.Log("[ShopUI] Not enough gold.");
        }
    }

    /* SELL TAB */
    void RefreshSellTab()
    {
        if (sellRowPrefab == null || sellRowContainer == null) return;
        /* Only redraw the open tab. */
        if (currentTab != ShopTab.Sell) return;

        List<CropData> sellable = SellableItems();

        while (sellRows.Count < sellable.Count)
            sellRows.Add(Instantiate(sellRowPrefab, sellRowContainer));

        for (int i = 0; i < sellRows.Count; i++)
            sellRows[i].SetActive(i < sellable.Count);

        for (int i = 0; i < sellable.Count; i++)
        {
            CropData crop = sellable[i];
            GameObject row = sellRows[i];
            if (crop == null) { row.SetActive(false); continue; }

            int owned = InventoryManager.Instance != null ? InventoryManager.Instance.GetCount(crop.cropName) : 0;

            TMP_Text nameText = row.transform.Find("NameText")?.GetComponent<TMP_Text>();
            TMP_Text countText = row.transform.Find("CountText")?.GetComponent<TMP_Text>();
            TMP_Text priceText = row.transform.Find("PriceText")?.GetComponent<TMP_Text>();
            Button rowButton = row.GetComponent<Button>();

            if (nameText != null) nameText.text = crop.cropName;
            if (countText != null) countText.text = crop.FormatAmount(owned);
            if (priceText != null) priceText.text = crop.PriceLabel;

            if (rowButton != null)
            {
                rowButton.onClick.RemoveAllListeners();
                rowButton.interactable = owned > 0;
                CropData captured = crop;
                rowButton.onClick.AddListener(() => SelectSellCrop(captured));
            }
        }
    }

    void SelectSellCrop(CropData crop)
    {
        selectedSellCrop = crop;
        sellQty = 1;

        RefreshDetailVisibility();

        RefreshSellDetail();
    }

    void ChangeSellQty(int delta)
    {
        if (selectedSellCrop == null) return;

        int owned = InventoryManager.Instance != null ? InventoryManager.Instance.GetCount(selectedSellCrop.cropName) : 0;
        sellQty = Mathf.Clamp(sellQty + delta, 1, Mathf.Max(1, owned));
        RefreshSellDetail();
    }

    void RefreshSellDetail()
    {
        if (selectedSellCrop == null) return;

        int owned = InventoryManager.Instance != null ? InventoryManager.Instance.GetCount(selectedSellCrop.cropName) : 0;
        sellQty = Mathf.Clamp(sellQty, 1, Mathf.Max(1, owned));

        int earnings = selectedSellCrop.sellPrice * sellQty;
        int gold = PlayerWallet.Instance != null ? PlayerWallet.Instance.Gold : 0;

        bool hasUnit = !string.IsNullOrEmpty(selectedSellCrop.unit);
        if (sellCropNameText != null) sellCropNameText.text = selectedSellCrop.cropName + " (have " + owned + (hasUnit ? " " + selectedSellCrop.unit : "") + ")";
        if (sellQtyText != null) sellQtyText.text = sellQty + (hasUnit ? " " + selectedSellCrop.unit : "");
        if (sellWalletText != null) sellWalletText.text = "You have $" + gold;
        if (sellEarningsText != null) sellEarningsText.text = "+$" + earnings;
        if (sellRemainingText != null) sellRemainingText.text = "$" + (gold + earnings) + " total";
        if (sellConfirmButton != null) sellConfirmButton.interactable = owned > 0;
    }

    /* What everything sellable in the inventory is worth right now. */
    int SellAllValue()
    {
        if (InventoryManager.Instance == null) return 0;
        int total = 0;
        foreach (CropData crop in SellableItems())
            if (crop != null) total += crop.sellPrice * InventoryManager.Instance.GetCount(crop.cropName);
        return total;
    }

    void RefreshSellAll()
    {
        int value = SellAllValue();
        if (sellAllButton != null) sellAllButton.interactable = value > 0;
        if (sellAllText != null) sellAllText.text = value > 0 ? "Sell All (+$" + value + ")" : "Sell All";
    }

    /* Sells every item the shop buys, all of it, in one go. */
    public void SellAll()
    {
        if (InventoryManager.Instance == null) return;

        int earnings = 0, items = 0;
        foreach (CropData crop in SellableItems())
        {
            if (crop == null) continue;
            int owned = InventoryManager.Instance.GetCount(crop.cropName);
            if (owned <= 0) continue;
            if (InventoryManager.Instance.RemoveCrop(crop.cropName, owned))
            {
                earnings += crop.sellPrice * owned;
                items += owned;
            }
        }
        if (earnings <= 0) return;

        PlayerWallet.Instance?.AddGold(earnings);
        PlayTradeSound();
        HUD.Instance?.ShowAlert("Sold everything for $" + earnings + "!");
        Debug.Log($"[ShopUI] Sold all ({items} items) for ${earnings}.");

        selectedSellCrop = null;
        RefreshDetailVisibility();
        RefreshSellTab();
        RefreshSellAll();
    }

    public void ConfirmSell()
    {
        if (selectedSellCrop == null || InventoryManager.Instance == null) return;

        int owned = InventoryManager.Instance.GetCount(selectedSellCrop.cropName);
        int qty = Mathf.Clamp(sellQty, 1, Mathf.Max(1, owned));
        if (qty <= 0 || owned <= 0) return;

        if (InventoryManager.Instance.RemoveCrop(selectedSellCrop.cropName, qty))
        {
            int earnings = selectedSellCrop.sellPrice * qty;
            PlayerWallet.Instance?.AddGold(earnings);
            PlayTradeSound();
            Debug.Log($"[ShopUI] Sold {qty}x {selectedSellCrop.cropName} for ${earnings}.");

            sellQty = 1;
            RefreshSellDetail();
        }
    }

    void RefreshGoldText()
    {
        if (goldText != null && PlayerWallet.Instance != null)
            goldText.text = "$" + PlayerWallet.Instance.Gold;
    }

    public void Open()
    {
        if (shopCanvas != null)
            shopCanvas.transform.SetPositionAndRotation(openPosition, openRotation);
        isOpen = true;
        AnyOpen = true;

        /* Close other menus first. */
        MenuManager.Instance?.CloseAllMenus();

        if (GameClock.Instance != null)
            GameClock.Instance.IsPaused = true;

        RefreshGoldText();

        selectedBuyCrop = null;
        selectedSellCrop = null;

        SelectTab(ShopTab.Buy);
    }

    public void Close()
    {
        if (shopCanvas != null)
            shopCanvas.transform.position = openPosition + HiddenOffset;
        isOpen = false;
        AnyOpen = false;

        if (GameClock.Instance != null)
            GameClock.Instance.IsPaused = false;
    }
}
