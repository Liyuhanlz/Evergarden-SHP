using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/* Backpack Seeds tab: a grid of owned seeds. Clicking one loads it into the
   seed bag and highlights it. */
public class SeedPickerUI : MonoBehaviour
{
    public static SeedPickerUI Instance { get; private set; }

    [Header("Canvas")]
    public GameObject panelRoot;

    [Header("Rows")]
    public Transform rowContainer;
    public GameObject rowPrefab;

    [Header("Title")]
    [Tooltip("Left blank -- picking here is a plain click, same as every other backpack tab, so no " +
             "extra instruction is needed. Kept as a field in case a future tab wants a caption.")]
    public TMP_Text titleText;

    private SeedBag targetBag;
    private readonly List<GameObject> spawnedRows = new List<GameObject>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (panelRoot != null) panelRoot.SetActive(false);
    }

    void OnEnable()
    {
        if (SeedInventory.Instance != null) SeedInventory.Instance.OnSeedsChanged += Refresh;
    }

    void OnDisable()
    {
        if (SeedInventory.Instance != null) SeedInventory.Instance.OnSeedsChanged -= Refresh;
    }

    /* Position set by MenuManager. */
    public void OpenViewOnly(Vector3 position, Quaternion rotation)
    {
        /* Loads the seed into the bag whether or not it's held. */
        targetBag = SeedBag.Instance;

        if (panelRoot != null)
        {
            panelRoot.transform.position = position;
            panelRoot.transform.rotation = rotation;
        }

        Show();
    }

    void Show()
    {
        Refresh();
        if (panelRoot != null) panelRoot.SetActive(true);

        /* Refresh the raycaster so new rows are clickable right away. */
        Canvas.ForceUpdateCanvases();
    }

    public void Close()
    {
        targetBag = null;
        if (panelRoot != null) panelRoot.SetActive(false);
    }

    static readonly Color DefaultRowColor = new Color(1f, 1f, 1f, 0.15f);
    static readonly Color LoadedRowColor = new Color(1f, 0.82f, 0.15f, 0.75f);

    private readonly List<CropData> ownedCrops = new List<CropData>();

    void Refresh()
    {
        if (titleText != null) titleText.text = "";

        if (rowPrefab == null || rowContainer == null || SeedInventory.Instance == null) return;

        /* Only crops the player has bought. */
        ownedCrops.Clear();
        foreach (CropData c in SeedInventory.Instance.knownCrops)
            if (c != null && SeedInventory.Instance.GetCount(c) > 0)
                ownedCrops.Add(c);

        /* Which crop the bag is actually loaded with right now. */
        CropData loadedCrop = SeedBag.Instance != null ? SeedBag.Instance.seedData : null;

        while (spawnedRows.Count < ownedCrops.Count)
            spawnedRows.Add(Instantiate(rowPrefab, rowContainer));

        for (int i = 0; i < spawnedRows.Count; i++)
            spawnedRows[i].SetActive(i < ownedCrops.Count);

        for (int i = 0; i < ownedCrops.Count; i++)
        {
            CropData crop = ownedCrops[i];
            GameObject row = spawnedRows[i];

            bool isLoaded = loadedCrop != null && loadedCrop == crop;

            TMP_Text countText = row.transform.Find("CountText")?.GetComponent<TMP_Text>();
            Button select = row.GetComponent<Button>();
            Image rowBackground = row.GetComponent<Image>();

            SetCellIcon(row, crop);
            if (countText != null) countText.text = "x" + SeedInventory.Instance.GetCount(crop);
            if (rowBackground != null) rowBackground.color = isLoaded ? LoadedRowColor : DefaultRowColor;

            if (select != null)
            {
                select.onClick.RemoveAllListeners();
                select.interactable = targetBag != null;

                CropData captured = crop;
                select.onClick.AddListener(() => PickSeed(captured));
            }
        }
    }

    /* Show the crop icon, or its name if there's no icon. */
    static void SetCellIcon(GameObject cell, CropData crop)
    {
        Image icon = cell.transform.Find("Icon")?.GetComponent<Image>();
        TMP_Text nameFallback = cell.transform.Find("NameFallback")?.GetComponent<TMP_Text>();

        bool hasIcon = crop.icon != null;

        if (icon != null)
        {
            icon.sprite = crop.icon;
            icon.enabled = hasIcon;
        }

        if (nameFallback != null)
        {
            nameFallback.gameObject.SetActive(!hasIcon);
            nameFallback.text = crop.cropName;
        }
    }

    void PickSeed(CropData crop)
    {
        if (targetBag == null) return;

        targetBag.seedData = crop;
        Debug.Log("[SeedPickerUI] Loaded " + crop.cropName + " into the seed bag.");

        /* Stay open and re-highlight the loaded seed. */
        Refresh();
    }
}
