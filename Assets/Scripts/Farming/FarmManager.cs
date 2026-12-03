using System.Collections.Generic;
using UnityEngine;

public class FarmManager : MonoBehaviour
{
    public static FarmManager Instance { get; private set; }

    [Header("All Farmland Tiles")]
    public List<Farmland> allTiles = new List<Farmland>();

    [Header("Player Reference")]
    public Transform playerTransform;

    private List<Farmland> readyTiles = new List<Farmland>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    void Start()
    {
        RefreshTileList();
    }

    [ContextMenu("Refresh Tile List")]
    public void RefreshTileList()
    {
        foreach (Farmland tile in allTiles)
        {
            if (tile != null)
                tile.OnReadyToHarvest -= HandleTileReady;
        }

        allTiles.Clear();
        allTiles.AddRange(FindObjectsByType<Farmland>(FindObjectsSortMode.None));

        foreach (Farmland tile in allTiles)
        {
            tile.OnReadyToHarvest += HandleTileReady;
        }

        Debug.Log("[FarmManager] Tracking " + allTiles.Count + " tiles.");
    }

    void HandleTileReady(Farmland tile)
    {
        if (!readyTiles.Contains(tile))
            readyTiles.Add(tile);

        /* Ready-to-harvest info is shown in the Magnifying Glass window instead. */
    }

    /* Harvests one tile when the player aims at a ready crop and presses A. */
    public CropData HarvestTile(Farmland tile)
    {
        if (tile == null) return null;

        /* Crops with pickable fruit are harvested by grabbing each fruit. */
        if (tile.HasPickableFruit) return null;

        CropData result = tile.Harvest();

        if (result != null)
        {
            int amount = result.harvestYield;
            if (tile.LastHarvestWasRegrowth)
                amount = Mathf.Max(1, Mathf.RoundToInt(amount * result.regrowthYieldMultiplier));

            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.AddCrop(result, amount);
            }
            else
            {
                Debug.LogWarning("[FarmManager] InventoryManager instance missing.");
            }

            readyTiles.Remove(tile);
            GameSfx.Play(GameSfx.Kind.Harvest, tile.transform.position);
        }

        return result;
    }

    /* Runs the tile's harvest after the last fruit is picked. */
    public void FinishFruitHarvest(Farmland tile)
    {
        if (tile == null) return;

        if (tile.Harvest() != null)
            readyTiles.Remove(tile);
    }
}
